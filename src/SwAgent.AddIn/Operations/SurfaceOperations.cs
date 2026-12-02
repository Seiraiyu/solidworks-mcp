using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the surface operations (design 1135, Surfaces; plan 11.D) share: SOLIDWORKS' type names, the tolerances and the checks.</summary>
public static class SurfaceFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2), as plan 11.D's diagnostic pass (Task 9) read them on 2027.
    public const string ExtrudeType = "ExtruRefSurface";
    public const string RevolveType = "RevolvRefSurf";
    public const string SweepType = "SweepRefSurface";
    public const string LoftType = "BlendRefSurface";
    public const string PlanarType = "PlanarSurface";

    // Plan 11.E's surface edits, as SOLIDWORKS has named them; plan 11.E's diagnostic pass (Task 9) reads them on 2027
    // and Task 10 corrects any that differ.
    public const string OffsetType = "OffsetRefSurface";
    public const string KnitType = "SewRefSurface";
    public const string TrimType = "TrimRefSurface";
    public const string FillType = "FillRefSurface";
    public const string ThickenType = "Thicken";

    /// <summary>
    /// A surface's area to the one its profile gives, relative (design 1135). Task 9 could not measure SOLIDWORKS against
    /// it: the body area it read was the boundary's length (fixed: a surface body's area is now its faces'). The live
    /// suite (run 20261202-123122-082) measured every surface at its formula to all six decimals reported (600, 200π, 400π,
    /// 100π, 500, 1600 and 800 mm², and the loft's 30√1000), so 1e-6 stands (Q1595).
    /// </summary>
    public const double AreaTolerance = 1e-6;

    /// <summary><see cref="AreaTolerance"/> as the checks write it.</summary>
    public const string AreaToleranceText = "1e-6";

    /// <summary>How close a profile's points must lie to the surface's open edges, mm.</summary>
    public const double EdgeToleranceMm = 1e-6;

    /// <summary>The names of the part's surface bodies now.</summary>
    public static HashSet<string> SurfaceNames(ISwDocument doc) =>
        new HashSet<string>(doc.ListBodies().Where(b => b.Kind == BodyKind.Surface).Select(b => b.Name), StringComparer.Ordinal);

    /// <summary>A 2D sketch's drawn curves (construction geometry and <paramref name="except"/> aside) in the part's model space.</summary>
    public static List<ModelCurve> Drawn(ISwDocument doc, SketchContents c, object? except = null) =>
        c.Segments.Where(s => !s.Construction && !ReferenceEquals(s.Entity, except)).SelectMany(s => doc.CurvesOf(s.Entity)).ToList();

    /// <summary>The surface bodies the feature made (not in <paramref name="before"/>): at least one, with area; verification_failed otherwise.</summary>
    public static List<BodyFacts> NewSurfaces(ISwDocument doc, FeatureResult result, string what, HashSet<string> before)
    {
        var made = doc.ListBodies().Where(b => b.Kind == BodyKind.Surface && !before.Contains(b.Name)).ToList();
        if (made.Count == 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} made no surface body",
                new JsonObject { ["check"] = "surface_body", ["expected"] = "at least 1", ["measured"] = 0 });
        }
        double area = made.Sum(b => b.AreaMm2);
        if (!(area > 0))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} made surface bodies with no area",
                new JsonObject { ["check"] = "surface_area", ["measured"] = area });
        }
        result.Checks.Add(FormattableString.Invariant($"it made {made.Count} surface {(made.Count == 1 ? "body" : "bodies")} ({string.Join(", ", made.Select(b => b.Name))}) of {area:0.######} mm²"));
        return made;
    }

    /// <summary>The surface's area is <paramref name="expected"/> to <see cref="AreaTolerance"/> relative; <paramref name="why"/> says where the number comes from.</summary>
    public static void AreaIs(FeatureResult result, string what, double expected, double measured, string why)
    {
        if (Math.Abs(measured - expected) > AreaTolerance * Math.Max(1, Math.Abs(expected)))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the {what} {result.Feature.Name} is {measured:0.######} mm², not {why} = {expected:0.######} mm²"),
                new JsonObject { ["check"] = "surface_area", ["expected"] = expected, ["measured"] = measured, ["why"] = why });
        }
        result.Checks.Add(FormattableString.Invariant($"its area is {measured:0.######} mm²: {why} = {expected:0.######} mm², to {AreaToleranceText} relative"));
    }

    /// <summary>Every point along <paramref name="curves"/> lies on an open edge of the bodies made, to <see cref="EdgeToleranceMm"/>; <paramref name="by"/> names the curves, <paramref name="lie"/> agrees with it.</summary>
    public static void Bounded(ISwDocument doc, FeatureResult result, string what, IReadOnlyList<BodyFacts> made, IReadOnlyList<ModelCurve> curves, string by, string lie = "lies")
    {
        var edges = made.SelectMany(b => doc.OpenEdges(b.Body)).ToList();
        if (edges.Count == 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} has no open edges, so {by} is not its boundary",
                new JsonObject { ["check"] = "boundary", ["expected"] = "open edges", ["measured"] = 0 });
        }
        foreach (var p in curves.SelectMany(c => CurveChains.Samples(c)))
        {
            double off = edges.Min(e => doc.DistanceMm(e, p));
            if (off > EdgeToleranceMm)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"a point of {by}, {p}, is {off:0.######} mm off every open edge of {result.Feature.Name}"),
                    new JsonObject { ["check"] = "boundary", ["expected"] = 0.0, ["measured"] = off });
            }
        }
        result.Checks.Add($"{by} {lie} on its open edges, to 1e-6 mm");
    }

    /// <summary>The up_to entity of an extrude end: a vertex or point for up_to_vertex, a face or plane for up_to_surface.</summary>
    public static object UpTo(ReferenceService references, ISwDocument doc, string text, ExtrudeEnd end, string field) => end == ExtrudeEnd.UpToVertex
        ? references.Resolve(doc, text, field, ReferenceKind.Vertex, ReferenceKind.Point).Entity
        : references.Resolve(doc, text, field, ReferenceKind.Face, ReferenceKind.Plane).Entity;
}

/// <summary>What a surface feature leaves (plan 11.E), which decides what SurfaceOperation checks before the operation's own Measure.</summary>
public enum SurfaceOutcome
{
    /// <summary>At least one new surface body (a name not there before), the solid bodies as they were: 11.D's surfaces, the offset, an unmerged fill.</summary>
    NewSurface,

    /// <summary>Surface bodies changed or replaced under names SOLIDWORKS picks (knit, trim, a merged fill): Measure finds them; the solid bodies as they were.</summary>
    Changed,

    /// <summary>Solid bodies made or grown (thicken, a knit that forms a solid): Measure checks them, and the solids may change.</summary>
    Solid,
}

/// <summary>
/// A surface feature (design 1135, Surfaces; plan 11.D). Make checks the request and makes the feature, recording the
/// numbers it will check; Check reads back that the feature has its type, made what its <see cref="Outcome"/> says (at
/// least one new surface body with area, by default), has faces, passes the operation's own Measure, and, unless it
/// makes solids, left the solid bodies and their volume as they were. A failure
/// deletes the feature (never its sketches): ModelChangeOperation rolls the transaction back.
/// </summary>
public abstract class SurfaceOperation<TRequest> : ModelChangeOperation<TRequest, FeatureResult>
    where TRequest : class
{
    HashSet<string> _before = new HashSet<string>(StringComparer.Ordinal);

    protected SurfaceOperation(AddInServices services)
        : base(services)
    {
    }

    /// <summary>What the surface is called in messages (surface extrude).</summary>
    protected abstract string What { get; }

    /// <summary>SOLIDWORKS' type name for it (a <see cref="SurfaceFacts"/> constant).</summary>
    protected abstract string Type { get; }

    /// <summary>Checks the request, resolves what it names, and makes the feature: never null (FeatureFacts.NotMade when SOLIDWORKS made none).</summary>
    protected abstract object Make(ISwDocument doc, TRequest request);

    /// <summary>The operation's own checks of the surface bodies it made.</summary>
    protected abstract void Measure(ISwDocument doc, TRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made);

    /// <summary>What the feature leaves; a new surface body unless the operation says otherwise.</summary>
    protected virtual SurfaceOutcome Outcome(TRequest request) => SurfaceOutcome.NewSurface;

    protected sealed override FeatureResult Change(ISwDocument doc, TRequest request, ModelTransaction tx, IOperationContext context)
    {
        _before = SurfaceFacts.SurfaceNames(doc);
        return FeatureFacts.Made(Services.References, doc, Make(doc, request), tx);
    }

    protected sealed override void Check(ISwDocument doc, TRequest request, FeatureResult result)
    {
        FeatureFacts.ExpectType(doc, result, Type, What);
        var outcome = Outcome(request);
        var made = outcome == SurfaceOutcome.NewSurface ? SurfaceFacts.NewSurfaces(doc, result, What, _before) : new List<BodyFacts>();
        FeatureFacts.MadeFaces(result, What);
        Measure(doc, request, result, made);
        if (outcome == SurfaceOutcome.Solid) return;
        int solids = doc.SolidBodyCount();
        if (solids != BodiesBefore)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What} {result.Feature.Name} left {solids} solid bodies where there were {BodiesBefore}",
                new JsonObject { ["check"] = "solid_bodies", ["expected"] = BodiesBefore, ["measured"] = solids });
        }
        FeatureFacts.VolumeChanged(result, What, VolumeBefore, Volume(doc, solids), 0);
    }
}

/// <summary>surface.extrude (design 1135, Surfaces): a sketch's profile extruded into a surface, checked by its area and boundary.</summary>
public sealed class SurfaceExtrudeOperation : SurfaceOperation<SurfaceExtrudeRequest>
{
    List<ModelCurve> _profile = new List<ModelCurve>();
    double? _expected;
    string _why = "";
    bool _oneWay;

    public SurfaceExtrudeOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "surface extrude";

    protected override string Type => SurfaceFacts.ExtrudeType;

    protected override string? DocumentOf(SurfaceExtrudeRequest request) => request.Document;

    protected override object Make(ISwDocument doc, SurfaceExtrudeRequest request)
    {
        var spec = Spec(request);
        var references = Services.References;
        var (sketch, _) = references.Resolve(doc, request.Sketch, "sketch", ReferenceKind.Sketch);
        var contents = CurveFacts.Sketch2d(doc, sketch, "sketch", What);
        if (request.UpTo != null) spec.UpTo = SurfaceFacts.UpTo(references, doc, request.UpTo, spec.End, "up_to");
        if (request.Direction2?.UpTo != null) spec.Direction2!.UpTo = SurfaceFacts.UpTo(references, doc, request.Direction2.UpTo, spec.Direction2.End, "/direction2/up_to");
        _profile = SurfaceFacts.Drawn(doc, contents);
        _oneWay = spec.End != ExtrudeEnd.MidPlane && spec.Direction2 == null;
        _expected = null;
        bool blind = (spec.End == ExtrudeEnd.Blind || spec.End == ExtrudeEnd.MidPlane) && (spec.Direction2 == null || spec.Direction2.End == ExtrudeEnd.Blind);
        if (blind)
        {
            double length = SurfaceAreas.Length(_profile);
            double depth = spec.DepthMm + (spec.Direction2?.DepthMm ?? 0);
            _expected = SurfaceAreas.Extruded(length, depth, 0);
            _why = FormattableString.Invariant($"the profile's {length:0.######} mm × {depth:0.######} mm");
        }
        return doc.SurfaceExtrude(sketch, spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"from {contents.Name}", "check that the sketch has something drawn and that the end can be reached");
    }

    /// <summary>Blind: the area; one way: the profile on the open edges.</summary>
    protected override void Measure(ISwDocument doc, SurfaceExtrudeRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        if (_expected is double expected) SurfaceFacts.AreaIs(result, What, expected, made.Sum(b => b.AreaMm2), _why);
        if (_oneWay) SurfaceFacts.Bounded(doc, result, What, made, _profile, "the profile");
    }

    static bool UpToEnd(ExtrudeEnd e) => e == ExtrudeEnd.UpToVertex || e == ExtrudeEnd.UpToSurface;

    /// <summary>The request as SOLIDWORKS takes it, every field checked: invalid_argument names the first that is wrong.</summary>
    internal static SurfaceExtrudeSpec Spec(SurfaceExtrudeRequest r)
    {
        var e = r.End ?? ExtrudeEnd.Blind;
        string end = WireNames.ForEnum(e);
        if (e == ExtrudeEnd.ThroughAll || e == ExtrudeEnd.UpToNext)
            throw FeatureFacts.Invalid("end", $"a surface extrude ends blind, mid_plane, up_to_vertex or up_to_surface, not {end}: SOLIDWORKS' surface extrude has no such end");
        bool depthEnd = e == ExtrudeEnd.Blind || e == ExtrudeEnd.MidPlane;
        if (depthEnd) FeatureFacts.Length(r.DepthMm, "depth_mm", $"a {end} surface extrude");
        else if (r.DepthMm != null) throw FeatureFacts.Invalid("depth_mm", $"depth_mm is for blind and mid_plane only, and this surface extrude ends {end}");
        if (UpToEnd(e) && r.UpTo == null) throw FeatureFacts.Invalid("up_to", $"a surface extrude that ends {end} needs up_to: the {(e == ExtrudeEnd.UpToVertex ? "vertex or point" : "face or plane")} it ends at");
        if (!UpToEnd(e) && r.UpTo != null) throw FeatureFacts.Invalid("up_to", $"up_to is for up_to_vertex and up_to_surface only, and this surface extrude ends {end}");
        if (e == ExtrudeEnd.MidPlane && r.Reverse == true) throw FeatureFacts.Invalid("reverse", "a mid_plane surface extrude goes both ways, so it cannot be reversed");
        var spec = new SurfaceExtrudeSpec { End = e, DepthMm = r.DepthMm ?? 0, Reverse = r.Reverse == true };
        if (r.Direction2 == null) return spec;
        if (e == ExtrudeEnd.MidPlane) throw FeatureFacts.Invalid("direction2", "a mid_plane surface extrude already goes both ways, so it takes no direction2");
        var d = r.Direction2;
        var e2 = d.End ?? ExtrudeEnd.Blind;
        string end2 = WireNames.ForEnum(e2);
        if (e2 != ExtrudeEnd.Blind && !UpToEnd(e2)) throw FeatureFacts.Invalid("/direction2/end", $"a surface extrude's second direction ends blind, up_to_vertex or up_to_surface, not {end2}");
        if (e2 == ExtrudeEnd.Blind) FeatureFacts.Length(d.DepthMm, "/direction2/depth_mm", "a blind second direction");
        else if (d.DepthMm != null) throw FeatureFacts.Invalid("/direction2/depth_mm", $"depth_mm is for a blind second direction, and this one ends {end2}");
        if (UpToEnd(e2) && d.UpTo == null) throw FeatureFacts.Invalid("/direction2/up_to", $"a second direction that ends {end2} needs up_to");
        if (!UpToEnd(e2) && d.UpTo != null) throw FeatureFacts.Invalid("/direction2/up_to", $"up_to is for up_to_vertex and up_to_surface only, and this second direction ends {end2}");
        spec.Direction2 = new ExtrudeSecond { End = e2, DepthMm = d.DepthMm ?? 0 };
        return spec;
    }
}

/// <summary>surface.revolve (design 1135, Surfaces): a sketch's profile revolved into a surface, checked by Pappus' area and its boundary.</summary>
public sealed class SurfaceRevolveOperation : SurfaceOperation<SurfaceRevolveRequest>
{
    List<ModelCurve> _profile = new List<ModelCurve>();
    double? _expected;
    string _why = "";
    bool _full;

    public SurfaceRevolveOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "surface revolve";

    protected override string Type => SurfaceFacts.RevolveType;

    protected override string? DocumentOf(SurfaceRevolveRequest request) => request.Document;

    protected override object Make(ISwDocument doc, SurfaceRevolveRequest request)
    {
        double angle = request.AngleDeg ?? 360;
        if (double.IsNaN(angle) || !(angle > 0 && angle <= 360)) throw FeatureFacts.Invalid("angle_deg", "angle_deg must be more than 0 and at most 360 degrees");
        var references = Services.References;
        var (sketch, _) = references.Resolve(doc, request.Sketch, "sketch", ReferenceKind.Sketch);
        var contents = CurveFacts.Sketch2d(doc, sketch, "sketch", What);
        var (axis, kind) = references.Resolve(doc, request.Axis, "axis", ReferenceKind.SketchEntity, ReferenceKind.Axis, ReferenceKind.Edge);
        var info = doc.Describe(axis);
        if (kind == ReferenceKind.SketchEntity && info.Feature != contents.Name)
            throw FeatureFacts.Invalid("axis", $"axis: that line is in {info.Feature}, not {contents.Name}; give a line or centerline of the sketch being revolved, a reference axis or a straight edge");
        if (kind != ReferenceKind.Axis && info.Geometry != GeometryType.Line)
            throw FeatureFacts.Invalid("axis", $"axis: a surface revolve turns about a straight line, and this is a {WireNames.ForEnum(info.Geometry)}");
        _profile = SurfaceFacts.Drawn(doc, contents, except: axis);
        if (_profile.Count == 0) throw FeatureFacts.Invalid("sketch", $"sketch: {contents.Name} holds only its axis; draw the profile to revolve beside it");
        _full = angle >= 360;
        _expected = null;
        var line = AxisLine(doc, axis, kind, info);
        if (line != null)
        {
            _expected = SurfaceAreas.Revolved(_profile, line.Value.Point, line.Value.Direction, contents.Normal, angle);
            _why = FormattableString.Invariant($"Pappus' {angle:0.###}° × each piece's length × its centroid's distance from the axis");
        }
        var spec = new SurfaceRevolveSpec { Axis = axis, AngleDeg = angle, Reverse = request.Reverse == true };
        return doc.SurfaceRevolve(sketch, spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"from {contents.Name}", "check that the profile lies wholly on one side of the axis");
    }

    /// <summary>The axis in the part: a line's or edge's start and direction (CurvesOf), or a reference axis's origin and direction; null when neither is known.</summary>
    static (Point3 Point, Vector3 Direction)? AxisLine(ISwDocument doc, object axis, ReferenceKind kind, EntityInfo info)
    {
        if (kind == ReferenceKind.Axis)
        {
            if (info.Origin == null || info.Axis == null) return null;
            return (info.Origin, info.Axis);
        }
        var curve = doc.CurvesOf(axis).FirstOrDefault(c => c.Kind == CurveKind.Line);
        if (curve == null) return null;
        return (curve.Start, SketchCurves.Minus(curve.End, curve.Start));
    }

    /// <summary>Pappus' area when it holds; less than a full turn, the profile on the open edges.</summary>
    protected override void Measure(ISwDocument doc, SurfaceRevolveRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        if (_expected is double expected) SurfaceFacts.AreaIs(result, What, expected, made.Sum(b => b.AreaMm2), _why);
        if (!_full) SurfaceFacts.Bounded(doc, result, What, made, _profile, "the profile");
    }
}

/// <summary>surface.sweep (design 1135, Surfaces): a sketch's profile swept along a path into a surface, checked by its boundary and, along one line on its normal, its area.</summary>
public sealed class SurfaceSweepOperation : SurfaceOperation<SurfaceSweepRequest>
{
    List<ModelCurve> _profile = new List<ModelCurve>();
    double? _expected;
    string _why = "";
    bool _closedPath;

    public SurfaceSweepOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "surface sweep";

    protected override string Type => SurfaceFacts.SweepType;

    protected override string? DocumentOf(SurfaceSweepRequest request) => request.Document;

    protected override object Make(ISwDocument doc, SurfaceSweepRequest request)
    {
        var references = Services.References;
        var (profile, _) = references.Resolve(doc, request.Profile, "profile", ReferenceKind.Sketch);
        var contents = CurveFacts.Sketch2d(doc, profile, "profile", What);
        var (path, kind) = CurveFacts.PathOrGuide(references, doc, request.Path, "path", edges: true);
        if (ReferenceEquals(path, profile)) throw FeatureFacts.Invalid("path", "path: the path must be another sketch, a curve or an edge, not the profile itself");
        var spec = new SurfaceSweepSpec { Path = path };
        var guides = CurveFacts.Guides(references, doc, request.Guides);
        for (int i = 0; i < guides.Count; i++)
        {
            if (ReferenceEquals(guides[i], profile) || ReferenceEquals(guides[i], path))
                throw FeatureFacts.Invalid($"/guides/{i}", $"/guides/{i} is the profile or the path; a guide is a sketch or curve of its own");
        }
        spec.Guides.AddRange(guides);
        _profile = SurfaceFacts.Drawn(doc, contents);
        var pathCurves = kind == ReferenceKind.Sketch
            ? SurfaceFacts.Drawn(doc, doc.ReadSketch(path))
            : kind == ReferenceKind.Feature
                ? doc.CurveEdges(path).SelectMany(e => doc.CurvesOf(e)).ToList()
                : doc.CurvesOf(path).ToList();
        _closedPath = SurfaceAreas.Closed(pathCurves);
        _expected = null;
        var line = kind == ReferenceKind.Sketch && guides.Count == 0 ? FeatureFacts.OnlyLine(doc.ReadSketch(path)) : null;
        if (line != null && SketchCurves.Parallel(line.Value.Direction, contents.Normal))
        {
            double length = SurfaceAreas.Length(_profile);
            _expected = length * line.Value.LengthMm;
            _why = FormattableString.Invariant($"the profile's {length:0.######} mm × the path's {line.Value.LengthMm:0.######} mm along its normal");
        }
        return doc.SurfaceSweep(profile, spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {contents.Name}", "check that the path starts on the profile's plane and that the profile does not cross itself as it follows the path");
    }

    /// <summary>The area along one line on the normal; unless the path is closed, the profile on the open edges.</summary>
    protected override void Measure(ISwDocument doc, SurfaceSweepRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        if (_expected is double expected) SurfaceFacts.AreaIs(result, What, expected, made.Sum(b => b.AreaMm2), _why);
        if (!_closedPath) SurfaceFacts.Bounded(doc, result, What, made, _profile, "the profile");
    }
}

/// <summary>surface.loft (design 1135, Surfaces): a surface lofted through sketch profiles, checked by its boundary.</summary>
public sealed class SurfaceLoftOperation : SurfaceOperation<SurfaceLoftRequest>
{
    List<ModelCurve> _ends = new List<ModelCurve>();

    public SurfaceLoftOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "surface loft";

    protected override string Type => SurfaceFacts.LoftType;

    protected override string? DocumentOf(SurfaceLoftRequest request) => request.Document;

    protected override object Make(ISwDocument doc, SurfaceLoftRequest request)
    {
        if (request.Profiles.Count < 2) throw FeatureFacts.Invalid("profiles", "a surface loft needs at least two profiles, in the order it passes through them");
        var references = Services.References;
        var spec = new SurfaceLoftSpec();
        spec.Profiles.AddRange(FeatureFacts.Entities(references, doc, request.Profiles, "profiles", ReferenceKind.Sketch));
        var contents = spec.Profiles.Select((p, i) => CurveFacts.Sketch2d(doc, p, $"/profiles/{i}", What)).ToList();
        var guides = CurveFacts.Guides(references, doc, request.Guides);
        for (int i = 0; i < guides.Count; i++)
        {
            if (spec.Profiles.Any(p => ReferenceEquals(p, guides[i])))
                throw FeatureFacts.Invalid($"/guides/{i}", $"/guides/{i} is one of the profiles; a guide is a sketch or curve of its own");
        }
        spec.Guides.AddRange(guides);
        _ends = SurfaceFacts.Drawn(doc, contents[0]).Concat(SurfaceFacts.Drawn(doc, contents[contents.Count - 1])).ToList();
        return doc.SurfaceLoft(spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"through {spec.Profiles.Count} profiles", "check that each profile is on its own plane, that they are all open or all closed, and that every guide touches every profile");
    }

    /// <summary>The first and last profiles on the open edges.</summary>
    protected override void Measure(ISwDocument doc, SurfaceLoftRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made) =>
        SurfaceFacts.Bounded(doc, result, What, made, _ends, "the first and last profiles", "lie");
}

/// <summary>surface.planar (design 1135, Surfaces): a flat surface in a closed sketch profile or loop of edges, checked by its faces, area and boundary.</summary>
public sealed class SurfacePlanarOperation : SurfaceOperation<SurfacePlanarRequest>
{
    List<ModelCurve> _loop = new List<ModelCurve>();
    double? _expected;
    string _why = "";

    public SurfacePlanarOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "planar surface";

    protected override string Type => SurfaceFacts.PlanarType;

    protected override string? DocumentOf(SurfacePlanarRequest request) => request.Document;

    protected override object Make(ISwDocument doc, SurfacePlanarRequest request)
    {
        if ((request.Sketch != null) == (request.Edges != null))
            throw FeatureFacts.Invalid("sketch", "give sketch or edges, one of them: a 2D sketch's closed profile, or the edges of one closed loop in a plane");
        var references = Services.References;
        object? sketch = null;
        var edges = new List<object>();
        string from;
        if (request.Sketch != null)
        {
            (sketch, _) = references.Resolve(doc, request.Sketch, "sketch", ReferenceKind.Sketch);
            var contents = CurveFacts.Sketch2d(doc, sketch, "sketch", What);
            _loop = SurfaceFacts.Drawn(doc, contents);
            if (!SurfaceAreas.Closed(_loop)) throw FeatureFacts.Invalid("sketch", $"sketch: {contents.Name}'s profile is open; a planar surface fills a closed one");
            _expected = FeatureFacts.Region(contents)?.AreaMm2;
            _why = $"the region {contents.Name}'s profile encloses";
            from = $"from {contents.Name}";
        }
        else
        {
            if (request.Edges!.Count == 0) throw FeatureFacts.Invalid("edges", "edges names no edge; give the edges of one closed loop");
            edges = FeatureFacts.Entities(references, doc, request.Edges, "edges", ReferenceKind.Edge);
            _loop = edges.SelectMany(e => doc.CurvesOf(e)).ToList();
            if (!SurfaceAreas.Closed(_loop)) throw FeatureFacts.Invalid("edges", "the edges do not close a loop: each edge's ends must meet another edge's");
            _expected = SurfaceAreas.LoopArea(_loop);
            _why = $"the region its {edges.Count} edges bound";
            from = $"from {edges.Count} edges";
        }
        return doc.SurfacePlanar(sketch, edges)
            ?? throw FeatureFacts.NotMade(doc, What, from, "check that the loop is closed, lies in one plane and does not cross itself");
    }

    /// <summary>Every face a plane, the region's area where it is measured, and the loop on the open edges.</summary>
    protected override void Measure(ISwDocument doc, SurfacePlanarRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        var curved = result.Faces.Where(f => f.Geometry != GeometryType.Plane).ToList();
        if (curved.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the {What} {result.Feature.Name} made {curved.Count} faces that are not planes ({string.Join(", ", curved.Select(f => WireNames.ForEnum(f.Geometry)))})",
                new JsonObject { ["check"] = "planar", ["expected"] = "plane", ["measured"] = WireNames.ForEnum(curved[0].Geometry) });
        }
        result.Checks.Add("every face it made is a plane");
        if (_expected is double expected) SurfaceFacts.AreaIs(result, What, expected, made.Sum(b => b.AreaMm2), _why);
        SurfaceFacts.Bounded(doc, result, What, made, _loop, "its boundary");
    }
}

/// <summary>surface.offset (design 1135, Surfaces; plan 11.E): faces offset into a new surface, checked by its boundary's distance from them and, for one plane or a copy, its area.</summary>
public sealed class SurfaceOffsetOperation : SurfaceOperation<SurfaceOffsetRequest>
{
    List<object> _faces = new List<object>();
    double _distance;
    double? _expected;
    string _why = "";

    public SurfaceOffsetOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "offset surface";

    protected override string Type => SurfaceFacts.OffsetType;

    protected override string? DocumentOf(SurfaceOffsetRequest request) => request.Document;

    protected override object Make(ISwDocument doc, SurfaceOffsetRequest request)
    {
        double d = request.DistanceMm;
        if (double.IsNaN(d) || double.IsInfinity(d) || d < 0 || d > SketchDraft.Reach)
            throw FeatureFacts.Invalid("distance_mm", FormattableString.Invariant($"distance_mm must be at least 0 (0 copies the faces) and at most {SketchDraft.Reach} mm, not {d}"));
        if (d == 0 && request.Reverse == true) throw FeatureFacts.Invalid("reverse", "reverse turns an offset to the faces' other side, and a distance of 0 has no side");
        if (request.Faces.Count == 0) throw FeatureFacts.Invalid("faces", "faces names no face; give the faces to offset (model.find kind face)");
        _faces = FeatureFacts.Entities(Services.References, doc, request.Faces, "faces", ReferenceKind.Face);
        _distance = d;
        var infos = _faces.Select(doc.Describe).ToList();
        _expected = null;
        if (d == 0)
        {
            _expected = infos.Sum(f => f.AreaMm2 ?? 0);
            _why = $"its {_faces.Count} {(_faces.Count == 1 ? "face's" : "faces'")} area, copied";
        }
        else if (infos.Count == 1 && infos[0].Geometry == GeometryType.Plane && infos[0].AreaMm2 is double area)
        {
            _expected = area;
            _why = "the planar face's area, offset";
        }
        return doc.SurfaceOffset(_faces, d, request.Reverse == true)
            ?? throw FeatureFacts.NotMade(doc, What, $"from {_faces.Count} faces", "check that the faces' curvature allows that distance on that side");
    }

    /// <summary>The area where it is predicted; every point along its open edges distance_mm from the nearest face it offset.</summary>
    protected override void Measure(ISwDocument doc, SurfaceOffsetRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        if (_expected is double expected) SurfaceFacts.AreaIs(result, What, expected, made.Sum(b => b.AreaMm2), _why);
        var edges = made.SelectMany(b => doc.OpenEdges(b.Body)).ToList();
        if (edges.Count == 0)
        {
            result.Checks.Add("it has no open edges, so no boundary to measure against the faces");
            return;
        }
        foreach (var p in edges.SelectMany(e => doc.CurvesOf(e)).SelectMany(c => CurveChains.Samples(c)))
        {
            double off = _faces.Min(f => doc.DistanceMm(f, p));
            if (Math.Abs(off - _distance) > SurfaceFacts.EdgeToleranceMm)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"a point of {result.Feature.Name}'s boundary, {p}, is {off:0.######} mm from the faces it offset, not {_distance:0.######} mm"),
                    new JsonObject { ["check"] = "offset_distance", ["expected"] = _distance, ["measured"] = off });
            }
        }
        result.Checks.Add(FormattableString.Invariant($"its boundary lies {_distance:0.######} mm from the faces it offset, to 1e-6 mm"));
    }
}

/// <summary>
/// surface.knit (design 1135, Surfaces; plan 11.E): surface bodies knitted into one, or into a solid. SOLIDWORKS names
/// the knitted body itself, so the result is found as the surfaces that are not the ones left alone; a solid as the
/// solid that was not there before.
/// </summary>
public sealed class SurfaceKnitOperation : SurfaceOperation<SurfaceKnitRequest>
{
    /// <summary>The widest gap a knit may be asked to close, mm.</summary>
    public const double MaxGapMm = 1;

    List<BodyFacts> _bodies = new List<BodyFacts>();
    HashSet<string> _others = new HashSet<string>(StringComparer.Ordinal);
    HashSet<string> _solidsBefore = new HashSet<string>(StringComparer.Ordinal);
    double _area;

    public SurfaceKnitOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "knit";

    protected override string Type => SurfaceFacts.KnitType;

    protected override string? DocumentOf(SurfaceKnitRequest request) => request.Document;

    protected override SurfaceOutcome Outcome(SurfaceKnitRequest request) => request.FormSolid == true ? SurfaceOutcome.Solid : SurfaceOutcome.Changed;

    protected override object Make(ISwDocument doc, SurfaceKnitRequest request)
    {
        bool solid = request.FormSolid == true;
        _bodies = BodyChanges.Named(Services.References, doc, request.Bodies, "bodies", BodyKind.Surface);
        if (_bodies.Count < 2 && !solid)
            throw FeatureFacts.Invalid("bodies", $"a knit joins surface bodies into one, and bodies names only {_bodies[0].Name}; name two or more, or ask form_solid to close one into a solid");
        if (request.GapToleranceMm is double gap && (double.IsNaN(gap) || gap <= 0 || gap > MaxGapMm))
            throw FeatureFacts.Invalid("gap_tolerance_mm", FormattableString.Invariant($"gap_tolerance_mm must be more than 0 and at most {MaxGapMm} mm, not {gap}"));
        var all = doc.ListBodies();
        var named = new HashSet<string>(_bodies.Select(b => b.Name), StringComparer.Ordinal);
        _others = new HashSet<string>(all.Where(b => b.Kind == BodyKind.Surface && !named.Contains(b.Name)).Select(b => b.Name), StringComparer.Ordinal);
        _solidsBefore = new HashSet<string>(all.Where(b => b.Kind == BodyKind.Solid).Select(b => b.Name), StringComparer.Ordinal);
        _area = _bodies.Sum(b => b.AreaMm2);
        var spec = new SurfaceKnitSpec { FormSolid = solid, GapToleranceMm = request.GapToleranceMm };
        return doc.SurfaceKnit(_bodies.Select(b => b.Body).ToList(), spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {string.Join(", ", named)}", "check that the bodies meet edge to edge, within gap_tolerance_mm when it is given");
    }

    /// <summary>One surface of their area; or, with form_solid, none of them left and one new solid of their area that is all the volume the part gained.</summary>
    protected override void Measure(ISwDocument doc, SurfaceKnitRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        const string why = "the area of the bodies it knitted";
        var now = doc.ListBodies();
        var left = now.Where(b => b.Kind == BodyKind.Surface && !_others.Contains(b.Name)).ToList();
        if (request.FormSolid != true)
        {
            if (left.Count != 1)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the knit {result.Feature.Name} left {left.Count} surface bodies ({string.Join(", ", left.Select(b => b.Name))}) of the {_bodies.Count} it was given, not one",
                    new JsonObject { ["check"] = "one_body", ["expected"] = 1, ["measured"] = left.Count });
            }
            result.Checks.Add($"it knitted {_bodies.Count} bodies into one ({left[0].Name})");
            SurfaceFacts.AreaIs(result, What, _area, left[0].AreaMm2, why);
            return;
        }
        if (left.Count > 0)
        {
            var open = left.SelectMany(b => doc.OpenEdges(b.Body)).ToList();
            double length = SurfaceAreas.Length(open.SelectMany(e => doc.CurvesOf(e)));
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the knit {result.Feature.Name} did not close into a solid: {left.Count} surface {(left.Count == 1 ? "body is" : "bodies are")} left, with {open.Count} open {(open.Count == 1 ? "edge" : "edges")} ({length:0.######} mm)"),
                new JsonObject { ["check"] = "form_solid", ["open_edges"] = open.Count, ["open_length_mm"] = length });
        }
        var solids = now.Where(b => b.Kind == BodyKind.Solid && !_solidsBefore.Contains(b.Name)).ToList();
        if (solids.Count != 1)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the knit {result.Feature.Name} made {solids.Count} new solid bodies, not one",
                new JsonObject { ["check"] = "solid_body", ["expected"] = 1, ["measured"] = solids.Count });
        }
        var solid = solids[0];
        result.Checks.Add(FormattableString.Invariant($"it knitted {_bodies.Count} bodies into a solid ({solid.Name}) of {solid.VolumeMm3:0.###} mm³"));
        SurfaceFacts.AreaIs(result, What, _area, solid.AreaMm2, why);
        double after = Volume(doc, doc.SolidBodyCount());
        if (!BodyChecks.SameVolume(VolumeBefore + solid.VolumeMm3, after, SurfaceFacts.AreaTolerance))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the part's solid volume went {VolumeBefore:0.###} -> {after:0.###} mm³, not up by the knitted solid's {solid.VolumeMm3:0.###} mm³: another solid changed"),
                new JsonObject { ["check"] = "solids", ["expected"] = VolumeBefore + solid.VolumeMm3, ["measured"] = after });
        }
        result.Checks.Add(FormattableString.Invariant($"the part's solid volume grew by exactly its volume: {VolumeBefore:0.###} -> {after:0.###} mm³"));
    }
}

/// <summary>
/// surface.trim (design 1135, Surfaces; plan 11.E): a standard trim keeping the pieces at points on them. SOLIDWORKS
/// names the trimmed bodies itself, so the trim is checked by the surfaces' total area falling and each keep point
/// lying on a surface left.
/// </summary>
public sealed class SurfaceTrimOperation : SurfaceOperation<SurfaceTrimRequest>
{
    List<Point3> _keep = new List<Point3>();
    double _areaBefore;

    public SurfaceTrimOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "trim";

    protected override string Type => SurfaceFacts.TrimType;

    protected override string? DocumentOf(SurfaceTrimRequest request) => request.Document;

    protected override SurfaceOutcome Outcome(SurfaceTrimRequest request) => SurfaceOutcome.Changed;

    protected override object Make(ISwDocument doc, SurfaceTrimRequest request)
    {
        var references = Services.References;
        var bodies = BodyChanges.Named(references, doc, request.Bodies, "bodies", BodyKind.Surface);
        var tool = Tool(references, doc, request.Tool);
        if (bodies.Any(b => ReferenceEquals(b.Body, tool)))
            throw FeatureFacts.Invalid("tool", "tool: the tool is one of the bodies being trimmed; a standard trim cuts them with something else");
        if (request.Keep.Count == 0) throw FeatureFacts.Invalid("keep", "keep names no point; give a point on each piece to keep");
        for (int i = 0; i < request.Keep.Count; i++)
        {
            double off = Nearest(doc, bodies, request.Keep[i]);
            if (off > SurfaceFacts.EdgeToleranceMm)
                throw FeatureFacts.Invalid($"/keep/{i}", FormattableString.Invariant($"/keep/{i}, {request.Keep[i]}, is {off:0.######} mm off the bodies being trimmed; give a point on the piece to keep"));
        }
        _keep = request.Keep.ToList();
        _areaBefore = doc.SurfaceSummary().AreaMm2;
        return doc.SurfaceTrim(bodies.Select(b => b.Body).ToList(), tool, _keep)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {string.Join(", ", bodies.Select(b => b.Name))}", "check that the tool cuts each body and that each keep point is on a piece it cuts off");
    }

    /// <summary>The tool: a surface body by name or reference, else a plane, sketch or face.</summary>
    static object Tool(ReferenceService references, ISwDocument doc, string text)
    {
        if (doc.ListBodies().Any(b => b.Kind == BodyKind.Surface && b.Name == text)) return references.ResolveBody(doc, text, "tool", BodyKind.Surface).Body;
        var (entity, kind) = references.Resolve(doc, text, "tool", ReferenceKind.Plane, ReferenceKind.Sketch, ReferenceKind.Face, ReferenceKind.Body);
        return kind == ReferenceKind.Body ? references.ResolveBody(doc, text, "tool", BodyKind.Surface).Body : entity;
    }

    /// <summary>How far <paramref name="p"/> is from the nearest face of <paramref name="bodies"/>, mm.</summary>
    static double Nearest(ISwDocument doc, IEnumerable<BodyFacts> bodies, Point3 p) =>
        bodies.SelectMany(b => doc.TopologyOf(b.Body, TopologyKind.Face)).Select(f => doc.DistanceMm(f, p)).DefaultIfEmpty(double.PositiveInfinity).Min();

    /// <summary>Less surface than before, and every keep point on a surface left.</summary>
    protected override void Measure(ISwDocument doc, SurfaceTrimRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        double after = doc.SurfaceSummary().AreaMm2;
        if (!(after < _areaBefore))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the trim {result.Feature.Name} left {after:0.######} mm² of surface where there were {_areaBefore:0.######} mm²: it cut nothing off"),
                new JsonObject { ["check"] = "trimmed", ["before"] = _areaBefore, ["measured"] = after });
        }
        result.Checks.Add(FormattableString.Invariant($"it cut the surfaces' area from {_areaBefore:0.######} to {after:0.######} mm²"));
        var surfaces = doc.ListBodies().Where(b => b.Kind == BodyKind.Surface).ToList();
        for (int i = 0; i < _keep.Count; i++)
        {
            double off = Nearest(doc, surfaces, _keep[i]);
            if (off > SurfaceFacts.EdgeToleranceMm)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"keep point {i}, {_keep[i]}, is {off:0.######} mm off every surface left: the trim kept another piece"),
                    new JsonObject { ["check"] = "kept", ["point"] = i, ["measured"] = off });
            }
        }
        result.Checks.Add($"each of the {_keep.Count} keep points lies on a surface it kept, to 1e-6 mm");
    }
}

/// <summary>
/// surface.fill (design 1135, Surfaces; plan 11.E): a patch across a closed loop of edges. Unmerged it is a new surface
/// bounded by exactly those edges; merged it closes them off, so the surfaces' open edges shrink by their length.
/// </summary>
public sealed class SurfaceFillOperation : SurfaceOperation<SurfaceFillRequest>
{
    List<ModelCurve> _loop = new List<ModelCurve>();
    double _boundary;
    double _openBefore;

    public SurfaceFillOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "filled surface";

    protected override string Type => SurfaceFacts.FillType;

    protected override string? DocumentOf(SurfaceFillRequest request) => request.Document;

    protected override SurfaceOutcome Outcome(SurfaceFillRequest request) => request.Merge == true ? SurfaceOutcome.Changed : SurfaceOutcome.NewSurface;

    /// <summary>The total length of the open edges of <paramref name="bodies"/>, mm.</summary>
    static double OpenLength(ISwDocument doc, IEnumerable<BodyFacts> bodies) =>
        SurfaceAreas.Length(bodies.SelectMany(b => doc.OpenEdges(b.Body)).SelectMany(e => doc.CurvesOf(e)));

    static IEnumerable<BodyFacts> Surfaces(ISwDocument doc) => doc.ListBodies().Where(b => b.Kind == BodyKind.Surface);

    protected override object Make(ISwDocument doc, SurfaceFillRequest request)
    {
        if (request.Edges.Count == 0) throw FeatureFacts.Invalid("edges", "edges names no edge; give the edges of one closed loop around the hole to fill");
        var edges = FeatureFacts.Entities(Services.References, doc, request.Edges, "edges", ReferenceKind.Edge);
        _loop = edges.SelectMany(e => doc.CurvesOf(e)).ToList();
        if (!SurfaceAreas.Closed(_loop)) throw FeatureFacts.Invalid("edges", "the edges do not close a loop: each edge's ends must meet another edge's");
        _boundary = SurfaceAreas.Length(_loop);
        _openBefore = OpenLength(doc, Surfaces(doc));
        var spec = new SurfaceFillSpec { Continuity = request.Continuity ?? FillContinuity.Contact, Merge = request.Merge == true };
        return doc.SurfaceFill(edges, spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"in {edges.Count} edges", "check that the edges close one loop and, for tangent or curvature, that each edge bounds a face");
    }

    /// <summary>Unmerged: bounded by the edges and by no more; merged: the open edges shorter by exactly the boundary.</summary>
    protected override void Measure(ISwDocument doc, SurfaceFillRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        if (request.Merge != true)
        {
            SurfaceFacts.Bounded(doc, result, What, made, _loop, "the boundary");
            double open = OpenLength(doc, made);
            if (Math.Abs(open - _boundary) > SurfaceFacts.AreaTolerance * Math.Max(1, _boundary))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the {What} {result.Feature.Name} has {open:0.######} mm of open edges, not the boundary's {_boundary:0.######} mm: it is bounded by more than those edges"),
                    new JsonObject { ["check"] = "boundary_length", ["expected"] = _boundary, ["measured"] = open });
            }
            result.Checks.Add(FormattableString.Invariant($"its open edges are the boundary's {_boundary:0.######} mm, no more"));
            return;
        }
        double after = OpenLength(doc, Surfaces(doc));
        double expected = _openBefore - _boundary;
        if (Math.Abs(after - expected) > SurfaceFacts.AreaTolerance * Math.Max(1, _openBefore))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"merged, the {What} {result.Feature.Name} left {after:0.######} mm of open edges, not {_openBefore:0.######} less the boundary's {_boundary:0.######} = {expected:0.######} mm: the boundary is not closed off"),
                new JsonObject { ["check"] = "merged", ["expected"] = expected, ["measured"] = after });
        }
        result.Checks.Add(FormattableString.Invariant($"merged, it closed the boundary off: the surfaces' open edges went from {_openBefore:0.######} to {after:0.######} mm"));
    }
}

/// <summary>
/// surface.thicken (design 1135, Surfaces; plan 11.E): a surface body thickened into solid, or a closed one filled. The
/// volume is checked as the part's solid volume grows, whether the thicken makes a solid of its own or merges into one.
/// </summary>
public sealed class SurfaceThickenOperation : SurfaceOperation<SurfaceThickenRequest>
{
    /// <summary>
    /// How many thicknesses a thicken to both sides adds. [MEASURED in plan 11.E's Task 9: 1 when SOLIDWORKS splits the
    /// thickness between the sides, 2 when it adds it to each.]
    /// </summary>
    public const double BothSidesFactor = 1;

    BodyFacts? _body;
    bool _enclosed;
    bool _predicted;
    double _low;
    double _high;
    string _why = "";
    HashSet<string> _solidsBefore = new HashSet<string>(StringComparer.Ordinal);

    public SurfaceThickenOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "thicken";

    protected override string Type => SurfaceFacts.ThickenType;

    protected override string? DocumentOf(SurfaceThickenRequest request) => request.Document;

    protected override SurfaceOutcome Outcome(SurfaceThickenRequest request) => SurfaceOutcome.Solid;

    protected override object Make(ISwDocument doc, SurfaceThickenRequest request)
    {
        var body = Services.References.ResolveBody(doc, request.Body, "body", BodyKind.Surface);
        _enclosed = request.FormSolidFromEnclosed == true;
        _predicted = false;
        var spec = new SurfaceThickenSpec { Side = request.Side ?? ThickenSide.One, FromEnclosed = _enclosed };
        if (_enclosed)
        {
            if (request.ThicknessMm != null) throw FeatureFacts.Invalid("thickness_mm", "form_solid_from_enclosed fills the volume the surface encloses, so it takes no thickness_mm");
            if (request.Side != null) throw FeatureFacts.Invalid("side", "form_solid_from_enclosed fills the volume the surface encloses, so it takes no side");
            int open = doc.OpenEdges(body.Body).Count;
            if (open > 0)
                throw FeatureFacts.Invalid("body", $"body: {body.Name} has {open} open edges, so it encloses no volume; knit it closed first (surface.knit), or thicken it by thickness_mm");
        }
        else
        {
            spec.ThicknessMm = FeatureFacts.Length(request.ThicknessMm, "thickness_mm", "a thicken");
            Predict(doc, body, spec);
        }
        _body = body;
        _solidsBefore = new HashSet<string>(doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).Select(b => b.Name), StringComparer.Ordinal);
        return doc.SurfaceThicken(body.Body, spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {body.Name}", "check that the thickness is less than the surface's smallest radius on the side it grows to");
    }

    /// <summary>Planes: area × thickness; planes and cylinders: Steiner's bound; any other face: not predicted.</summary>
    void Predict(ISwDocument doc, BodyFacts body, SurfaceThickenSpec spec)
    {
        var faces = doc.TopologyOf(body.Body, TopologyKind.Face).Select(doc.Describe).ToList();
        _predicted = faces.Count > 0 && faces.All(f => f.Geometry == GeometryType.Plane || (f.Geometry == GeometryType.Cylinder && f.RadiusMm > 0));
        if (!_predicted) return;
        double t = spec.ThicknessMm * (spec.Side == ThickenSide.Both ? BothSidesFactor : 1);
        var radii = faces.Where(f => f.Geometry == GeometryType.Cylinder).Select(f => f.RadiusMm!.Value).ToList();
        double? r = radii.Count == 0 ? (double?)null : radii.Min();
        (_low, _high) = SurfaceEdits.Thickened(body.AreaMm2, t, r);
        _why = r == null
            ? FormattableString.Invariant($"{body.Name}'s {body.AreaMm2:0.######} mm² × {t:0.######} mm")
            : FormattableString.Invariant($"{body.Name}'s {body.AreaMm2:0.######} mm² × {t:0.######} mm × (1 ± {t:0.######} / (2 × {r:0.######} mm))");
    }

    /// <summary>The solid volume grew: by the prediction where there is one; enclosed, a new solid of the surface's area.</summary>
    protected override void Measure(ISwDocument doc, SurfaceThickenRequest request, FeatureResult result, IReadOnlyList<BodyFacts> made)
    {
        var body = _body!;
        double after = Volume(doc, doc.SolidBodyCount());
        double grew = after - VolumeBefore;
        if (!(grew > 0))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the {What} {result.Feature.Name} left the part's solid volume at {after:0.###} mm³, where it was {VolumeBefore:0.###} mm³: it added no solid"),
                new JsonObject { ["check"] = "solid", ["before"] = VolumeBefore, ["measured"] = after });
        }
        var solids = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid && !_solidsBefore.Contains(b.Name)).ToList();
        string into = solids.Count == 1 ? $"a new solid ({solids[0].Name})" : solids.Count == 0 ? "the part's solids" : $"{solids.Count} new solids";
        result.Checks.Add(FormattableString.Invariant($"it grew {into} by {grew:0.###} mm³"));
        if (_enclosed)
        {
            if (solids.Count == 1) SurfaceFacts.AreaIs(result, What, body.AreaMm2, solids[0].AreaMm2, $"the area of {body.Name}, which it encloses");
            return;
        }
        if (!_predicted)
        {
            result.Checks.Add($"its volume is not predicted: {body.Name}'s faces are not all planes and cylinders");
            return;
        }
        if (!SurfaceEdits.Within(grew, _low, _high, SurfaceFacts.AreaTolerance))
        {
            string range = _low == _high ? FormattableString.Invariant($"{_low:0.######} mm³") : FormattableString.Invariant($"{_low:0.######} to {_high:0.######} mm³");
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the {What} {result.Feature.Name} added {grew:0.######} mm³, not {_why} = {range}"),
                new JsonObject { ["check"] = "volume", ["low"] = _low, ["high"] = _high, ["measured"] = grew });
        }
        result.Checks.Add(_low == _high
            ? FormattableString.Invariant($"its volume is {grew:0.######} mm³: {_why} = {_low:0.######} mm³, to 1e-6 relative")
            : FormattableString.Invariant($"its volume is {grew:0.######} mm³, within {_why} = {_low:0.######} to {_high:0.######} mm³"));
    }
}
