using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

public enum CurveKind
{
    Line,
    Arc,
    Circle,
    Other,
}

/// <summary>
/// A curve in the part's model space, mm: an edge, one edge of a face's outer loop, or a sketch segment, as a convert
/// or offset takes it (design 1135, Convert and offset entities). An arc runs counterclockwise from Start to End seen
/// from the tip of its Axis.
/// </summary>
public sealed class ModelCurve
{
    public CurveKind Kind { get; set; }
    public Point3 Start { get; set; } = new Point3();
    public Point3 End { get; set; } = new Point3();
    public Point3 Center { get; set; } = new Point3();
    public Vector3 Axis { get; set; } = new Vector3(0, 0, 1);
    public double RadiusMm { get; set; }
    public double LengthMm { get; set; }

    /// <summary>Points along a curve that is not a line, arc or circle, in order, its ends included.</summary>
    public List<Point3> Samples { get; } = new List<Point3>();

    public static ModelCurve Line(Point3 start, Point3 end) =>
        new ModelCurve { Kind = CurveKind.Line, Start = start, End = end, LengthMm = SketchCurves.Distance(start, end) };

    public static ModelCurve Circle(Point3 center, Vector3 axis, double radiusMm)
    {
        var n = SketchCurves.Unit(axis);
        var u = SketchCurves.Perpendicular(n);
        var start = SketchCurves.Plus(center, u, radiusMm);
        return new ModelCurve { Kind = CurveKind.Circle, Center = center, Axis = n, RadiusMm = radiusMm, Start = start, End = start, LengthMm = 2 * Math.PI * radiusMm };
    }

    public static ModelCurve Arc(Point3 center, Vector3 axis, Point3 start, Point3 end)
    {
        var n = SketchCurves.Unit(axis);
        double r = SketchCurves.Distance(center, start);
        return new ModelCurve { Kind = CurveKind.Arc, Center = center, Axis = n, RadiusMm = r, Start = start, End = end, LengthMm = r * SketchCurves.Sweep(center, n, start, end) };
    }
}

/// <summary>A 2D sketch's plane in the part: its origin and axes, as SketchContents reads them.</summary>
public sealed class SketchFrame
{
    public SketchFrame(Point3 origin, Vector3 xAxis, Vector3 yAxis, Vector3 normal)
    {
        Origin = origin;
        XAxis = xAxis;
        YAxis = yAxis;
        Normal = normal;
    }

    public Point3 Origin { get; }
    public Vector3 XAxis { get; }
    public Vector3 YAxis { get; }
    public Vector3 Normal { get; }

    /// <summary>The point's shadow on the plane, in the sketch's coordinates.</summary>
    public Point2 ToSketch(Point3 p)
    {
        double dx = p.X - Origin.X, dy = p.Y - Origin.Y, dz = p.Z - Origin.Z;
        return new Point2(dx * XAxis.X + dy * XAxis.Y + dz * XAxis.Z, dx * YAxis.X + dy * YAxis.Y + dz * YAxis.Z);
    }

    /// <summary>How far the point is above the plane, along its normal.</summary>
    public double Height(Point3 p) => (p.X - Origin.X) * Normal.X + (p.Y - Origin.Y) * Normal.Y + (p.Z - Origin.Z) * Normal.Z;
}

public enum Curve2Kind
{
    Line,
    Arc,
    Circle,
    Polyline,
}

/// <summary>A piece of an offset's source chain in the sketch's own coordinates, mm.</summary>
public sealed class SketchCurve2
{
    public Curve2Kind Kind { get; set; }
    public Point2 Start { get; set; } = new Point2();
    public Point2 End { get; set; } = new Point2();
    public Point2 Center { get; set; } = new Point2();
    public double RadiusMm { get; set; }
    public bool Counterclockwise { get; set; } = true;
    public List<Point2> Points { get; } = new List<Point2>();
}

/// <summary>
/// The arithmetic of the convert and offset checks (design 1135, Convert and offset entities), without SOLIDWORKS: how
/// long a curve's shadow on a sketch plane is, and how far a point in the sketch is from a chain of curves.
/// </summary>
public static class SketchCurves
{
    /// <summary>Simpson intervals for an arc seen at an angle: the error is below 1e-12 of its length.</summary>
    const int Steps = 2000;

    /// <summary>
    /// The length of the curve's shadow on the plane (its own length when <paramref name="frame"/> is null, for a 3D
    /// sketch), and whether that is exact: lines, arcs and circles are; any other curve not parallel to the plane is
    /// measured along its samples.
    /// </summary>
    public static (double LengthMm, bool Exact) ProjectedLength(ModelCurve c, SketchFrame? frame)
    {
        if (frame == null) return (c.LengthMm, true);
        switch (c.Kind)
        {
            case CurveKind.Line:
                return (Distance(frame.ToSketch(c.Start), frame.ToSketch(c.End)), true);
            case CurveKind.Arc:
            case CurveKind.Circle:
                return Parallel(c.Axis, frame.Normal) ? (c.LengthMm, true) : (Integrate(c, frame), true);
            default:
                if (c.Samples.Count > 1 && c.Samples.All(p => Math.Abs(frame.Height(p) - frame.Height(c.Samples[0])) < 1e-9)) return (c.LengthMm, true);
                return (PolylineLength(c.Samples.Select(frame.ToSketch).ToList()), false);
        }
    }

    /// <summary>The curve in the sketch: lines as lines, arcs and circles parallel to the plane as arcs and circles, anything else as its sampled shadow.</summary>
    public static IReadOnlyList<SketchCurve2> InSketch(ModelCurve c, SketchFrame frame)
    {
        switch (c.Kind)
        {
            case CurveKind.Line:
                return new[] { new SketchCurve2 { Kind = Curve2Kind.Line, Start = frame.ToSketch(c.Start), End = frame.ToSketch(c.End) } };
            case CurveKind.Circle when Parallel(c.Axis, frame.Normal):
                return new[] { new SketchCurve2 { Kind = Curve2Kind.Circle, Center = frame.ToSketch(c.Center), RadiusMm = c.RadiusMm } };
            case CurveKind.Arc when Parallel(c.Axis, frame.Normal):
                return new[]
                {
                    new SketchCurve2
                    {
                        Kind = Curve2Kind.Arc, Center = frame.ToSketch(c.Center), RadiusMm = c.RadiusMm, Start = frame.ToSketch(c.Start), End = frame.ToSketch(c.End),
                        Counterclockwise = Dot(c.Axis, frame.Normal) > 0,
                    },
                };
            default:
            {
                var poly = new SketchCurve2 { Kind = Curve2Kind.Polyline };
                var points = c.Kind == CurveKind.Arc || c.Kind == CurveKind.Circle ? ArcPoints(c, 256) : c.Samples;
                poly.Points.AddRange(points.Select(frame.ToSketch));
                return new[] { poly };
            }
        }
    }

    /// <summary>True when no piece of the chain is a sampled polyline.</summary>
    public static bool Exact(IEnumerable<SketchCurve2> chain) => chain.All(c => c.Kind != Curve2Kind.Polyline);

    /// <summary>How far the point is from the nearest piece of the chain, mm.</summary>
    public static double Distance(Point2 p, IEnumerable<SketchCurve2> chain) => chain.Min(c => Distance(p, c));

    public static double Distance(Point2 p, SketchCurve2 c)
    {
        switch (c.Kind)
        {
            case Curve2Kind.Line:
                return SegmentDistance(p, c.Start, c.End);
            case Curve2Kind.Circle:
                return Math.Abs(Distance(p, c.Center) - c.RadiusMm);
            case Curve2Kind.Arc:
                return OnArc(p, c) ? Math.Abs(Distance(p, c.Center) - c.RadiusMm) : Math.Min(Distance(p, c.Start), Distance(p, c.End));
            default:
                double best = double.MaxValue;
                for (int i = 1; i < c.Points.Count; i++) best = Math.Min(best, SegmentDistance(p, c.Points[i - 1], c.Points[i]));
                return c.Points.Count == 1 ? Distance(p, c.Points[0]) : best;
        }
    }

    /// <summary>Points along an arc or circle, from its start counterclockwise about its axis, its ends included.</summary>
    public static IReadOnlyList<Point3> ArcPoints(ModelCurve c, int n)
    {
        double sweep = c.Kind == CurveKind.Circle ? 2 * Math.PI : c.LengthMm / c.RadiusMm;
        var (u, v) = Basis(c);
        return Enumerable.Range(0, n + 1).Select(i =>
        {
            double t = sweep * i / n;
            return new Point3(
                c.Center.X + c.RadiusMm * (Math.Cos(t) * u.X + Math.Sin(t) * v.X),
                c.Center.Y + c.RadiusMm * (Math.Cos(t) * u.Y + Math.Sin(t) * v.Y),
                c.Center.Z + c.RadiusMm * (Math.Cos(t) * u.Z + Math.Sin(t) * v.Z));
        }).ToList();
    }

    /// <summary>The angle from start to end turning counterclockwise about the axis, in (0, 2π].</summary>
    public static double Sweep(Point3 center, Vector3 axis, Point3 start, Point3 end)
    {
        var u = Unit(Minus(start, center));
        var v = Cross(Unit(axis), u);
        var e = Minus(end, center);
        double angle = Math.Atan2(Dot(e, v), Dot(e, u));
        if (angle <= 1e-12) angle += 2 * Math.PI;
        return angle;
    }

    /// <summary>The length of an arc's or circle's shadow on a plane it is not parallel to: Simpson's rule over its angle.</summary>
    static double Integrate(ModelCurve c, SketchFrame frame)
    {
        double sweep = c.Kind == CurveKind.Circle ? 2 * Math.PI : c.LengthMm / c.RadiusMm;
        var (u, v) = Basis(c);
        double ux = Dot(u, frame.XAxis), uy = Dot(u, frame.YAxis), vx = Dot(v, frame.XAxis), vy = Dot(v, frame.YAxis);
        double Speed(double t)
        {
            double x = -Math.Sin(t) * ux + Math.Cos(t) * vx, y = -Math.Sin(t) * uy + Math.Cos(t) * vy;
            return c.RadiusMm * Math.Sqrt(x * x + y * y);
        }
        double h = sweep / Steps, sum = Speed(0) + Speed(sweep);
        for (int i = 1; i < Steps; i++) sum += (i % 2 == 1 ? 4 : 2) * Speed(i * h);
        return sum * h / 3;
    }

    static (Vector3 U, Vector3 V) Basis(ModelCurve c)
    {
        var n = Unit(c.Axis);
        var u = Unit(Minus(c.Start, c.Center));
        return (u, Cross(n, u));
    }

    static bool OnArc(Point2 p, SketchCurve2 c)
    {
        double a0 = Math.Atan2(c.Start.Y - c.Center.Y, c.Start.X - c.Center.X);
        double a1 = Math.Atan2(c.End.Y - c.Center.Y, c.End.X - c.Center.X);
        double ap = Math.Atan2(p.Y - c.Center.Y, p.X - c.Center.X);
        double sweep = c.Counterclockwise ? Turn(a1 - a0) : Turn(a0 - a1);
        double at = c.Counterclockwise ? Turn(ap - a0) : Turn(a0 - ap);
        return at <= sweep;
    }

    static double Turn(double angle)
    {
        double a = angle % (2 * Math.PI);
        return a < 0 ? a + 2 * Math.PI : a;
    }

    static double SegmentDistance(Point2 p, Point2 a, Point2 b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        double t = len2 == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2));
        return Distance(p, new Point2(a.X + t * dx, a.Y + t * dy));
    }

    static double PolylineLength(IReadOnlyList<Point2> points)
    {
        double sum = 0;
        for (int i = 1; i < points.Count; i++) sum += Distance(points[i - 1], points[i]);
        return sum;
    }

    public static bool Parallel(Vector3 a, Vector3 b) => Math.Abs(Dot(Unit(a), Unit(b))) > 1 - 1e-9;

    public static double Distance(Point2 a, Point2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    public static double Distance(Point3 a, Point3 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    public static double Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    public static Vector3 Minus(Point3 a, Point3 b) => new Vector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Point3 Plus(Point3 p, Vector3 v, double times) => new Point3(p.X + v.X * times, p.Y + v.Y * times, p.Z + v.Z * times);

    public static Vector3 Unit(Vector3 v)
    {
        double length = Math.Sqrt(Dot(v, v));
        return length == 0 ? v : new Vector3(v.X / length, v.Y / length, v.Z / length);
    }

    /// <summary>A unit vector perpendicular to <paramref name="n"/>.</summary>
    public static Vector3 Perpendicular(Vector3 n) => Unit(Math.Abs(n.X) < 0.9 ? Cross(n, new Vector3(1, 0, 0)) : Cross(n, new Vector3(0, 1, 0)));
}
