using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class AdvancedMateSeamTests : MateTestBase
{
    [Fact]
    public void The_fake_makes_an_advanced_mate_with_every_entity_and_its_kind()
    {
        var spec = new AdvancedMateSpec { Kind = MateKind.Symmetric, Groups = new[] { new object[] { BlockLeft, PinSide }, new object[] { PlateLeft } } };
        var made = Asm.AddAdvancedMate(spec, out string? error, out string recipe);
        Assert.NotNull(made);
        Assert.Null(error);
        Assert.Equal("fake", recipe);
        var m = Asm.MateItems.Single();
        Assert.Equal(MateKind.Symmetric, m.Facts.Kind);
        Assert.Equal(3, m.Sides.Count);
        Assert.Contains("mate symmetric", Asm.Calls);
    }
}

public class AdvancedMateBaseTests
{
    [Fact]
    public void The_base_is_an_assembly_change() =>
        Assert.True(typeof(AssemblyChangeOperation<MateSymmetricRequest, AdvancedMateResult>).IsAssignableFrom(typeof(AdvancedMateOperation<MateSymmetricRequest>)));
}
