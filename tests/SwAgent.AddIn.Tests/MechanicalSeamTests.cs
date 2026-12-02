using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class MechanicalSeamTests : MateTestBase
{
    [Fact]
    public void A_gear_mate_holds_its_ratio_and_reverse()
    {
        var made = Asm.AddAdvancedMate(new AdvancedMateSpec
        {
            Kind = MateKind.Gear, RatioNumerator = 20, RatioDenominator = 40, Reverse = true,
            Groups = new[] { new object[] { PinSide }, new object[] { PlateHole } },
        }, out string? error, out _);
        Assert.Null(error);
        var info = MateChecks.Describe(Services.References, Doc, Asm, made!);
        Assert.Equal(0.5, info.Ratio);
        Assert.True(info.Reverse);
    }

    [Fact]
    public void A_rack_given_by_diameter_reads_pi_times_it_per_turn()
    {
        var made = Asm.AddAdvancedMate(new AdvancedMateSpec
        {
            Kind = MateKind.RackPinion, PinionDiameterMm = 20, Groups = new[] { new object[] { BlockFront }, new object[] { PinSide } },
        }, out _, out _);
        var info = MateChecks.Describe(Services.References, Doc, Asm, made!);
        Assert.Equal(20, info.PinionDiameterMm);
        Assert.Equal(System.Math.PI * 20, info.DistancePerTurnMm!.Value, 9);
    }

    [Fact]
    public void A_refused_selection_makes_nothing_and_names_itself()
    {
        Asm.RefusedRecipes.Add(0);
        var made = Asm.AddAdvancedMate(new AdvancedMateSpec
        {
            Kind = MateKind.Screw, Recipe = 0, DistancePerTurnMm = 1.5, Groups = new[] { new object[] { PinSide }, new object[] { PlateHole } },
        }, out string? error, out string recipe);
        Assert.Null(made);
        Assert.Equal("swAddMateError_IncorrectSelections", error);
        Assert.Equal("fake 0", recipe);
        Assert.Empty(Asm.MateItems);
    }

    [Theory]
    [InlineData(WidthOption.Free, 0)]
    [InlineData(WidthOption.Centred, 1)]
    [InlineData(WidthOption.Distance, 2)]
    [InlineData(WidthOption.Percent, 3)]
    public void Slot_options_map_both_ways(WidthOption option, int sw)
    {
        Assert.Equal(sw, SolidWorksCodes.SlotOption(option));
        Assert.Equal(option, SolidWorksCodes.SlotOptionOf(sw));
    }
}
