using System;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>Plan 12.E, Task 3. The bar's front view at 1:2, its origin drawn at (150, 70), centred at (200, 75).</summary>
public class ViewExtraRecipesTests
{
    static readonly ViewTransform Bar = new ViewTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 150, 70, 0, 0.5);
    static readonly SheetPoint Centre = new SheetPoint(200, 75);

    [Theory]
    [InlineData(0, 0.175)]
    [InlineData(1, -0.05)]
    [InlineData(2, 0.05)]
    public void A_break_position_is_given_in_each_frame_and_read_back(int frame, double raw)
    {
        // Model x 50 is drawn at sheet x 175: 0.175 m on the sheet, -0.05 m in the view's own sketch, 0.05 m in the model.
        Assert.Equal(raw, ViewExtraRecipes.ToSolidWorks(frame, 50, Bar, BreakOrientation.Horizontal, Centre), 12);
        Assert.Equal(50, ViewExtraRecipes.FromSolidWorks(frame, raw, Bar, BreakOrientation.Horizontal, Centre), 9);
    }

    [Fact]
    public void Recipes_out_of_range_are_refused_and_each_is_said()
    {
        Assert.Contains("0 to 3", ViewExtraRecipes.Refusal(ViewExtraKind.Auxiliary, 4));
        Assert.Contains("0 to 2", ViewExtraRecipes.Refusal(ViewExtraKind.Break, -1));
        Assert.Contains("0 to 2", ViewExtraRecipes.Refusal(ViewExtraKind.Uncrop, 3));
        Assert.StartsWith("crop recipe 1: ", ViewExtraRecipes.Say(ViewExtraKind.Crop, 1));
        Assert.Equal(4, ViewExtraRecipes.Count(ViewExtraKind.Auxiliary));
    }

    [Fact]
    public void Orientations_and_styles_map_both_ways()
    {
        foreach (BreakOrientation o in Enum.GetValues(typeof(BreakOrientation)))
            Assert.Equal(o, ViewExtraRecipes.OrientationOf(ViewExtraRecipes.Lines(o)));
        foreach (BreakStyle s in Enum.GetValues(typeof(BreakStyle)))
            Assert.Equal(s, ViewExtraRecipes.StyleOf(ViewExtraRecipes.Style(s)));
        Assert.NotEqual(ViewExtraRecipes.Lines(BreakOrientation.Horizontal), ViewExtraRecipes.Lines(BreakOrientation.Vertical));
        Assert.Null(ViewExtraRecipes.StyleOf(5));
    }

    [Fact]
    public void A_gap_reads_back_as_it_was_given() =>
        Assert.Equal(10, ViewExtraRecipes.GapMm(ViewExtraRecipes.GapRaw(10, 0.5), 0.5), 9);

    [Fact]
    public void Crop_answers_are_named()
    {
        Assert.Equal("no error", ViewExtraRecipes.CropAnswer(ViewExtraRecipes.CropNoError));
        Assert.Contains("detail or broken", ViewExtraRecipes.CropAnswer(2));
        Assert.Contains("nothing could be drawn", ViewExtraRecipes.CropAnswer(null));
    }

    [Fact]
    public void Uncrop_recipe_1_is_refused_and_rollbacks_skip_it()
    {
        Assert.Contains("crashed or hung", ViewExtraRecipes.Refusal(ViewExtraKind.Uncrop, 1));
        Assert.DoesNotContain(1, ViewExtraRecipes.For(ViewExtraKind.Uncrop));
    }

    [Fact]
    public void The_pass_pinned_what_it_found()
    {
        // 12.E diagnostic pass, runs 20261202-153905-188 and 20261202-154310-054.
        Assert.Equal(new[] { 0 }, ViewExtraRecipes.For(ViewExtraKind.Auxiliary));
        Assert.Equal(new[] { 1 }, ViewExtraRecipes.For(ViewExtraKind.Break));
        Assert.Equal(1, ViewExtraRecipes.AuxiliaryFacesSide);
        Assert.True(ViewExtraRecipes.VerticalLinesShortenX);
        Assert.False(ViewExtraRecipes.LabelReadsBack);
        Assert.False(ViewExtraRecipes.BrokenViewDrawsReadable);
        Assert.Empty(ViewExtraRecipes.For(ViewExtraKind.Crop));
        Assert.Contains("#94", ViewExtraRecipes.Gap(ViewExtraKind.Crop));
        Assert.Empty(ViewExtraRecipes.For(ViewExtraKind.Uncrop));
        Assert.Contains("#94", ViewExtraRecipes.Gap(ViewExtraKind.Uncrop));
        Assert.Null(ViewExtraRecipes.RollbackUncrop());
        Assert.Contains("#91", ViewExtraRecipes.OptionGap("label"));
        Assert.Contains("#92", ViewExtraRecipes.OptionGap("flip"));
        Assert.Contains("#93", ViewExtraRecipes.OptionGap("gap_mm"));
        Assert.Null(ViewExtraRecipes.OptionGap("aligned_false"));
        Assert.Null(ViewExtraRecipes.Gap(ViewExtraKind.Auxiliary));
        Assert.Null(ViewExtraRecipes.Gap(ViewExtraKind.Break));
        // Extras live run 20261202-155514-769 and probe 20261202-160710-518: the Auxiliary View command left open ends by recipe 0.
        Assert.Equal(new[] { 0 }, ViewExtraRecipes.EndCommand());
    }
}