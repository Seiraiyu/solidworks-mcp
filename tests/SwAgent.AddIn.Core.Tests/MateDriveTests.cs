using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class MateDriveTests
{
    static Transform At(double x, double y, double z) => new Transform
    {
        Origin = new Point3(x, y, z), XAxis = new Vector3(1, 0, 0), YAxis = new Vector3(0, 1, 0), ZAxis = new Vector3(0, 0, 1),
    };

    [Fact]
    public void A_slide_is_signed_along_the_direction()
    {
        Assert.Equal(5, MateDrive.SlideMm(At(0, 0, 0), At(0, 0, 5), new Vector3(0, 0, 2)), 9);
        Assert.Equal(-5, MateDrive.SlideMm(At(0, 0, 0), At(0, 0, 5), new Vector3(0, 0, -1)), 9);
    }

    [Theory]
    [InlineData(30.0)]
    [InlineData(-45.0)]
    [InlineData(170.0)]
    public void A_turn_about_an_axis_reads_back_signed(double deg)
    {
        var axis = new Vector3(0, 0, 1);
        var turned = MateDrive.Turned(At(10, 0, 0), new Point3(0, 0, 0), axis, deg);
        Assert.Equal(deg, MateDrive.TurnDeg(At(10, 0, 0), turned, axis), 6);
        Assert.Equal(10, System.Math.Sqrt(turned.Origin.X * turned.Origin.X + turned.Origin.Y * turned.Origin.Y), 9);
    }

    [Fact]
    public void A_turn_about_the_x_axis_is_read_from_the_z_axis()
    {
        var axis = new Vector3(1, 0, 0);
        Assert.Equal(20, MateDrive.TurnDeg(At(0, 0, 0), MateDrive.Turned(At(0, 0, 0), new Point3(0, 0, 0), axis, 20), axis), 6);
    }

    [Fact]
    public void Couplings_compare_sizes_to_the_tolerances()
    {
        var turn = MateDrive.Turn("driven_turn_deg", -5, 5.004);
        Assert.Equal((5.0, 5.004, 0.01), (turn.Expected, turn.Measured, turn.Tolerance));
        Assert.Null(MateGeometry.Failing(new[] { turn }));
        var slide = MateDrive.Slide("rack_slide_mm", 1.7453, -1.7473);
        Assert.Equal("rack_slide_mm", MateGeometry.Failing(new[] { slide })!.Condition);
    }

    [Fact]
    public void Two_steps_must_couple_the_same_way()
    {
        Assert.Null(MateGeometry.Failing(new[] { MateDrive.Sense("turn_sense", -0.5, -0.5) }));
        Assert.Equal("turn_sense", MateGeometry.Failing(new[] { MateDrive.Sense("turn_sense", -0.5, 0.5) })!.Condition);
    }
}
