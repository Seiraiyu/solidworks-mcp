using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>Plan 12.F, Task 3.</summary>
public class TableRecipesTests
{
    [Fact]
    public void Recipes_out_of_range_are_refused_and_each_is_said()
    {
        Assert.Contains("0 to 1", TableRecipes.Refusal(TableCallKind.RevisionTable, 2));
        Assert.Contains("0 to 2", TableRecipes.Refusal(TableCallKind.Revision, -1));
        Assert.Contains("0 to 3", TableRecipes.Refusal(TableCallKind.HoleTable, 4));
        Assert.Null(TableRecipes.Refusal(TableCallKind.HoleTable, 0));
        Assert.StartsWith("hole_table recipe 0: ", TableRecipes.Say(TableCallKind.HoleTable, 0));
    }

    [Fact]
    public void The_pass_pinned_what_it_found()
    {
        // 12.F diagnostic pass, run 20261202-164415-505-table-diagnostics, and the follow-up table-revision-probe.
        Assert.Equal(new[] { 0 }, TableRecipes.For(TableCallKind.RevisionTable));
        Assert.Equal(new[] { 0 }, TableRecipes.For(TableCallKind.Revision));
        Assert.Equal(new[] { 0 }, TableRecipes.For(TableCallKind.HoleTable));
        Assert.Equal(0, TableRecipes.Use(TableCallKind.HoleTable));
        Assert.Equal(1, TableRecipes.HoleXSign);
        Assert.Equal(1, TableRecipes.HoleYSign);
        Assert.False(TableRecipes.RevisionPropertyAfterRebuild);
        Assert.Contains("#97", TableRecipes.OptionGap("revision_property"));
        Assert.Null(TableRecipes.Gap(TableCallKind.Revision));
        Assert.Null(TableRecipes.OptionGap("date"));
        Assert.Null(TableRecipes.OptionGap("approved"));
        Assert.Null(TableRecipes.OptionGap("holes"));
        Assert.Null(TableRecipes.OptionGap("face"));
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(1, 0, 0)]
    [InlineData(2, 2, 1)]
    [InlineData(3, 1, 4)]
    public void Each_hole_recipe_says_its_marks(int recipe, int origin, int holes) =>
        Assert.Equal((origin, holes), TableRecipes.Marks(recipe));

    [Theory]
    [InlineData(0, "mm")]
    [InlineData(3, "in")]
    [InlineData(1, "cm")]
    [InlineData(5, "ft-in")]
    public void A_unit_has_its_short_name(int unit, string name) => Assert.Equal(name, TableRecipes.UnitName(unit));
}
