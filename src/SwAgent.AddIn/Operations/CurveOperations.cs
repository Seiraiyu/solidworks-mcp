using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the curve operations (design 1135, Curves; plan 11.C) and the cosmetic thread share.</summary>
public static class CurveFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2), as plan 11.C's diagnostic pass (Task 11) read them on 2027.
    public const string HelixType = "Helix";
    public const string ThroughPointsType = "CurveInFile";
    public const string ProjectedType = "ProjCurve";
    public const string CompositeType = "CompositeCurve";
    public const string SplitLineType = "SplitLine";
    public const string CosmeticThreadType = "CosmeticThread";

    /// <summary>How close a curve's points must be to where they belong, mm (design 1135).</summary>
    public const double PointToleranceMm = 1e-6;

    /// <summary>A 2D sketch with something drawn in it; invalid_argument naming <paramref name="field"/> otherwise.</summary>
    public static SketchContents Sketch2d(ISwDocument doc, object sketch, string field, string what)
    {
        var c = doc.ReadSketch(sketch);
        if (c.ThreeD) throw FeatureFacts.Invalid(field, $"{field}: {c.Name} is a 3D sketch; a {what} needs a 2D sketch on a plane (sketch.create)");
        if (!c.Segments.Any(s => !s.Construction)) throw FeatureFacts.Invalid(field, $"{field}: {c.Name} has nothing drawn in it for a {what}");
        return c;
    }

    /// <summary>A point of a 2D sketch in the part, mm.</summary>
    public static Point3 ToModel(SketchContents c, Point2 p) => new Point3(
        c.Origin.X + p.X * c.XAxis.X + p.Y * c.YAxis.X,
        c.Origin.Y + p.X * c.XAxis.Y + p.Y * c.YAxis.Y,
        c.Origin.Z + p.X * c.XAxis.Z + p.Y * c.YAxis.Z);

    /// <summary>The curves a curve feature is, in model space; verification_failed when SOLIDWORKS gives it none.</summary>
    public static List<ModelCurve> Curves(ISwDocument doc, FeatureResult result, object feature, string what)
    {
        var edges = doc.CurveEdges(feature);
        if (edges.Count == 0)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} has no curve to measure", new JsonObject { ["check"] = "curve" });
        return edges.SelectMany(e => doc.CurvesOf(e)).ToList();
    }

    /// <summary>The curves make one chain; verification_failed with the gap otherwise.</summary>
    public static CurveChain Chain(FeatureResult result, IReadOnlyList<ModelCurve> curves, string what)
    {
        var chain = CurveChains.Join(curves);
        if (chain.Connected) return chain;
        throw new SwAgentException(ErrorCode.VerificationFailed,
            FormattableString.Invariant($"the {what} {result.Feature.Name} is not one chain: its pieces leave a {chain.GapMm:0.######} mm gap at {chain.End}"),
            new JsonObject { ["check"] = "curve_chain", ["measured"] = chain.GapMm });
    }

    /// <summary>The chain runs from <paramref name="start"/> to <paramref name="end"/>, either way round, to <see cref="PointToleranceMm"/>.</summary>
    public static void EndsAt(FeatureResult result, string what, CurveChain chain, Point3 start, Point3 end)
    {
        double direct = Math.Max(SketchCurves.Distance(chain.Start, start), SketchCurves.Distance(chain.End, end));
        double swapped = Math.Max(SketchCurves.Distance(chain.End, start), SketchCurves.Distance(chain.Start, end));
        double off = Math.Min(direct, swapped);
        if (off > PointToleranceMm)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the {what} {result.Feature.Name} runs from {chain.Start} to {chain.End}, not from {start} to {end}: an end is {off:0.######} mm off"),
                new JsonObject { ["check"] = "curve_ends", ["expected"] = $"{start} to {end}", ["measured"] = $"{chain.Start} to {chain.End}" });
        }
        result.Checks.Add($"it runs from {start} to {end}, to 1e-6 mm");
    }

    /// <summary>A 2D sketch's drawn curves in its own plane (the frame they are seen in, along its normal), and whether they are exact: lines, arcs and circles.</summary>
    public static (SketchFrame Frame, List<SketchCurve2> Chain, bool Exact) Shadow(ISwDocument doc, SketchContents c)
    {
        var frame = new SketchFrame(c.Origin, c.XAxis, c.YAxis, c.Normal);
        var chain = c.Segments.Where(s => !s.Construction)
            .SelectMany(s => doc.CurvesOf(s.Entity))
            .SelectMany(m => SketchCurves.InSketch(m, frame))
            .ToList();
        return (frame, chain, SketchCurves.Exact(chain));
    }

    /// <summary>
    /// A sweep's path, or a sweep's or loft's guide: a sketch, a curve (a feature SOLIDWORKS gives curve segments: CurveEdges),
    /// or, with <paramref name="edges"/>, a model edge; invalid_argument for any other feature.
    /// </summary>
    public static (object Entity, ReferenceKind Kind) PathOrGuide(ReferenceService references, ISwDocument doc, string text, string field, bool edges)
    {
        var kinds = edges
            ? new[] { ReferenceKind.Sketch, ReferenceKind.Feature, ReferenceKind.Edge }
            : new[] { ReferenceKind.Sketch, ReferenceKind.Feature };
        var (entity, kind) = references.Resolve(doc, text, field, kinds);
        if (kind == ReferenceKind.Feature && doc.CurveEdges(entity).Count == 0)
            throw FeatureFacts.Invalid(field, $"{field}: {doc.Describe(entity).Name} is a feature but not a curve; give a sketch, a curve (curve.helix, curve.through_points, curve.projected, curve.composite){(edges ? " or an edge" : "")}");
        return (entity, kind);
    }

    /// <summary>Guide curves: sketches or curves, each once; fields /guides/i.</summary>
    public static List<object> Guides(ReferenceService references, ISwDocument doc, IReadOnlyList<string>? texts)
    {
        var list = new List<object>();
        if (texts == null) return list;
        for (int i = 0; i < texts.Count; i++)
        {
            string at = $"/guides/{i}";
            int seen = texts.Take(i).ToList().IndexOf(texts[i]);
            if (seen >= 0) throw FeatureFacts.Invalid(at, $"{at} names the same sketch or curve as /guides/{seen}");
            list.Add(PathOrGuide(references, doc, texts[i], at, edges: false).Entity);
        }
        return list;
    }
}

/// <summary>curve.helix (design 1135, Curves): a helix or spiral from a sketch's one circle, checked by its ends and, without taper, its length.</summary>
public sealed class CurveHelixOperation : ModelChangeOperation<CurveHelixRequest, FeatureResult>
{
    public CurveHelixOperation(AddInServices services)
        : base(services)
    {
    }

    /// <summary>A helix's length to its formula, relative (design 1135). Q1587: if plan 11.C's Task 11 measures SOLIDWORKS' helix further off, Task 12 sets this to the measured error, at most 1e-4.</summary>
    public const double LengthTolerance = 1e-6;

    public const double MaxRevolutions = 1000;

    HelixShape? _shape;
    object? _feature;

    protected override string? DocumentOf(CurveHelixRequest request) => request.Document;

    static string What(HelixMode mode) => mode == HelixMode.Spiral ? "spiral" : "helix";

    protected override FeatureResult Change(ISwDocument doc, CurveHelixRequest request, ModelTransaction tx, IOperationContext context)
    {
        var spec = Spec(request);
        string what = What(spec.Mode);
        var (sketch, _) = Services.References.Resolve(doc, request.Sketch, "sketch", ReferenceKind.Sketch);
        var contents = CurveFacts.Sketch2d(doc, sketch, "sketch", what);
        var drawn = contents.Segments.Where(s => !s.Construction).ToList();
        if (drawn.Count != 1 || drawn[0].Kind != SketchSegmentKind.Circle || drawn[0].Center == null || drawn[0].RadiusMm == null)
            throw FeatureFacts.Invalid("sketch", $"sketch: a {what} starts from a sketch holding exactly one circle, and {contents.Name} holds {string.Join(", ", drawn.Select(s => WireNames.ForEnum(s.Kind)))}");
        double radius = drawn[0].RadiusMm!.Value;
        if (spec.TaperDeg > 0 && !spec.TaperOutward && spec.HeightMm * Math.Tan(spec.TaperDeg * Math.PI / 180) >= radius)
            throw FeatureFacts.Invalid("taper_deg", FormattableString.Invariant($"taper_deg: narrowing by {spec.TaperDeg:0.###}° over {spec.HeightMm:0.###} mm takes the {radius:0.###} mm radius to nothing; use a smaller taper, or taper_outward"));
        _shape = Shape(contents, drawn[0].Center!, radius, spec);
        var feature = _feature = doc.Helix(sketch, spec)
            ?? throw FeatureFacts.NotMade(doc, what, $"on {contents.Name}", "check that the sketch holds its one circle and nothing else drawn");
        return FeatureFacts.Made(Services.References, doc, feature, tx);
    }

    /// <summary>
    /// The curve the parameters define: start angle 0 along the sketch's x axis, angles counterclockwise about the
    /// sketch's normal unless clockwise, rising along the normal unless reversed. <MEASURED: Task 12 writes here what
    /// Task 11 measured on SOLIDWORKS 2027, and changes the zero direction or the turn if it differs.>
    /// </summary>
    internal static HelixShape Shape(SketchContents c, Point2 center, double radius, HelixSpec spec) =>
        new HelixShape(CurveFacts.ToModel(c, center), c.Normal, c.XAxis, radius)
        {
            PitchMm = spec.PitchMm,
            Revolutions = spec.Revolutions,
            HeightMm = spec.HeightMm,
            StartAngleDeg = spec.StartAngleDeg,
            Spiral = spec.Mode == HelixMode.Spiral,
            Clockwise = spec.Clockwise,
            Reverse = spec.Reverse,
            TaperDeg = spec.TaperDeg,
            TaperOutward = spec.TaperOutward,
        };

    static string Takes(HelixMode mode) => mode switch
    {
        HelixMode.HeightAndRevolutions => "height_mm and revolutions",
        HelixMode.HeightAndPitch => "height_mm and pitch_mm",
        _ => "pitch_mm and revolutions",
    };

    static double Turns(double? value)
    {
        if (value == null) throw FeatureFacts.Invalid("revolutions", "this helix needs revolutions");
        double v = value.Value;
        if (double.IsNaN(v) || v <= 0 || v > MaxRevolutions) throw FeatureFacts.Invalid("revolutions", $"revolutions must be more than 0 and at most {MaxRevolutions}, not {v}");
        return v;
    }

    /// <summary>The request as SOLIDWORKS takes it: the mode's two numbers checked and the third worked out; invalid_argument names the first field that is wrong.</summary>
    internal static HelixSpec Spec(CurveHelixRequest r)
    {
        var mode = r.Mode ?? HelixMode.PitchAndRevolutions;
        string name = WireNames.ForEnum(mode);
        bool spiral = mode == HelixMode.Spiral;
        void NotHere(double? value, string field)
        {
            if (value != null) throw FeatureFacts.Invalid(field, $"{field} is not given for {name}: it takes {Takes(mode)}");
        }
        var spec = new HelixSpec { Mode = mode, Clockwise = r.Clockwise == true, Reverse = r.Reverse == true };
        if (mode != HelixMode.HeightAndRevolutions) spec.PitchMm = FeatureFacts.Length(r.PitchMm, "pitch_mm", $"a helix by {name}");
        else NotHere(r.PitchMm, "pitch_mm");
        if (mode == HelixMode.HeightAndRevolutions || mode == HelixMode.HeightAndPitch) spec.HeightMm = FeatureFacts.Length(r.HeightMm, "height_mm", $"a helix by {name}");
        else NotHere(r.HeightMm, "height_mm");
        if (mode != HelixMode.HeightAndPitch) spec.Revolutions = Turns(r.Revolutions);
        else NotHere(r.Revolutions, "revolutions");
        switch (mode)
        {
            case HelixMode.PitchAndRevolutions:
                spec.HeightMm = spec.PitchMm * spec.Revolutions;
                break;
            case HelixMode.HeightAndRevolutions:
                spec.PitchMm = spec.HeightMm / spec.Revolutions;
                break;
            case HelixMode.HeightAndPitch:
                spec.Revolutions = spec.HeightMm / spec.PitchMm;
                if (spec.Revolutions > MaxRevolutions) throw FeatureFacts.Invalid("pitch_mm", $"height_mm over pitch_mm makes {spec.Revolutions} revolutions, more than {MaxRevolutions}");
                break;
        }
        double start = r.StartAngleDeg ?? 0;
        if (double.IsNaN(start) || start < 0 || start >= 360) throw FeatureFacts.Invalid("start_angle_deg", $"start_angle_deg must be 0 or more and less than 360, not {start}");
        spec.StartAngleDeg = start;
        if (r.TaperDeg != null)
        {
            if (spiral) throw FeatureFacts.Invalid("taper_deg", "taper_deg is for a helix; a spiral stays in its sketch's plane");
            if (!(r.TaperDeg > 0 && r.TaperDeg < 90)) throw FeatureFacts.Invalid("taper_deg", $"taper_deg must be more than 0 and less than 90 degrees, not {r.TaperDeg}");
            spec.TaperDeg = r.TaperDeg.Value;
            spec.TaperOutward = r.TaperOutward == true;
        }
        else if (r.TaperOutward != null)
        {
            throw FeatureFacts.Invalid("taper_outward", "taper_outward is for a tapered helix; give taper_deg too");
        }
        if (spiral && r.Reverse != null) throw FeatureFacts.Invalid("reverse", "reverse is for a helix; a spiral stays in its sketch's plane");
        return spec;
    }

    /// <summary>The feature is a helix, one chain from the start to the end the parameters give, as long as the formula without taper, and the volume is unchanged.</summary>
    protected override void Check(ISwDocument doc, CurveHelixRequest request, FeatureResult result)
    {
        var shape = _shape!;
        string what = shape.Spiral ? "spiral" : "helix";
        FeatureFacts.ExpectType(doc, result, CurveFacts.HelixType, what);
        var chain = CurveFacts.Chain(result, CurveFacts.Curves(doc, result, _feature!, what), what);
        CurveFacts.EndsAt(result, what, chain, shape.Start, shape.End);
        if (shape.LengthMm is double expected)
        {
            double measured = chain.LengthMm;
            if (Math.Abs(measured - expected) > LengthTolerance * expected)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the helix {result.Feature.Name} is {measured:0.######} mm long, not revolutions × √((2πr)² + pitch²) = {expected:0.######} mm"),
                    new JsonObject { ["check"] = "curve_length", ["expected"] = expected, ["measured"] = measured });
            }
            result.Checks.Add(FormattableString.Invariant($"it is {measured:0.######} mm long: revolutions × √((2πr)² + pitch²) = {expected:0.######} mm"));
        }
        FeatureFacts.VolumeChanged(result, what, VolumeBefore, Volume(doc, doc.SolidBodyCount()), 0);
    }
}

/// <summary>curve.through_points (design 1135, Curves): a curve through XYZ points, checked point by point.</summary>
public sealed class CurveThroughPointsOperation : ModelChangeOperation<CurveThroughPointsRequest, FeatureResult>
{
    const string What = "curve through points";

    object? _feature;

    public CurveThroughPointsOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(CurveThroughPointsRequest request) => request.Document;

    protected override FeatureResult Change(ISwDocument doc, CurveThroughPointsRequest request, ModelTransaction tx, IOperationContext context)
    {
        bool closed = request.Closed == true;
        var points = request.Points;
        if (points.Count < (closed ? 3 : 2))
            throw FeatureFacts.Invalid("points", closed ? "a closed curve needs at least three points" : "a curve needs at least two points");
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (new[] { p.X, p.Y, p.Z }.Any(v => double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > SketchDraft.Reach))
                throw FeatureFacts.Invalid($"/points/{i}", $"/points/{i} must be within {SketchDraft.Reach} mm of the origin along each axis");
            int seen = points.Take(i).ToList().FindIndex(q => SketchCurves.Distance(p, q) <= CurveFacts.PointToleranceMm);
            if (seen >= 0) throw FeatureFacts.Invalid($"/points/{i}", $"/points/{i} is where /points/{seen} is");
        }
        var feature = _feature = doc.CurveThroughPoints(points, closed)
            ?? throw FeatureFacts.NotMade(doc, "curve", $"through {points.Count} points", "check that the points do not double back on themselves");
        return FeatureFacts.Made(Services.References, doc, feature, tx);
    }

    /// <summary>Every point is on the curve, it ends at the first and last points (or meets itself, closed), and the volume is unchanged.</summary>
    protected override void Check(ISwDocument doc, CurveThroughPointsRequest request, FeatureResult result)
    {
        FeatureFacts.ExpectType(doc, result, CurveFacts.ThroughPointsType, What);
        var chain = CurveFacts.Chain(result, CurveFacts.Curves(doc, result, _feature!, What), What);
        var edges = doc.CurveEdges(_feature!);
        var points = request.Points;
        for (int i = 0; i < points.Count; i++)
        {
            double off = edges.Min(e => doc.DistanceMm(e, points[i]));
            if (off > CurveFacts.PointToleranceMm)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"/points/{i} {points[i]} is {off:0.######} mm off {result.Feature.Name}"),
                    new JsonObject { ["check"] = "point_on_curve", ["field"] = $"/points/{i}", ["expected"] = 0.0, ["measured"] = off });
            }
        }
        result.Checks.Add($"all {points.Count} points lie on it, to 1e-6 mm");
        if (request.Closed == true)
        {
            if (!chain.Closed)
            {
                double apart = SketchCurves.Distance(chain.Start, chain.End);
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"{result.Feature.Name} was asked to be closed, and its ends are {apart:0.######} mm apart"),
                    new JsonObject { ["check"] = "closed", ["expected"] = 0.0, ["measured"] = apart });
            }
            result.Checks.Add("its ends meet: it is closed");
        }
        else
        {
            CurveFacts.EndsAt(result, What, chain, points[0], points[points.Count - 1]);
        }
        FeatureFacts.VolumeChanged(result, What, VolumeBefore, Volume(doc, doc.SolidBodyCount()), 0);
    }
}

/// <summary>curve.projected (design 1135, Curves): a sketch projected onto faces or onto another sketch, checked point by point.</summary>
public sealed class CurveProjectedOperation : ModelChangeOperation<CurveProjectedRequest, FeatureResult>
{
    const string What = "projected curve";

    /// <summary>How close a point must lie over a sketch of curves that are not lines, arcs or circles, mm (measured along samples).</summary>
    public const double SampledToleranceMm = 0.01;

    object? _feature;
    List<object> _faces = new List<object>();
    SketchContents? _first;
    SketchContents? _second;

    public CurveProjectedOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(CurveProjectedRequest request) => request.Document;

    protected override FeatureResult Change(ISwDocument doc, CurveProjectedRequest request, ModelTransaction tx, IOperationContext context)
    {
        var references = Services.References;
        bool toFaces = request.OntoFaces != null, toSketch = request.OntoSketch != null;
        if (toFaces == toSketch) throw FeatureFacts.Invalid("onto_faces", "give onto_faces or onto_sketch, one of them: the faces or the sketch to project onto");
        var (sketch, _) = references.Resolve(doc, request.Sketch, "sketch", ReferenceKind.Sketch);
        var first = _first = CurveFacts.Sketch2d(doc, sketch, "sketch", What);
        object? onto = null;
        _second = null;
        _faces = new List<object>();
        if (toFaces)
        {
            if (request.OntoFaces!.Count == 0) throw FeatureFacts.Invalid("onto_faces", "onto_faces names no face; give at least one");
            _faces = FeatureFacts.Entities(references, doc, request.OntoFaces, "onto_faces", ReferenceKind.Face);
        }
        else
        {
            if (request.Reverse != null) throw FeatureFacts.Invalid("reverse", "reverse is for a projection onto faces; onto a sketch, the curve is where the two sketches meet");
            (onto, _) = references.Resolve(doc, request.OntoSketch!, "onto_sketch", ReferenceKind.Sketch);
            if (ReferenceEquals(onto, sketch)) throw FeatureFacts.Invalid("onto_sketch", "onto_sketch is the sketch itself; give another sketch");
            var second = _second = CurveFacts.Sketch2d(doc, onto, "onto_sketch", What);
            if (SketchCurves.Parallel(first.Normal, second.Normal))
                throw FeatureFacts.Invalid("onto_sketch", $"onto_sketch: {second.Name} is on a plane parallel to {first.Name}'s, so the two never meet in a curve; use sketches on planes at an angle");
        }
        var feature = _feature = doc.ProjectedCurve(sketch, _faces, onto, request.Reverse == true)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {first.Name}", toFaces
                ? "check that the sketch's shadow along its normal (against it, with reverse) falls on the faces"
                : "check that the two sketches' shadows cross");
        return FeatureFacts.Made(references, doc, feature, tx);
    }

    /// <summary>The feature is a projected curve with length, every sampled point on a face named or over both sketches, and the volume is unchanged.</summary>
    protected override void Check(ISwDocument doc, CurveProjectedRequest request, FeatureResult result)
    {
        FeatureFacts.ExpectType(doc, result, CurveFacts.ProjectedType, What);
        var curves = CurveFacts.Curves(doc, result, _feature!, What);
        double length = curves.Sum(c => c.LengthMm);
        if (!(length > 0))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What} {result.Feature.Name} has no length", new JsonObject { ["check"] = "curve", ["measured"] = length });
        var points = curves.SelectMany(c => CurveChains.Samples(c)).ToList();
        if (_second == null)
        {
            foreach (var p in points)
            {
                double off = _faces.Min(f => doc.DistanceMm(f, p));
                if (off > CurveFacts.PointToleranceMm)
                {
                    throw new SwAgentException(ErrorCode.VerificationFailed,
                        FormattableString.Invariant($"{result.Feature.Name} passes {p}, {off:0.######} mm off every face named"),
                        new JsonObject { ["check"] = "on_faces", ["expected"] = 0.0, ["measured"] = off });
                }
            }
            result.Checks.Add(FormattableString.Invariant($"{points.Count} points along its {length:0.###} mm lie on the faces, to 1e-6 mm"));
        }
        else
        {
            foreach (var sketch in new[] { _first!, _second })
            {
                var (frame, chain, exact) = CurveFacts.Shadow(doc, sketch);
                double tolerance = exact ? CurveFacts.PointToleranceMm : SampledToleranceMm;
                double worst = points.Max(p => SketchCurves.Distance(frame.ToSketch(p), chain));
                if (worst > tolerance)
                {
                    throw new SwAgentException(ErrorCode.VerificationFailed,
                        FormattableString.Invariant($"{result.Feature.Name} strays {worst:0.######} mm from {sketch.Name}'s curves seen along its normal"),
                        new JsonObject { ["check"] = "over_sketch", ["expected"] = 0.0, ["measured"] = worst });
                }
                result.Checks.Add($"it lies over {sketch.Name} seen along its normal, to {(exact ? "1e-6" : "0.01")} mm");
            }
        }
        FeatureFacts.VolumeChanged(result, What, VolumeBefore, Volume(doc, doc.SolidBodyCount()), 0);
    }
}

/// <summary>curve.composite (design 1135, Curves): edges, sketch segments and curves joined into one, checked as one chain of their length.</summary>
public sealed class CurveCompositeOperation : ModelChangeOperation<CurveCompositeRequest, FeatureResult>
{
    const string What = "composite curve";

    object? _feature;
    double _expectedMm;
    int _count;

    public CurveCompositeOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(CurveCompositeRequest request) => request.Document;

    protected override FeatureResult Change(ISwDocument doc, CurveCompositeRequest request, ModelTransaction tx, IOperationContext context)
    {
        var texts = request.Entities;
        if (texts.Count == 0) throw FeatureFacts.Invalid("entities", "name the edges, sketch segments and curves to join");
        var entities = new List<object>();
        var sources = new List<ModelCurve>();
        for (int i = 0; i < texts.Count; i++)
        {
            string at = $"/entities/{i}";
            int seen = texts.Take(i).ToList().IndexOf(texts[i]);
            if (seen >= 0) throw FeatureFacts.Invalid(at, $"{at} names the same entity as /entities/{seen}");
            var (entity, kind) = Services.References.Resolve(doc, texts[i], at, ReferenceKind.Edge, ReferenceKind.SketchEntity, ReferenceKind.Feature);
            if (kind == ReferenceKind.Feature)
            {
                var edges = doc.CurveEdges(entity);
                if (edges.Count == 0) throw FeatureFacts.Invalid(at, $"{at}: {doc.Describe(entity).Name} is a feature but not a curve; a composite curve joins edges, sketch segments and curves");
                sources.AddRange(edges.SelectMany(e => doc.CurvesOf(e)));
            }
            else
            {
                sources.AddRange(doc.CurvesOf(entity));
            }
            entities.Add(entity);
        }
        var joined = CurveChains.Join(sources);
        if (!joined.Connected)
            throw FeatureFacts.Invalid("entities", FormattableString.Invariant($"the entities do not meet end to end: the chain stops at {joined.End}, {joined.GapMm:0.######} mm from the nearest loose end; a composite curve joins entities whose ends meet"));
        _expectedMm = joined.LengthMm;
        _count = entities.Count;
        var feature = _feature = doc.CompositeCurve(entities)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {entities.Count} entities", "check that each is an edge, a sketch segment or a curve, joined to the next");
        return FeatureFacts.Made(Services.References, doc, feature, tx);
    }

    /// <summary>The feature is a composite curve, one chain as long as its entities, and the volume is unchanged.</summary>
    protected override void Check(ISwDocument doc, CurveCompositeRequest request, FeatureResult result)
    {
        FeatureFacts.ExpectType(doc, result, CurveFacts.CompositeType, What);
        var chain = CurveFacts.Chain(result, CurveFacts.Curves(doc, result, _feature!, What), What);
        if (Math.Abs(chain.LengthMm - _expectedMm) > CurveFacts.PointToleranceMm)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"{result.Feature.Name} is {chain.LengthMm:0.######} mm long, not the {_expectedMm:0.######} mm of its {_count} entities"),
                new JsonObject { ["check"] = "curve_length", ["expected"] = _expectedMm, ["measured"] = chain.LengthMm });
        }
        result.Checks.Add(FormattableString.Invariant($"it is one chain {chain.LengthMm:0.######} mm long, as long as its {_count} entities together"));
        FeatureFacts.VolumeChanged(result, What, VolumeBefore, Volume(doc, doc.SolidBodyCount()), 0);
    }
}

/// <summary>curve.split_line (design 1135, Curves): a projection split line, checked by the part's faces, their area and the edges over the sketch.</summary>
public sealed class CurveSplitLineOperation : ModelChangeOperation<CurveSplitLineRequest, FeatureResult>
{
    const string What = "split line";

    object? _feature;
    SketchContents? _sketch;
    int _facesBefore;
    double _areaBefore;
    int _overBefore;

    public CurveSplitLineOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(CurveSplitLineRequest request) => request.Document;

    protected override FeatureResult Change(ISwDocument doc, CurveSplitLineRequest request, ModelTransaction tx, IOperationContext context)
    {
        if (request.BothDirections == true && request.Reverse != null)
            throw FeatureFacts.Invalid("reverse", "reverse picks one way to project, and both_directions projects both ways; give one or the other");
        var references = Services.References;
        var (sketch, _) = references.Resolve(doc, request.Sketch, "sketch", ReferenceKind.Sketch);
        var contents = _sketch = CurveFacts.Sketch2d(doc, sketch, "sketch", What);
        if (request.Faces.Count == 0) throw FeatureFacts.Invalid("faces", "a split line needs the faces to split");
        var faces = FeatureFacts.Entities(references, doc, request.Faces, "faces", ReferenceKind.Face);
        (_facesBefore, _areaBefore) = Faces(doc);
        _overBefore = OverSketch(doc, contents);
        var feature = _feature = doc.SplitLine(sketch, faces, request.BothDirections == true, request.Reverse == true)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {contents.Name}", "check that the sketch's shadow along its normal (against it, with reverse) crosses the faces");
        return FeatureFacts.Made(references, doc, feature, tx);
    }

    /// <summary>How many faces the part has, and their total area, mm².</summary>
    static (int Count, double AreaMm2) Faces(ISwDocument doc)
    {
        var faces = doc.Topology(TopologyKind.Face);
        return (faces.Count, faces.Sum(f => doc.Describe(f).AreaMm2 ?? 0));
    }

    /// <summary>How many of the part's edges lie over the sketch's curves seen along its normal: every sampled point to 1e-6 mm.</summary>
    static int OverSketch(ISwDocument doc, SketchContents sketch)
    {
        var (frame, chain, _) = CurveFacts.Shadow(doc, sketch);
        int over = 0;
        foreach (var edge in doc.Topology(TopologyKind.Edge))
        {
            IReadOnlyList<ModelCurve> curves;
            try
            {
                curves = doc.CurvesOf(edge);
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument)
            {
                continue;
            }
            if (curves.SelectMany(c => CurveChains.Samples(c)).All(p => SketchCurves.Distance(frame.ToSketch(p), chain) <= CurveFacts.PointToleranceMm)) over++;
        }
        return over;
    }

    /// <summary>The feature is a split line, the part has more faces and the same area, more edges lie over the sketch, and the volume is unchanged.</summary>
    protected override void Check(ISwDocument doc, CurveSplitLineRequest request, FeatureResult result)
    {
        FeatureFacts.ExpectType(doc, result, CurveFacts.SplitLineType, What);
        var (count, area) = Faces(doc);
        if (count <= _facesBefore)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the part has {count} faces after {result.Feature.Name}, and had {_facesBefore}: nothing was split",
                new JsonObject { ["check"] = "face_count", ["expected"] = $"more than {_facesBefore}", ["measured"] = count });
        }
        if (Math.Abs(area - _areaBefore) > 1e-6 * Math.Max(1, _areaBefore))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the part's faces hold {area:0.######} mm² after {result.Feature.Name}, not the {_areaBefore:0.######} mm² they held"),
                new JsonObject { ["check"] = "face_area", ["expected"] = _areaBefore, ["measured"] = area });
        }
        int over = OverSketch(doc, _sketch!);
        if (over <= _overBefore)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"no new edge lies over {_sketch!.Name} seen along its normal: {over} do, and {_overBefore} did before",
                new JsonObject { ["check"] = "split_edges", ["expected"] = $"more than {_overBefore}", ["measured"] = over });
        }
        result.Checks.Add(FormattableString.Invariant($"the part has {count} faces, {count - _facesBefore} more, with the same {area:0.###} mm² in all; {over - _overBefore} new edges lie over {_sketch!.Name}"));
        FeatureFacts.VolumeChanged(result, What, VolumeBefore, Volume(doc, doc.SolidBodyCount()), 0);
    }
}
