using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class MateRecipesTests
{
    [Fact]
    public void The_advanced_recipes_12A_pinned_stay_alone()
    {
        Assert.Equal("marks 1/2", Assert.Single(MateRecipes.For(MateKind.Symmetric)).Say());
        Assert.Equal("marks 0", Assert.Single(MateRecipes.For(MateKind.ProfileCenter)).Say());
    }

    [Fact]
    public void Width_has_no_selection_and_says_why()
    {
        Assert.Empty(MateRecipes.For(MateKind.Width));
        Assert.Contains("#61", MateRecipes.Gap(MateKind.Width));
        Assert.Null(MateRecipes.Gap(MateKind.Gear));
    }

    [Theory]
    [InlineData(MateKind.Gear)]
    [InlineData(MateKind.RackPinion)]
    [InlineData(MateKind.Screw)]
    [InlineData(MateKind.Cam)]
    [InlineData(MateKind.Hinge)]
    [InlineData(MateKind.Slot)]
    public void Every_mechanical_kind_has_selections_to_try(MateKind kind) => Assert.NotEmpty(MateRecipes.For(kind));

    [Fact]
    public void A_group_past_the_marks_takes_the_last_mark()
    {
        var r = new MateRecipe(true, 1, 2);
        Assert.Equal(1, r.MarkOf(0));
        Assert.Equal(2, r.MarkOf(5));
        Assert.Equal("marks 1/2, groups reversed", r.Say());
    }
}
