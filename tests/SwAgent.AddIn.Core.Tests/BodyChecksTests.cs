using System;
using System.Collections.Generic;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class BodyChecksTests
{
    [Fact]
    public void A_persistent_id_and_a_name_pack_and_read_back_apart()
    {
        Assert.True(BodyIds.TryRead(BodyIds.FromPersistId(new byte[] { 9, 8, 7 }), out var id, out var name));
        Assert.Equal(new byte[] { 9, 8, 7 }, id);
        Assert.Null(name);
        Assert.True(BodyIds.TryRead(BodyIds.FromName("Boss-Extrude1"), out id, out name));
        Assert.Null(id);
        Assert.Equal("Boss-Extrude1", name);
        Assert.False(BodyIds.TryRead(new byte[] { 3, 1 }, out _, out _));
        Assert.False(BodyIds.TryRead(new byte[] { 1 }, out _, out _));
        Assert.Throws<ArgumentException>(() => BodyIds.FromName(""));
    }

    [Fact]
    public void Volumes_are_the_same_within_a_relative_tolerance()
    {
        Assert.True(BodyChecks.SameVolume(8000, 8000.004));
        Assert.False(BodyChecks.SameVolume(8000, 8000.1));
        Assert.True(BodyChecks.SameVolume(0, 0));
        Assert.False(BodyChecks.SameVolume(8000, 8000.004, 1e-9));
    }

    [Theory]
    [InlineData(BodyBoolean.Add, 12000, true)]
    [InlineData(BodyBoolean.Add, 7000, false)]
    [InlineData(BodyBoolean.Add, 17000, false)]
    [InlineData(BodyBoolean.Subtract, 4000, true)]
    [InlineData(BodyBoolean.Subtract, 9000, false)]
    [InlineData(BodyBoolean.Subtract, 0, false)]
    [InlineData(BodyBoolean.Common, 4000, true)]
    [InlineData(BodyBoolean.Common, 8500, false)]
    public void A_combines_volume_is_bounded_by_its_bodies(BodyBoolean op, double measured, bool ok)
    {
        string? why = BodyChecks.CombineBounds(op, 8000, new[] { 8000.0 }, measured);
        Assert.Equal(ok, why == null);
    }

    [Fact]
    public void A_centre_moves_by_a_translation_or_turns_about_an_axis_through_a_point()
    {
        var c = new Point3(10, 10, 10);
        var moved = BodyChecks.Moved(c, new Vector3(50, 0, 0), null);
        Assert.Equal((60.0, 10.0, 10.0), (moved.X, moved.Y, moved.Z));
        var turned = BodyChecks.Moved(c, null, new BodyRotation { Axis = BodyAxis.Z, AngleDeg = 90 });
        Assert.Equal(-10, turned.X, 9);
        Assert.Equal(10, turned.Y, 9);
        Assert.Equal(10, turned.Z, 9);
        var about = BodyChecks.Moved(c, null, new BodyRotation { Axis = BodyAxis.X, Point = new Point3(0, 10, 0), AngleDeg = 180 });
        Assert.Equal(10, about.X, 9);
        Assert.Equal(10, about.Y, 9);
        Assert.Equal(-10, about.Z, 9);
    }

    [Fact]
    public void Bodies_match_by_kind_size_and_centre()
    {
        var expected = new List<BodySignature> { new BodySignature(BodyKind.Solid, 8000, new Point3(10, 10, 10)), new BodySignature(BodyKind.Solid, 8000, new Point3(20, 10, 10)) };
        var actual = new List<BodySignature> { new BodySignature(BodyKind.Solid, 8000, new Point3(20, 10, 10)), new BodySignature(BodyKind.Solid, 8000, new Point3(10, 10, 10.00001)) };
        var (missing, extra) = BodyChecks.Match(expected, actual);
        Assert.Empty(missing);
        Assert.Empty(extra);
        actual[0] = new BodySignature(BodyKind.Surface, 8000, new Point3(20, 10, 10));
        (missing, extra) = BodyChecks.Match(expected, actual);
        Assert.Equal(new[] { 1 }, missing);
        Assert.Equal(new[] { 0 }, extra);
    }
}
