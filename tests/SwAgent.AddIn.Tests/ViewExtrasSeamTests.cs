using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.E, Task 4: the fake behaves as SOLIDWORKS is expected to, and the recipes' numbers are SOLIDWORKS' own.</summary>
public class ViewExtrasSeamTests : ViewExtrasTestBase
{
    [Fact]
    public void An_auxiliary_view_looks_square_to_its_edge_from_its_side_on_its_projection_line()
    {
        var toward = new SheetPoint(160, 200);
        string name = Drw.AuxiliaryView(Front.Facts.Name, Chamfer, toward, true, "A", false, 0)!;
        var v = Drw.View(name);
        Assert.Equal(ViewType.Auxiliary, v.Facts.Type);
        Assert.Equal(Front.Facts.Name, v.Facts.Parent);
        var sight = ViewExtrasGeometry.Sight(Front.Transform!, Chamfer.Info.Origin!, Chamfer.Info.Axis!, toward)!;
        int sign = ViewExtraRecipes.AuxiliaryFacesSide == 0 ? 1 : ViewExtraRecipes.AuxiliaryFacesSide;
        Assert.Null(ViewExtrasGeometry.SightMismatch(Front.Transform!, v.Transform!, Chamfer.Info.Axis!, sight, sign));
        Assert.Null(ViewExtrasGeometry.ProjectionLineMismatch(sight, v.Transform!, Chamfer.Info.Origin!));
        Assert.Equal("A", Drw.ReadAuxiliary(name)!.Label);
        Assert.Null(Drw.ReadAuxiliary(Front.Facts.Name));
        Assert.Equal(new[] { "auxiliary 0" }, Drw.Recipes);
    }

    [Fact]
    public void A_break_leaves_its_band_out_and_unbreaking_puts_it_back()
    {
        string bar = BarView.Facts.Name;
        var before = DrawingReader.Extents(Drw, Drw.ReadView(bar)!)!;
        Assert.True(Drw.Break(bar, new BreakSpec { Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150, Style = BreakStyle.Zigzag, Frame = 2 }));
        var facts = Drw.ReadView(bar)!;
        Assert.True(facts.Broken);
        Assert.Null(ViewExtrasGeometry.BrokenMismatch(before, DrawingReader.Extents(Drw, facts)!, BreakOrientation.Horizontal, 50, 10));
        var line = Assert.Single(Drw.BreakLines(bar));
        Assert.Equal(0.05, line.Position1, 12);
        Assert.Equal(0.15, line.Position2, 12);
        Assert.Equal(ViewExtraRecipes.Style(BreakStyle.Zigzag), line.Style);
        Assert.True(Drw.Unbreak(bar));
        facts = Drw.ReadView(bar)!;
        Assert.False(facts.Broken);
        Assert.Empty(Drw.BreakLines(bar));
        Assert.True(ViewGeometry.SameBox(before, DrawingReader.Extents(Drw, facts)!));
    }

    [Fact]
    public void A_crop_draws_only_inside_its_profile_and_uncropping_puts_it_back()
    {
        string front = Front.Facts.Name;
        var before = DrawingReader.Extents(Drw, Drw.ReadView(front)!)!;
        Assert.Equal(ViewExtraRecipes.CropNoError, Drw.Crop(front, new CropProfile { Centre = new SheetPoint(100, 150), RadiusMm = 10 }, 0));
        var facts = Drw.ReadView(front)!;
        Assert.True(facts.Cropped);
        Assert.Null(ViewCutGeometry.OutsideCircle(DrawingReader.Points(Drw, facts), new SheetPoint(100, 150), 10));
        Assert.True(Drw.Uncrop(front, 0));
        Assert.False(Drw.ReadView(front)!.Cropped);
        Assert.True(ViewGeometry.SameBox(before, DrawingReader.Extents(Drw, Drw.ReadView(front)!)!));
        Assert.Equal(new[] { "crop 0", "uncrop 0" }, Drw.Recipes);
    }

    [Fact]
    public void The_recipes_numbers_are_SOLIDWORKS_own()
    {
        int vertical = ViewExtraRecipes.VerticalLinesShortenX ? ViewExtraRecipes.Lines(BreakOrientation.Horizontal) : ViewExtraRecipes.Lines(BreakOrientation.Vertical);
        Assert.Equal((int)swBreakLineOrientation_e.swBreakLineVertical, vertical);
        Assert.Equal((int)swBreakLineStyle_e.swBreakLine_Straight, ViewExtraRecipes.Style(BreakStyle.Straight));
        Assert.Equal((int)swBreakLineStyle_e.swBreakLine_ZigZag, ViewExtraRecipes.Style(BreakStyle.Zigzag));
        Assert.Equal((int)swBreakLineStyle_e.swBreakLine_Curve, ViewExtraRecipes.Style(BreakStyle.Curve));
        Assert.Equal((int)swBreakLineStyle_e.swBreakLine_SmallZigZag, ViewExtraRecipes.Style(BreakStyle.SmallZigzag));
        Assert.Equal((int)swCropViewErrors_e.swCropViewErrors_NoError, ViewExtraRecipes.CropNoError);
        Assert.Equal((int)swCropViewErrors_e.swCropViewErrors_CannotCropDetailOrBrokenView, 2);
    }
}
