using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// A helix or flat spiral as its parameters define it (design 1135, Curves), in the part's space, mm: where it starts
/// and ends, and how long it is. Angles run counterclockwise about <see cref="Normal"/> from <see cref="Zero"/>
/// (clockwise when <see cref="Clockwise"/>); a helix rises along the normal (against it when <see cref="Reverse"/>).
/// Plan 11.C, Task 11 measured which way SOLIDWORKS 2027 starts and turns; CurveHelixOperation passes that in.
/// </summary>
public sealed class HelixShape
{
    public HelixShape(Point3 center, Vector3 normal, Vector3 zero, double radiusMm)
    {
        Center = center;
        Normal = SketchCurves.Unit(normal);
        Zero = SketchCurves.Unit(zero);
        RadiusMm = radiusMm;
    }

    public Point3 Center { get; }
    public Vector3 Normal { get; }

    /// <summary>The direction from the centre to where start angle 0 is, in the circle's plane.</summary>
    public Vector3 Zero { get; }

    public double RadiusMm { get; }
    public double PitchMm { get; set; }
    public double Revolutions { get; set; }

    /// <summary>The rise from start to end, mm; 0 for a spiral.</summary>
    public double HeightMm { get; set; }

    public double StartAngleDeg { get; set; }
    public bool Spiral { get; set; }
    public bool Clockwise { get; set; }
    public bool Reverse { get; set; }

    /// <summary>0 for no taper.</summary>
    public double TaperDeg { get; set; }

    public bool TaperOutward { get; set; }

    /// <summary>The radius a fraction <paramref name="t"/> (0 to 1) of the way along.</summary>
    public double RadiusAt(double t) => Spiral
        ? RadiusMm + PitchMm * Revolutions * t
        : RadiusMm + (TaperOutward ? 1 : -1) * HeightMm * t * Math.Tan(TaperDeg * Math.PI / 180);

    /// <summary>The point a fraction <paramref name="t"/> (0 to 1) of the way along.</summary>
    public Point3 At(double t)
    {
        double angle = StartAngleDeg * Math.PI / 180 + (Clockwise ? -1 : 1) * 2 * Math.PI * Revolutions * t;
        double rise = Spiral ? 0 : (Reverse ? -1 : 1) * HeightMm * t;
        double r = RadiusAt(t), c = Math.Cos(angle), s = Math.Sin(angle);
        var side = SketchCurves.Cross(Normal, Zero);
        return new Point3(
            Center.X + r * (c * Zero.X + s * side.X) + rise * Normal.X,
            Center.Y + r * (c * Zero.Y + s * side.Y) + rise * Normal.Y,
            Center.Z + r * (c * Zero.Z + s * side.Z) + rise * Normal.Z);
    }

    public Point3 Start => At(0);

    public Point3 End => At(1);

    /// <summary>revolutions × √((2πr)² + pitch²) for a helix without taper; null for a spiral or a tapered helix, whose ends are checked instead.</summary>
    public double? LengthMm => Spiral || TaperDeg != 0
        ? (double?)null
        : Revolutions * Math.Sqrt(Math.Pow(2 * Math.PI * RadiusMm, 2) + PitchMm * PitchMm);
}

/// <summary>Curves joined end to end: whether they make one chain, its free ends and its length (mm).</summary>
public sealed class CurveChain
{
    public bool Connected { get; set; }
    public Point3 Start { get; set; } = new Point3();
    public Point3 End { get; set; } = new Point3();
    public double LengthMm { get; set; }

    /// <summary>When not connected: how far the chain's open end is from the nearest loose end, mm.</summary>
    public double GapMm { get; set; }

    public bool Closed => Connected && SketchCurves.Distance(Start, End) <= CurveChains.JoinToleranceMm;
}

/// <summary>
/// The arithmetic of the composite, helix and through-points checks (design 1135, Curves), without SOLIDWORKS: curves
/// joined end to end, and points along a curve for the on-face and over-sketch checks.
/// </summary>
public static class CurveChains
{
    /// <summary>How close two ends must be to meet, mm.</summary>
    public const double JoinToleranceMm = 1e-6;

    /// <summary>
    /// Follows the curves end to end from a free end (any end when the chain is closed): each next curve is the unused
    /// one with an end where the chain has got to. Stops at the first gap, which it measures.
    /// </summary>
    public static CurveChain Join(IReadOnlyList<ModelCurve> curves, double toleranceMm = JoinToleranceMm)
    {
        var chain = new CurveChain { LengthMm = curves.Sum(c => c.LengthMm) };
        if (curves.Count == 0) return chain;
        bool Near(Point3 a, Point3 b) => SketchCurves.Distance(a, b) <= toleranceMm;
        bool Loose(int i, Point3 p) => !curves.Where((c, j) => j != i).Any(c => Near(c.Start, p) || Near(c.End, p));
        int first = 0;
        bool forward = true;
        for (int i = 0; i < curves.Count; i++)
        {
            if (Loose(i, curves[i].Start))
            {
                first = i;
                forward = true;
                break;
            }
            if (Loose(i, curves[i].End))
            {
                first = i;
                forward = false;
                break;
            }
        }
        var used = new bool[curves.Count];
        used[first] = true;
        chain.Start = forward ? curves[first].Start : curves[first].End;
        var at = forward ? curves[first].End : curves[first].Start;
        for (int n = 1; n < curves.Count; n++)
        {
            int next = -1;
            bool nextForward = true;
            for (int j = 0; j < curves.Count && next < 0; j++)
            {
                if (used[j]) continue;
                if (Near(curves[j].Start, at)) next = j;
                else if (Near(curves[j].End, at))
                {
                    next = j;
                    nextForward = false;
                }
            }
            if (next < 0)
            {
                chain.GapMm = Enumerable.Range(0, curves.Count).Where(j => !used[j])
                    .Min(j => Math.Min(SketchCurves.Distance(curves[j].Start, at), SketchCurves.Distance(curves[j].End, at)));
                chain.End = at;
                return chain;
            }
            used[next] = true;
            at = nextForward ? curves[next].End : curves[next].Start;
        }
        chain.End = at;
        chain.Connected = true;
        return chain;
    }

    /// <summary>Points along a curve, its ends included: n + 1 along a line, arc or circle, the curve's own samples otherwise.</summary>
    public static IReadOnlyList<Point3> Samples(ModelCurve c, int n = 16)
    {
        switch (c.Kind)
        {
            case CurveKind.Line:
                return Enumerable.Range(0, n + 1).Select(i => new Point3(
                    c.Start.X + (c.End.X - c.Start.X) * i / n,
                    c.Start.Y + (c.End.Y - c.Start.Y) * i / n,
                    c.Start.Z + (c.End.Z - c.Start.Z) * i / n)).ToList();
            case CurveKind.Arc:
            case CurveKind.Circle:
                return SketchCurves.ArcPoints(c, n);
            default:
                return c.Samples.Count > 0 ? c.Samples : new List<Point3> { c.Start, c.End };
        }
    }
}
