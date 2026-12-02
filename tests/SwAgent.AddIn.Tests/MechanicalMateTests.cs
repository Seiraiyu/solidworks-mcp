using System;
using System.Linq;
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
