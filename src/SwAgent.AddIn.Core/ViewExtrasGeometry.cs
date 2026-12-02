using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using static System.FormattableString;

namespace SwAgent.AddIn.Core;

/// <summary>
/// An auxiliary view's line of sight from its parent (design 1142, Auxiliary, break and crop views), sheet mm: where the
/// parent draws the edge's midpoint, the edge's drawn direction (Along, a unit pair), the direction square to it toward
/// the side the view goes on (Off, a unit pair), and the model direction toward that side (Side).
/// </summary>
public sealed class AuxiliarySight
{
    public AuxiliarySight(SheetPoint middle, double alongX, double alongY, double offX, double offY, Vector3 side)
    {
        Middle = middle;
        AlongX = alongX;
        AlongY = alongY;
        OffX = offX;
        OffY = offY;
        Side = side;
    }

    public SheetPoint Middle { get; }

    public double AlongX { get; }

    public double AlongY { get; }

    public double OffX { get; }

    public double OffY { get; }

    public Vector3 Side { get; }
}

/// <summary>
/// The arithmetic of auxiliary, broken and cropped views (design 1142), without SOLIDWORKS: an auxiliary view's line of
/// sight, where it goes and whether it looks and sits as it should; a break band's place on the sheet and the size a
/// broken view should draw; a crop profile's image and whether what a view draws lies inside it. Model mm in, sheet mm out.
/// </summary>
public static class ViewExtrasGeometry
{
    /// <summary>Directions agree within this many degrees (design 1142: 0.01°).</summary>
    public const double AngleToleranceDeg = 0.01;

    static double Tol => ViewGeometry.PositionToleranceMm;

    /// <summary>
    /// The line of sight of an auxiliary view of a straight edge (its midpoint and direction, model mm) of a parent with
    /// transform <paramref name="parent"/>, going off toward <paramref name="toward"/> (sheet mm): the side of the edge's
    /// drawn line that point is on. Null when the parent draws the edge as a point (seen end on), or when
    /// <paramref name="toward"/> lies on the edge's drawn line (within 0.01 mm), so it names no side.
    /// </summary>
    public static AuxiliarySight? Sight(ViewTransform parent, Point3 middle, Vector3 axis, SheetPoint toward)
    {
        var u = Unit(axis);
        var a = ViewGeometry.ToSheet(parent, middle);
        var b = ViewGeometry.ToSheet(parent, new Point3(middle.X + u.X, middle.Y + u.Y, middle.Z + u.Z));
        double ex = b.X - a.X, ey = b.Y - a.Y, length = Math.Sqrt(ex * ex + ey * ey);
        if (length <= 1e-9 * Math.Max(1, parent.Scale)) return null;
        ex /= length;
        ey /= length;
        double nx = -ey, ny = ex;
        double side = (toward.X - a.X) * nx + (toward.Y - a.Y) * ny;
        if (Math.Abs(side) <= Tol) return null;
        if (side < 0)
        {
            nx = -nx;
            ny = -ny;
        }
        var right = ViewGeometry.Right(parent);
        var up = ViewGeometry.Up(parent);
        var model = Unit(new Vector3(nx * right.X + ny * up.X, nx * right.Y + ny * up.Y, nx * right.Z + ny * up.Z));
        return new AuxiliarySight(a, ex, ey, nx, ny, model);
    }

    /// <summary>
    /// The line of sight that goes off away from what the parent draws: toward the edge's drawn midpoint mirrored through
    /// the centre of <paramref name="parentExtents"/>; up the sheet, then right, when the edge's line runs through that
    /// centre. Null when the parent draws the edge as a point.
    /// </summary>
    public static AuxiliarySight? SightAway(ViewTransform parent, Point3 middle, Vector3 axis, SheetBox parentExtents)
    {
        var a = ViewGeometry.ToSheet(parent, middle);
        var c = ViewGeometry.Centre(parentExtents);
        return Sight(parent, middle, axis, new SheetPoint(2 * a.X - c.X, 2 * a.Y - c.Y))
            ?? Sight(parent, middle, axis, new SheetPoint(a.X, a.Y + 1))
            ?? Sight(parent, middle, axis, new SheetPoint(a.X + 1, a.Y));
    }

    /// <summary>
    /// Where an auxiliary view goes when no position is asked: off the edge's drawn midpoint along the sight, past what the
    /// parent draws on that side, then <paramref name="gapMm"/>, then half of <paramref name="depthMm"/> (the model's depth
    /// seen from the parent, ViewGeometry.Depth, which the auxiliary view shows across its projection line).
    /// </summary>
    public static SheetPoint AuxiliaryPlace(AuxiliarySight sight, SheetBox parentExtents, double depthMm, double gapMm)
    {
        double reach = Corners(parentExtents).Max(p => AlongSight(sight, sight.Middle, p));
        double d = Math.Max(0, reach) + gapMm + depthMm / 2;
        return new SheetPoint(sight.Middle.X + sight.OffX * d, sight.Middle.Y + sight.OffY * d);
    }

    /// <summary>How far <paramref name="to"/> lies from <paramref name="from"/> along the sight, sheet mm (along the projection line).</summary>
    public static double AlongSight(AuxiliarySight sight, SheetPoint from, SheetPoint to) =>
        (to.X - from.X) * sight.OffX + (to.Y - from.Y) * sight.OffY;

    /// <summary>
    /// Null when an auxiliary view with transform <paramref name="aux"/> looks as design 1142 checks it: the model
    /// direction it faces is square to the edge and lies in its parent's view plane (square to the parent's facing), each
    /// within <see cref="AngleToleranceDeg"/>; and it faces the side <paramref name="sight"/> goes off on when
    /// <paramref name="facesSide"/> is 1, away from it when -1, either way when 0. Otherwise what was measured.
    /// </summary>
    public static string? SightMismatch(ViewTransform parent, ViewTransform aux, Vector3 axis, AuxiliarySight sight, int facesSide)
    {
        var f = Unit(ViewGeometry.Facing(aux));
        double limit = Math.Sin(AngleToleranceDeg * Math.PI / 180);
        double toEdge = Math.Abs(Dot(f, Unit(axis)));
        if (toEdge > limit) return Invariant($"it faces {f}, {Degrees(toEdge):0.###}° off square to the edge {Unit(axis)}");
        double toParent = Math.Abs(Dot(f, Unit(ViewGeometry.Facing(parent))));
        if (toParent > limit) return Invariant($"it faces {f}, {Degrees(toParent):0.###}° out of its parent's view plane (square to {ViewGeometry.Facing(parent)})");
        if (facesSide != 0 && Dot(f, sight.Side) * facesSide <= 0)
            return $"it faces {f}, but should face {(facesSide > 0 ? "" : "away from ")}the side it was put on, {sight.Side}";
        return null;
    }

    /// <summary>
    /// Null when an aligned auxiliary view shares its parent's projection line: the edge's midpoint (model mm) is drawn at
    /// the same place along the edge's drawn direction in both views, within 0.01 mm. Otherwise what was measured.
    /// </summary>
    public static string? ProjectionLineMismatch(AuxiliarySight sight, ViewTransform aux, Point3 middle)
    {
        var b = ViewGeometry.ToSheet(aux, middle);
        double off = (b.X - sight.Middle.X) * sight.AlongX + (b.Y - sight.Middle.Y) * sight.AlongY;
        return Math.Abs(off) <= Tol ? null
            : Invariant($"it is off its projection line: the edge's midpoint is drawn {off:0.###} mm along the edge from where its parent draws it ({sight.Middle} in the parent, {b} in it)");
    }

    /// <summary>The model's extent along a break's axis, model mm: the least and most of its box's corners in the view's own axes (its right for horizontal, its up for vertical).</summary>
    public static (double Min, double Max) ModelSpan(ViewTransform t, Box3 box, BreakOrientation orientation)
    {
        var along = Corners(box).Select(c => ViewGeometry.Rotate(t, c)).Select(v => orientation == BreakOrientation.Horizontal ? v.X : v.Y).ToList();
        return (along.Min(), along.Max());
    }

    /// <summary>Where a band from..to (model mm along the axis) is drawn, sheet mm along the sheet's x (horizontal) or y (vertical).</summary>
    public static (double From, double To) BandOnSheet(ViewTransform t, BreakOrientation orientation, double fromMm, double toMm)
    {
        double offset = orientation == BreakOrientation.Horizontal ? t.TxMm : t.TyMm;
        return (fromMm * t.Scale + offset, toMm * t.Scale + offset);
    }

    /// <summary>Null when from..to is a band (to more than from) lying inside the model's span with some of the model left on both sides; otherwise why not.</summary>
    public static string? BandOutside(double fromMm, double toMm, (double Min, double Max) span)
    {
        if (!(toMm > fromMm)) return Invariant($"to_mm ({toMm:0.###}) must be more than from_mm ({fromMm:0.###})");
        if (fromMm <= span.Min + Tol || toMm >= span.Max - Tol)
            return Invariant($"the band {fromMm:0.###}..{toMm:0.###} mm must lie inside the model's extent along that axis, {span.Min:0.###}..{span.Max:0.###} mm, with some of the model left on both sides");
        return null;
    }

    /// <summary>A box's size along a break's axis: its width for horizontal, its height for vertical.</summary>
    public static double Along(SheetBox box, BreakOrientation orientation) =>
        orientation == BreakOrientation.Horizontal ? ViewGeometry.Width(box) : ViewGeometry.Height(box);

    /// <summary>A box's size across a break's axis.</summary>
    public static double Across(SheetBox box, BreakOrientation orientation) =>
        orientation == BreakOrientation.Horizontal ? ViewGeometry.Height(box) : ViewGeometry.Width(box);

    /// <summary>
    /// Null when a view that drew <paramref name="before"/> draws <paramref name="after"/> once broken: along the axis, as
    /// long as before less the band as drawn (<paramref name="bandSheetMm"/>) plus the gap; across it, as before; each within
    /// 0.01 mm. Otherwise what was measured.
    /// </summary>
    public static string? BrokenMismatch(SheetBox before, SheetBox after, BreakOrientation orientation, double bandSheetMm, double gapMm)
    {
        string axis = orientation == BreakOrientation.Horizontal ? "sheet's x" : "sheet's y";
        double was = Along(before, orientation), expected = was - bandSheetMm + gapMm, now = Along(after, orientation);
        if (Math.Abs(now - expected) > Tol)
            return Invariant($"it draws {now:0.###} mm along the {axis}, but should draw {expected:0.###} mm: the {was:0.###} mm it drew, less the band's {bandSheetMm:0.###} mm, plus the {gapMm:0.###} mm gap");
        double across = Across(before, orientation), nowAcross = Across(after, orientation);
        if (Math.Abs(nowAcross - across) > Tol)
            return Invariant($"it draws {nowAcross:0.###} mm across the break, but drew {across:0.###} mm before");
        return null;
    }

    /// <summary>The rectangle two drawn corners span, square to the sheet.</summary>
    public static SheetBox Span(SheetPoint a, SheetPoint b) => new SheetBox
    {
        Min = new SheetPoint(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
        Max = new SheetPoint(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)),
    };

    /// <summary>The square around a drawn circle.</summary>
    public static SheetBox CircleBox(SheetPoint centre, double radiusMm) => new SheetBox
    {
        Min = new SheetPoint(centre.X - radiusMm, centre.Y - radiusMm),
        Max = new SheetPoint(centre.X + radiusMm, centre.Y + radiusMm),
    };

    /// <summary>True when two boxes share some area.</summary>
    public static bool Overlaps(SheetBox a, SheetBox b) =>
        a.Min.X < b.Max.X && b.Min.X < a.Max.X && a.Min.Y < b.Max.Y && b.Min.Y < a.Max.Y;

    /// <summary>True when a drawn circle holds the whole of <paramref name="box"/> (every corner within its radius): cropping to it would leave everything.</summary>
    public static bool CircleHolds(SheetPoint centre, double radiusMm, SheetBox box) =>
        Corners(box).All(p => Math.Sqrt((p.X - centre.X) * (p.X - centre.X) + (p.Y - centre.Y) * (p.Y - centre.Y)) <= radiusMm + Tol);

    /// <summary>Null when every point lies inside <paramref name="box"/> (allowing 0.01 mm) and there is at least one; otherwise what was measured.</summary>
    public static string? OutsideBox(IReadOnlyList<SheetPoint> points, SheetBox box)
    {
        if (points.Count == 0) return "it draws nothing";
        foreach (var p in points)
        {
            if (p.X < box.Min.X - Tol || p.X > box.Max.X + Tol || p.Y < box.Min.Y - Tol || p.Y > box.Max.Y + Tol)
                return $"it draws {p}, outside the rectangle {box}";
        }
        return null;
    }

    /// <summary>Null when <paramref name="after"/> is narrower or lower than <paramref name="before"/> by more than 0.01 mm; otherwise what was measured.</summary>
    public static string? NotShrunk(SheetBox before, SheetBox after) =>
        ViewGeometry.Width(after) < ViewGeometry.Width(before) - Tol || ViewGeometry.Height(after) < ViewGeometry.Height(before) - Tol
            ? null
            : $"it draws {after}, no smaller than the {before} it drew before";

    static double Degrees(double sine) => Math.Asin(Math.Min(1, sine)) * 180 / Math.PI;

    static double Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    static Vector3 Unit(Vector3 v)
    {
        double n = Math.Sqrt(Dot(v, v));
        return n == 0 ? v : new Vector3(v.X / n, v.Y / n, v.Z / n);
    }

    static IEnumerable<SheetPoint> Corners(SheetBox box)
    {
        yield return box.Min;
        yield return new SheetPoint(box.Max.X, box.Min.Y);
        yield return box.Max;
        yield return new SheetPoint(box.Min.X, box.Max.Y);
    }

    static IEnumerable<Point3> Corners(Box3 box)
    {
        foreach (double x in new[] { box.Min.X, box.Max.X })
        {
            foreach (double y in new[] { box.Min.Y, box.Max.Y })
            {
                foreach (double z in new[] { box.Min.Z, box.Max.Z }) yield return new Point3(x, y, z);
            }
        }
    }
}
