using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class HelixShapeTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    static void Same(Point3 expected, Point3 actual)
    {
        Assert.True(SketchCurves.Distance(expected, actual) < 1e-9, $"expected {expected}, measured {actual}");
    }

    /// <summary>A 10 mm circle at the origin on the front plane: normal +z, start angle 0 along +x.</summary>
    static HelixShape Helix(double pitch = 5, double revolutions = 4) =>
        new HelixShape(Q(0, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 0), 10) { PitchMm = pitch, Revolutions = revolutions, HeightMm = pitch * revolutions };

    [Fact]
    public void A_helix_is_revolutions_times_one_turns_slant_length()
    {
        var h = Helix();
        Assert.Equal(4 * Math.Sqrt(Math.Pow(20 * Math.PI, 2) + 25), h.LengthMm!.Value, 9);
        Same(Q(10, 0, 0), h.Start);
        Same(Q(10, 0, 20), h.End);
    }

    [Fact]
    public void A_quarter_turn_goes_counterclockwise_about_the_normal_unless_clockwise_and_rises_unless_reversed()
    {
        var h = Helix(revolutions: 0.25);
        Same(Q(0, 10, 1.25), h.End);
        h.Clockwise = true;
        Same(Q(0, -10, 1.25), h.End);
        h.Reverse = true;
        Same(Q(0, -10, -1.25), h.End);
    }

    [Fact]
    public void The_start_angle_turns_the_start_round_the_circle()
    {
        var h = Helix();
        h.StartAngleDeg = 90;
        Same(Q(0, 10, 0), h.Start);
        Same(Q(0, 10, 20), h.End);
    }

    [Fact]
    public void A_spiral_moves_out_by_its_pitch_each_turn_and_has_no_length_to_check()
    {
        var s = new HelixShape(Q(0, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 0), 10) { Spiral = true, PitchMm = 2, Revolutions = 3 };
        Same(Q(10, 0, 0), s.Start);
        Same(Q(16, 0, 0), s.End);
        Assert.Null(s.LengthMm);
    }

    [Fact]
    public void A_taper_widens_or_narrows_the_radius_by_height_times_its_tangent()
    {
        var h = Helix(pitch: 10, revolutions: 1);
        h.TaperDeg = 45;
        h.TaperOutward = true;
        Same(Q(20, 0, 10), h.End);
        Assert.Null(h.LengthMm);
        h.TaperOutward = false;
        Same(Q(0, 0, 10), h.End);
    }

    [Fact]
    public void Another_plane_sets_the_frame_by_its_normal_and_zero_direction()
    {
        // The right plane: normal +x, and (as SOLIDWORKS sets its sketch) x along -z.
        var h = new HelixShape(Q(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1), 10) { PitchMm = 5, Revolutions = 0.25, HeightMm = 1.25 };
        Same(Q(0, 0, -10), h.Start);
        Same(Q(1.25, 10, 0), h.End);
    }
}

public class MetricThreadsTests
{
    [Theory]
    [InlineData("M8x1.25")]
    [InlineData("m8 x 1.25")]
    [InlineData("M8×1.25")]
    [InlineData("M8")]
    public void A_size_is_found_however_it_is_written(string size)
    {
        var t = MetricThreads.Find(size)!;
        Assert.Equal("M8x1.25", t.Size);
        Assert.Equal((8.0, 1.25, 6.8), (t.MajorMm, t.PitchMm, t.TapDrillMm));
        Assert.Equal(6.466, t.MinorMm, 3);
    }

    [Fact]
    public void Fine_pitches_and_trailing_zeros_are_their_own_sizes()
    {
        Assert.Equal("M8x1", MetricThreads.Find("M8x1.0")!.Size);
        Assert.Equal("M6x1", MetricThreads.Canonical("M6x1.0"));
        Assert.Null(MetricThreads.Find("M7"));
        Assert.Null(MetricThreads.Find("bolt"));
        Assert.Null(MetricThreads.Canonical("Ø5.0"));
    }

    [Fact]
    public void A_hole_fits_by_its_tap_drill_and_a_shaft_by_its_major_diameter()
    {
        Assert.Equal(new[] { "M8x1.25" }, MetricThreads.Fitting(6.8, hole: true).Select(t => t.Size));
        Assert.Equal(new[] { "M8x1.25" }, MetricThreads.Fitting(6.805, hole: true).Select(t => t.Size));
        Assert.Empty(MetricThreads.Fitting(6.75, hole: true));
        Assert.Equal(new[] { "M8x1.25", "M8x1" }, MetricThreads.Fitting(8, hole: false).Select(t => t.Size));
        Assert.Empty(MetricThreads.Fitting(10, hole: true));
        Assert.Equal("M12x1.75", MetricThreads.Nearest(10, hole: true).Size);
    }

    [Fact]
    public void A_size_not_in_the_table_names_the_nearest_three()
    {
        Assert.Equal(new[] { "M6x1", "M8x1.25", "M8x1" }, MetricThreads.NearestNames("M7"));
        Assert.Equal(3, MetricThreads.NearestNames("thread").Count);
    }
}

public class CurveChainsTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    [Fact]
    public void Lines_meeting_either_way_round_make_one_chain_with_its_free_ends()
    {
        var chain = CurveChains.Join(new[] { ModelCurve.Line(Q(0, 0, 0), Q(10, 0, 0)), ModelCurve.Line(Q(10, 20, 0), Q(10, 0, 0)) });
        Assert.True(chain.Connected);
        Assert.False(chain.Closed);
        Assert.Equal(30, chain.LengthMm, 9);
        Assert.Equal(new[] { 0.0, 10 }, new[] { chain.Start, chain.End }.Select(p => p.X).OrderBy(x => x));
        Assert.Equal(new[] { 0.0, 20 }, new[] { chain.Start, chain.End }.Select(p => p.Y).OrderBy(y => y));
    }

    [Fact]
    public void A_gap_is_measured_from_the_chains_open_end()
    {
        var chain = CurveChains.Join(new[] { ModelCurve.Line(Q(0, 0, 0), Q(10, 0, 0)), ModelCurve.Line(Q(10.5, 0, 0), Q(20, 0, 0)) });
        Assert.False(chain.Connected);
        Assert.Equal(0.5, chain.GapMm, 9);
    }

    [Fact]
    public void A_square_and_a_circle_are_closed()
    {
        var square = new[]
        {
            ModelCurve.Line(Q(0, 0, 0), Q(10, 0, 0)), ModelCurve.Line(Q(10, 0, 0), Q(10, 10, 0)),
            ModelCurve.Line(Q(0, 10, 0), Q(10, 10, 0)), ModelCurve.Line(Q(0, 10, 0), Q(0, 0, 0)),
        };
        Assert.True(CurveChains.Join(square).Closed);
        Assert.True(CurveChains.Join(new[] { ModelCurve.Circle(Q(0, 0, 0), new Vector3(0, 0, 1), 5) }).Closed);
    }

    [Fact]
    public void Samples_run_along_a_line_from_end_to_end()
    {
        var points = CurveChains.Samples(ModelCurve.Line(Q(0, 0, 0), Q(16, 0, 0)));
        Assert.Equal(17, points.Count);
        Assert.Equal(Enumerable.Range(0, 17).Select(i => (double)i), points.Select(p => p.X));
    }
}
