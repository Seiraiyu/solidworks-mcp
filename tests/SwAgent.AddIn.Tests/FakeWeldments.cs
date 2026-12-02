using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>The weldment profile preference and library configurations of the fake SOLIDWORKS (plan 11.F).</summary>
sealed partial class FakeSolidWorks
{
    public List<string> WeldmentProfileFolderList { get; } = new List<string>();

    public Dictionary<string, List<string>> LibraryConfigurationNames { get; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> WeldmentProfileFolders() => WeldmentProfileFolderList;

    public IReadOnlyList<string> LibraryConfigurations(string path) =>
        LibraryConfigurationNames.TryGetValue(path, out var names) ? names : new List<string>();
}

/// <summary>
/// Weldments of a <see cref="FakeDocument"/> (plan 11.F). A member is a body per segment of <see cref="MemberAreaMm2"/> ×
/// its length, centred on its segment, with two straight edges along it 20 mm either side; the cut list groups solid
/// bodies of the same volume; each feature reads back what it was asked. The knobs make them wrong. Deleting a feature
/// puts the bodies back.
/// </summary>
sealed partial class FakeDocument
{
    public List<StructuralMemberSpec> StructuralMembers { get; } = new List<StructuralMemberSpec>();
    public List<(List<object> Members, List<object> Boundary, WeldmentTrimSpec Spec)> WeldmentTrims { get; } = new List<(List<object>, List<object>, WeldmentTrimSpec)>();
    public List<(List<object> Faces, EndCapSpec Spec)> EndCaps { get; } = new List<(List<object>, EndCapSpec)>();
    public List<(object Face1, object Face2, GussetSpec Spec)> GussetCalls { get; } = new List<(object, object, GussetSpec)>();

    /// <summary>Whether the part is a weldment now.</summary>
    public bool Weldment { get; set; }

    /// <summary>The profile area the fake builds members of, mm².</summary>
    public double MemberAreaMm2 { get; set; } = 534.796;

    /// <summary>Added to every member's volume, mm³.</summary>
    public double MemberVolumeError { get; set; }

    /// <summary>SOLIDWORKS adds the Weldment feature (when the part is not a weldment) and then makes no member: the call returns null.</summary>
    public bool MemberNotMade { get; set; }

    /// <summary>As <see cref="MemberNotMade"/>, but the call returns the Weldment feature it added (as MakeSurface's newest-feature fallback did).</summary>
    public bool MemberReturnsWeldment { get; set; }

    /// <summary>A member makes no body for its first segment.</summary>
    public bool MemberSkipsOne { get; set; }

    /// <summary>A member's two edges run this far past each end and stop this far short (a mitred end), mm; its volume stays area × length.</summary>
    public double MemberMiterMm { get; set; }

    /// <summary>Members have no straight edges (a round profile).</summary>
    public bool MemberRound { get; set; }

    /// <summary>Members are built this far along x from their segments, mm (in the wrong place).</summary>
    public double MemberShiftMm { get; set; }

    /// <summary>New members are not put in the cut list.</summary>
    public bool CutListMissesMembers { get; set; }

    /// <summary>A trimmed member's end edge lies this far off the boundary plane, mm.</summary>
    public double TrimMissMm { get; set; }

    /// <summary>A trim also shortens the first solid body it was not given by 10 mm.</summary>
    public bool TrimTakesOther { get; set; }

    /// <summary>Added to every end cap's and gusset's volume, mm³.</summary>
    public double WeldmentVolumeError { get; set; }

    /// <summary>Added to every number a weldment feature reads back (a double that did not take).</summary>
    public double ReadBackError { get; set; }

    /// <summary>Each body's straight edges, by its entity.</summary>
    public Dictionary<object, List<FakeEntity>> BodyEdges { get; } = new Dictionary<object, List<FakeEntity>>();

    /// <summary>Each cut-list item's properties, by its name.</summary>
    public Dictionary<string, List<FakeCustomProperty>> CutListProps { get; } = new Dictionary<string, List<FakeCustomProperty>>(StringComparer.Ordinal);

    readonly Dictionary<object, ModelCurve> _memberLine = new Dictionary<object, ModelCurve>();
    readonly Dictionary<object, WeldmentDefinition> _definitions = new Dictionary<object, WeldmentDefinition>();
    readonly Dictionary<string, FakeEntity> _cutListFolders = new Dictionary<string, FakeEntity>(StringComparer.Ordinal);

    public bool IsWeldment() => Weldment;

    public object? StructuralMember(StructuralMemberSpec spec)
    {
        StructuralMembers.Add(spec);
        Refusing("a structural member");
        if (FeatureRefuses) return null;
        FakeEntity? weldment = null;
        if (!Weldment)
        {
            weldment = AddFeature("Weldment", "Weldment");
            Weldment = true;
            Undo(weldment, () => Weldment = false);
        }
        if (MemberNotMade || MemberReturnsWeldment) return MemberReturnsWeldment ? weldment : null;
        var lines = spec.Groups.SelectMany(g => g).Select(s => CurvesOf(s).Single()).Skip(MemberSkipsOne ? 1 : 0).ToList();
        var feature = Replacing("Structural Member", WeldmentFacts.MemberType, 1, name =>
        {
            var next = Shapes.Concat(lines.Select((l, i) => Member($"{name}[{i + 1}]", l))).ToList();
            CutListOf(next);
            return next;
        });
        var d = Definition(feature);
        d.Texts["profile"] = spec.ProfilePath;
        d.Texts["configuration"] = spec.Configuration;
        d.Texts["corner"] = spec.Corner == null ? "none" : WireNames.ForEnum(spec.Corner.Value);
        d.Numbers["rotation_deg"] = spec.RotationDeg + ReadBackError;
        return feature;
    }

    /// <summary>A member along <paramref name="line"/>: area × length, its box 20 mm about the line, two edges along it.</summary>
    FakeBodyShape Member(string name, ModelCurve line)
    {
        var shift = new Vector3(MemberShiftMm, 0, 0);
        var a = SketchCurves.Plus(line.Start, shift, 1);
        var b = SketchCurves.Plus(line.End, shift, 1);
        var mid = new Point3((a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2);
        var box = BoxOf(Math.Min(a.X, b.X) - 20, Math.Min(a.Y, b.Y) - 20, Math.Min(a.Z, b.Z) - 20, Math.Max(a.X, b.X) + 20, Math.Max(a.Y, b.Y) + 20, Math.Max(a.Z, b.Z) + 20);
        var shape = Shape(name, BodyKind.Solid, MemberAreaMm2 * line.LengthMm + MemberVolumeError, mid, box, 160 * line.LengthMm);
        var dir = SketchCurves.Unit(SketchCurves.Minus(b, a));
        var side = SketchCurves.Perpendicular(dir);
        BodyEdges[shape.Entity] = MemberRound ? new List<FakeEntity>() : new List<FakeEntity>
        {
            BodyEdge(name, ModelCurve.Line(SketchCurves.Plus(SketchCurves.Plus(a, side, 20), dir, -MemberMiterMm), SketchCurves.Plus(SketchCurves.Plus(b, side, 20), dir, MemberMiterMm))),
            BodyEdge(name, ModelCurve.Line(SketchCurves.Plus(SketchCurves.Plus(a, side, -20), dir, MemberMiterMm), SketchCurves.Plus(SketchCurves.Plus(b, side, -20), dir, -MemberMiterMm))),
        };
        _memberLine[shape.Entity] = ModelCurve.Line(a, b);
        return shape;
    }

    FakeEntity BodyEdge(string feature, ModelCurve c)
    {
        var edge = Add(ReferenceKind.Edge, new EntityInfo { Feature = feature, Geometry = GeometryType.Line, LengthMm = c.LengthMm });
        Curves[edge] = new List<ModelCurve> { c };
        return edge;
    }

    /// <summary>Puts each solid of <paramref name="shapes"/> in the cut-list item of its volume (items numbered by first appearance).</summary>
    void CutListOf(List<FakeBodyShape> shapes)
    {
        var keys = new List<double>();
        foreach (var s in shapes.Where(s => s.Kind == BodyKind.Solid))
        {
            if (CutListMissesMembers && s.CutListItem == null) continue;
            double key = Math.Round(s.VolumeMm3, 3);
            int k = keys.IndexOf(key);
            if (k < 0)
            {
                keys.Add(key);
                k = keys.Count - 1;
            }
            s.CutListItem = $"Cut-List-Item{k + 1}";
        }
    }

    WeldmentDefinition Definition(object feature)
    {
        var d = new WeldmentDefinition();
        _definitions[feature] = d;
        return d;
    }

    /// <summary>Each member cut at the first boundary: at a plane (its origin and normal) where the member crosses it, else 10 mm short; the end edge on the boundary (plus TrimMissMm).</summary>
    public object? WeldmentTrim(IReadOnlyList<object> members, IReadOnlyList<object> boundary, WeldmentTrimSpec spec)
    {
        WeldmentTrims.Add((members.ToList(), boundary.ToList(), spec));
        Refusing("a trim/extend");
        if (FeatureRefuses) return null;
        var used = members.Select(ShapeOf).ToList();
        var bound = (FakeEntity)boundary[0];
        var feature = Replacing("Trim/Extend", WeldmentFacts.TrimType, 1, name =>
        {
            var next = Shapes.ToList();
            var other = next.FirstOrDefault(s => s.Kind == BodyKind.Solid && !used.Contains(s));
            foreach (var s in used) next[next.IndexOf(s)] = Trimmed(s, bound);
            if (TrimTakesOther && other != null) next[next.IndexOf(other)] = Shape(other.Name, other.Kind, other.VolumeMm3 - 10 * MemberAreaMm2, other.Centroid, other.Box, other.AreaMm2);
            return next;
        });
        var d = Definition(feature);
        d.Texts["corner"] = WireNames.ForEnum(spec.Type);
        return feature;
    }

    /// <summary>The member kept from its start to the boundary.</summary>
    FakeBodyShape Trimmed(FakeBodyShape s, FakeEntity bound)
    {
        var line = _memberLine[s.Entity];
        var dir = SketchCurves.Unit(SketchCurves.Minus(line.End, line.Start));
        double keep = line.LengthMm - 10;
        Vector3 normal = dir;
        if (bound.Kind == ReferenceKind.Plane && bound.Info.Origin != null && bound.Info.Normal != null)
        {
            normal = SketchCurves.Unit(bound.Info.Normal);
            double along = SketchCurves.Dot(SketchCurves.Minus(bound.Info.Origin, line.Start), normal) / SketchCurves.Dot(dir, normal);
            keep = along;
        }
        var end = SketchCurves.Plus(line.Start, dir, keep);
        var shape = Member(s.Name, ModelCurve.Line(line.Start, end));
        var side = SketchCurves.Perpendicular(dir);
        var at = SketchCurves.Plus(end, normal, TrimMissMm);
        BodyEdges[shape.Entity].Add(BodyEdge(s.Name, ModelCurve.Line(SketchCurves.Plus(at, side, -20), SketchCurves.Plus(at, side, 20))));
        shape.CutListItem = s.CutListItem;
        return shape;
    }

    /// <summary>A cap per face: its loop's corners made square (as SOLIDWORKS 2027 caps), inset, × the thickness, centred on the loop.</summary>
    public object? EndCap(IReadOnlyList<object> faces, EndCapSpec spec)
    {
        EndCaps.Add((faces.ToList(), spec));
        Refusing("an end cap");
        if (FeatureRefuses) return null;
        var feature = Replacing("End cap", WeldmentFacts.EndCapType, faces.Count, name => Shapes.Concat(faces.Select((f, i) =>
        {
            var loop = CurvesOf(f);
            var squared = Outline.Squared(loop);
            double area = (squared == null ? null : Outline.Inset(squared, spec.InsetMm)) ?? Outline.Area(loop) ?? 100;
            return Shape($"{name}[{i + 1}]", BodyKind.Solid, area * spec.ThicknessMm + WeldmentVolumeError, Outline.Centre(loop), null, 2 * area);
        })).ToList());
        var d = Definition(feature);
        d.Numbers["thickness_mm"] = spec.ThicknessMm + ReadBackError;
        d.Numbers["inset_mm"] = spec.InsetMm + ReadBackError;
        return feature;
    }

    /// <summary>One triangular plate of its legs (between the faces' normals) × the thickness.</summary>
    public object? Gusset(object face1, object face2, GussetSpec spec)
    {
        GussetCalls.Add((face1, face2, spec));
        Refusing("a gusset");
        if (FeatureRefuses) return null;
        var n1 = ((FakeEntity)face1).Info.Normal ?? new Vector3(0, 1, 0);
        var n2 = ((FakeEntity)face2).Info.Normal ?? new Vector3(1, 0, 0);
        double area = Gussets.Area(spec.D1Mm, spec.D2Mm, Gussets.FaceAngleDeg(n1, n2));
        var feature = Replacing("Gusset", WeldmentFacts.GussetType, 3, name =>
            Shapes.Concat(new[] { Shape(name, BodyKind.Solid, area * spec.ThicknessMm + WeldmentVolumeError, new Point3(0, 0, 0), null, 2 * area) }).ToList());
        var d = Definition(feature);
        d.Texts["shape"] = "triangular";
        d.Numbers["thickness_mm"] = spec.ThicknessMm + ReadBackError;
        d.Numbers["d1_mm"] = spec.D1Mm + ReadBackError;
        d.Numbers["d2_mm"] = spec.D2Mm + ReadBackError;
        return feature;
    }

    public WeldmentDefinition? ReadWeldment(object feature) => _definitions.TryGetValue(feature, out var d) ? d : null;

    /// <summary>The items the bodies are in, by name, in order of their numbers; each item's folder is an entity of the document (for references).</summary>
    public IReadOnlyList<CutListFacts> CutList(bool update) => Shapes.Where(s => s.CutListItem != null).GroupBy(s => s.CutListItem!)
        .OrderBy(g => g.Key.Length).ThenBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => new CutListFacts(CutListFolder(g.Key), g.Key, g.Select(s => s.Name).ToList())).ToList();

    /// <summary>Puts the bodies in a cut-list item of that name (a sheet-metal part's, or a test's own).</summary>
    public void AddCutListItem(string name, params FakeBodyShape[] bodies)
    {
        foreach (var b in bodies) b.CutListItem = name;
    }

    FakeEntity CutListFolder(string name)
    {
        if (!_cutListFolders.TryGetValue(name, out var folder)) _cutListFolders[name] = folder = Add(ReferenceKind.Feature, new EntityInfo { Name = name });
        return folder;
    }

    List<FakeCustomProperty> CutListScope(string item)
    {
        if (!CutListProps.TryGetValue(item, out var list)) CutListProps[item] = list = new List<FakeCustomProperty>();
        return list;
    }

    public IReadOnlyList<CustomPropertyFacts> CutListItemProperties(string item) =>
        CutListScope(item).Select(p => new CustomPropertyFacts(p.Name, p.Type, p.Value, p.Value)).ToList();

    public string? WriteCutListItemProperty(string item, string name, CustomPropertyType type, string value)
    {
        CustomCalls.Add($"write [{item}]/{name}");
        if (string.Equals(name, CustomWriteRefused, StringComparison.OrdinalIgnoreCase)) return "swCustomInfoAddResult_GenericFail";
        if (CustomIgnored) return null;
        var scope = CutListScope(item);
        var had = scope.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (had == null) scope.Add(new FakeCustomProperty { Name = name, Type = type, Value = value });
        else
        {
            had.Type = type;
            had.Value = value;
        }
        Document.Dirty = true;
        return null;
    }

    public string? DeleteCutListItemProperty(string item, string name)
    {
        CustomCalls.Add($"delete [{item}]/{name}");
        if (string.Equals(name, CustomDeleteRefused, StringComparison.OrdinalIgnoreCase)) return "swCustomInfoDeleteResult_LinkedProp";
        if (CustomIgnored) return null;
        if (CutListScope(item).RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) == 0) return "swCustomInfoDeleteResult_NotPresent";
        Document.Dirty = true;
        return null;
    }
}
