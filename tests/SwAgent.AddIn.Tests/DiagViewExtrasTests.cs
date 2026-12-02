using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.E, Task 5: one recipe at a time, read back raw, then undone.</summary>
public class DiagViewExtrasTests : ViewExtrasTestBase
{
    AddInServices Diagnostics(bool on = true) =>
        new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 1, NullLog.Instance, diagnosticsEnabled: on));

    DiagViewExtrasResult Diag(DiagViewExtrasRequest request, bool on = true) => Run(new DiagViewExtrasOperation(Diagnostics(on)), request);

    [Fact]
    public void Refused_unless_diagnostics_are_on_and_for_a_recipe_out_of_range()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Diag(new DiagViewExtrasRequest { View = Front.Facts.Name, Kind = ViewExtraKind.Uncrop }, on: false)).Code);
        var e = Fails(() => Diag(new DiagViewExtrasRequest { View = Front.Facts.Name, Kind = ViewExtraKind.Auxiliary, Recipe = 9 }));
        Assert.Equal("/recipe", e.Error.Details!["field"]);
        Assert.Empty(Drw.Calls);
    }

    [Fact]
    public void An_auxiliary_view_is_made_read_back_raw_and_deleted()
    {
        int views = DrawingReader.ViewCount(Drw);
        var r = Diag(new DiagViewExtrasRequest { View = Front.Facts.Name, Kind = ViewExtraKind.Auxiliary, Recipe = 1, Edge = On(Chamfer), At = new SheetPoint(160, 200), Label = "B" });
        Assert.True(r.Made);
        Assert.StartsWith("auxiliary recipe 1: ", r.Recipe);
        Assert.Equal("auxiliary", r.Type);
        Assert.Equal(Front.Facts.Name, r.Parent);
        Assert.Equal("B", r.Label);
        Assert.NotNull(r.Facing);
        Assert.Contains("deleted", r.Undone);
        Assert.Equal(views, DrawingReader.ViewCount(Drw));
        Assert.Equal(new[] { "auxiliary 1" }, Drw.Recipes);
    }

    [Fact]
    public void A_break_reads_its_line_in_every_frame_and_is_taken_out()
    {
        var r = Diag(new DiagViewExtrasRequest { View = BarView.Facts.Name, Kind = ViewExtraKind.Break, Recipe = 2, Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150 });
        Assert.True(r.Made);
        Assert.True(r.Broken);
        var line = Assert.Single(r.BreakLines);
        Assert.Contains("model frame 50..150", line.AsModelMm);
        Assert.Equal(100, ViewGeometry.Width(r.ExtentsBefore!), 9);
        Assert.Equal(60, ViewGeometry.Width(r.ExtentsAfter!), 9);
        Assert.Contains("broken now False", r.Undone);
        Assert.False(Drw.ReadView(BarView.Facts.Name)!.Broken);
    }

    [Fact]
    public void A_crop_is_made_and_taken_off_with_the_undo_recipe_asked()
    {
        var r = Diag(new DiagViewExtrasRequest
        {
            View = Front.Facts.Name, Kind = ViewExtraKind.Crop, Recipe = 0, UndoRecipe = 2,
            Circle = new CropCircle { Centre = new ModelPlace { Point = new Point3(30, 20, 20) }, RadiusMm = 10 },
        });
        Assert.True(r.Made);
        Assert.Equal(ViewExtraRecipes.CropNoError, r.CropAnswer);
        Assert.True(r.Cropped);
        Assert.Contains("uncrop recipe 2", r.Undone);
        Assert.False(Drw.ReadView(Front.Facts.Name)!.Cropped);
        Assert.Equal(new[] { "crop 0", "uncrop 2" }, Drw.Recipes);
    }

    [Fact]
    public void Keep_leaves_a_crop_for_an_uncrop_to_take_off()
    {
        Diag(new DiagViewExtrasRequest { View = Front.Facts.Name, Kind = ViewExtraKind.Crop, Recipe = 1, Keep = true, Rectangle = new CropRectangle { CornerA = new ModelPlace { Point = new Point3(10, 10, 20) }, CornerB = new ModelPlace { Point = new Point3(50, 30, 20) } } });
        Assert.True(Drw.ReadView(Front.Facts.Name)!.Cropped);
        var r = Diag(new DiagViewExtrasRequest { View = Front.Facts.Name, Kind = ViewExtraKind.Uncrop, Recipe = 0 });
        Assert.True(r.Made);
        Assert.False(r.Cropped);
    }

    [Fact]
    public void Uncrop_recipe_1_is_never_asked_again()
    {
        var e = Fails(() => Diag(new DiagViewExtrasRequest { View = Front.Facts.Name, Kind = ViewExtraKind.Uncrop, Recipe = 1 }));
        Assert.Contains("Crop View", e.Message);
        Assert.Empty(Drw.Recipes);
    }

    [Fact]
    public void The_outline_is_read_after_the_call()
    {
        var r = Diag(new DiagViewExtrasRequest { View = BarView.Facts.Name, Kind = ViewExtraKind.Break, Recipe = 1, Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150 });
        Assert.Contains(r.Notes, n => n.StartsWith("outline (IView.GetOutline) (")); 
    }
}
