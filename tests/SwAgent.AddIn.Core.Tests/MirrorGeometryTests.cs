using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class MirrorGeometryTests
{
    static readonly Point3 O = new Point3(0, 0, 0);
    static readonly Vector3 X = new Vector3(1, 0, 0);

    static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    [Fact]
    public void A_point_reflects_through_a_plane_off_the_origin()
    {
        var p = MirrorGeometry.Reflect(new Point3(30, 4, 5), new Point3(10, 0, 0), new Vector3(2, 0, 0));
        Assert.Equal(-10, p.X, 9);
        Assert.Equal(4, p.Y, 9);
        Assert.Equal(5, p.Z, 9);
    }

    [Fact]
    public void A_direction_reflects_only_across_the_normal()
    {
        var v = MirrorGeometry.Reflect(new Vector3(1, 1, 0), new Vector3(0, 1, 0));
        Assert.Equal(1, v.X, 9);
        Assert.Equal(-1, v.Y, 9);
    }

    [Fact]
    public void Every_copy_placement_is_right_handed_and_puts_the_centre_of_mass_at_its_reflection()
    {
        var seed = new Transform { Origin = new Point3(30, 0, 0) };
        var centre = new Point3(50, 10, 5);
        var list = MirrorGeometry.CopyPlacements(seed, centre, O, X);
        Assert.Equal(new[] { "x_flipped", "y_flipped", "z_flipped", "all_flipped" }, list.Select(c => c.Orientation));
        foreach (var (_, at) in list)
        {
            var z = Cross(at.XAxis, at.YAxis);
            Assert.Equal(at.ZAxis.X, z.X, 9);
            Assert.Equal(at.ZAxis.Y, z.Y, 9);
            Assert.Equal(at.ZAxis.Z, z.Z, 9);
            var landed = Placement.ToAssembly(at, new Point3(20, 10, 5));
            Assert.Equal(-50, landed.X, 9);
            Assert.Equal(10, landed.Y, 9);
            Assert.Equal(5, landed.Z, 9);
        }
        var xFlipped = list[0].At;
        Assert.Equal(-70, xFlipped.Origin.X, 9);
        Assert.Equal(1, xFlipped.XAxis.X, 9);
    }

    [Fact]
    public void A_copy_matches_the_placement_whose_axes_it_has()
    {
        var list = MirrorGeometry.CopyPlacements(new Transform { Origin = new Point3(30, 0, 0) }, new Point3(50, 10, 5), O, X);
        var actual = list[1].At;
        var (orientation, offset, _) = MirrorGeometry.MatchCopy(list, actual);
        Assert.Equal("y_flipped", orientation);
        Assert.Equal(0, offset, 9);
        var moved = new Transform { Origin = new Point3(actual.Origin.X + 0.5, actual.Origin.Y, actual.Origin.Z), XAxis = actual.XAxis, YAxis = actual.YAxis, ZAxis = actual.ZAxis };
        Assert.Equal(0.5, MirrorGeometry.MatchCopy(list, moved).OffsetMm, 9);
    }

    [Fact]
    public void A_copy_with_axes_no_mirror_gives_matches_nothing()
    {
        var list = MirrorGeometry.CopyPlacements(new Transform(), new Point3(5, 5, 5), O, X);
        var turned = new Transform { XAxis = new Vector3(0, 1, 0), YAxis = new Vector3(-1, 0, 0), ZAxis = new Vector3(0, 0, 1) };
        Assert.Null(MirrorGeometry.MatchCopy(list, turned).Orientation);
    }

    [Fact]
    public void An_opposite_hand_file_is_the_seeds_name_with_the_suffix_in_the_folder()
    {
        Assert.Equal(System.IO.Path.Combine(@"C:\out", "lbracket-mirror.SLDPRT"),
            MirrorGeometry.OppositeHandPath(@"C:\in\lbracket.SLDPRT", @"C:\out", "-mirror"));
    }

    [Fact]
    public void Volumes_compare_relatively()
    {
        Assert.True(MirrorGeometry.RelativeDifference(8000, 8000.000001) < MirrorGeometry.VolumeTolerance);
        Assert.False(MirrorGeometry.RelativeDifference(8000, 8000.1) < MirrorGeometry.VolumeTolerance);
    }
}
