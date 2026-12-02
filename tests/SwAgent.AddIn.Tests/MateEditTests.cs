using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class MateEditTests : MateTestBase
{
    public MateEditTests()
    {
        Asm.OnMate = (_, _) => Move(Block, 15, 0, 0);
        Add(MateType.Distance, Side(Ref(BlockLeft)), Side(Ref(PlateLeft)), distance: 15);
        Asm.OnMate = null;
    }

    MateEditResult Edit(MateEditRequest r)
    {
        r.Document = "stand.SLDASM";
        return Run(new MateEditOperation(Services), r);
    }

    [Fact]
    public void A_new_distance_is_measured_and_reported_as_changed()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        var r = Edit(new MateEditRequest { Mate = "Distance1", DistanceMm = 25 });
        Assert.Equal(25, r.Mate.DistanceMm);
        Assert.Equal(25, r.Measured.Single().Measured, 9);
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal("distance_mm", changed.Property);
        Assert.Equal("15", changed.Before);
        Assert.Equal("25", changed.After);
    }

    [Fact]
    public void A_value_that_does_not_hold_is_put_back_with_the_block()
    {
        Asm.OnMate = (_, m) => { if (m.Facts.DistanceMm == 25) Move(Block, 3, 0, 0); };
        var e = Fails(() => Edit(new MateEditRequest { Mate = "Distance1", DistanceMm = 25 }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal(15, Asm.MateItems.Single().Facts.DistanceMm);
        Assert.Equal(15, Block.Info.Transform.Origin.X, 9);
    }

    [Fact]
    public void Suppressing_imposes_nothing_and_is_checked_by_its_state()
    {
        var r = Edit(new MateEditRequest { Mate = "Distance1", Suppressed = true });
        Assert.True(r.Mate.Suppressed);
        Assert.Empty(r.Measured);
        Assert.Equal("suppressed", Assert.Single(r.Change.Changed).Property);
    }

    [Theory]
    [InlineData(null, 30.0, null, "/angle_deg")]
    [InlineData(null, null, null, "/mate")]
    public void A_value_the_mate_does_not_have_is_refused(double? distance, double? angle, bool? suppressed, string field)
    {
        var e = Fails(() => Edit(new MateEditRequest { Mate = "Distance1", DistanceMm = distance, AngleDeg = angle, Suppressed = suppressed }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
    }

    [Fact]
    public void A_mate_of_no_known_kind_takes_only_suppressed_and_is_named_by_its_SOLIDWORKS_type()
    {
        Asm.MateItems.Single().Facts.Type = null;
        Asm.MateItems.Single().Facts.SolidWorksType = "swMateUNKNOWN";
        var e = Fails(() => Edit(new MateEditRequest { Mate = "Distance1", Flip = true }));
        Assert.Contains("swMateUNKNOWN", e.Message);
        Assert.Contains("mate.delete", e.Message);
    }

    [Fact]
    public void SOLIDWORKS_refusing_the_edit_is_operation_failed()
    {
        Asm.EditMateRefused = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Edit(new MateEditRequest { Mate = "Distance1", DistanceMm = 20 })).Code);
    }

    [Fact]
    public void An_advanced_mate_is_suppressed_and_unsuppressed()
    {
        var entity = Doc.Add(ReferenceKind.Mate, new EntityInfo { Name = "Symmetric1", Geometry = GeometryType.Other });
        Asm.MateItems.Add(new FakeMate(entity, new MateFacts { Name = "Symmetric1", Kind = MateKind.Symmetric, SolidWorksType = "swMateSYMMETRIC" }, new[] { PlateLeft, BlockLeft }));
        var r = Run(new MateEditOperation(Services), new MateEditRequest { Document = "stand.SLDASM", Mate = "Symmetric1", Suppressed = true });
        Assert.True(r.Mate.Suppressed);
        r = Run(new MateEditOperation(Services), new MateEditRequest { Document = "stand.SLDASM", Mate = "Symmetric1", Suppressed = false });
        Assert.False(r.Mate.Suppressed);
    }

    [Fact]
    public void An_advanced_mates_other_values_are_refused_with_the_way_to_change_them()
    {
        var entity = Doc.Add(ReferenceKind.Mate, new EntityInfo { Name = "Width1", Geometry = GeometryType.Other });
        Asm.MateItems.Add(new FakeMate(entity, new MateFacts { Name = "Width1", Kind = MateKind.Width, SolidWorksType = "swMateWIDTH" }, new[] { PlateLeft, BlockLeft }));
        var e = Fails(() => Run(new MateEditOperation(Services), new MateEditRequest { Document = "stand.SLDASM", Mate = "Width1", DistanceMm = 3 }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("mate.delete", e.Message);
    }
}
