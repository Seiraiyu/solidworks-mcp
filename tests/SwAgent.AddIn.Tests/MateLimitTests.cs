using System;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class MateLimitTests : MateTestBase
{
    MateAddResult AddLimited(double distance, double? min, double? max, MateType type = MateType.Distance, double? angle = null, double? minDeg = null, double? maxDeg = null) =>
        Run(new MateAddOperation(Services), new MateAddRequest
        {
            Document = "stand.SLDASM", Type = type, Entities = { Side(Ref(BlockLeft)), Side(Ref(PlateLeft)) },
            DistanceMm = type == MateType.Distance ? distance : null, AngleDeg = angle, MinMm = min, MaxMm = max, MinDeg = minDeg, MaxDeg = maxDeg,
        });

    [Theory]
    [InlineData(10.0, 5.0, null, "/max_mm")]
    [InlineData(10.0, null, 15.0, "/min_mm")]
    [InlineData(10.0, 15.0, 5.0, "/min_mm")]
    [InlineData(20.0, 5.0, 15.0, "/distance_mm")]
    public void Limits_come_in_pairs_in_order_around_the_value(double distance, double? min, double? max, string field)
    {
        var e = Fails(() => AddLimited(distance, min, max));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.Empty(Asm.Calls);
    }

    [Fact]
    public void Limits_in_mm_are_for_distance_mates_only()
    {
        var e = Fails(() => AddLimited(0, 5, 15, MateType.Coincident));
        Assert.Equal("/min_mm", e.Error.Details!["field"]);
    }

    [Fact]
    public void Limits_in_degrees_are_for_angle_mates_only()
    {
        var e = Fails(() => AddLimited(10, null, null, MateType.Distance, minDeg: 0, maxDeg: 90));
        Assert.Equal("/min_deg", e.Error.Details!["field"]);
    }

    [Fact]
    public void A_limit_distance_mate_is_made_with_its_limits()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        LimitAt(15);
        var r = AddLimited(10, 5, 15);
        Assert.Equal((5.0, 15.0), (r.Mate.MinMm!.Value, r.Mate.MaxMm!.Value));
        var made = Asm.MateItems.Single().Facts;
        Assert.Equal((5.0, 15.0), (made.MinMm!.Value, made.MaxMm!.Value));
    }

    [Fact]
    public void mate_edit_sets_new_limits()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        LimitAt(15);
        AddLimited(10, 5, 15);
        Asm.OnMate = null;
        var r = Run(new MateEditOperation(Services), new MateEditRequest { Document = "stand.SLDASM", Mate = Asm.MateItems.Single().Facts.Name, MinMm = 2, MaxMm = 30 });
        Assert.Equal((2.0, 30.0), (r.Mate.MinMm!.Value, r.Mate.MaxMm!.Value));
    }

    [Fact]
    public void A_limit_mate_reports_its_value_within_the_limits()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        LimitAt(15);
        var r = AddLimited(10, 5, 15);
        Assert.Contains(r.Measured, m => m.Condition == "distance_within_limits_mm" && m.Measured == 10);
    }

    [Fact]
    public void Limits_SOLIDWORKS_did_not_keep_fail_the_check_and_the_mate_is_deleted()
    {
        Asm.OnMate = (asm, m) => { Move(Block, 10, 0, 0); m.Facts.MinMm = 0; m.Facts.MaxMm = 0; };
        var e = Fails(() => AddLimited(10, 5, 15));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("min_mm", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void The_fake_drag_moves_a_component_and_says_so()
    {
        var to = MateDriveTarget(Block, 5);
        var outcome = Asm.Drag(Block.Entity, to);
        Assert.True(outcome.Moved);
        Assert.Equal(5, Block.Info.Transform.Origin.X, 9);
        Assert.Contains("drag block-1", Asm.Calls);
    }

    [Fact]
    public void A_failed_edit_that_gave_a_plain_mate_limits_leaves_it_plain()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        Add(MateType.Distance, Side(Ref(BlockLeft)), Side(Ref(PlateLeft)), distance: 10);
        Asm.OnMate = (_, m) => { if (m.Facts.MinMm == 5) m.Facts.MinMm = 4; };
        var e = Fails(() => Run(new MateEditOperation(Services), new MateEditRequest { Document = "stand.SLDASM", Mate = Asm.MateItems.Single().Facts.Name, MinMm = 5, MaxMm = 15 }));
        Assert.Equal("min_mm", e.Error.Details!["check"]);
        var facts = Asm.MateItems.Single().Facts;
        Assert.Null(facts.MinMm);
        Assert.Null(facts.MaxMm);
    }

    void LimitAt(double max) => Asm.OnDrag = (c, to) =>
    {
        double wanted = to.Origin.X - c.Info.Transform.Origin.X;
        double room = max - (c.Info.Transform.Origin.X + 0);
        Move(c, Math.Min(wanted, room), 0, 0);
        return true;
    };

    [Fact]
    public void Driven_past_its_upper_limit_a_limit_mate_stops_there_and_the_block_is_put_back()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        LimitAt(15);
        var r = AddLimited(10, 5, 15);
        var driven = r.Measured.Single(m => m.Condition == "driven_distance_mm");
        Assert.Equal(15, driven.Expected, 9);
        Assert.Equal(15, driven.Measured, 9);
        Assert.Contains("block-1", r.Drive);
        Assert.Equal(10, Block.Info.Transform.Origin.X, 9);
    }

    [Fact]
    public void A_limit_that_does_not_stop_the_drive_fails_and_the_mate_is_deleted()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        Asm.OnDrag = (c, to) => { Move(c, to.Origin.X - c.Info.Transform.Origin.X, 0, 0); return true; };
        var e = Fails(() => AddLimited(10, 5, 15));
        Assert.Equal("driven_distance_mm", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void A_drive_SOLIDWORKS_does_not_make_leaves_a_static_check_and_says_why()
    {
        Asm.OnMate = (_, _) => Move(Block, 10, 0, 0);
        Asm.OnDrag = (_, _) => false;
        var r = AddLimited(10, 5, 15);
        Assert.DoesNotContain(r.Measured, m => m.Condition == "driven_distance_mm");
        Assert.Contains("checked by reading them back only", r.Drive);
    }

    static Transform MateDriveTarget(FakeComponent c, double dx) =>
        SwAgent.AddIn.Core.MateDrive.Translated(c.Info.Transform, new Vector3(dx, 0, 0));
}
