using System;
using System.Collections.Generic;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class SurfaceAreasTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    static readonly Vector3 Z = new Vector3(0, 0, 1);
    static readonly Vector3 Y = new Vector3(0, 1, 0);

    /// <summary>A 40 × 20 rectangle at height <paramref name="z"/>, corner at the origin.</summary>
    static List<ModelCurve> Rectangle(double z = 0) => new List<ModelCurve>
    {
        ModelCurve.Line(Q(0, 0, z), Q(40, 0, z)), ModelCurve.Line(Q(40, 0, z), Q(40, 20, z)),
        ModelCurve.Line(Q(40, 20, z), Q(0, 20, z)), ModelCurve.Line(Q(0, 20, z), Q(0, 0, z)),
    };

    [Fact]
    public void An_extruded_profile_is_its_length_times_the_depth_plus_its_caps()
    {
        Assert.Equal(600, SurfaceAreas.Extruded(30, 20, 0), 9);
        var half = ModelCurve.Arc(Q(0, 0, 0), Z, Q(10, 0, 0), Q(-10, 0, 0));
        Assert.Equal(200 * Math.PI, SurfaceAreas.Extruded(SurfaceAreas.Length(new[] { half }), 20, 0), 9);
        Assert.Equal(120 * 10 + 2 * 800, SurfaceAreas.Extruded(SurfaceAreas.Length(Rectangle()), 10, 2 * 800), 9);
    }

    [Fact]
    public void Curves_are_closed_when_every_end_meets_another()
    {
        Assert.True(SurfaceAreas.Closed(Rectangle()));
        Assert.True(SurfaceAreas.Closed(new[] { ModelCurve.Circle(Q(0, 0, 0), Z, 5) }));
        Assert.False(SurfaceAreas.Closed(new[] { ModelCurve.Line(Q(0, 0, 0), Q(30, 0, 0)) }));
        Assert.False(SurfaceAreas.Closed(Rectangle().GetRange(0, 3)));
        var tee = Rectangle();
        tee.Add(ModelCurve.Line(Q(20, 0, 0), Q(20, -10, 0)));
        Assert.False(SurfaceAreas.Closed(tee));
        Assert.False(SurfaceAreas.Closed(new List<ModelCurve>()));
    }

    [Fact]
    public void A_curves_centroid_is_its_middle_its_centre_or_inside_its_arc()
    {
        var c = SurfaceAreas.Centroid(ModelCurve.Line(Q(20, 0, 0), Q(20, 10, 0)))!;
        Assert.True(SketchCurves.Distance(Q(20, 5, 0), c) < 1e-12);
        var arc = SurfaceAreas.Centroid(ModelCurve.Arc(Q(0, 0, 0), Z, Q(10, 0, 0), Q(-10, 0, 0)))!;
        Assert.True(SketchCurves.Distance(Q(0, 20 / Math.PI, 0), arc) < 1e-9, $"measured {arc}");
        Assert.True(SketchCurves.Distance(Q(3, 4, 0), SurfaceAreas.Centroid(ModelCurve.Circle(Q(3, 4, 0), Z, 5))!) < 1e-12);
        Assert.Null(SurfaceAreas.Centroid(new ModelCurve { Kind = CurveKind.Other }));
    }

    [Fact]
    public void A_revolved_profile_is_Pappus_area()
    {
        var wall = new[] { ModelCurve.Line(Q(20, 0, 0), Q(20, 10, 0)) };
        Assert.Equal(400 * Math.PI, SurfaceAreas.Revolved(wall, Q(0, 0, 0), Y, Z, 360)!.Value, 9);
        Assert.Equal(100 * Math.PI, SurfaceAreas.Revolved(wall, Q(0, 0, 0), Y, Z, 90)!.Value, 9);
        // A half circle of radius 5 centred 20 mm from the axis: 5π long, its centroid still 20 mm out (it bulges along the axis).
        var bump = new[] { ModelCurve.Arc(Q(20, 0, 0), Z, Q(25, 0, 0), Q(15, 0, 0)) };
        Assert.Equal(2 * Math.PI * 5 * Math.PI * 20, SurfaceAreas.Revolved(bump, Q(0, 0, 0), Y, Z, 360)!.Value, 9);
        // About an axis given by any point on it and either direction.
        Assert.Equal(400 * Math.PI, SurfaceAreas.Revolved(wall, Q(0, 7, 0), new Vector3(0, -2, 0), Z, 360)!.Value, 9);
    }

    [Fact]
    public void Pappus_is_not_given_across_the_axis_or_for_other_curves()
    {
        Assert.Null(SurfaceAreas.Revolved(new[] { ModelCurve.Line(Q(-5, 0, 0), Q(5, 0, 0)) }, Q(0, 0, 0), Y, Z, 360));
        Assert.Null(SurfaceAreas.Revolved(new[] { new ModelCurve { Kind = CurveKind.Other, Start = Q(10, 0, 0), End = Q(10, 5, 0), LengthMm = 5 } }, Q(0, 0, 0), Y, Z, 360));
        // Touching the axis is not crossing it.
        Assert.Equal(2 * Math.PI * 10 * 5, SurfaceAreas.Revolved(new[] { ModelCurve.Line(Q(0, 0, 0), Q(10, 0, 0)) }, Q(0, 0, 0), Y, Z, 360)!.Value, 9);
    }

    [Fact]
    public void A_closed_loop_of_lines_or_one_circle_bounds_its_area()
    {
        Assert.Equal(800, SurfaceAreas.LoopArea(Rectangle(10))!.Value, 9);
        var shuffled = Rectangle(10);
        (shuffled[1], shuffled[3]) = (shuffled[3], shuffled[1]);
        shuffled[2] = ModelCurve.Line(shuffled[2].End, shuffled[2].Start);
        Assert.Equal(800, SurfaceAreas.LoopArea(shuffled)!.Value, 9);
        Assert.Equal(25 * Math.PI, SurfaceAreas.LoopArea(new[] { ModelCurve.Circle(Q(0, 0, 0), Z, 5) })!.Value, 9);
        Assert.Null(SurfaceAreas.LoopArea(Rectangle().GetRange(0, 3)));
        Assert.Null(SurfaceAreas.LoopArea(new[] { ModelCurve.Arc(Q(0, 0, 0), Z, Q(10, 0, 0), Q(-10, 0, 0)), ModelCurve.Line(Q(-10, 0, 0), Q(10, 0, 0)) }));
    }
}
