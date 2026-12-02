using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Surface edits of a <see cref="FakeDocument"/> (plan 11.E): each is a feature that leaves the bodies SOLIDWORKS would,
/// so the operations' checks can be proven; the knobs make them wrong. Deleting the feature puts the bodies and their
/// open edges back.
/// </summary>
sealed partial class FakeDocument
{
    public List<(List<object> Faces, double DistanceMm, bool Reverse)> SurfaceOffsets { get; } = new List<(List<object>, double, bool)>();
    public List<(List<object> Bodies, SurfaceKnitSpec Spec)> SurfaceKnits { get; } = new List<(List<object>, SurfaceKnitSpec)>();
    public List<(List<object> Bodies, object Tool, List<Point3> Keep)> SurfaceTrims { get; } = new List<(List<object>, object, List<Point3>)>();
    public List<(List<object> Edges, SurfaceFillSpec Spec)> SurfaceFills { get; } = new List<(List<object>, SurfaceFillSpec)>();
    public List<(object Body, SurfaceThickenSpec Spec)> SurfaceThickens { get; } = new List<(object, SurfaceThickenSpec)>();

    /// <summary>A knit with form_solid leaves a surface with one 20 mm open edge (the surfaces not closing).</summary>
    public bool KnitStaysOpen { get; set; }

    /// <summary>A knit leaves two surface bodies, each half the area (the surfaces not meeting).</summary>
    public bool KnitLeavesApart { get; set; }

    /// <summary>The volume of the solid a closing knit makes, mm³.</summary>
    public double KnitSolidVolumeMm3 { get; set; } = 8000;

    /// <summary>The share of the trimmed bodies' area a trim keeps.</summary>
    public double TrimKeeps { get; set; } = 0.75;

    /// <summary>What DistanceMm reads from a trimmed body's faces to any point (a trim that kept another piece).</summary>
    public double TrimKeepMissMm { get; set; }

    /// <summary>A merged fill leaves its edges open.</summary>
    public bool FillLeavesOpen { get; set; }

    /// <summary>Added to a thicken's volume, mm³.</summary>
    public double ThickenVolumeError { get; set; }

    /// <summary>The volume an enclosed thicken fills, mm³.</summary>
    public double EnclosedVolumeMm3 { get; set; } = 8000;

    /// <summary>A <paramref name="width"/> × <paramref name="height"/> rectangle of lines at height <paramref name="z"/>, its corner at (x, y).</summary>
    public static ModelCurve[] Rectangle(double x, double y, double width, double height, double z = 0) => new[]
    {
        ModelCurve.Line(new Point3(x, y, z), new Point3(x + width, y, z)),
        ModelCurve.Line(new Point3(x + width, y, z), new Point3(x + width, y + height, z)),
        ModelCurve.Line(new Point3(x + width, y + height, z), new Point3(x, y + height, z)),
        ModelCurve.Line(new Point3(x, y + height, z), new Point3(x, y, z)),
    };

    public static ModelCurve[] Square(double x, double y, double side, double z = 0) => Rectangle(x, y, side, side, z);

    /// <summary>A surface body of <paramref name="areaMm2"/> whose faces lie under every point asked (DistanceMm 0), and whose open edges are <paramref name="boundary"/>.</summary>
    public FakeBodyShape AddSurface(string name, double areaMm2, params ModelCurve[] boundary)
    {
        var shape = AddBody(name, BodyKind.Surface, 0, new Point3(0, 0, 0), null, areaMm2);
        shape.Faces.ForEach(f => f.Info.DistanceMm = 0);
        _openEdges[shape.Entity] = boundary.Select(c => OpenEdge(name, c, 0)).ToList();
        return shape;
    }

    FakeEntity OpenEdge(string feature, ModelCurve c, double missMm)
    {
        var edge = Add(ReferenceKind.Edge, new EntityInfo
        {
            Feature = feature, Geometry = c.Kind == CurveKind.Line ? GeometryType.Line : GeometryType.Circle, LengthMm = c.LengthMm, DistanceMm = missMm,
        });
        Curves[edge] = new List<ModelCurve> { c };
        return edge;
    }

    /// <summary>A feature that leaves the bodies <paramref name="next"/> gives for its name; deleting it puts the bodies and the open edges back.</summary>
    FakeEntity Replacing(string prefix, string type, int faces, Func<string, List<FakeBodyShape>> next)
    {
        var feature = MakeFeature(prefix, type, 0, faces);
        var before = Shapes.ToList();
        var open = _openEdges.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
        SetShapes(next(feature.Info.Name!));
        Undo(feature, () =>
        {
            SetShapes(before);
            _openEdges.Clear();
            foreach (var kv in open) _openEdges[kv.Key] = kv.Value;
        });
        return feature;
    }

    /// <summary>A surface of the faces' area whose open edges are one 10 mm line per face; each face then reads the distance asked (plus SurfaceEdgeMissMm) from any point.</summary>
    public object? SurfaceOffset(IReadOnlyList<object> faces, double distanceMm, bool reverse)
    {
        SurfaceOffsets.Add((faces.ToList(), distanceMm, reverse));
        Refusing("an offset surface");
        if (FeatureRefuses) return null;
        var sources = faces.Cast<FakeEntity>().ToList();
        sources.ForEach(f => f.Info.DistanceMm = distanceMm + SurfaceEdgeMissMm);
        var boundary = sources.Select((_, i) => ModelCurve.Line(new Point3(0, 10 * i, 0), new Point3(10, 10 * i, 0))).ToList();
        return Surface("Surface-Offset", SurfaceFacts.OffsetType, sources.Sum(f => f.Info.AreaMm2 ?? 0), boundary);
    }

    /// <summary>The bodies replaced by one of their area (plus SurfaceAreaError): a surface, or with form_solid a solid of KnitSolidVolumeMm3.</summary>
    public object? SurfaceKnit(IReadOnlyList<object> bodies, SurfaceKnitSpec spec)
    {
        SurfaceKnits.Add((bodies.ToList(), spec));
        Refusing("a knit");
        if (FeatureRefuses) return null;
        var used = bodies.Select(ShapeOf).ToList();
        double area = used.Sum(s => s.AreaMm2) + SurfaceAreaError;
        var origin = new Point3(0, 0, 0);
        return Replacing("Surface-Knit", SurfaceFacts.KnitType, 1, name =>
        {
            var kept = Shapes.Where(s => !used.Contains(s)).ToList();
            if (spec.FormSolid && !KnitStaysOpen) return kept.Concat(new[] { Shape(name, BodyKind.Solid, KnitSolidVolumeMm3, origin, null, area) }).ToList();
            if (KnitLeavesApart) return kept.Concat(new[] { Shape(name, BodyKind.Surface, 0, origin, null, area / 2), Shape(name + "[2]", BodyKind.Surface, 0, origin, null, area / 2) }).ToList();
            var knitted = Shape(name, BodyKind.Surface, 0, origin, null, area);
            if (KnitStaysOpen) _openEdges[knitted.Entity] = new List<FakeEntity> { OpenEdge(name, ModelCurve.Line(origin, new Point3(20, 0, 0)), 0) };
            return kept.Concat(new[] { knitted }).ToList();
        });
    }

    /// <summary>The bodies replaced by one of TrimKeeps of their area, whose faces read TrimKeepMissMm from any point.</summary>
    public object? SurfaceTrim(IReadOnlyList<object> bodies, object tool, IReadOnlyList<Point3> keep)
    {
        SurfaceTrims.Add((bodies.ToList(), tool, keep.ToList()));
        Refusing("a trim");
        if (FeatureRefuses) return null;
        var used = bodies.Select(ShapeOf).ToList();
        return Replacing("Surface-Trim", SurfaceFacts.TrimType, 1, name =>
        {
            var trimmed = Shape(name, BodyKind.Surface, 0, new Point3(0, 0, 0), null, used.Sum(s => s.AreaMm2) * TrimKeeps);
            trimmed.Faces.ForEach(f => f.Info.DistanceMm = TrimKeepMissMm);
            return Shapes.Where(s => !used.Contains(s)).Concat(new[] { trimmed }).ToList();
        });
    }

    /// <summary>Unmerged, a surface of the loop's area (100 mm² when not measured) bounded by the edges' curves; merged, the edges are no longer open (unless FillLeavesOpen).</summary>
    public object? SurfaceFill(IReadOnlyList<object> edges, SurfaceFillSpec spec)
    {
        SurfaceFills.Add((edges.ToList(), spec));
        Refusing("a filled surface");
        if (FeatureRefuses) return null;
        var loop = edges.SelectMany(e => CurvesOf(e)).ToList();
        if (!spec.Merge) return Surface("Surface-Fill", SurfaceFacts.FillType, SurfaceAreas.LoopArea(loop) ?? 100, loop);
        return Replacing("Surface-Fill", SurfaceFacts.FillType, 1, _ =>
        {
            if (!FillLeavesOpen)
            {
                foreach (var list in _openEdges.Values) list.RemoveAll(e => edges.Contains(e));
            }
            return Shapes.ToList();
        });
    }

    /// <summary>The surface replaced by a solid of its area × the thickness (BothSidesFactor of it for both sides) plus ThickenVolumeError, or EnclosedVolumeMm3 enclosed.</summary>
    public object? SurfaceThicken(object body, SurfaceThickenSpec spec)
    {
        SurfaceThickens.Add((body, spec));
        Refusing("a thicken");
        if (FeatureRefuses) return null;
        var surface = ShapeOf(body);
        double t = spec.ThicknessMm * (spec.Side == ThickenSide.Both ? SurfaceThickenOperation.BothSidesFactor : 1);
        double volume = spec.FromEnclosed ? EnclosedVolumeMm3 : surface.AreaMm2 * t + ThickenVolumeError;
        double area = spec.FromEnclosed ? surface.AreaMm2 : 2 * surface.AreaMm2;
        return Replacing("Thicken", SurfaceFacts.ThickenType, 6, name =>
            Shapes.Where(s => s != surface).Concat(new[] { Shape(name, BodyKind.Solid, volume, surface.Centroid, surface.Box, area) }).ToList());
    }
}
