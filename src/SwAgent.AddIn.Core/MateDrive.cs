using System;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The drive's arithmetic (design 1142, Mechanical mates; plan 12.B): how far a component turned about an axis or slid
/// along a direction between two transforms, a transform turned, and a coupling's size and sense compared with what the
/// mate asks, in the assembly's coordinates, mm and degrees. Pure: unit-tested.
/// </summary>
public static class MateDrive
{
    /// <summary>How far the origin moved along <paramref name="direction"/>, signed, mm.</summary>
    public static double SlideMm(Transform before, Transform after, Vector3 direction)
    {
        var d = Unit(direction);
        return (after.Origin.X - before.Origin.X) * d.X + (after.Origin.Y - before.Origin.Y) * d.Y + (after.Origin.Z - before.Origin.Z) * d.Z;
    }

    /// <summary>
    /// How far a component turned about <paramref name="axis"/>, signed by the right-hand rule, degrees in (-180, 180]: the
    /// turn of its x axis projected onto the plane normal to the axis, or of its z axis when its x axis lies along the axis.
    /// </summary>
    public static double TurnDeg(Transform before, Transform after, Vector3 axis)
    {
        var n = Unit(axis);
        bool useX = Math.Abs(Dot(before.XAxis, n)) < 0.9;
        var a = Flat(useX ? before.XAxis : before.ZAxis, n);
        var b = Flat(useX ? after.XAxis : after.ZAxis, n);
        return Math.Atan2(Dot(Cross(a, b), n), Dot(a, b)) * 180 / Math.PI;
    }

    /// <summary>The transform turned by <paramref name="deg"/> about the line through <paramref name="through"/> along <paramref name="axis"/> (right hand).</summary>
    public static Transform Turned(Transform t, Point3 through, Vector3 axis, double deg)
    {
        var n = Unit(axis);
        double r = deg * Math.PI / 180;
        var o = Rotate(new Vector3(t.Origin.X - through.X, t.Origin.Y - through.Y, t.Origin.Z - through.Z), n, r);
        return new Transform
        {
            Origin = new Point3(through.X + o.X, through.Y + o.Y, through.Z + o.Z),
            XAxis = Rotate(t.XAxis, n, r), YAxis = Rotate(t.YAxis, n, r), ZAxis = Rotate(t.ZAxis, n, r),
        };
    }

    /// <summary>A driven turn against what the mate asks, by size (the sense is <see cref="Sense"/>'s), to 0.01 degrees.</summary>
    public static MateMeasurement Turn(string condition, double expectedDeg, double measuredDeg) => new MateMeasurement
    {
        Condition = condition, Expected = Math.Abs(expectedDeg), Measured = Math.Abs(measuredDeg), Tolerance = MateGeometry.AngleToleranceDeg,
    };

    /// <summary>A driven slide against what the mate asks, by size, to 0.001 mm.</summary>
    public static MateMeasurement Slide(string condition, double expectedMm, double measuredMm) => new MateMeasurement
    {
        Condition = condition, Expected = Math.Abs(expectedMm), Measured = Math.Abs(measuredMm), Tolerance = MateGeometry.DistanceToleranceMm,
    };

    /// <summary>1 when two steps' couplings (driven over driver) have the same sign, as one mate's must; otherwise -1 or 0.</summary>
    public static MateMeasurement Sense(string condition, double firstRatio, double secondRatio) => new MateMeasurement
    {
        Condition = condition, Expected = 1, Measured = Math.Sign(firstRatio) * Math.Sign(secondRatio), Tolerance = 0,
    };

    /// <summary>Rodrigues' rotation of <paramref name="v"/> about unit <paramref name="n"/> by <paramref name="r"/> radians.</summary>
    static Vector3 Rotate(Vector3 v, Vector3 n, double r)
    {
        double c = Math.Cos(r), s = Math.Sin(r), k = Dot(n, v) * (1 - c);
        var x = Cross(n, v);
        return new Vector3(v.X * c + x.X * s + n.X * k, v.Y * c + x.Y * s + n.Y * k, v.Z * c + x.Z * s + n.Z * k);
    }

    static Vector3 Flat(Vector3 v, Vector3 n)
    {
        double d = Dot(v, n);
        return Unit(new Vector3(v.X - d * n.X, v.Y - d * n.Y, v.Z - d * n.Z));
    }

    internal static Vector3 Unit(Vector3 v)
    {
        double l = Math.Sqrt(Dot(v, v));
        if (!(l > 1e-12)) throw new SwAgentException(ErrorCode.InvalidArgument, "a drive direction or axis has no length");
        return new Vector3(v.X / l, v.Y / l, v.Z / l);
    }

    static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    internal static double Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
