using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ComponentRecipesTests
{
    // 12.C's diagnostic pass (run 20261202-121129-244): every selection recipe returned null for both kinds, and none crashed.
    // The copy probe (run 20261202-122451-274) made nothing at mirror 1, so the opposite-hand probe was not run (Q1564, Q1594).
    [Theory]
    [InlineData(ComponentMirrorKind.Copy, "#76", "failed at mirror 1")]
    [InlineData(ComponentMirrorKind.OppositeHand, "#77", "not run")]
    public void Both_kinds_are_stated_gaps_and_nothing_is_asked(ComponentMirrorKind kind, string issue, string probe)
    {
        Assert.Empty(ComponentRecipes.MirrorFor(kind));
        Assert.Contains(issue, ComponentRecipes.MirrorGap(kind));
        Assert.Contains(probe, ComponentRecipes.MirrorGap(kind));
        Assert.Contains("never asked again", ComponentRecipes.Refusal(ComponentRecipes.ArraysRecipe, kind));
    }

    [Theory]
    [InlineData(ComponentMirrorKind.Copy)]
    [InlineData(ComponentMirrorKind.OppositeHand)]
    public void No_selection_recipe_crashed_so_each_may_still_be_asked_by_the_diagnostic(ComponentMirrorKind kind)
    {
        foreach (var r in ComponentRecipes.Candidates) Assert.Null(ComponentRecipes.Refusal(r.Index, kind));
    }

    [Fact]
    public void A_recipe_out_of_range_is_refused() =>
        Assert.Contains("0 to 3", ComponentRecipes.Refusal(7, ComponentMirrorKind.Copy));

    [Fact]
    public void Replace_is_pinned_to_mark_0_or_one_asked_for()
    {
        Assert.Equal(0, Assert.Single(ComponentRecipes.ReplaceFor(null)).Mark);
        Assert.Equal(1, Assert.Single(ComponentRecipes.ReplaceFor(1)).Mark);
    }
}
