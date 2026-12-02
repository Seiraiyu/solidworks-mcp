using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ComponentRecipesTests
{
    [Theory]
    [InlineData(ComponentMirrorKind.Copy)]
    [InlineData(ComponentMirrorKind.OppositeHand)]
    public void Until_the_pass_every_selection_candidate_is_tried_and_none_passes_an_array(ComponentMirrorKind kind)
    {
        var list = ComponentRecipes.MirrorFor(kind);
        Assert.Equal(4, list.Count);
        Assert.All(list, r => Assert.False(r.Arrays));
        Assert.Equal(list.Select(r => r.Index), Enumerable.Range(0, 4));
        Assert.Null(ComponentRecipes.MirrorGap(kind));
    }

    [Fact]
    public void The_array_probe_is_refused_while_selection_has_not_failed()
    {
        string? why = ComponentRecipes.Refusal(ComponentRecipes.ArraysRecipe, ComponentMirrorKind.Copy);
        Assert.Contains("object-array", why);
        Assert.Contains("Q1564", why);
        Assert.Null(ComponentRecipes.Refusal(0, ComponentMirrorKind.Copy));
    }

    [Fact]
    public void A_recipe_out_of_range_is_refused() =>
        Assert.Contains("0 to 3", ComponentRecipes.Refusal(7, ComponentMirrorKind.Copy));

    [Fact]
    public void Replace_tries_mark_0_then_mark_1_or_one_asked_for()
    {
        Assert.Equal(new[] { 0, 1 }, ComponentRecipes.ReplaceFor(null).Select(r => r.Mark));
        Assert.Equal(1, Assert.Single(ComponentRecipes.ReplaceFor(1)).Mark);
    }
}
