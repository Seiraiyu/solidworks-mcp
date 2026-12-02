using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>A body as the body checks compare it: its kind, its size (volume for a solid, area for a surface) and its centre, mm.</summary>
public sealed class BodySignature
{
    public BodySignature(BodyKind kind, double size, Point3 centroid)
    {
        Kind = kind;
        Size = size;
        Centroid = centroid;
    }

    public BodyKind Kind { get; }
    public double Size { get; }
    public Point3 Centroid { get; }
}

/// <summary>The arithmetic of the body checks (design 1135, Bodies), with no SOLIDWORKS: volumes, bounds, centres moved.</summary>
public static class BodyChecks
{
    /// <summary>Two volumes (or areas) are the same within this, relative.</summary>
    public const double Relative = 1e-6;

    /// <summary>Two centres are the same within this, mm.</summary>
    public const double PositionMm = 1e-4;

    public static bool SameVolume(double expected, double measured, double relative = Relative) =>
        Math.Abs(expected - measured) <= relative * Math.Max(Math.Abs(expected), Math.Abs(measured)) + 1e-12;

    public static bool SamePoint(Point3 a, Point3 b, double toleranceMm = PositionMm) =>
        Math.Abs(a.X - b.X) <= toleranceMm && Math.Abs(a.Y - b.Y) <= toleranceMm && Math.Abs(a.Z - b.Z) <= toleranceMm;

    /// <summary>
    /// Null when <paramref name="measured"/> is a volume <paramref name="op"/> can give from a main body of
    /// <paramref name="main"/> and tools of <paramref name="tools"/> mm³; otherwise why not. Add lies between the largest
    /// body and the sum, subtract above 0 and at most main, common above 0 and at most the smallest.
    /// </summary>
    public static string? CombineBounds(BodyBoolean op, double main, IReadOnlyList<double> tools, double measured)
    {
        var all = new[] { main }.Concat(tools).ToList();
        double slack = Relative * Math.Max(all.Sum(), 1);
        switch (op)
        {
            case BodyBoolean.Add:
                if (measured < all.Max() - slack) return FormattableString.Invariant($"{measured:0.###} mm³ is less than the largest body, {all.Max():0.###} mm³");
                if (measured > all.Sum() + slack) return FormattableString.Invariant($"{measured:0.###} mm³ is more than the bodies' sum, {all.Sum():0.###} mm³");
                return null;
            case BodyBoolean.Subtract:
                if (measured <= slack) return "nothing is left of main";
                if (measured > main + slack) return FormattableString.Invariant($"{measured:0.###} mm³ is more than main, {main:0.###} mm³");
                return null;
            default:
                if (measured <= slack) return "the bodies share nothing";
                if (measured > all.Min() + slack) return FormattableString.Invariant($"{measured:0.###} mm³ is more than the smallest body, {all.Min():0.###} mm³");
                return null;
        }
    }

    /// <summary>Where <paramref name="p"/> goes under a translation (mm) or a right-handed rotation about an axis of the part through a point (the origin by default).</summary>
    public static Point3 Moved(Point3 p, Vector3? translateMm, BodyRotation? rotate)
    {
        if (translateMm != null) return new Point3(p.X + translateMm.X, p.Y + translateMm.Y, p.Z + translateMm.Z);
        if (rotate == null) return new Point3(p.X, p.Y, p.Z);
        var o = rotate.Point ?? new Point3(0, 0, 0);
        double a = rotate.AngleDeg * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        double x = p.X - o.X, y = p.Y - o.Y, z = p.Z - o.Z;
        return rotate.Axis switch
        {
            BodyAxis.X => new Point3(o.X + x, o.Y + y * cos - z * sin, o.Z + y * sin + z * cos),
            BodyAxis.Y => new Point3(o.X + x * cos + z * sin, o.Y + y, o.Z - x * sin + z * cos),
            _ => new Point3(o.X + x * cos - y * sin, o.Y + x * sin + y * cos, o.Z + z),
        };
    }

    /// <summary>
    /// Pairs each expected body with one actual body of its kind, size (within <see cref="Relative"/>) and centre (within
    /// <see cref="PositionMm"/>), each used once. The indexes of the expected bodies with no match, and of the actual ones left over.
    /// </summary>
    public static (List<int> Missing, List<int> Extra) Match(IReadOnlyList<BodySignature> expected, IReadOnlyList<BodySignature> actual)
    {
        var free = Enumerable.Range(0, actual.Count).ToList();
        var missing = new List<int>();
        for (int i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            int found = IndexWhere(free, j => actual[j].Kind == e.Kind && SameVolume(e.Size, actual[j].Size) && SamePoint(e.Centroid, actual[j].Centroid));
            if (found < 0) missing.Add(i);
            else free.Remove(found);
        }
        return (missing, free);
    }

    /// <summary>The first index in <paramref name="list"/> that <paramref name="match"/> accepts, or -1.</summary>
    static int IndexWhere(List<int> list, Func<int, bool> match)
    {
        foreach (int i in list)
        {
            if (match(i)) return i;
        }
        return -1;
    }
}
