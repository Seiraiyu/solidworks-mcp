using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The areas surfaces from sketches must have (design 1135, Surfaces; plan 11.D), from their profiles' curves in the
/// part's model space, mm and mm²: an extruded profile's length × its depth, Pappus' area for a revolved profile, and the
/// region a closed loop bounds; and whether curves close. No SOLIDWORKS: the operations read the curves through
/// ISwDocument.CurvesOf (whose line ends come from GetCurveParams3, as 11.C's live run found they must).
/// </summary>
public static class SurfaceAreas
{
    /// <summary>How close two ends must be to meet, and a point to an axis to count as on it, mm.</summary>
    public const double JoinToleranceMm = 1e-6;

    /// <summary>The curves' total length, mm.</summary>
    public static double Length(IEnumerable<ModelCurve> curves) => curves.Sum(c => c.LengthMm);

    /// <summary>An extruded surface's area: the profile's length × the depth, plus <paramref name="capsMm2"/> for its capped ends.</summary>
    public static double Extruded(double profileLengthMm, double depthMm, double capsMm2) => profileLengthMm * depthMm + capsMm2;

    /// <summary>The curves make closed loops: every end meets an even number of ends (its own included; a circle's two ends are one point).</summary>
    public static bool Closed(IReadOnlyList<ModelCurve> curves)
    {
        if (curves.Count == 0) return false;
        var ends = curves.SelectMany(c => new[] { c.Start, c.End }).ToList();
        return ends.All(p => ends.Count(q => SketchCurves.Distance(p, q) <= JoinToleranceMm) % 2 == 0);
    }

    /// <summary>
    /// The centroid of a line's, arc's or circle's length: a line's middle, a circle's centre, and an arc's centre moved
    /// r·sin(α)/α towards the arc's middle (α half the arc's angle); null for any other curve.
    /// </summary>
    public static Point3? Centroid(ModelCurve c)
    {
        switch (c.Kind)
        {
            case CurveKind.Line:
                return new Point3((c.Start.X + c.End.X) / 2, (c.Start.Y + c.End.Y) / 2, (c.Start.Z + c.End.Z) / 2);
            case CurveKind.Circle:
                return c.Center;
            case CurveKind.Arc:
                double half = c.LengthMm / c.RadiusMm / 2;
                var middle = SketchCurves.ArcPoints(c, 2)[1];
                double k = Math.Sin(half) / half;
                return new Point3(c.Center.X + (middle.X - c.Center.X) * k, c.Center.Y + (middle.Y - c.Center.Y) * k, c.Center.Z + (middle.Z - c.Center.Z) * k);
            default:
                return null;
        }
    }

    /// <summary>How far <paramref name="p"/> is from the line through <paramref name="axisPoint"/> along the unit <paramref name="unit"/>, mm.</summary>
    public static double DistanceToAxis(Point3 p, Point3 axisPoint, Vector3 unit)
    {
        var cross = SketchCurves.Cross(SketchCurves.Minus(p, axisPoint), unit);
        return Math.Sqrt(SketchCurves.Dot(cross, cross));
    }

    /// <summary>
    /// Pappus: the area a profile sweeps turning <paramref name="angleDeg"/> about the line through
    /// <paramref name="axisPoint"/> along <paramref name="axisDirection"/> is the angle (radians) × Σ each curve's length ×
    /// its centroid's distance from the axis. Null when a curve is not a line, arc or circle, or when points of the profile
    /// (17 along each curve) lie on both sides of the axis in the profile's plane (normal <paramref name="planeNormal"/>),
    /// where the theorem does not hold.
    /// </summary>
    public static double? Revolved(IReadOnlyList<ModelCurve> profile, Point3 axisPoint, Vector3 axisDirection, Vector3 planeNormal, double angleDeg)
    {
        var unit = SketchCurves.Unit(axisDirection);
        bool below = false, above = false;
        double sum = 0;
        foreach (var c in profile)
        {
            var centroid = Centroid(c);
            if (centroid == null) return null;
            foreach (var p in CurveChains.Samples(c))
            {
                double side = SketchCurves.Dot(SketchCurves.Cross(unit, SketchCurves.Minus(p, axisPoint)), planeNormal);
                if (side < -JoinToleranceMm) below = true;
                if (side > JoinToleranceMm) above = true;
            }
            sum += c.LengthMm * DistanceToAxis(centroid, axisPoint, unit);
        }
        if (below && above) return null;
        return angleDeg * Math.PI / 180 * sum;
    }

    /// <summary>
    /// The area one closed loop bounds: one circle's πr², or lines joined end to end around a plane (Newell's vector area,
    /// half the length of Σ pᵢ × pᵢ₊₁). Null for anything else: arcs and other curves, an open chain, or several loops.
    /// </summary>
    public static double? LoopArea(IReadOnlyList<ModelCurve> curves)
    {
        if (curves.Count == 1 && curves[0].Kind == CurveKind.Circle) return Math.PI * curves[0].RadiusMm * curves[0].RadiusMm;
        if (curves.Count < 3 || curves.Any(c => c.Kind != CurveKind.Line)) return null;
        bool Near(Point3 a, Point3 b) => SketchCurves.Distance(a, b) <= JoinToleranceMm;
        var unused = curves.Skip(1).ToList();
        var points = new List<Point3> { curves[0].Start };
        var at = curves[0].End;
        while (unused.Count > 0)
        {
            int next = unused.FindIndex(c => Near(c.Start, at) || Near(c.End, at));
            if (next < 0) return null;
            points.Add(at);
            at = Near(unused[next].Start, at) ? unused[next].End : unused[next].Start;
            unused.RemoveAt(next);
        }
        if (!Near(at, points[0])) return null;
        double x = 0, y = 0, z = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var q = points[(i + 1) % points.Count];
            x += p.Y * q.Z - p.Z * q.Y;
            y += p.Z * q.X - p.X * q.Z;
            z += p.X * q.Y - p.Y * q.X;
        }
        return Math.Sqrt(x * x + y * y + z * z) / 2;
    }
}
