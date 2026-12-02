using System;
using System.Collections.Generic;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>
/// Plan 12.E, Task 1. The block's front view at 1:1 with its origin drawn at (70, 130), so it draws (70, 130)..(130, 170);
/// a 45° chamfer's front edge from (50, 40, 20) to (60, 30, 20), drawn from (120, 170) to (130, 160), its middle at
/// (125, 165). The bar (200 x 20 x 20) seen from the front at 1:2 with its origin drawn at (150, 70).
/// </summary>
public class ViewExtrasGeometryTests
{
    static readonly double A = 1 / Math.Sqrt(2);
    static readonly ViewTransform Front = new ViewTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 70, 130, 0, 1);
    static readonly SheetBox Drawn = new SheetBox { Min = new SheetPoint(70, 130), Max = new SheetPoint(130, 170) };
    static readonly Point3 Middle = new Point3(55, 35, 20);
    static readonly Vector3 Axis = new Vector3(1, -1, 0);
    static readonly ViewTransform Bar = new ViewTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 150, 70, 0, 0.5);
    static readonly Box3 BarBox = new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(200, 20, 20) };

    static ViewTransform T(Vector3 right, Vector3 up, Vector3 facing, double tx, double ty) =>
        new ViewTransform(new[] { right.X, up.X, facing.X, right.Y, up.Y, facing.Y, right.Z, up.Z, facing.Z }, tx, ty, 0, 1);

    /// <summary>
    /// An auxiliary view of the chamfer as SOLIDWORKS is expected to draw it: the edge's drawn direction kept, the front's
    /// +Z drawn back toward the front, facing (A, A, 0) (or its opposite, flipped); the edge's middle drawn
    /// <paramref name="off"/> mm along the sight from (125, 165) and <paramref name="slide"/> mm along the edge.
    /// </summary>
    static ViewTransform Aux(double off, double slide, bool flipped = false)
    {
        var e = new Vector3(A, -A, 0);
        var n = flipped ? new Vector3(0, 0, 1) : new Vector3(0, 0, -1);
        var right = new Vector3(A * e.X + A * n.X, A * e.Y + A * n.Y, A * e.Z + A * n.Z);
        var up = new Vector3(-A * e.X + A * n.X, -A * e.Y + A * n.Y, -A * e.Z + A * n.Z);
        var facing = flipped ? new Vector3(-A, -A, 0) : new Vector3(A, A, 0);
        var drawn = ViewGeometry.ToSheet(T(right, up, facing, 0, 0), Middle);
        double x = 125 + off * A + slide * A, y = 165 + off * A - slide * A;
        return T(right, up, facing, x - drawn.X, y - drawn.Y);
    }

    [Fact]
    public void The_sight_of_a_chamfer_goes_off_square_to_its_edge_away_from_the_view()
    {
        var s = ViewExtrasGeometry.SightAway(Front, Middle, Axis, Drawn)!;
        Assert.Equal(125, s.Middle.X, 9);
        Assert.Equal(165, s.Middle.Y, 9);
        Assert.Equal(A, s.AlongX, 9);
        Assert.Equal(-A, s.AlongY, 9);
        Assert.Equal(A, s.OffX, 9);
        Assert.Equal(A, s.OffY, 9);
        Assert.Equal(A, s.Side.X, 9);
        Assert.Equal(A, s.Side.Y, 9);
        Assert.Equal(0, s.Side.Z, 9);
    }

    [Fact]
    public void A_point_names_the_side_and_one_on_the_edges_line_names_none()
    {
        var s = ViewExtrasGeometry.Sight(Front, Middle, Axis, new SheetPoint(100, 150))!;
        Assert.Equal(-A, s.OffX, 9);
        Assert.Equal(-A, s.OffY, 9);
        Assert.Null(ViewExtrasGeometry.Sight(Front, Middle, Axis, new SheetPoint(135, 155)));
    }

    [Fact]
    public void An_edge_seen_end_on_has_no_sight() =>
        Assert.Null(ViewExtrasGeometry.SightAway(Front, new Point3(60, 40, 10), new Vector3(0, 0, 1), Drawn));

    [Fact]
    public void Placed_beside_the_parent_past_its_edges_the_gap_and_half_its_depth()
    {
        var s = ViewExtrasGeometry.SightAway(Front, Middle, Axis, Drawn)!;
        // The corner (130, 170) reaches 5·√2 along the sight; then the 20 mm gap; then half the 20 mm depth.
        var at = ViewExtrasGeometry.AuxiliaryPlace(s, Drawn, 20, 20);
        double d = 5 * Math.Sqrt(2) + 20 + 10;
        Assert.Equal(125 + d * A, at.X, 9);
        Assert.Equal(165 + d * A, at.Y, 9);
        Assert.Equal(d, ViewExtrasGeometry.AlongSight(s, s.Middle, at), 9);
    }

    [Fact]
    public void An_aligned_view_square_to_the_edge_matches_its_sight()
    {
        var s = ViewExtrasGeometry.SightAway(Front, Middle, Axis, Drawn)!;
        var aux = Aux(40, 0);
        Assert.Null(ViewExtrasGeometry.SightMismatch(Front, aux, Axis, s, 1));
        Assert.Null(ViewExtrasGeometry.SightMismatch(Front, aux, Axis, s, 0));
        Assert.Contains("away from", ViewExtrasGeometry.SightMismatch(Front, aux, Axis, s, -1));
        Assert.Null(ViewExtrasGeometry.SightMismatch(Front, Aux(40, 0, flipped: true), Axis, s, -1));
        Assert.Contains("should face the side", ViewExtrasGeometry.SightMismatch(Front, Aux(40, 0, flipped: true), Axis, s, 1));
        Assert.Null(ViewExtrasGeometry.ProjectionLineMismatch(s, aux, Middle));
        Assert.Contains("off its projection line", ViewExtrasGeometry.ProjectionLineMismatch(s, Aux(40, 0.02), Middle));
    }

    [Fact]
    public void A_view_turned_off_the_edge_or_out_of_the_parents_plane_is_named()
    {
        var s = ViewExtrasGeometry.SightAway(Front, Middle, Axis, Drawn)!;
        double c = Math.Cos(Math.PI / 180), n = Math.Sin(Math.PI / 180);
        var tilted = T(new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(A * c, A * c, n), 0, 0);
        Assert.Contains("out of its parent's view plane", ViewExtrasGeometry.SightMismatch(Front, tilted, Axis, s, 0));
        var turned = T(new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(Math.Cos(Math.PI / 4 + Math.PI / 180), Math.Sin(Math.PI / 4 + Math.PI / 180), 0), 0, 0);
        Assert.Contains("off square to the edge", ViewExtrasGeometry.SightMismatch(Front, turned, Axis, s, 0));
    }

    [Fact]
    public void A_band_is_placed_on_the_sheet_through_the_transform()
    {
        Assert.Equal((0.0, 200.0), ViewExtrasGeometry.ModelSpan(Bar, BarBox, BreakOrientation.Horizontal));
        Assert.Equal((0.0, 20.0), ViewExtrasGeometry.ModelSpan(Bar, BarBox, BreakOrientation.Vertical));
        Assert.Equal((175.0, 225.0), ViewExtrasGeometry.BandOnSheet(Bar, BreakOrientation.Horizontal, 50, 150));
        Assert.Equal((72.5, 77.5), ViewExtrasGeometry.BandOnSheet(Bar, BreakOrientation.Vertical, 5, 15));
    }

    [Theory]
    [InlineData(50, 150, null)]
    [InlineData(150, 50, "more than")]
    [InlineData(0, 150, "inside the model's extent")]
    [InlineData(50, 200, "inside the model's extent")]
    public void A_band_must_lie_inside_the_model(double from, double to, string? says)
    {
        var why = ViewExtrasGeometry.BandOutside(from, to, (0, 200));
        if (says == null) Assert.Null(why);
        else Assert.Contains(says, why);
    }

    [Fact]
    public void A_broken_view_is_shorter_by_the_band_at_its_scale_plus_the_gap()
    {
        var before = new SheetBox { Min = new SheetPoint(150, 70), Max = new SheetPoint(250, 80) };
        var after = new SheetBox { Min = new SheetPoint(175, 70), Max = new SheetPoint(235, 80) };
        Assert.Null(ViewExtrasGeometry.BrokenMismatch(before, after, BreakOrientation.Horizontal, 50, 10));
        var wide = new SheetBox { Min = new SheetPoint(175, 70), Max = new SheetPoint(236, 80) };
        Assert.Contains("should draw 60", ViewExtrasGeometry.BrokenMismatch(before, wide, BreakOrientation.Horizontal, 50, 10));
        var taller = new SheetBox { Min = new SheetPoint(175, 69), Max = new SheetPoint(235, 80) };
        Assert.Contains("across the break", ViewExtrasGeometry.BrokenMismatch(before, taller, BreakOrientation.Horizontal, 50, 10));
        Assert.Equal(100, ViewExtrasGeometry.Along(before, BreakOrientation.Horizontal), 9);
        Assert.Equal(10, ViewExtrasGeometry.Along(before, BreakOrientation.Vertical), 9);
    }

    [Fact]
    public void Crop_profiles_are_measured_against_what_the_view_draws()
    {
        var circle = ViewExtrasGeometry.CircleBox(new SheetPoint(100, 150), 10);
        Assert.Equal(90, circle.Min.X, 9);
        Assert.Equal(160, circle.Max.Y, 9);
        Assert.True(ViewExtrasGeometry.Overlaps(circle, Drawn));
        Assert.False(ViewExtrasGeometry.Overlaps(ViewExtrasGeometry.CircleBox(new SheetPoint(300, 150), 10), Drawn));
        Assert.False(ViewExtrasGeometry.CircleHolds(new SheetPoint(100, 150), 10, Drawn));
        Assert.True(ViewExtrasGeometry.CircleHolds(new SheetPoint(100, 150), 40, Drawn));
        var span = ViewExtrasGeometry.Span(new SheetPoint(120, 140), new SheetPoint(80, 160));
        Assert.Equal(80, span.Min.X, 9);
        Assert.Equal(160, span.Max.Y, 9);
        Assert.Null(ViewExtrasGeometry.OutsideBox(new[] { new SheetPoint(80, 140), new SheetPoint(120.005, 160) }, span));
        Assert.Contains("(121, 150)", ViewExtrasGeometry.OutsideBox(new[] { new SheetPoint(121, 150) }, span));
        Assert.Equal("it draws nothing", ViewExtrasGeometry.OutsideBox(new List<SheetPoint>(), span));
        Assert.Null(ViewExtrasGeometry.NotShrunk(Drawn, span));
        Assert.Contains("no smaller", ViewExtrasGeometry.NotShrunk(Drawn, Drawn));
    }
}
