using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>How a member's end meets: free (nothing there), mitred or butted against another member at a corner.</summary>
public enum MemberEndKind
{
    Free,
    Miter,
    Butt,
}

/// <summary>One end of a member's segment, and the angle between its segment and the other at a corner (degrees).</summary>
public sealed class MemberEnd
{
    public static readonly MemberEnd Free = new MemberEnd(MemberEndKind.Free, 0);

    public MemberEnd(MemberEndKind kind, double cornerDeg)
    {
        Kind = kind;
        CornerDeg = cornerDeg;
    }

    public MemberEndKind Kind { get; }
    public double CornerDeg { get; }
}

/// <summary>
/// A structural member's length and volume (design 1135, Weldments; plan 11.F). A member is a prism of its profile, cut
/// by planes at its ends, so its volume is the profile's area × the length of its centroid's path, which lies between
/// its shortest and longest straight edges along it: exact where those are the same (free and butt ends). A round
/// profile has no straight edge along it and a centroid on its path; its length is the segment's, changed by the corner
/// treatment at each end (<see cref="Centred"/>).
/// </summary>
public static class MemberLength
{
    /// <summary>A member's volume to its area × length, relative: the data file gives areas to 1e-9 m² (2e-6 of 534.796 mm²).</summary>
    public const double Relative = 1e-4;

    /// <summary>The shortest and longest straight edges parallel to <paramref name="direction"/>; null when none is.</summary>
    public static (double Shortest, double Longest)? AlongEdges(Vector3 direction, IEnumerable<ModelCurve> edges)
    {
        var lengths = edges.Where(e => e.Kind == CurveKind.Line && e.LengthMm > 0 && SketchCurves.Parallel(direction, SketchCurves.Minus(e.End, e.Start)))
            .Select(e => e.LengthMm).ToList();
        if (lengths.Count == 0) return null;
        return (lengths.Min(), lengths.Max());
    }

    /// <summary>Whether <paramref name="volumeMm3"/> lies between area × shortest and area × longest, to <paramref name="relative"/>.</summary>
    public static bool Within(double volumeMm3, double areaMm2, double shortest, double longest, double relative = Relative) =>
        volumeMm3 >= areaMm2 * shortest * (1 - relative) && volumeMm3 <= areaMm2 * longest * (1 + relative);

    /// <summary>The angle at a corner between two segments, each given by its direction away from the corner, degrees.</summary>
    public static double CornerDeg(Vector3 awayA, Vector3 awayB)
    {
        double cos = SketchCurves.Dot(SketchCurves.Unit(awayA), SketchCurves.Unit(awayB));
        return Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
    }

    /// <summary>How much a mitred end is shorter with a gap: half the gap over sin(corner / 2), along the member.</summary>
    public static double MiterShortening(double gapMm, double cornerDeg) => gapMm == 0 ? 0 : gapMm / 2 / Math.Sin(cornerDeg * Math.PI / 360);

    /// <summary>
    /// The lengths a member of a profile centred on its path can have, ascending: its segment's, changed at each end by
    /// nothing (free), less the gap's share (miter), or plus half the profile's width or height (it runs through) or less
    /// that and the gap (it stops at the other member): SOLIDWORKS picks which member of a butt runs through.
    /// </summary>
    public static IReadOnlyList<double> Centred(double segmentMm, MemberEnd start, MemberEnd end, IReadOnlyList<double> halfExtentsMm, double gapMm)
    {
        var all = Deltas(start, halfExtentsMm, gapMm).SelectMany(a => Deltas(end, halfExtentsMm, gapMm).Select(b => segmentMm + a + b)).OrderBy(x => x).ToList();
        var distinct = new List<double>();
        foreach (double x in all)
        {
            if (distinct.Count == 0 || Math.Abs(distinct[distinct.Count - 1] - x) > 1e-9) distinct.Add(x);
        }
        return distinct;
    }

    static IEnumerable<double> Deltas(MemberEnd e, IReadOnlyList<double> halves, double gapMm) => e.Kind switch
    {
        MemberEndKind.Free => new[] { 0.0 },
        MemberEndKind.Miter => new[] { -MiterShortening(gapMm, e.CornerDeg) },
        _ => halves.SelectMany(h => new[] { h, -h - gapMm }),
    };
}

/// <summary>
/// A closed planar loop of lines, arcs and circles (an end face's outer edges, plan 11.F): its area by Green's theorem
/// (half the length of the loop's vector area, Σ ½ p × q for a line and ½ (c × (e − s) + r²θ n) for an arc turning θ
/// about n), and the area of its inward offset.
/// </summary>
public static class Outline
{
    const double JoinMm = 1e-6;

    /// <summary>The area the loop bounds; null when its curves do not join end to end into one closed loop, or one is not a line, arc or circle.</summary>
    public static double? Area(IReadOnlyList<ModelCurve> loop)
    {
        var v = VectorArea(loop);
        return v == null ? (double?)null : Math.Sqrt(SketchCurves.Dot(v, v));
    }

    public static double Perimeter(IReadOnlyList<ModelCurve> loop) => loop.Sum(c => c.LengthMm);

    /// <summary>The middle of the loop's ends: an end cap's centre to match it to its face.</summary>
    public static Point3 Centre(IReadOnlyList<ModelCurve> loop)
    {
        var points = loop.SelectMany(c => new[] { c.Kind == CurveKind.Circle ? c.Center : c.Start, c.Kind == CurveKind.Circle ? c.Center : c.End }).ToList();
        return new Point3(points.Average(p => p.X), points.Average(p => p.Y), points.Average(p => p.Z));
    }

    /// <summary>
    /// The area of the loop offset inward by <paramref name="insetMm"/>: a circle's (r − d)²π; a convex loop whose corners
    /// are all tangent arcs of radius at least d, A − P·d + π·d²; a convex polygon, A − P·d + d²·Σ tan(turn / 2). Null
    /// for anything else (concave, sharp corners beside arcs, arcs tighter than the inset).
    /// </summary>
    public static double? Inset(IReadOnlyList<ModelCurve> loop, double insetMm)
    {
        var chain = Chain(loop);
        var v = VectorArea(loop);
        if (chain == null || v == null) return null;
        double area = Math.Sqrt(SketchCurves.Dot(v, v));
        double d = insetMm;
        if (d == 0) return area;
        if (chain.Count == 1 && chain[0].Curve.Kind == CurveKind.Circle)
        {
            double r = chain[0].Curve.RadiusMm;
            return r >= d ? Math.PI * (r - d) * (r - d) : (double?)null;
        }
        var n = SketchCurves.Unit(v);
        bool arcs = chain.Any(c => c.Curve.Kind == CurveKind.Arc);
        double sharp = 0;
        for (int i = 0; i < chain.Count; i++)
        {
            var (c, reversed) = chain[i];
            if (c.Kind == CurveKind.Arc)
            {
                bool left = SketchCurves.Dot(c.Axis, n) * (reversed ? -1 : 1) > 0;
                if (!left || c.RadiusMm < d) return null;
            }
            var next = chain[(i + 1) % chain.Count];
            var tOut = Tangent(c, reversed, atEnd: true);
            var tIn = Tangent(next.Curve, next.Reversed, atEnd: false);
            double turn = Math.Atan2(SketchCurves.Dot(SketchCurves.Cross(tOut, tIn), n), SketchCurves.Dot(tOut, tIn));
            if (turn < -1e-9) return null;
            if (turn > 1e-9)
            {
                if (arcs) return null;
                sharp += Math.Tan(turn / 2);
            }
        }
        double p = Perimeter(loop);
        return arcs ? area - p * d + Math.PI * d * d : area - p * d + d * d * sharp;
    }

    /// <summary>
    /// The loop with its corner arcs made square: the polygon its lines make, each extended to meet the next, as
    /// SOLIDWORKS 2027 caps a member's end (plan 11.F, Task 13: an ISO 40 x 40 x 4 tube's end, its outer corners rounded,
    /// capped 5 mm thick was 40 × 40 × 5 = 8000 mm³, run 20261202-150754-372). Null for a loop that does not close, a
    /// circle, or one whose lines do not meet (two parallel lines with an arc between).
    /// </summary>
    public static IReadOnlyList<ModelCurve>? Squared(IReadOnlyList<ModelCurve> loop)
    {
        var chain = Chain(loop);
        if (chain == null || chain.Any(c => c.Curve.Kind == CurveKind.Circle)) return null;
        var lines = chain.Where(c => c.Curve.Kind == CurveKind.Line)
            .Select(c => c.Reversed ? (Start: c.Curve.End, End: c.Curve.Start) : (Start: c.Curve.Start, End: c.Curve.End)).ToList();
        if (lines.Count < 3) return null;
        // Collinear neighbours are one side.
        var sides = new List<(Point3 Start, Point3 End)>();
        foreach (var l in lines)
        {
            if (sides.Count > 0 && Collinear(sides[sides.Count - 1], l)) sides[sides.Count - 1] = (sides[sides.Count - 1].Start, l.End);
            else sides.Add(l);
        }
        if (sides.Count > 1 && Collinear(sides[sides.Count - 1], sides[0]))
        {
            sides[0] = (sides[sides.Count - 1].Start, sides[0].End);
            sides.RemoveAt(sides.Count - 1);
        }
        if (sides.Count < 3) return null;
        var corners = new List<Point3>();
        for (int i = 0; i < sides.Count; i++)
        {
            var corner = Meet(sides[(i + sides.Count - 1) % sides.Count], sides[i]);
            if (corner == null) return null;
            corners.Add(corner);
        }
        return corners.Select((p, i) => ModelCurve.Line(p, corners[(i + 1) % corners.Count])).ToList();
    }

    static bool Collinear((Point3 Start, Point3 End) a, (Point3 Start, Point3 End) b)
    {
        var da = SketchCurves.Minus(a.End, a.Start);
        return SketchCurves.Parallel(da, SketchCurves.Minus(b.End, b.Start)) && SketchCurves.Distance(a.End, b.Start) <= JoinMm;
    }

    /// <summary>Where the lines through two sides meet (they are coplanar); null when they are parallel.</summary>
    static Point3? Meet((Point3 Start, Point3 End) a, (Point3 Start, Point3 End) b)
    {
        var d1 = SketchCurves.Minus(a.End, a.Start);
        var d2 = SketchCurves.Minus(b.End, b.Start);
        var n = SketchCurves.Cross(d1, d2);
        double nn = SketchCurves.Dot(n, n);
        if (nn < 1e-18 * SketchCurves.Dot(d1, d1) * SketchCurves.Dot(d2, d2)) return null;
        double t = SketchCurves.Dot(SketchCurves.Cross(SketchCurves.Minus(b.Start, a.Start), d2), n) / nn;
        return SketchCurves.Plus(a.Start, d1, t);
    }

    /// <summary>The curves in order around the loop, each with whether it runs from its end to its start; null when they do not close one loop.</summary>
    static List<(ModelCurve Curve, bool Reversed)>? Chain(IReadOnlyList<ModelCurve> loop)
    {
        if (loop.Count == 0 || loop.Any(c => c.Kind == CurveKind.Other)) return null;
        if (loop.Count == 1) return loop[0].Kind == CurveKind.Circle ? new List<(ModelCurve, bool)> { (loop[0], false) } : null;
        if (loop.Any(c => c.Kind == CurveKind.Circle)) return null;
        bool Near(Point3 a, Point3 b) => SketchCurves.Distance(a, b) <= JoinMm;
        var chain = new List<(ModelCurve, bool)> { (loop[0], false) };
        var unused = loop.Skip(1).ToList();
        var at = loop[0].End;
        while (unused.Count > 0)
        {
            int next = unused.FindIndex(c => Near(c.Start, at) || Near(c.End, at));
            if (next < 0) return null;
            bool reversed = !Near(unused[next].Start, at);
            chain.Add((unused[next], reversed));
            at = reversed ? unused[next].Start : unused[next].End;
            unused.RemoveAt(next);
        }
        return Near(at, loop[0].Start) ? chain : null;
    }

    static Vector3? VectorArea(IReadOnlyList<ModelCurve> loop)
    {
        var chain = Chain(loop);
        if (chain == null) return null;
        double x = 0, y = 0, z = 0;
        foreach (var (c, reversed) in chain)
        {
            Vector3 part;
            if (c.Kind == CurveKind.Line)
            {
                part = SketchCurves.Cross(V(c.Start), V(c.End));
            }
            else
            {
                double theta = c.Kind == CurveKind.Circle ? 2 * Math.PI : SketchCurves.Sweep(c.Center, c.Axis, c.Start, c.End);
                var chord = c.Kind == CurveKind.Circle ? new Vector3(0, 0, 0) : SketchCurves.Minus(c.End, c.Start);
                var centre = SketchCurves.Cross(V(c.Center), chord);
                double r2 = c.RadiusMm * c.RadiusMm * theta;
                var axis = SketchCurves.Unit(c.Axis);
                part = new Vector3(centre.X + r2 * axis.X, centre.Y + r2 * axis.Y, centre.Z + r2 * axis.Z);
            }
            double s = reversed ? -0.5 : 0.5;
            x += s * part.X;
            y += s * part.Y;
            z += s * part.Z;
        }
        return new Vector3(x, y, z);
    }

    /// <summary>The unit direction the loop runs at the curve's end (<paramref name="atEnd"/>) or start, as it is traversed.</summary>
    static Vector3 Tangent(ModelCurve c, bool reversed, bool atEnd)
    {
        bool atOwnEnd = atEnd != reversed;
        Vector3 t;
        if (c.Kind == CurveKind.Line)
        {
            t = SketchCurves.Minus(c.End, c.Start);
        }
        else
        {
            var p = atOwnEnd ? c.End : c.Start;
            t = SketchCurves.Cross(c.Axis, SketchCurves.Minus(p, c.Center));
        }
        t = SketchCurves.Unit(t);
        return reversed ? new Vector3(-t.X, -t.Y, -t.Z) : t;
    }

    static Vector3 V(Point3 p) => new Vector3(p.X, p.Y, p.Z);
}

/// <summary>A gusset's profile area (plan 11.F), mm², between two faces at <c>angleDeg</c>.</summary>
public static class Gussets
{
    /// <summary>
    /// A triangle of legs d1 and d2 along faces at α: d1 × d2 × sin α / 2. SOLIDWORKS 2027 makes only triangular,
    /// unchamfered gussets through its API (Task 13; issue #89): 30 and 30 mm at 90°, 5 mm thick, was 2250 mm³ exactly.
    /// </summary>
    public static double Area(double d1, double d2, double angleDeg) => d1 * d2 * Math.Sin(angleDeg * Math.PI / 180) / 2;

    /// <summary>The angle between two planar faces meeting at an edge, from their outward normals: 180° less the angle between the normals.</summary>
    public static double FaceAngleDeg(Vector3 normal1, Vector3 normal2)
    {
        double cos = SketchCurves.Dot(SketchCurves.Unit(normal1), SketchCurves.Unit(normal2));
        return 180 - Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
    }
}
