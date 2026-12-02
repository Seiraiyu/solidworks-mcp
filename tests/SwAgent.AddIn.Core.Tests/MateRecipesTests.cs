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
    [InlineData(MateKind.Gear, "marks 0/0")]
    [InlineData(MateKind.Screw, "marks 0/0")]
    [InlineData(MateKind.Slot, "marks 1/2")]
    public void The_pass_pinned_one_selection(MateKind kind, string marks) => Assert.Equal(marks, Assert.Single(MateRecipes.For(kind)).Say());

    [Theory]
    [InlineData(MateKind.Cam, "#67")]
    [InlineData(MateKind.Hinge, "#68")]
    [InlineData(MateKind.RackPinion, "#69")]
    public void Kinds_the_pass_could_not_make_are_gaps_with_their_issue(MateKind kind, string issue)
    {
        Assert.Empty(MateRecipes.For(kind));
        Assert.Contains(issue, MateRecipes.Gap(kind));
        Assert.Contains("diagnostic pass", MateRecipes.Gap(kind));
    }

    [Fact]
    public void A_slot_percent_is_a_value_gap_and_its_distance_is_not()
    {
        Assert.Contains("#72", MateRecipes.ValueGap(MateKind.Slot, "percent"));
        Assert.Null(MateRecipes.ValueGap(MateKind.Slot, "distance"));
        Assert.Null(MateRecipes.ValueGap(MateKind.Screw, "distance_per_turn_mm"));
    }

    [Fact]
    public void A_group_past_the_marks_takes_the_last_mark()
    {
        var r = new MateRecipe(true, 1, 2);
        Assert.Equal(1, r.MarkOf(0));
        Assert.Equal(2, r.MarkOf(5));
        Assert.Equal("marks 1/2, groups reversed", r.Say());
    }
}
