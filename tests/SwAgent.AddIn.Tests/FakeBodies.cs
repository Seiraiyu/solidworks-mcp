using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>A body of a fake part (plan 11.A): its entity (for references), measurements and faces.</summary>
sealed class FakeBodyShape
{
    public FakeEntity Entity { get; set; } = null!;
    public string Name { get; set; } = "";
    public BodyKind Kind { get; set; }
    public double VolumeMm3 { get; set; }
    public double AreaMm2 { get; set; }
    public Point3 Centroid { get; set; } = new Point3();
    public Box3? Box { get; set; }
    public bool Hidden { get; set; }
    public string? CutListItem { get; set; }
    public List<FakeEntity> Faces { get; } = new List<FakeEntity>();
}

/// <summary>
/// A fake part's bodies (plan 11.A). Each body feature replaces the shapes with what it makes, as SOLIDWORKS would, and
/// deleting the feature puts the old shapes back. Tests steer the outcome: <see cref="Booleans"/> is the modeller's
/// truth, <see cref="CombineMakes"/> what the combine feature actually leaves when it should differ, and the
/// Split/MoveCopy/Delete knobs break their results the same way.
/// </summary>
sealed partial class FakeDocument
{
    public List<FakeBodyShape> Shapes { get; } = new List<FakeBodyShape>();

    readonly Dictionary<string, int> _bodyNames = new Dictionary<string, int>(StringComparer.Ordinal);

    public static Box3 BoxOf(double x0, double y0, double z0, double x1, double y1, double z1) =>
        new Box3 { Min = new Point3(x0, y0, z0), Max = new Point3(x1, y1, z1) };

    /// <summary>Adds a body with six faces; a solid adds its volume to the part's mass properties.</summary>
    public FakeBodyShape AddBody(string name, BodyKind kind, double volumeMm3, Point3 centroid, Box3? box, double areaMm2 = 0, bool hidden = false)
    {
        var shape = Shape(name, kind, volumeMm3, centroid, box, areaMm2);
        shape.Hidden = hidden;
        Shapes.Add(shape);
        if (kind == BodyKind.Solid)
        {
            MassProperties ??= new ModelMassResult();
            MassProperties.VolumeMm3 += volumeMm3;
        }
        return shape;
    }

    /// <summary>A 20 mm cube from x = <paramref name="x"/> to x + 20, y and z 0 to 20: 8000 mm³, centred at (x + 10, 10, 10).</summary>
    public FakeBodyShape AddCube(string name, double x) =>
        AddBody(name, BodyKind.Solid, 8000, new Point3(x + 10, 10, 10), BoxOf(x, 0, 0, x + 20, 20, 20), areaMm2: 2400);

    FakeBodyShape Shape(string name, BodyKind kind, double volumeMm3, Point3 centroid, Box3? box, double areaMm2)
    {
        var shape = new FakeBodyShape
        {
            Entity = Add(ReferenceKind.Body, new EntityInfo { Name = name, Geometry = GeometryType.Other }),
            Name = name, Kind = kind, VolumeMm3 = volumeMm3, AreaMm2 = areaMm2, Centroid = centroid, Box = box,
        };
        for (int i = 0; i < 6; i++) shape.Faces.Add(Add(ReferenceKind.Face, new EntityInfo { Feature = name, Geometry = GeometryType.Plane, AreaMm2 = areaMm2 / 6 }));
        return shape;
    }

    FakeBodyShape ShapeOf(object body) => Shapes.Single(s => ReferenceEquals(s.Entity, body));

    public IReadOnlyList<BodyFacts> ListBodies() =>
        Shapes.OrderBy(s => s.Kind).Select(s => new BodyFacts(s.Entity, s.Name, s.Kind, s.Faces.Count, s.Kind == BodyKind.Solid ? s.VolumeMm3 : 0, s.AreaMm2, s.Centroid, s.Box, s.Hidden, s.CutListItem)).ToList();

    public (int Count, double AreaMm2) SurfaceSummary() =>
        (Shapes.Count(s => s.Kind == BodyKind.Surface), Shapes.Where(s => s.Kind == BodyKind.Surface).Sum(s => s.AreaMm2));

    public IReadOnlyList<object> TopologyOf(object body, TopologyKind kind) =>
        kind == TopologyKind.Face ? ShapeOf(body).Faces.Cast<object>().ToList() : new List<object>();

    /// <summary>Every feature made with a scope: the feature's name and the bodies' names.</summary>
    public List<(string Feature, List<string> Bodies)> Scopes { get; } = new List<(string, List<string>)>();

    /// <summary>A feature with a scope is not made (SOLIDWORKS refusing the scope).</summary>
    public bool ScopeRefused { get; set; }

    /// <summary>Run when a feature with a scope is made: a test changes a body outside the scope here (SOLIDWORKS ignoring the scope).</summary>
    public Action? OnScope { get; set; }

    /// <summary>Records the scope of a feature just made, as SOLIDWORKS takes it at creation.</summary>
    object? Scoped(object? made, IReadOnlyList<object>? bodies)
    {
        if (made == null || bodies == null) return made;
        Scopes.Add((((FakeEntity)made).Info.Name ?? "?", bodies.Select(x => ShapeOf(x).Name).ToList()));
        OnScope?.Invoke();
        return made;
    }

    /// <summary>What TryBoolean reports (the modeller's truth); null for a modeller that gives nothing.</summary>
    public BooleanOutcome? Booleans { get; set; }

    /// <summary>What the combine feature leaves, when it differs from <see cref="Booleans"/> (a combine that is not what was asked).</summary>
    public BooleanOutcome? CombineMakes { get; set; }

    /// <summary>Body features (combine, split, move/copy, delete body) make nothing (SOLIDWORKS returning no feature).</summary>
    public bool BodyFeatureRefuses { get; set; }

    public List<string> BodyCalls { get; } = new List<string>();

    public BooleanOutcome? TryBoolean(BodyBoolean op, object main, IReadOnlyList<object> tools) => Booleans;

    public object? Combine(BodyBoolean op, object main, IReadOnlyList<object> tools)
    {
        var used = new[] { main }.Concat(tools).Select(ShapeOf).ToList();
        BodyCalls.Add($"combine {Wire(op)} {string.Join(",", used.Select(s => s.Name))}");
        var outcome = CombineMakes ?? Booleans;
        if (BodyFeatureRefuses || outcome == null) return null;
        string name = Next("Combine");
        var made = Enumerable.Range(0, outcome.Pieces)
            .Select(i => Shape(outcome.Pieces == 1 ? name : $"{name}[{i + 1}]", BodyKind.Solid, outcome.VolumeMm3 / outcome.Pieces, used[0].Centroid, used[0].Box, 0)).ToList();
        return BodyFeature(name, "CombineBodies", Shapes.Where(s => !used.Contains(s)).Concat(made).ToList());
    }

    /// <summary>Added to the second piece of every body split (a split that loses or gains volume).</summary>
    public double SplitError { get; set; }

    public object? Split(IReadOnlyList<object> tools)
    {
        BodyCalls.Add($"split by {tools.Count}");
        if (BodyFeatureRefuses) return null;
        string name = Next("Split");
        var next = new List<FakeBodyShape>();
        foreach (var s in Shapes)
        {
            if (s.Kind != BodyKind.Solid)
            {
                next.Add(s);
                continue;
            }
            next.Add(Shape(s.Name + "[1]", BodyKind.Solid, s.VolumeMm3 / 2, new Point3(s.Centroid.X, s.Centroid.Y, s.Centroid.Z - 5), s.Box, 0));
            next.Add(Shape(s.Name + "[2]", BodyKind.Solid, s.VolumeMm3 / 2 + SplitError, new Point3(s.Centroid.X, s.Centroid.Y, s.Centroid.Z + 5), s.Box, 0));
        }
        return BodyFeature(name, "Split", next);
    }

    /// <summary>Added to x of every centre moved (a move that lands in the wrong place).</summary>
    public double MoveErrorMm { get; set; }

    public object? MoveCopy(IReadOnlyList<object> bodies, Vector3? translateMm, BodyRotation? rotate, bool copy)
    {
        var moved = bodies.Select(ShapeOf).ToList();
        BodyCalls.Add($"{(copy ? "copy" : "move")} {string.Join(",", moved.Select(s => s.Name))}");
        if (BodyFeatureRefuses) return null;
        string name = Next("Body-Move/Copy");
        var next = copy ? Shapes.ToList() : Shapes.Where(s => !moved.Contains(s)).ToList();
        foreach (var s in moved)
        {
            var c = BodyChecks.Moved(s.Centroid, translateMm, rotate);
            Box3? box = s.Box == null || translateMm == null ? s.Box : BoxOf(s.Box.Min.X + translateMm.X, s.Box.Min.Y + translateMm.Y, s.Box.Min.Z + translateMm.Z,
                s.Box.Max.X + translateMm.X, s.Box.Max.Y + translateMm.Y, s.Box.Max.Z + translateMm.Z);
            next.Add(Shape(copy ? s.Name + "[copy]" : s.Name, s.Kind, s.VolumeMm3, new Point3(c.X + MoveErrorMm, c.Y, c.Z), box, s.AreaMm2));
        }
        return BodyFeature(name, "MoveCopyBody", next);
    }

    /// <summary>A body the delete-body feature leaves although it should go (SOLIDWORKS deleting fewer).</summary>
    public string? BodyDeleteSpares { get; set; }

    public object? DeleteBodies(IReadOnlyList<object> bodies, bool keep)
    {
        var named = bodies.Select(ShapeOf).ToList();
        BodyCalls.Add($"{(keep ? "keep" : "delete")} {string.Join(",", named.Select(s => s.Name))}");
        if (BodyFeatureRefuses) return null;
        string name = Next("Body-Delete/Keep");
        var next = Shapes.Where(s => (keep ? named.Contains(s) : !named.Contains(s)) || s.Name == BodyDeleteSpares).ToList();
        return BodyFeature(name, "BodyDelete", next);
    }

    string Next(string prefix)
    {
        _bodyNames[prefix] = _bodyNames.TryGetValue(prefix, out int n) ? n + 1 : 1;
        return prefix + _bodyNames[prefix];
    }

    static string Wire(BodyBoolean op) => WireNames.ForEnum(op);

    /// <summary>A feature in the tree that leaves <paramref name="after"/> as the bodies; deleting it puts the old ones back.</summary>
    FakeEntity BodyFeature(string name, string type, List<FakeBodyShape> after)
    {
        var before = Shapes.ToList();
        var feature = AddFeature(name, type);
        SetShapes(after);
        Undo(feature, () => SetShapes(before));
        return feature;
    }

    /// <summary>Makes <paramref name="next"/> the bodies: entities of bodies gone leave the document, new ones join it, and the solid volume follows.</summary>
    void SetShapes(List<FakeBodyShape> next)
    {
        double delta = next.Where(s => s.Kind == BodyKind.Solid).Sum(s => s.VolumeMm3) - Shapes.Where(s => s.Kind == BodyKind.Solid).Sum(s => s.VolumeMm3);
        foreach (var gone in Shapes.Where(s => !next.Contains(s)))
        {
            Entities.Remove(gone.Entity);
            Entities.RemoveAll(gone.Faces.Contains);
        }
        foreach (var added in next.Where(s => !Shapes.Contains(s)))
        {
            if (!Entities.Contains(added.Entity)) Entities.Add(added.Entity);
            Entities.AddRange(added.Faces.Where(f => !Entities.Contains(f)));
        }
        Shapes.Clear();
        Shapes.AddRange(next);
        MassProperties ??= new ModelMassResult();
        MassProperties.VolumeMm3 += delta;
    }
}
