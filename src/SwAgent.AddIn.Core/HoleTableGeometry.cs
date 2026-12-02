using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>A hole as a hole table should list it: its centre's X and Y from the origin along the view's axes, and its diameter, model mm.</summary>
public sealed class ExpectedHole
{
    public string Name { get; set; } = "";

    public double XMm { get; set; }

    public double YMm { get; set; }

    public double DiameterMm { get; set; }

    public override string ToString() => FormattableString.Invariant($"{Name} at ({XMm:0.###}, {YMm:0.###}) Ø{DiameterMm:0.###}");
}

/// <summary>A hole table's row as read: its tag, and its X, Y and size cells as numbers (null for a cell that holds none).</summary>
public sealed class HoleCells
{
    public HoleCells(string tag, CellNumber? x, CellNumber? y, CellNumber? size)
    {
        Tag = tag;
        X = x;
        Y = y;
        Size = size;
    }

    public string Tag { get; }

    public CellNumber? X { get; }

    public CellNumber? Y { get; }

    public CellNumber? Size { get; }
}

/// <summary>
/// What a hole table of a view should hold (design 1142, Revision and hole tables; plan 12.F): one row per hole, its X
/// and Y the hole centre's offset from the origin along the view's right and up directions (ViewGeometry.Right/Up),
/// model mm, and its size the hole's diameter. Holes are those the view sees end on.
/// </summary>
public static class HoleTableGeometry
{
    /// <summary>cos 0.01°: how near a hole's axis must be to the view's line of sight.</summary>
    public const double EndOnCos = 0.99999998476912901;

    /// <summary>How near a circle's centre must be to a face's plane to lie in it, mm.</summary>
    public const double PlaneToleranceMm = 0.001;

    static double Dot(Vector3 a, double x, double y, double z) => a.X * x + a.Y * y + a.Z * z;

    /// <summary>The row a hole centred at <paramref name="centre"/> of radius <paramref name="radiusMm"/> should have, measured from <paramref name="origin"/>; the signs flip an axis where the pass found SOLIDWORKS measuring the other way.</summary>
    public static ExpectedHole Expected(ViewTransform t, Point3 origin, Point3 centre, double radiusMm, string name, int xSign = 1, int ySign = 1)
    {
        double dx = centre.X - origin.X, dy = centre.Y - origin.Y, dz = centre.Z - origin.Z;
        return new ExpectedHole
        {
            Name = name, XMm = xSign * Dot(ViewGeometry.Right(t), dx, dy, dz), YMm = ySign * Dot(ViewGeometry.Up(t), dx, dy, dz), DiameterMm = 2 * radiusMm,
        };
    }

    /// <summary>Whether the view sees an axis end on: along its line of sight, either way, within 0.01°.</summary>
    public static bool EndOn(ViewTransform t, Vector3 axis)
    {
        double length = Math.Sqrt(axis.X * axis.X + axis.Y * axis.Y + axis.Z * axis.Z);
        if (length == 0) return false;
        var f = ViewGeometry.Facing(t);
        return Math.Abs(Dot(f, axis.X, axis.Y, axis.Z)) / length >= EndOnCos;
    }

    /// <summary>The indexes of <paramref name="circles"/> that are holes of a planar face: centred in its plane and box, their axes along its normal.</summary>
    public static List<int> OnFace(Point3 faceOrigin, Vector3 normal, Box3? box, IReadOnlyList<(Point3 Centre, Vector3 Axis)> circles)
    {
        double n = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
        var found = new List<int>();
        for (int i = 0; i < circles.Count; i++)
        {
            var (c, a) = circles[i];
            double off = Dot(normal, c.X - faceOrigin.X, c.Y - faceOrigin.Y, c.Z - faceOrigin.Z) / n;
            double al = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
            bool square = al > 0 && Math.Abs(Dot(normal, a.X, a.Y, a.Z)) / (n * al) >= EndOnCos;
            bool inside = box == null
                || (c.X >= box.Min.X - PlaneToleranceMm && c.X <= box.Max.X + PlaneToleranceMm
                    && c.Y >= box.Min.Y - PlaneToleranceMm && c.Y <= box.Max.Y + PlaneToleranceMm
                    && c.Z >= box.Min.Z - PlaneToleranceMm && c.Z <= box.Max.Z + PlaneToleranceMm);
            if (Math.Abs(off) <= PlaneToleranceMm && square && inside) found.Add(i);
        }
        return found;
    }

    /// <summary>
    /// Each row paired with the hole it lists (row index, hole index), or what is wrong: a row count other than the holes',
    /// a tag on two rows, a row missing a number, a row at no hole asked (to the digits its cells show), a size other than
    /// its hole's.
    /// </summary>
    public static (List<(int Row, int Hole)> Pairs, string? Mismatch) Match(IReadOnlyList<ExpectedHole> expected, IReadOnlyList<HoleCells> rows)
    {
        var pairs = new List<(int, int)>();
        if (rows.Count != expected.Count) return (pairs, $"{rows.Count} rows for {expected.Count} holes");
        var twice = rows.GroupBy(r => r.Tag, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (twice != null) return (pairs, $"{twice.Key} is the tag of {twice.Count()} rows");
        var used = new HashSet<int>();
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            if (row.X == null) return (pairs, $"{row.Tag} has no X");
            if (row.Y == null) return (pairs, $"{row.Tag} has no Y");
            if (row.Size == null) return (pairs, $"{row.Tag} has no size");
            int hole = -1;
            for (int h = 0; h < expected.Count && hole < 0; h++)
                if (!used.Contains(h) && TableCells.Matches(row.X, expected[h].XMm) && TableCells.Matches(row.Y, expected[h].YMm)) hole = h;
            if (hole < 0)
                return (pairs, FormattableString.Invariant($"{row.Tag} at ({row.X.Mm:0.###}, {row.Y.Mm:0.###}) is no hole asked (holes: {string.Join("; ", expected)})"));
            if (!TableCells.Matches(row.Size, expected[hole].DiameterMm))
                return (pairs, FormattableString.Invariant($"{row.Tag}: size {row.Size} for a hole of Ø{expected[hole].DiameterMm:0.###}"));
            used.Add(hole);
            pairs.Add((r, hole));
        }
        return (pairs, null);
    }
}
