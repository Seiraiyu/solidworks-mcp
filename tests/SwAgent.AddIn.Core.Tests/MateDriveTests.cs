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

    [Fact]
    public void Translated_moves_the_origin_only()
    {
        var t = MateDrive.Translated(At(1, 2, 3), new Vector3(10, 0, 0));
        Assert.Equal(11, t.Origin.X, 9);
        Assert.Equal(1, t.XAxis.X, 9);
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
}
