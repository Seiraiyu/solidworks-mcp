using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Curves and cosmetic threads of a <see cref="FakeDocument"/> (plan 11.C): each curve is a feature with edges of its
/// own whose curves are what SOLIDWORKS would build (a helix along HelixShape, a curve through points as their
/// polyline, a projection as its sketch's curves), so the operations' checks can be proven; the knobs make them wrong.
/// Deleting the feature takes its edges and its split faces back.
/// </summary>
sealed partial class FakeDocument
{
    readonly Dictionary<FakeEntity, List<FakeEntity>> _curveEdges = new Dictionary<FakeEntity, List<FakeEntity>>();
    readonly Dictionary<FakeEntity, CosmeticThreadFacts> _threads = new Dictionary<FakeEntity, CosmeticThreadFacts>();

    public List<HelixSpec> Helices { get; } = new List<HelixSpec>();
    public List<(List<Point3> Points, bool Closed)> PointCurves { get; } = new List<(List<Point3>, bool)>();
    public List<(object Sketch, List<object> Faces, object? OntoSketch, bool Reverse)> Projections { get; } = new List<(object, List<object>, object?, bool)>();
    public List<List<object>> Composites { get; } = new List<List<object>>();
    public List<(object Sketch, List<object> Faces, bool Both, bool Reverse)> SplitLines { get; } = new List<(object, List<object>, bool, bool)>();
    public List<CosmeticThreadSpec> CosmeticThreads { get; } = new List<CosmeticThreadSpec>();

    /// <summary>A curve's last point lands this far along x from where it should (a curve that is not what was asked).</summary>
    public double CurveEndError { get; set; }

    /// <summary>What DistanceMm reads from a new curve's edges to any point (a curve that misses its points).</summary>
    public double CurveMissMm { get; set; }

    /// <summary>A helix comes out this much longer than its shape, mm.</summary>
    public double HelixLengthError { get; set; }

    /// <summary>The volume a curve, split line or cosmetic thread changes the part by, mm³ (none should).</summary>
    public double CurveVolumeMm3 { get; set; }

    /// <summary>The curves a projection makes; the projected sketch's own curves when null.</summary>
    public List<ModelCurve>? ProjectionCurves { get; set; }

    /// <summary>A composite's last piece is moved this far along x (the chain broken).</summary>
    public double CompositeGapMm { get; set; }

    /// <summary>A split line adds this much area to each face it splits (area not kept).</summary>
    public double SplitAreaError { get; set; }

    /// <summary>A split line makes no edge over its sketch.</summary>
    public bool SplitMakesNoEdges { get; set; }

    /// <summary>Each circular edge's cylinder, for ThreadSiteOf.</summary>
    public Dictionary<object, ThreadSite> ThreadSites { get; } = new Dictionary<object, ThreadSite>();

    /// <summary>When set, what a cosmetic thread reads back instead of what it was given.</summary>
    public CosmeticThreadFacts? ThreadReadsBack { get; set; }

    void Refusing(string what)
    {
        if (FeatureSelectFails) throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS did not select what {what} needs");
    }

    FakeSketch FakeSketchOf(object sketch) => Sketches.Single(s => ReferenceEquals(s.Feature, sketch));

    static double PolylineMm(IReadOnlyList<Point3> p) => Enumerable.Range(1, p.Count - 1).Sum(i => SketchCurves.Distance(p[i - 1], p[i]));

    /// <summary>A curve feature with one edge through <paramref name="points"/>, its last point CurveEndError along x.</summary>
    FakeEntity MakeCurve(string prefix, string type, List<Point3> points, double lengthMm)
    {
        var last = points[points.Count - 1];
        points[points.Count - 1] = new Point3(last.X + CurveEndError, last.Y, last.Z);
        var curve = new ModelCurve { Kind = CurveKind.Other, Start = points[0], End = points[points.Count - 1], LengthMm = lengthMm };
        curve.Samples.AddRange(points);
        return WithEdges(MakeFeature(prefix, type, CurveVolumeMm3, 0), new List<ModelCurve> { curve });
    }

    /// <summary>Gives a feature one edge per curve, read by CurvesOf, DistanceMm CurveMissMm from any point; Delete takes them away.</summary>
    FakeEntity WithEdges(FakeEntity feature, List<ModelCurve> curves)
    {
        var edges = curves.Select(c =>
        {
            var edge = Add(ReferenceKind.Edge, new EntityInfo { Feature = feature.Info.Name, Geometry = GeometryType.Spline, LengthMm = c.LengthMm, DistanceMm = CurveMissMm });
            Curves[edge] = new List<ModelCurve> { c };
            return edge;
        }).ToList();
        _curveEdges[feature] = edges;
        Undo(feature, () =>
        {
            Entities.RemoveAll(edges.Contains);
            _curveEdges.Remove(feature);
        });
        return feature;
    }

    public object? Helix(object sketch, HelixSpec spec)
    {
        Helices.Add(spec);
        Refusing("a helix");
        if (FeatureRefuses) return null;
        var s = FakeSketchOf(sketch);
        var circle = s.Segments.Single(x => x.Kind == SketchSegmentKind.Circle && !x.Construction);
        var frame = s.PlaneFrame();
        var shape = new HelixShape(s.ToModel(circle.Center!), frame.Normal, frame.XAxis, circle.RadiusMm!.Value)
        {
            PitchMm = spec.PitchMm, Revolutions = spec.Revolutions, HeightMm = spec.HeightMm, StartAngleDeg = spec.StartAngleDeg,
            Spiral = spec.Mode == HelixMode.Spiral, Clockwise = spec.Clockwise, Reverse = spec.Reverse, TaperDeg = spec.TaperDeg, TaperOutward = spec.TaperOutward,
        };
        var points = Enumerable.Range(0, 65).Select(i => shape.At(i / 64.0)).ToList();
        return MakeCurve("Helix/Spiral", CurveFacts.HelixType, points, (shape.LengthMm ?? PolylineMm(points)) + HelixLengthError);
    }

    public object? CurveThroughPoints(IReadOnlyList<Point3> points, bool closed)
    {
        PointCurves.Add((points.ToList(), closed));
        Refusing("a curve through points");
        if (FeatureRefuses) return null;
        var through = points.ToList();
        if (closed) through.Add(points[0]);
        return MakeCurve("Curve", CurveFacts.ThroughPointsType, through, PolylineMm(through));
    }

    public object? ProjectedCurve(object sketch, IReadOnlyList<object> faces, object? ontoSketch, bool reverse)
    {
        Projections.Add((sketch, faces.ToList(), ontoSketch, reverse));
        Refusing("a projected curve");
        if (FeatureRefuses) return null;
        var s = FakeSketchOf(sketch);
        var curves = ProjectionCurves?.ToList() ?? s.Segments.Where(x => !x.Construction).Select(r => s.ToModel(r)).ToList();
        return WithEdges(MakeFeature("Curve", CurveFacts.ProjectedType, CurveVolumeMm3, 0), curves);
    }

    public object? CompositeCurve(IReadOnlyList<object> entities)
    {
        Composites.Add(entities.ToList());
        Refusing("a composite curve");
        if (FeatureRefuses) return null;
        var curves = entities.SelectMany(e => e is FakeEntity f && _curveEdges.TryGetValue(f, out var edges)
            ? edges.SelectMany(x => CurvesOf(x))
            : CurvesOf(e)).ToList();
        if (CompositeGapMm != 0)
        {
            var last = curves[curves.Count - 1];
            var moved = new ModelCurve { Kind = CurveKind.Other, LengthMm = last.LengthMm,
                Start = new Point3(last.Start.X + CompositeGapMm, last.Start.Y, last.Start.Z), End = new Point3(last.End.X + CompositeGapMm, last.End.Y, last.End.Z) };
            moved.Samples.Add(moved.Start);
            moved.Samples.Add(moved.End);
            curves[curves.Count - 1] = moved;
        }
        return WithEdges(MakeFeature("CompCurve", CurveFacts.CompositeType, CurveVolumeMm3, 0), curves);
    }

    /// <summary>Halves each face (the other half a new face), and adds an edge over each of the sketch's lines, ThroughMm along its normal.</summary>
    public object? SplitLine(object sketch, IReadOnlyList<object> faces, bool bothDirections, bool reverse)
    {
        SplitLines.Add((sketch, faces.ToList(), bothDirections, reverse));
        Refusing("a split line");
        if (FeatureRefuses) return null;
        var feature = MakeFeature("Split Line", CurveFacts.SplitLineType, CurveVolumeMm3, 0);
        var made = new List<FakeEntity>();
        foreach (var face in faces.Cast<FakeEntity>())
        {
            double area = face.Info.AreaMm2 ?? 0;
            face.Info.AreaMm2 = area / 2;
            made.Add(Add(ReferenceKind.Face, new EntityInfo { Feature = feature.Info.Name, Geometry = face.Info.Geometry, AreaMm2 = area / 2 + SplitAreaError, Normal = face.Info.Normal }));
            Undo(feature, () => face.Info.AreaMm2 = area);
        }
        if (!SplitMakesNoEdges)
        {
            var s = FakeSketchOf(sketch);
            var n = s.PlaneFrame().Normal;
            Point3 Up(Point3 p) => new Point3(p.X + n.X * ThroughMm, p.Y + n.Y * ThroughMm, p.Z + n.Z * ThroughMm);
            foreach (var r in s.Segments.Where(x => !x.Construction && x.Kind == SketchSegmentKind.Line))
            {
                var c = s.ToModel(r);
                var edge = Add(ReferenceKind.Edge, new EntityInfo { Feature = feature.Info.Name, Geometry = GeometryType.Line, LengthMm = c.LengthMm });
                Curves[edge] = new List<ModelCurve> { ModelCurve.Line(Up(c.Start), Up(c.End)) };
                made.Add(edge);
            }
        }
        Undo(feature, () => Entities.RemoveAll(made.Contains));
        return feature;
    }

    public IReadOnlyList<object> CurveEdges(object feature) =>
        feature is FakeEntity f && _curveEdges.TryGetValue(f, out var edges) ? edges.Where(Entities.Contains).Cast<object>().ToList() : new List<object>();

    /// <summary>A curve feature's length, for the fake's sweep along it.</summary>
    public double CurveLength(FakeEntity feature) => CurveEdges(feature).SelectMany(e => CurvesOf(e)).Sum(c => c.LengthMm);

    public ThreadSite? ThreadSiteOf(object edge) => ThreadSites.TryGetValue(edge, out var site) ? site : null;

    public object? CosmeticThread(CosmeticThreadSpec spec)
    {
        CosmeticThreads.Add(spec);
        Refusing("a cosmetic thread");
        if (FeatureRefuses) return null;
        var feature = MakeFeature("Cosmetic Thread", CurveFacts.CosmeticThreadType, CurveVolumeMm3, 0);
        _threads[feature] = ThreadReadsBack ?? new CosmeticThreadFacts(spec.Standard, spec.Size, spec.End, spec.DepthMm, spec.DiameterMm);
        return feature;
    }

    public CosmeticThreadFacts? ReadCosmeticThread(object feature) =>
        feature is FakeEntity f && _threads.TryGetValue(f, out var facts) ? facts : null;
}
