using System;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class SketchCurvesTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);
    static Point2 P(double x, double y) => new Point2(x, y);

    /// <summary>The front plane as SOLIDWORKS sets it: x along x, y along y, normal z.</summary>
    static readonly SketchFrame Front = new SketchFrame(Q(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1));

    [Fact]
    public void A_line_is_as_long_as_its_shadow_on_the_plane_and_its_own_length_in_3d()
    {
        var line = ModelCurve.Line(Q(0, 0, 0), Q(30, 0, 40));
        Assert.Equal(50, line.LengthMm, 12);
        Assert.Equal((30.0, true), SketchCurves.ProjectedLength(line, Front));
        Assert.Equal((50.0, true), SketchCurves.ProjectedLength(line, null));
    }

    [Fact]
    public void A_circle_parallel_to_the_plane_keeps_its_length()
    {
        var circle = ModelCurve.Circle(Q(5, 5, 20), new Vector3(0, 0, -1), 10);
        var (length, exact) = SketchCurves.ProjectedLength(circle, Front);
        Assert.True(exact);
        Assert.Equal(20 * Math.PI, length, 9);
    }

    [Fact]
    public void A_circle_seen_at_60_degrees_is_an_ellipse_half_as_high()
    {
        double c = Math.Cos(Math.PI / 3), s = Math.Sin(Math.PI / 3);
        var circle = ModelCurve.Circle(Q(0, 0, 0), new Vector3(0, s, c), 10);
        var (length, exact) = SketchCurves.ProjectedLength(circle, Front);
        Assert.True(exact);
        // The ellipse with semi-axes 10 and 5, measured as a polygon of 400000 sides.
        const int n = 400_000;
        double perimeter = 0;
        for (int i = 0; i < n; i++)
        {
            double a = 2 * Math.PI * i / n, b = 2 * Math.PI * (i + 1) / n;
            perimeter += Math.Sqrt(Math.Pow(10 * (Math.Cos(b) - Math.Cos(a)), 2) + Math.Pow(5 * (Math.Sin(b) - Math.Sin(a)), 2));
        }
        Assert.Equal(perimeter, length, 6);
    }

    [Fact]
    public void A_quarter_arc_is_a_quarter_of_its_circle()
    {
        var arc = ModelCurve.Arc(Q(0, 0, 0), new Vector3(0, 0, 1), Q(10, 0, 0), Q(0, 10, 0));
        Assert.Equal(5 * Math.PI, arc.LengthMm, 9);
        var back = ModelCurve.Arc(Q(0, 0, 0), new Vector3(0, 0, -1), Q(10, 0, 0), Q(0, 10, 0));
        Assert.Equal(15 * Math.PI, back.LengthMm, 9);
    }

    [Fact]
    public void Another_curve_is_exact_in_a_parallel_plane_and_sampled_otherwise()
    {
        var flat = new ModelCurve { Kind = CurveKind.Other, Start = Q(0, 0, 5), End = Q(20, 0, 5), LengthMm = 23.5 };
        flat.Samples.AddRange(new[] { Q(0, 0, 5), Q(10, 3, 5), Q(20, 0, 5) });
        Assert.Equal((23.5, true), SketchCurves.ProjectedLength(flat, Front));
        var steep = new ModelCurve { Kind = CurveKind.Other, Start = Q(0, 0, 0), End = Q(20, 0, 10), LengthMm = 30 };
        steep.Samples.AddRange(new[] { Q(0, 0, 0), Q(10, 0, 5), Q(20, 0, 10) });
        var (length, exact) = SketchCurves.ProjectedLength(steep, Front);
        Assert.False(exact);
        Assert.Equal(20, length, 12);
    }

    [Fact]
    public void Distances_to_lines_circles_and_polylines()
    {
        var line = new SketchCurve2 { Kind = Curve2Kind.Line, Start = P(0, 0), End = P(40, 0) };
        Assert.Equal(5, SketchCurves.Distance(P(20, -5), line), 12);
        Assert.Equal(Math.Sqrt(125), SketchCurves.Distance(P(50, 5), line), 12);
        var circle = new SketchCurve2 { Kind = Curve2Kind.Circle, Center = P(0, 0), RadiusMm = 10 };
        Assert.Equal(5, SketchCurves.Distance(P(0, 15), circle), 12);
        var poly = new SketchCurve2 { Kind = Curve2Kind.Polyline };
        poly.Points.AddRange(new[] { P(0, 0), P(10, 0), P(10, 10) });
        Assert.Equal(2, SketchCurves.Distance(P(12, 5), poly), 12);
        Assert.Equal(2, SketchCurves.Distance(P(12, 5), new[] { line, circle, poly }), 12);
    }

    [Fact]
    public void An_arc_is_near_only_within_its_sweep_and_its_direction_counts()
    {
        var ccw = new SketchCurve2 { Kind = Curve2Kind.Arc, Center = P(0, 0), RadiusMm = 10, Start = P(10, 0), End = P(0, 10), Counterclockwise = true };
        Assert.Equal(10, SketchCurves.Distance(P(20 / Math.Sqrt(2), 20 / Math.Sqrt(2)), ccw), 9);
        Assert.Equal(Math.Sqrt(500), SketchCurves.Distance(P(0, -20), ccw), 9);
        var cw = new SketchCurve2 { Kind = Curve2Kind.Arc, Center = P(0, 0), RadiusMm = 10, Start = P(10, 0), End = P(0, 10), Counterclockwise = false };
        Assert.Equal(10, SketchCurves.Distance(P(0, -20), cw), 9);
    }

    [Fact]
    public void Curves_in_the_sketch_keep_arcs_parallel_to_it_and_sample_the_rest()
    {
        var below = ModelCurve.Arc(Q(0, 0, 7), new Vector3(0, 0, -1), Q(10, 0, 7), Q(0, 10, 7));
        var arc = SketchCurves.InSketch(below, Front).Single();
        Assert.Equal(Curve2Kind.Arc, arc.Kind);
        Assert.False(arc.Counterclockwise);
        Assert.Equal(10, arc.RadiusMm, 12);
        Assert.True(SketchCurves.Exact(new[] { arc }));

        var tilted = ModelCurve.Circle(Q(0, 0, 0), new Vector3(0, 1, 0), 10);
        var shadow = SketchCurves.InSketch(tilted, Front).Single();
        Assert.Equal(Curve2Kind.Polyline, shadow.Kind);
        Assert.False(SketchCurves.Exact(new[] { shadow }));
        Assert.All(shadow.Points, p => Assert.Equal(0, p.Y, 9));
    }
}
