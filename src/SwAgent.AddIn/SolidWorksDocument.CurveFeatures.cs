using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Curves and cosmetic threads (design 1135; plan 11.C), with the selection marks and call shapes plan 11.C's diagnostic
/// pass measured on SOLIDWORKS 2027 SP0 (runs 20261202-112010-632, 20261202-112312-728 and 20261202-112407-880). UI thread only. Each call selects what it needs, makes the
/// feature, clears the selection, and finds what it made as the new feature of its type in the tree when the call
/// returns nothing (InsertHelix, InsertCurveFileEnd and InsertCompositeCurve return no feature). There is no split line:
/// InsertSplitLineProject made nothing in 18 call shapes (#73).
/// </summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>InsertCosmeticThread3's standard for a thread without one: -1 and 0 both made one, reading back standard -2 (none) and the diameter given.</summary>
    const int NoStandard = -1;

    /// <summary>
    /// InsertCosmeticThread3's standard type for a hole's and a shaft's thread. Measured: only "Machine Threads" applies a
    /// standard on either; "Tapped Hole", "Tapped hole", "Tapped Holes", "Straight Tap", "Bottoming Tapped Hole" and ""
    /// made a thread with no standard (it reads back -2, no size).
    /// </summary>
    const string HoleThreadType = "Machine Threads";
    const string ShaftThreadType = "Machine Threads";

    HashSet<string> FeatureNames() => new HashSet<string>(AllFeatures().Select(f => f.Name), StringComparer.Ordinal);

    /// <summary>Selects, calls and clears; the feature the call returned, else the new feature of <paramref name="type"/>.</summary>
    object? MakeCurve(string type, Action select, Func<object?> call)
    {
        var before = FeatureNames();
        Doc.ClearSelection2(true);
        try
        {
            select();
            var made = call() as IFeature;
            return made ?? AllFeatures().LastOrDefault(f => f.GetTypeName2() == type && !before.Contains(f.Name));
        }
        finally
        {
            Doc.ClearSelection2(true);
        }
    }

    /// <summary>
    /// InsertHelix with the sketch selected (mark 0), in metres and radians. Measured: start angle 0 is along the sketch's
    /// x axis, the turn is counterclockwise about the sketch's normal (clockwise with Clockwise), and it rises along the
    /// normal (against it with Reversed), as HelixShape has it; one IReferenceCurve segment.
    /// </summary>
    public object? Helix(object sketch, HelixSpec s)
    {
        var defined = s.Mode switch
        {
            HelixMode.HeightAndRevolutions => swHelixDefinedBy_e.swHelixDefinedByHeightAndRevolution,
            HelixMode.HeightAndPitch => swHelixDefinedBy_e.swHelixDefinedByHeightAndPitch,
            HelixMode.Spiral => swHelixDefinedBy_e.swHelixDefinedBySpiral,
            _ => swHelixDefinedBy_e.swHelixDefinedByPitchAndRevolution,
        };
        return MakeCurve(CurveFacts.HelixType, () => Pick(sketch, append: false, mark: 0), () =>
        {
            Doc.InsertHelix(s.Reverse, s.Clockwise, s.TaperDeg > 0, s.TaperOutward, (int)defined, s.HeightMm / Mm, s.PitchMm / Mm, s.Revolutions, s.TaperDeg * Rad, s.StartAngleDeg * Rad);
            return null;
        });
    }

    /// <summary>InsertCurveFileBegin, a point at a time in metres, InsertCurveFileEnd. Closed: the first point again at the end, which measured as one closed segment.</summary>
    public object? CurveThroughPoints(IReadOnlyList<Point3> points, bool closed) =>
        MakeCurve(CurveFacts.ThroughPointsType, () => { }, () =>
        {
            Doc.InsertCurveFileBegin();
            foreach (var p in points) Doc.InsertCurveFilePoint(p.X / Mm, p.Y / Mm, p.Z / Mm);
            if (closed) Doc.InsertCurveFilePoint(points[0].X / Mm, points[0].Y / Mm, points[0].Z / Mm);
            Doc.InsertCurveFileEnd();
            return null;
        });

    /// <summary>
    /// InsertProjectedSketch2. Onto faces: the faces selected first, then the sketch, all mark 0 (measured: with the sketch
    /// first, at face mark 0 or 1, it made nothing). Onto a sketch: both sketches, mark 0. It returns the feature.
    /// </summary>
    public object? ProjectedCurve(object sketch, IReadOnlyList<object> faces, object? ontoSketch, bool reverse) =>
        MakeCurve(CurveFacts.ProjectedType, () =>
        {
            for (int i = 0; i < faces.Count; i++) Pick(faces[i], append: i > 0, mark: 0);
            Pick(sketch, append: faces.Count > 0, mark: 0);
            if (ontoSketch != null) Pick(ontoSketch, append: true, mark: 0);
        }, () => Doc.InsertProjectedSketch2(reverse ? 1 : 0));

    /// <summary>InsertCompositeCurve with every entity selected, mark 1 (measured: mark 0 made nothing).</summary>
    public object? CompositeCurve(IReadOnlyList<object> entities) =>
        MakeCurve(CurveFacts.CompositeType, () =>
        {
            for (int i = 0; i < entities.Count; i++) Pick(entities[i], append: i > 0, mark: 1);
        }, () =>
        {
            Doc.InsertCompositeCurve();
            return null;
        });

    /// <summary>The edges of a curve feature: its IReferenceCurve's segments (measured: a helix, a curve through points and a projected curve have one, a composite one per entity).</summary>
    public IReadOnlyList<object> CurveEdges(object feature) =>
        feature is IFeature f && f.GetSpecificFeature2() is IReferenceCurve curve && curve.GetSegments() is object[] segments
            ? segments.OfType<IEdge>().Cast<object>().ToList()
            : new List<object>();

    /// <summary>
    /// The cylinder a circular edge bounds. Measured on 2027: FaceInSurfaceSense is true on a hole's cylindrical face
    /// (a cut through the block) and false on a shaft's (a boss), so a face in its surface's sense is a hole.
    /// </summary>
    public ThreadSite? ThreadSiteOf(object edge)
    {
        if (!(edge is IEdge e) || !(e.GetCurve() is ICurve curve) || !curve.IsCircle()) return null;
        foreach (var face in (e.GetTwoAdjacentFaces2() as object[] ?? new object[0]).OfType<IFace2>())
        {
            if (!(face.GetSurface() is ISurface surface) || !surface.IsCylinder()) continue;
            var p = (double[])surface.CylinderParams;
            return new ThreadSite(2 * p[6] * Mm, hole: face.FaceInSurfaceSense());
        }
        return null;
    }

    /// <summary>InsertCosmeticThread3 with the edge selected (mark 0): the Hole Wizard's standard, its type for a hole or a shaft, the size, the other diameter, the end and depth, in metres.</summary>
    public object? CosmeticThread(CosmeticThreadSpec s)
    {
        int standard = s.Standard switch
        {
            HoleStandard.Iso => (int)swWzdHoleStandards_e.swStandardISO,
            HoleStandard.AnsiMetric => (int)swWzdHoleStandards_e.swStandardAnsiMetric,
            _ => NoStandard,
        };
        string type = s.Standard == null ? "" : s.Hole ? HoleThreadType : ShaftThreadType;
        var end = s.End switch
        {
            ThreadEnd.Through => swCosmeticThreadType_e.swApplyCosmeticThread_ThroughFeature,
            ThreadEnd.UpToNext => swCosmeticThreadType_e.swApplyCosmeticThread_UpToNext,
            _ => swCosmeticThreadType_e.swApplyCosmeticThread_Blind,
        };
        return MakeCurve(CurveFacts.CosmeticThreadType, () => Pick(s.Edge, append: false, mark: 0),
            () => Doc.FeatureManager.InsertCosmeticThread3(standard, type, SizeFor(s.Standard, s.Size), s.DiameterMm / Mm, (int)end, s.DepthMm / Mm, ""));
    }

    /// <summary>
    /// A size as the Hole Wizard spells it. Measured: ISO writes a coarse size without its pitch (M8, M10; "M8x1.25" made
    /// M8x1.0) and a fine one with a decimal pitch (M8x1.0); ANSI Metric writes every size with its pitch (M8x1.25; "M8"
    /// made M8x1.0). A size SOLIDWORKS does not know reads back as another, which the read-back check refuses.
    /// </summary>
    internal static string SizeFor(HoleStandard? standard, string? size)
    {
        var t = Core.MetricThreads.Find(size);
        if (standard == null || t == null) return size ?? "";
        string major = t.MajorMm.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        string pitch = t.PitchMm.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);
        return standard == HoleStandard.Iso && t.Coarse ? $"M{major}" : $"M{major}x{pitch}";
    }

    public CosmeticThreadFacts? ReadCosmeticThread(object feature)
    {
        if (!(feature is IFeature f) || !(f.GetDefinition() is ICosmeticThreadFeatureData d)) return null;
        HoleStandard? standard = d.Standard == (int)swWzdHoleStandards_e.swStandardISO ? HoleStandard.Iso
            : d.Standard == (int)swWzdHoleStandards_e.swStandardAnsiMetric ? HoleStandard.AnsiMetric
            : (HoleStandard?)null;
        var end = d.EndCondition == (int)swCosmeticThreadType_e.swApplyCosmeticThread_ThroughFeature ? ThreadEnd.Through
            : d.EndCondition == (int)swCosmeticThreadType_e.swApplyCosmeticThread_UpToNext ? ThreadEnd.UpToNext
            : ThreadEnd.Blind;
        return new CosmeticThreadFacts(standard, string.IsNullOrEmpty(d.Size) ? null : d.Size, end, d.BlindDepth * Mm, d.Diameter * Mm);
    }
}
