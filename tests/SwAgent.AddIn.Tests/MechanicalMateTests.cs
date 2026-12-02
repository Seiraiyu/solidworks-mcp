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
    public void Gear_2_turns_half_as_far_as_gear_1()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        var r = Gear(reverse: true);
        Assert.Equal(MateKind.Gear, r.Mate.Kind);
        Assert.Equal(0.5, r.Mate.Ratio);
        Assert.True(r.Mate.Reverse);
        Assert.Equal(new[] { "driven_turn_deg", "driven_turn_deg_back", "turn_sense" }, r.Measured.Select(m => m.Condition));
        Assert.Equal(5, r.Measured[0].Measured, 6);
        Assert.Equal(2.5, r.Measured[1].Measured, 6);
        Assert.StartsWith("driven", r.Drive);
        Assert.DoesNotContain(Asm.MateItems, m => m.Facts.Type == MateType.Angle);
    }

    [Fact]
    public void A_gear_that_turns_the_wrong_amount_is_deleted()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 3));
        var e = Fails(() => Gear());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("driven_turn_deg", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void A_held_gear_is_checked_statically_and_says_so()
    {
        var r = Gear();
        Assert.StartsWith("not driven:", r.Drive);
        Assert.Empty(r.Measured);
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

public class MateRackPinionTests : MechanicalMateTestBase
{
    AdvancedMateResult RackPinion(double? diameter = 20, double? perTurn = null, FakeEntity? rack = null) =>
        Run(new MateRackPinionOperation(Services) { Planes = (_, _, p, c) => PlaneOf(p, c) }, new MateRackPinionRequest
        {
            Document = "stand.SLDASM", Rack = Side(Ref(rack ?? RackEdge)), Pinion = Side(Ref(Gear1Side)), PinionDiameterMm = diameter, DistancePerTurnMm = perTurn,
        });

    [Fact]
    public void Ten_degrees_of_a_20_mm_pinion_slides_the_rack_pi_x_20_x_10_over_360()
    {
        Solve(Gear1, d => Move(Rack, -d * Math.PI * 20 / 360, 0, 0));
        var r = RackPinion();
        Assert.Equal(20, r.Mate.PinionDiameterMm);
        Assert.Equal(Math.PI * 20 * 10 / 360, r.Measured.Single(m => m.Condition == "rack_slide_mm").Measured, 6);
        Assert.Contains(r.Measured, m => m.Condition == "slide_sense" && m.Measured == 1);
    }

    [Fact]
    public void A_rack_off_by_a_tenth_fails_and_is_deleted()
    {
        Solve(Gear1, d => Move(Rack, -d * Math.PI * 22 / 360, 0, 0));
        Assert.Equal("rack_slide_mm", Fails(() => RackPinion()).Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void Travel_per_turn_reads_back_as_given()
    {
        Solve(Gear1, d => Move(Rack, -d * 50.0 / 360, 0, 0));
        var r = RackPinion(diameter: null, perTurn: 50);
        Assert.Equal(50, r.Mate.DistancePerTurnMm);
    }

    [Fact]
    public void Exactly_one_value()
    {
        Assert.Equal("/pinion_diameter_mm", Fails(() => RackPinion(diameter: 20, perTurn: 50)).Error.Details!["field"]);
        Assert.Equal("/pinion_diameter_mm", Fails(() => RackPinion(diameter: null)).Error.Details!["field"]);
    }

    [Fact]
    public void A_face_is_not_a_rack() => Assert.Equal(ErrorCode.InvalidArgument, Fails(() => RackPinion(rack: BlockFront)).Code);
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
    public void Both_fixed_is_refused()
    {
        var e = Fails(() => Screw(a: PlateHole, b: BoltSide));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/entities/1", e.Error.Details!["field"]);
    }

    [Fact]
    public void A_pitch_must_be_positive() => Assert.Equal("/distance_per_turn_mm", Fails(() => Screw(perTurn: -1)).Error.Details!["field"]);
}

public class MateCamTests : MechanicalMateTestBase
{
    // The cam's centre is 5 mm off its pivot along +x; turned theta, it rises 5 sin(theta), and a follower that keeps
    // touching rises with it.
    double _theta;

    void FollowerKeepsTouching() => Solve(Cam, d =>
    {
        _theta += d;
        double want = 315 + 5 * Math.Sin(_theta * Math.PI / 180);
        Move(Follower, 0, want - FollowerBottom.Info.Origin!.Y, 0);
    });

    AdvancedMateResult CamMate(FakeEntity? follower = null) =>
        Run(new MateCamOperation(Services) { Planes = (_, _, p, c) => PlaneOf(p, c) }, new MateCamRequest
        {
            Document = "stand.SLDASM", CamFaces = { Side(Ref(CamSide)) }, Follower = Side(Ref(follower ?? FollowerBottom)),
        });

    [Fact]
    public void The_follower_touches_the_cam_at_rest_and_at_each_step()
    {
        FollowerKeepsTouching();
        var r = CamMate();
        Assert.Equal(new[] { "touching_mm", "touching_mm_driven", "touching_mm_driven_back" }, r.Measured.Select(m => m.Condition));
        Assert.All(r.Measured, m => Assert.True(m.Measured < 1e-9, m.Condition));
        Assert.StartsWith("driven: cam-1", r.Drive);
    }

    [Fact]
    public void A_follower_left_behind_fails_and_the_cam_mate_is_deleted()
    {
        Solve(Cam, _ => { });
        var e = Fails(() => CamMate());
        Assert.Equal("touching_mm_driven", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void An_edge_is_no_follower() => Assert.Equal(ErrorCode.InvalidArgument, Fails(() => CamMate(RackEdge)).Code);
}

public class MateHingeTests : MechanicalMateTestBase
{
    AdvancedMateResult Hinge(double? min = null, double? max = null, bool angle = false) =>
        Run(new MateHingeOperation(Services), new MateHingeRequest
        {
            Document = "stand.SLDASM",
            Concentric = { Side(Ref(PinSide)), Side(Ref(PlateHole)) },
            Coincident = { Side(Ref(PinBottom)), Side(Ref(PlateTop)) },
            Angle = angle ? new System.Collections.Generic.List<MateEntity> { Side(Ref(BlockFront)), Side(Ref(PlateFront)) } : null,
            MinDeg = min, MaxDeg = max,
        });

    [Fact]
    public void The_pin_stands_in_the_hole_on_the_plate()
    {
        Asm.OnMate = (_, m) => { if (m.Facts.Kind == MateKind.Hinge) Move(Pin, -40, 10, 10); };
        var r = Hinge();
        Assert.Equal(MateKind.Hinge, r.Mate.Kind);
        Assert.Contains(r.Measured, m => m.Condition == "axis_offset_mm");
        Assert.Contains(r.Measured, m => m.Condition == "distance_mm");
        Assert.Null(MateGeometry.Failing(r.Measured));
        Assert.StartsWith("not driven: a hinge", r.Drive);
    }

    [Fact]
    public void Limits_read_back()
    {
        Asm.OnMate = (_, m) => { if (m.Facts.Kind == MateKind.Hinge) Move(Pin, -40, 10, 10); };
        var r = Hinge(0, 90, angle: true);
        Assert.Equal((0.0, 90.0), (r.Mate.MinDeg!.Value, r.Mate.MaxDeg!.Value));
    }

    [Fact]
    public void A_pin_off_the_hole_fails() 
    {
        Asm.OnMate = (_, m) => { if (m.Facts.Kind == MateKind.Hinge) Move(Pin, -39, 10, 10); };
        Assert.Equal("axis_offset_mm", Fails(() => Hinge()).Error.Details!["check"]);
    }

    [Fact]
    public void Limits_need_the_angle_pair_and_an_order()
    {
        Assert.Equal("/angle", Fails(() => Hinge(0, 90)).Error.Details!["field"]);
        Assert.Equal("/min_deg", Fails(() => Hinge(90, 10, angle: true)).Error.Details!["field"]);
        Assert.Equal("/angle", Fails(() => Hinge(angle: true)).Error.Details!["field"]);
    }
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
    public void Free_is_the_default_and_percent_reads_back()
    {
        Assert.Equal(WidthOption.Free, Slot().Mate.Option);
        Assert.Equal(25, Slot(WidthOption.Percent, percent: 25).Mate.Percent);
    }

    [Fact]
    public void A_tilted_pin_fails()
    {
        Asm.OnMate = (_, m) => { if (m.Facts.Kind == MateKind.Slot) PinSide.Info.Axis = new Vector3(1, 0, 0); };
        Assert.Equal("axis_to_slot_deg", Fails(() => Slot()).Error.Details!["check"]);
    }

    [Fact]
    public void Values_go_with_their_option()
    {
        Assert.Equal("/distance_mm", Fails(() => Slot(WidthOption.Centred, distance: 5)).Error.Details!["field"]);
        Assert.Equal("/distance_mm", Fails(() => Slot(WidthOption.Distance)).Error.Details!["field"]);
        Assert.Equal("/percent", Fails(() => Slot(WidthOption.Percent, percent: 150)).Error.Details!["field"]);
    }
}
