using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.E, Task 13: view.set takes a break out or a crop off, and moves a view that stays broken.</summary>
public class ViewSetBreakCropTests : ViewExtrasTestBase
{
    ViewResult Set(ViewSetRequest request) => Run(new ViewSetOperation(Services), request);

    void BreakTheBar() =>
        Run(new ViewBreakOperation(Services), new ViewBreakRequest { View = BarView.Facts.Name, Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150 });

    [Fact]
    public void Broken_false_takes_the_break_out_and_the_bar_draws_its_whole_box()
    {
        BreakTheBar();
        var r = Set(new ViewSetRequest { View = BarView.Facts.Name, Broken = false });
        Assert.False(r.View.Broken);
        Assert.Equal(100, ViewGeometry.Width(r.View.Extents!), 9);
        Assert.Equal("broken", Assert.Single(r.Change.Changed).Property);
        Assert.Empty(Drw.BreakLines(BarView.Facts.Name));
    }

    [Fact]
    public void Cropped_false_is_a_stated_gap()
    {
        // No call takes a crop off on SOLIDWORKS 2027 SP0 (12.E's pass, #94).
        Front.Facts.Cropped = true;
        var e = Fails(() => Set(new ViewSetRequest { View = Front.Facts.Name, Cropped = false }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#94", e.Message);
        Assert.Empty(Drw.Recipes);
        Assert.True(Drw.ReadView(Front.Facts.Name)!.Cropped);
    }

    [Theory]
    [InlineData("broken true", "/broken")]
    [InlineData("cropped true", "/cropped")]
    [InlineData("not broken", "/broken")]
    [InlineData("not cropped", "/cropped")]
    public void Only_false_and_only_for_a_view_that_has_one(string what, string field)
    {
        var e = Fails(() => _ = what switch
        {
            "broken true" => Set(new ViewSetRequest { View = BarView.Facts.Name, Broken = true }),
            "cropped true" => Set(new ViewSetRequest { View = BarView.Facts.Name, Cropped = true }),
            "not broken" => Set(new ViewSetRequest { View = BarView.Facts.Name, Broken = false }),
            _ => Set(new ViewSetRequest { View = BarView.Facts.Name, Cropped = false }),
        });
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
    }

    [Fact]
    public void A_break_that_will_not_come_out_is_operation_failed_and_stays()
    {
        BreakTheBar();
        Drw.UnbreakFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Set(new ViewSetRequest { View = BarView.Facts.Name, Broken = false })).Code);
        Assert.True(Drw.ReadView(BarView.Facts.Name)!.Broken);
    }

    [Fact]
    public void A_broken_view_moved_draws_what_it_drew_moved()
    {
        BreakTheBar();
        var r = Set(new ViewSetRequest { View = BarView.Facts.Name, At = new SheetPoint(250, 100) });
        Assert.True(r.View.Broken);
        Assert.Equal(60, ViewGeometry.Width(r.View.Extents!), 9);
        Assert.Equal(100, r.View.Position.Y, 9);
    }
}
