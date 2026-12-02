using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class MemberLengthTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    [Fact]
    public void Edges_along_the_member_give_its_shortest_and_longest_length()
    {
        var edges = new[] { ModelCurve.Line(Q(0, 0, 0), Q(100, 0, 0)), ModelCurve.Line(Q(120, 40, 0), Q(0, 40, 0)), ModelCurve.Line(Q(0, 0, 0), Q(0, 40, 0)) };
        Assert.Equal((100.0, 120.0), MemberLength.AlongEdges(new Vector3(1, 0, 0), edges)!.Value);
        Assert.Null(MemberLength.AlongEdges(new Vector3(0, 0, 1), edges));
    }

    [Fact]
    public void A_volume_lies_between_area_times_the_shortest_and_the_longest()
    {
        Assert.True(MemberLength.Within(534.796 * 100, 534.796, 100, 100));
        Assert.True(MemberLength.Within(534.796 * 110, 534.796, 100, 120));
        Assert.False(MemberLength.Within(534.796 * 100.02, 534.796, 100, 100));
        Assert.False(MemberLength.Within(534.796 * 95, 534.796, 100, 120));
    }

    [Fact]
    public void A_corner_angle_is_between_the_segments_leaving_it() =>
        Assert.Equal(90, MemberLength.CornerDeg(new Vector3(1, 0, 0), new Vector3(0, 1, 0)), 9);

    [Fact]
    public void A_centred_profile_keeps_its_length_at_free_and_mitred_ends()
    {
        var free = MemberEnd.Free;
        var miter = new MemberEnd(MemberEndKind.Miter, 90);
        Assert.Equal(new[] { 100.0 }, MemberLength.Centred(100, free, free, new[] { 20.0 }, 0));
        Assert.Equal(new[] { 100.0 }, MemberLength.Centred(100, miter, miter, new[] { 20.0 }, 0));
        Assert.Equal(100 - 2 / Math.Sqrt(2), MemberLength.Centred(100, miter, free, new[] { 20.0 }, 2).Single(), 9);
    }

    [Fact]
    public void A_butt_end_runs_through_by_half_the_profile_or_stops_short_by_half_and_the_gap()
    {
        var butt = new MemberEnd(MemberEndKind.Butt, 90);
        Assert.Equal(new[] { 79.0, 120.0 }, MemberLength.Centred(100, butt, MemberEnd.Free, new[] { 20.0 }, 1));
        Assert.Equal(new[] { 60.0, 100.0, 140.0 }, MemberLength.Centred(100, butt, butt, new[] { 20.0 }, 0));
    }
}

public class OutlineTests
{
    static Point3 Q(double x, double y) => new Point3(x, y, 0);

    static readonly Vector3 Z = new Vector3(0, 0, 1);

    static List<ModelCurve> Square(double side) => new List<ModelCurve>
    {
        ModelCurve.Line(Q(0, 0), Q(side, 0)), ModelCurve.Line(Q(side, 0), Q(side, side)),
        ModelCurve.Line(Q(side, side), Q(0, side)), ModelCurve.Line(Q(0, side), Q(0, 0)),
    };

    /// <summary>A <paramref name="side"/> square with corners rounded to <paramref name="r"/>, its second line drawn backwards.</summary>
    static List<ModelCurve> Rounded(double side, double r) => new List<ModelCurve>
    {
        ModelCurve.Line(Q(r, 0), Q(side - r, 0)),
        ModelCurve.Arc(Q(side - r, r), Z, Q(side - r, 0), Q(side, r)),
        ModelCurve.Line(Q(side, side - r), Q(side, r)),
        ModelCurve.Arc(Q(side - r, side - r), Z, Q(side, side - r), Q(side - r, side)),
        ModelCurve.Line(Q(side - r, side), Q(r, side)),
        ModelCurve.Arc(Q(r, side - r), Z, Q(r, side), Q(0, side - r)),
        ModelCurve.Line(Q(0, side - r), Q(0, r)),
        ModelCurve.Arc(Q(r, r), Z, Q(0, r), Q(r, 0)),
    };

    [Fact]
    public void A_loop_of_lines_arcs_or_a_circle_bounds_its_area()
    {
        Assert.Equal(1600, Outline.Area(Square(40))!.Value, 9);
        Assert.Equal(1600 - (4 - Math.PI) * 16, Outline.Area(Rounded(40, 4))!.Value, 9);
        Assert.Equal(100 * Math.PI, Outline.Area(new[] { ModelCurve.Circle(Q(5, 5), Z, 10) })!.Value, 9);
        Assert.Null(Outline.Area(Square(40).Take(3).ToList()));
    }

    [Fact]
    public void An_inset_square_loses_its_perimeter_and_gains_its_corners()
    {
        Assert.Equal(1296, Outline.Inset(Square(40), 2)!.Value, 9);
        Assert.Equal(1600, Outline.Inset(Square(40), 0)!.Value, 9);
    }

    [Fact]
    public void An_inset_rounded_square_is_the_rounded_square_inside_it()
    {
        Assert.Equal(36 * 36 - (4 - Math.PI) * 4, Outline.Inset(Rounded(40, 4), 2)!.Value, 9);
        Assert.Null(Outline.Inset(Rounded(40, 4), 5));
    }

    [Fact]
    public void A_concave_outline_is_not_predicted()
    {
        var l = new List<ModelCurve>
        {
            ModelCurve.Line(Q(0, 0), Q(40, 0)), ModelCurve.Line(Q(40, 0), Q(40, 10)), ModelCurve.Line(Q(40, 10), Q(10, 10)),
            ModelCurve.Line(Q(10, 10), Q(10, 40)), ModelCurve.Line(Q(10, 40), Q(0, 40)), ModelCurve.Line(Q(0, 40), Q(0, 0)),
        };
        Assert.Equal(700, Outline.Area(l)!.Value, 9);
        Assert.Null(Outline.Inset(l, 1));
    }

    [Fact]
    public void An_outline_centre_is_the_middle_of_its_ends() =>
        Assert.Equal(20, Outline.Centre(Square(40)).X, 9);
}

public class GussetAreaTests
{
    [Theory]
    [InlineData(GussetShape.Triangular, 50, 50, null, null, 90, 1250)]
    [InlineData(GussetShape.Triangular, 50, 50, null, 10.0, 90, 1200)]
    [InlineData(GussetShape.Polygonal, 50, 50, 10.0, null, 90, 1500)]
    [InlineData(GussetShape.Polygonal, 50, 50, 10.0, 10.0, 90, 1450)]
    public void A_gusset_profile_has_its_area(GussetShape shape, double d1, double d2, double? d3, double? chamfer, double angle, double area) =>
        Assert.Equal(area, Gussets.Area(shape, d1, d2, d3, chamfer, angle)!.Value, 9);

    [Fact]
    public void A_triangle_between_faces_at_60_degrees_is_smaller_and_a_polygon_is_not_predicted()
    {
        Assert.Equal(1250 * Math.Sin(Math.PI / 3), Gussets.Area(GussetShape.Triangular, 50, 50, null, null, 60)!.Value, 9);
        Assert.Null(Gussets.Area(GussetShape.Polygonal, 50, 50, 10, null, 60));
    }

    [Fact]
    public void The_angle_between_two_faces_comes_from_their_normals()
    {
        Assert.Equal(90, Gussets.FaceAngleDeg(new Vector3(0, 1, 0), new Vector3(1, 0, 0)), 9);
        Assert.Equal(120, Gussets.FaceAngleDeg(new Vector3(0, 1, 0), new Vector3(Math.Sqrt(3) / 2, 0.5, 0)), 9);
    }
}
