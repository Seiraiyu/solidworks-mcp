using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Surfaces from sketches of a <see cref="FakeDocument"/> (plan 11.D): each is a feature with one face of its own that
/// adds a surface body of the area SOLIDWORKS would give it, whose open edges are its boundary's curves, so the
/// operations' checks can be proven; the knobs make them wrong. Deleting the feature takes the body and its edges back.
/// </summary>
sealed partial class FakeDocument
{
    readonly Dictionary<object, List<FakeEntity>> _openEdges = new Dictionary<object, List<FakeEntity>>();

    public List<(object Sketch, SurfaceExtrudeSpec Spec)> SurfaceExtrudes { get; } = new List<(object, SurfaceExtrudeSpec)>();
    public List<(object Sketch, SurfaceRevolveSpec Spec)> SurfaceRevolves { get; } = new List<(object, SurfaceRevolveSpec)>();
    public List<(object Profile, SurfaceSweepSpec Spec)> SurfaceSweeps { get; } = new List<(object, SurfaceSweepSpec)>();
    public List<SurfaceLoftSpec> SurfaceLofts { get; } = new List<SurfaceLoftSpec>();
    public List<(object? Sketch, List<object> Edges)> SurfacePlanars { get; } = new List<(object?, List<object>)>();

    /// <summary>Added to every surface's area, mm² (a surface that is not what was asked).</summary>
    public double SurfaceAreaError { get; set; }

    /// <summary>What DistanceMm reads from a new surface's open edges to any point (a boundary that misses its profile).</summary>
    public double SurfaceEdgeMissMm { get; set; }

    /// <summary>Surface features are made without a surface body.</summary>
    public bool SurfaceMakesNoBody { get; set; }

    /// <summary>The solid volume a surface feature changes the part by, mm³ (none should).</summary>
    public double SurfaceSolidVolumeMm3 { get; set; }

    /// <summary>A capped surface extrude keeps its profile as open edges (SOLIDWORKS not capping it).</summary>
    public bool CapsLeftOpen { get; set; }

    /// <summary>A planar surface's faces read as cylinders.</summary>
    public bool PlanarFacesCurved { get; set; }

    /// <summary>A sketch's drawn curves in model space, but for <paramref name="except"/> (a revolve's axis line).</summary>
    List<ModelCurve> DrawnCurves(object sketch, object? except = null)
    {
        var s = FakeSketchOf(sketch);
        return s.Segments.Where(x => !x.Construction && !ReferenceEquals(x.Entity, except)).Select(s.ToModel).ToList();
    }

    /// <summary>A surface feature: one face of its own, and a surface body named after it of <paramref name="areaMm2"/> (plus SurfaceAreaError) with one open edge per boundary curve.</summary>
    FakeEntity Surface(string prefix, string type, double areaMm2, List<ModelCurve> boundary)
    {
        var feature = MakeFeature(prefix, type, SurfaceSolidVolumeMm3, 1);
        if (SurfaceMakesNoBody) return feature;
        var shape = Shape(feature.Info.Name!, BodyKind.Surface, 0, new Point3(0, 0, 0), null, areaMm2 + SurfaceAreaError);
        var edges = boundary.Select(c =>
        {
            var edge = Add(ReferenceKind.Edge, new EntityInfo
            {
                Feature = feature.Info.Name, Geometry = c.Kind == CurveKind.Line ? GeometryType.Line : GeometryType.Circle, LengthMm = c.LengthMm, DistanceMm = SurfaceEdgeMissMm,
            });
            Curves[edge] = new List<ModelCurve> { c };
            return edge;
        }).ToList();
        _openEdges[shape.Entity] = edges;
        var before = Shapes.ToList();
        SetShapes(before.Concat(new[] { shape }).ToList());
        Undo(feature, () =>
        {
            SetShapes(before);
            Entities.RemoveAll(edges.Contains);
            _openEdges.Remove(shape.Entity);
        });
        return feature;
    }

    /// <summary>The profile's length × the depth (ThroughMm for an up_to end), plus both caps (the region, else 100 mm² each).</summary>
    public object? SurfaceExtrude(object sketch, SurfaceExtrudeSpec spec)
    {
        SurfaceExtrudes.Add((sketch, spec));
        Refusing("a surface extrude");
        if (FeatureRefuses) return null;
        var profile = DrawnCurves(sketch);
        double depth = (spec.End == ExtrudeEnd.Blind || spec.End == ExtrudeEnd.MidPlane ? spec.DepthMm : ThroughMm)
            + (spec.Direction2 == null ? 0 : spec.Direction2.End == ExtrudeEnd.Blind ? spec.Direction2.DepthMm : ThroughMm);
        double caps = spec.CapEnds ? 2 * (FeatureFacts.Region(ReadSketch(sketch))?.AreaMm2 ?? 100) : 0;
        var boundary = spec.CapEnds && !CapsLeftOpen ? new List<ModelCurve>() : profile;
        return Surface("Surface-Extrude", SurfaceFacts.ExtrudeType, SurfaceAreas.Length(profile) * depth + caps, boundary);
    }

    /// <summary>Pappus' area about the axis line of the sketch, a reference axis (its origin and direction) or an edge with curves; 1000 mm² otherwise.</summary>
    public object? SurfaceRevolve(object sketch, SurfaceRevolveSpec spec)
    {
        SurfaceRevolves.Add((sketch, spec));
        Refusing("a surface revolve");
        if (FeatureRefuses) return null;
        var s = FakeSketchOf(sketch);
        var profile = DrawnCurves(sketch, except: spec.Axis);
        var axis = (FakeEntity)spec.Axis;
        var segment = s.Segments.FirstOrDefault(x => ReferenceEquals(x.Entity, axis));
        ModelCurve? line = segment != null ? s.ToModel(segment) : Curves.TryGetValue(axis, out var curves) ? curves.FirstOrDefault() : null;
        double? area = line != null
            ? SurfaceAreas.Revolved(profile, line.Start, SketchCurves.Minus(line.End, line.Start), s.PlaneFrame().Normal, spec.AngleDeg)
            : axis.Info.Origin != null && axis.Info.Axis != null
                ? SurfaceAreas.Revolved(profile, axis.Info.Origin, axis.Info.Axis, s.PlaneFrame().Normal, spec.AngleDeg)
                : null;
        return Surface("Surface-Revolve", SurfaceFacts.RevolveType, area ?? 1000, profile);
    }

    /// <summary>The profile's length × the path's (an edge's LengthMm, a curve's length, or a sketch's drawn length).</summary>
    public object? SurfaceSweep(object profile, SurfaceSweepSpec spec)
    {
        SurfaceSweeps.Add((profile, spec));
        Refusing("a surface sweep");
        if (FeatureRefuses) return null;
        var curves = DrawnCurves(profile);
        var path = (FakeEntity)spec.Path;
        double length = path.Kind == ReferenceKind.Edge
            ? path.Info.LengthMm ?? 10
            : path.Kind == ReferenceKind.Feature
                ? CurveLength(path)
                : ReadSketch(path).Segments.Where(x => !x.Construction).Sum(x => x.LengthMm > 0 ? x.LengthMm : Length(x));
        return Surface("Surface-Sweep", SurfaceFacts.SweepType, SurfaceAreas.Length(curves) * length, curves);
    }

    /// <summary>The first and last profiles' mean length × ThroughMm, bounded by both.</summary>
    public object? SurfaceLoft(SurfaceLoftSpec spec)
    {
        SurfaceLofts.Add(spec);
        Refusing("a surface loft");
        if (FeatureRefuses) return null;
        var first = DrawnCurves(spec.Profiles[0]);
        var last = DrawnCurves(spec.Profiles[spec.Profiles.Count - 1]);
        double area = (SurfaceAreas.Length(first) + SurfaceAreas.Length(last)) / 2 * ThroughMm;
        return Surface("Surface-Loft", SurfaceFacts.LoftType, area, first.Concat(last).ToList());
    }

    /// <summary>The sketch's region, or the loop the edges' curves bound (100 mm² when neither is measured).</summary>
    public object? SurfacePlanar(object? sketch, IReadOnlyList<object> edges)
    {
        SurfacePlanars.Add((sketch, edges.ToList()));
        Refusing("a planar surface");
        if (FeatureRefuses) return null;
        var loop = sketch != null ? DrawnCurves(sketch) : edges.SelectMany(e => CurvesOf(e)).ToList();
        double? area = sketch != null ? FeatureFacts.Region(ReadSketch(sketch))?.AreaMm2 : SurfaceAreas.LoopArea(loop);
        var feature = Surface("Surface-Plane", SurfaceFacts.PlanarType, area ?? 100, loop);
        if (PlanarFacesCurved) _facesOf[feature].ForEach(f => f.Info.Geometry = GeometryType.Cylinder);
        return feature;
    }

    public IReadOnlyList<object> OpenEdges(object body) =>
        _openEdges.TryGetValue(body, out var edges) ? edges.Where(Entities.Contains).Cast<object>().ToList() : new List<object>();
}
