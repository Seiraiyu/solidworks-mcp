using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.E, Task 11: the bar's front view at 1:2, centred at (250, 60), drawing (200, 55)..(300, 65); the template's gap is 10 mm.</summary>
public class ViewBreakTests : ViewExtrasTestBase
{
    ViewBreakResult Break(double from = 50, double to = 150, double? gap = null, BreakStyle? style = null, BreakOrientation orientation = BreakOrientation.Horizontal, string? view = null) =>
        Run(new ViewBreakOperation(Services), new ViewBreakRequest { View = view ?? BarView.Facts.Name, Orientation = orientation, FromMm = from, ToMm = to, GapMm = gap, Style = style });

    [Fact]
    public void The_bar_broken_from_50_to_150_is_shorter_by_the_band_at_its_scale_less_the_gap()
    {
        var r = Break();
        Assert.True(r.View.Broken);
        Assert.Equal(50, r.FromMm, 9);
        Assert.Equal(150, r.ToMm, 9);
        Assert.Equal(225, r.SheetFromMm, 9);
        Assert.Equal(275, r.SheetToMm, 9);
        Assert.Equal(10, r.GapMm, 9);
        Assert.Equal(BreakStyle.Straight, r.Style);
        Assert.Equal(100, r.LengthBeforeMm, 9);
        Assert.Equal(60, r.LengthAfterMm, 9);
        Assert.Equal("broken", Assert.Single(r.Change.Changed).Property);
        Assert.Equal(new[] { $"break {ViewExtraRecipes.Use(ViewExtraKind.Break)}" }, Drw.Recipes);
    }

    [Fact]
    public void A_gap_and_a_style_are_given_and_read_back()
    {
        if (ViewExtraRecipes.OptionGap("gap_mm") != null || ViewExtraRecipes.OptionGap("zigzag") != null) return;
        var r = Break(gap: 6, style: BreakStyle.Zigzag);
        Assert.Equal(6, r.GapMm, 9);
        Assert.Equal(56, r.LengthAfterMm, 9);
        Assert.Equal(BreakStyle.Zigzag, r.Style);
    }

    [Fact]
    public void A_style_is_given_and_read_back()
    {
        var r = Break(style: BreakStyle.Zigzag);
        Assert.Equal(BreakStyle.Zigzag, r.Style);
    }

    [Fact]
    public void A_gap_is_refused_naming_its_issue_while_its_unit_cannot_be_measured()
    {
        if (ViewExtraRecipes.OptionGap("gap_mm") == null) return;
        var e = Fails(() => Break(gap: 6));
        Assert.Equal("/gap_mm", e.Error.Details!["field"]);
        Assert.Contains("#93", e.Message);
        Assert.Empty(Drw.Recipes);
    }

    [Fact]
    public void A_vertical_break_shortens_the_view_up_the_sheet()
    {
        var r = Break(5, 15, orientation: BreakOrientation.Vertical);
        Assert.Equal(10, r.LengthBeforeMm, 9);
        Assert.Equal(10 - 5 + r.GapMm, r.LengthAfterMm, 9);
    }

    [Fact]
    public void A_dimension_across_the_break_still_reads_its_value()
    {
        Drw.Annotated.Add(new AnnotationFacts { Name = "RD1", Sheet = "Sheet1", View = BarView.Facts.Name, Kind = AnnotationKind.Dimension, Value = 200 });
        Assert.Equal(new[] { "RD1 200" }, Break().Dimensions);
    }

    [Theory]
    [InlineData("band reversed", "/from_mm")]
    [InlineData("band at the end", "/from_mm")]
    [InlineData("gap 0", "/gap_mm")]
    [InlineData("section view", "/view")]
    [InlineData("already broken", "/view")]
    [InlineData("cropped", "/view")]
    public void Each_bad_request_is_refused_naming_its_field_before_anything_is_broken(string what, string field)
    {
        string? view = null;
        if (what == "section view")
            view = Run(new ViewSectionOperation(Services), new ViewSectionRequest { Parent = Front.Facts.Name, Cut = new SectionCut { Through = new ModelPlace { Point = new Point3(20, 20, 10) } } }).View.Name;
        if (what == "already broken") Break();
        if (what == "cropped") BarView.Facts.Cropped = true;
        Drw.Calls.Clear();
        var e = Fails(() => _ = what switch
        {
            "band reversed" => Break(150, 50),
            "band at the end" => Break(0, 150),
            "gap 0" => Break(gap: 0),
            _ => Break(view: view),
        });
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.DoesNotContain(Drw.Calls, c => c.StartsWith("break"));
    }

    [Fact]
    public void A_break_that_draws_the_whole_bar_is_taken_out_again_when_a_broken_view_draws_readably()
    {
        Drw.BreakDrawsWhole = true;
        if (!ViewExtraRecipes.BrokenViewDrawsReadable)
        {
            // 12.E's pass: a broken view's drawing does not read on 2027, so the break is checked by its line (deviation 7).
            Assert.Equal(60, Break().LengthAfterMm, 9);
            return;
        }
        var e = Fails(() => Break());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("extents", e.Error.Details!["check"]);
        Assert.False(Drw.ReadView(BarView.Facts.Name)!.Broken);
        Assert.Contains($"unbreak {BarView.Facts.Name}", Drw.Calls);
    }

    [Fact]
    public void A_break_whose_line_lands_off_the_band_is_taken_out_again()
    {
        Drw.BreakLandsOff = true;
        Assert.Equal("band", Fails(() => Break()).Error.Details!["check"]);
        Assert.False(Drw.ReadView(BarView.Facts.Name)!.Broken);
    }

    [Fact]
    public void Nothing_made_is_operation_failed()
    {
        Drw.BreakFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Break()).Code);
        Assert.False(Drw.ReadView(BarView.Facts.Name)!.Broken);
    }
}
