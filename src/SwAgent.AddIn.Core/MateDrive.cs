using System;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The drive check's arithmetic (design 1142, Mechanical mates): a component's transform moved by a slide or a turn, and
/// how far one moved or turned between two transforms, in the assembly's coordinates, mm and degrees. Pure: unit-tested.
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
        double sin = Dot(Cross(a, b), n), cos = Dot(a, b);
        return Math.Atan2(sin, cos) * 180 / Math.PI;
    }

    /// <summary>The transform moved by <paramref name="by"/>, mm.</summary>
    public static Transform Translated(Transform t, Vector3 by) => new Transform
    {
        Origin = new Point3(t.Origin.X + by.X, t.Origin.Y + by.Y, t.Origin.Z + by.Z),
        XAxis = t.XAxis, YAxis = t.YAxis, ZAxis = t.ZAxis,
    };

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

    static Vector3 Unit(Vector3 v)
    {
        double l = Math.Sqrt(Dot(v, v));
        if (!(l > 1e-12)) throw new SwAgentException(ErrorCode.InvalidArgument, "a drive direction or axis has no length");
        return new Vector3(v.X / l, v.Y / l, v.Z / l);
    }

    static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    static double Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
