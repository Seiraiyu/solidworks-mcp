using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class MateGearTests : MechanicalMateTestBase
{
    AdvancedMateResult Gear(double ra = 20, double rb = 40, bool? reverse = null, FakeEntity? a = null, FakeEntity? b = null) =>
        Run(new MateGearOperation(Services) { Planes = (_, _, p, c) => PlaneOf(p, c) }, new MateGearRequest
        {
            Document = "stand.SLDASM", Entities = { Side(Ref(a ?? Gear1Side)), Side(Ref(b ?? Gear2Side)) }, RatioA = ra, RatioB = rb, Reverse = reverse,
        });

    [Fact]
    public void A_gear_reads_its_ratio_as_SOLIDWORKS_holds_it_b_over_a_and_its_reverse()
    {
        var r = Gear(reverse: true);
        Assert.Equal(MateKind.Gear, r.Mate.Kind);
        Assert.Equal(2, r.Mate.Ratio);
        Assert.True(r.Mate.Reverse);
    }

    [Fact]
    public void A_gear_is_checked_statically_and_drive_names_the_issue()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        var r = Gear();
        Assert.StartsWith("not driven:", r.Drive);
        Assert.Contains("#70", r.Drive);
        Assert.Empty(r.Measured);
        Assert.DoesNotContain(Asm.Calls, c => c == "mate angle");
    }

    [Fact]
    public void A_gear_that_holds_another_ratio_fails_and_is_deleted()
    {
        Asm.HeldValues = f => f.Ratio = 3;
        var e = Fails(() => Gear());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("ratio", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void A_fixed_gear_is_refused_before_SOLIDWORKS_is_asked()
    {
        var e = Fails(() => Gear(b: BoltSide));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/entities/1", e.Error.Details!["field"]);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("mate", StringComparison.Ordinal));
    }

    [Fact]
    public void A_flat_face_is_not_a_gear() =>
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Gear(b: BlockFront)).Code);

    [Fact]
    public void Ratios_must_be_positive() => Assert.Equal("/ratio_b", Fails(() => Gear(rb: 0)).Error.Details!["field"]);
}
public class MateGapTests : MechanicalMateTestBase
{
    /// <summary>A kind 12.B's diagnostic pass could not make: refused with its issue before anything is resolved or selected.</summary>
    void Refused(Func<AdvancedMateResult> run, string issue)
    {
        var e = Fails(() => run());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains(issue, e.Error.Message);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("mate", StringComparison.Ordinal));
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void Rack_and_pinion_is_refused_with_its_gap() => Refused(() => Run(new MateRackPinionOperation(Services), new MateRackPinionRequest
    {
        Document = "stand.SLDASM", Rack = Side(Ref(RackEdge)), Pinion = Side(Ref(Gear1Side)), PinionDiameterMm = 20,
    }), "#69");

    [Fact]
    public void Cam_is_refused_with_its_gap() => Refused(() => Run(new MateCamOperation(Services), new MateCamRequest
    {
        Document = "stand.SLDASM", CamFaces = { Side(Ref(CamSide)) }, Follower = Side(Ref(FollowerBottom)),
    }), "#67");

    [Fact]
    public void Hinge_is_refused_with_its_gap() => Refused(() => Run(new MateHingeOperation(Services), new MateHingeRequest
    {
        Document = "stand.SLDASM", Concentric = { Side(Ref(PinSide)), Side(Ref(PlateHole)) }, Coincident = { Side(Ref(PinBottom)), Side(Ref(PlateTop)) },
    }), "#68");
}
public class MateScrewTests : MechanicalMateTestBase
{
    static readonly Point3 BoltAxis = new Point3(0, 200, 0);

    AdvancedMateResult Screw(double perTurn = 1.5, FakeEntity? a = null, FakeEntity? b = null) =>
        Run(new MateScrewOperation(Services) { Planes = (_, _, p, c) => PlaneOf(p, c) }, new MateScrewRequest
        {
            Document = "stand.SLDASM", Entities = { Side(Ref(a ?? NutHole)), Side(Ref(b ?? BoltSide)) }, DistancePerTurnMm = perTurn,
        });

    [Fact]
    public void The_nut_advances_1_5_mm_per_turn_on_the_fixed_bolt()
    {
        Solve(Nut, d => Move(Nut, 0, 0, d * 1.5 / 360), BoltAxis);
        var r = Screw();
        Assert.Equal(1.5, r.Mate.DistancePerTurnMm);
        Assert.Contains(r.Measured, m => m.Condition == "axis_offset_mm" && m.Measured < 1e-9);
        Assert.Equal(1.5 * 10 / 360, r.Measured.Single(m => m.Condition == "screw_slide_mm").Measured, 9);
        Assert.StartsWith("driven: nut-1", r.Drive);
    }

    [Fact]
    public void A_nut_that_advances_twice_as_far_fails()
    {
        Solve(Nut, d => Move(Nut, 0, 0, d * 3.0 / 360), BoltAxis);
        Assert.Equal("screw_slide_mm", Fails(() => Screw()).Error.Details!["check"]);
    }

    [Fact]
    public void A_nut_that_advances_twice_as_far_on_the_first_step_fails_when_the_second_is_held()
    {
        Solve(Nut, d => Move(Nut, 0, 0, d * 3.0 / 360), BoltAxis, turns: 1);
        var e = Fails(() => Screw());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("screw_slide_mm", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void A_nut_that_advances_right_on_the_first_step_passes_on_it_when_the_second_is_held()
    {
        Solve(Nut, d => Move(Nut, 0, 0, d * 1.5 / 360), BoltAxis, turns: 1);
        var r = Screw();
        Assert.Equal(1.5 * 10 / 360, r.Measured.Single(m => m.Condition == "screw_slide_mm").Measured, 9);
        Assert.DoesNotContain(r.Measured, m => m.Condition == "screw_slide_mm_back");
        Assert.StartsWith("driven: nut-1", r.Drive);
        Assert.Contains("the second step was held", r.Drive);
    }

    [Fact]
    public void A_nut_its_other_mates_hold_is_kept_and_checked_statically()
    {
        var r = Screw();
        Assert.Contains(Asm.MateItems, m => m.Facts.Kind == MateKind.Screw);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("delete Screw", StringComparison.Ordinal));
        Assert.Equal(1.5, r.Mate.DistancePerTurnMm);
        Assert.Contains(r.Measured, m => m.Condition == "axis_offset_mm" && m.Measured < 1e-9);
        Assert.DoesNotContain(r.Measured, m => m.Condition.StartsWith("screw_slide_mm", StringComparison.Ordinal));
        Assert.StartsWith("not driven:", r.Drive);
        Assert.Contains("its other mates hold it", r.Drive);
        Assert.Contains("checked statically", r.Drive);
    }

    [Fact]
    public void Both_fixed_is_refused()
    {
        var e = Fails(() => Screw(a: PlateHole, b: BoltSide));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/entities/1", e.Error.Details!["field"]);
    }

    [Fact]
    public void A_screw_that_holds_another_advance_fails_and_is_deleted()
    {
        Asm.HeldValues = f => f.DistancePerTurnMm = 1;
        var e = Fails(() => Screw());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("distance_per_turn_mm", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void A_pitch_must_be_positive() => Assert.Equal("/distance_per_turn_mm", Fails(() => Screw(perTurn: -1)).Error.Details!["field"]);
}

public class MateSlotTests : MechanicalMateTestBase
{
    internal readonly FakeEntity SlotEnd;

    public MateSlotTests()
    {
        SlotEnd = Asm.AddEntity("plate-1", ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Cylinder, Origin = new Point3(30, 10, 5), Axis = Z, RadiusMm = 5 });
    }

    AdvancedMateResult Slot(WidthOption? option = null, double? distance = null, double? percent = null) =>
        Run(new MateSlotOperation(Services), new MateSlotRequest
        {
            Document = "stand.SLDASM", Slot = Side(Ref(SlotEnd)), Other = Side(Ref(PinSide)), Option = option, DistanceMm = distance, Percent = percent,
        });

    [Fact]
    public void A_centred_pin_stands_square_in_the_slot()
    {
        var r = Slot(WidthOption.Centred);
        Assert.Equal(WidthOption.Centred, r.Mate.Option);
        Assert.Equal("axis_to_slot_deg", Assert.Single(r.Measured).Condition);
        Assert.StartsWith("not driven: a slot", r.Drive);
    }

    [Fact]
    public void Free_is_the_default_and_distance_reads_back()
    {
        Assert.Equal(WidthOption.Free, Slot().Mate.Option);
        Assert.Equal(5, Slot(WidthOption.Distance, distance: 5).Mate.DistanceMm);
    }

    [Fact]
    public void Percent_is_refused_with_its_gap_before_anything_is_made()
    {
        var e = Fails(() => Slot(WidthOption.Percent, percent: 25));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#72", e.Error.Message);
        Assert.Equal("/option", e.Error.Details!["field"]);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("mate", StringComparison.Ordinal));
    }

    [Fact]
    public void A_tilted_pin_fails()
    {
        Asm.OnMate = (_, m) => { if (m.Facts.Kind == MateKind.Slot) PinSide.Info.Axis = new Vector3(1, 0, 0); };
        Assert.Equal("axis_to_slot_deg", Fails(() => Slot()).Error.Details!["check"]);
    }

    [Fact]
    public void A_slot_that_holds_another_distance_fails_and_is_deleted()
    {
        Asm.HeldValues = f => f.DistanceMm = 0;
        var e = Fails(() => Slot(WidthOption.Distance, distance: 5));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("distance_mm", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void Values_go_with_their_option()
    {
        Assert.Equal("/distance_mm", Fails(() => Slot(WidthOption.Centred, distance: 5)).Error.Details!["field"]);
        Assert.Equal("/distance_mm", Fails(() => Slot(WidthOption.Distance)).Error.Details!["field"]);
        Assert.Equal("/percent", Fails(() => Slot(WidthOption.Centred, percent: 25)).Error.Details!["field"]);
    }
}
