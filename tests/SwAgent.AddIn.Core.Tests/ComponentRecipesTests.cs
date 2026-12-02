using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ComponentRecipesTests
{
    // 12.C's diagnostic pass (run 20261202-121129-244): every selection recipe returned null for both kinds, and none crashed.
    [Theory]
    [InlineData(ComponentMirrorKind.Copy)]
    [InlineData(ComponentMirrorKind.OppositeHand)]
    public void Selection_made_neither_kind_so_no_selection_recipe_is_tried_and_the_probe_is_due(ComponentMirrorKind kind)
    {
        Assert.Empty(ComponentRecipes.MirrorFor(kind));
        Assert.Null(ComponentRecipes.Refusal(ComponentRecipes.ArraysRecipe, kind));
        Assert.Null(ComponentRecipes.MirrorGap(kind));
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
