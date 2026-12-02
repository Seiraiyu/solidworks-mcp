using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class ScreenshotOperationTests : DrawingTestBase
{
    readonly FakeDocument _part;

    public ScreenshotOperationTests()
    {
        Services.ScreenshotsFolder = PathOf("shots");
        _part = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        _part.Document.Dirty = false;
        Sw.CurrentDoc = _part;
    }

    DocumentScreenshotResult Shoot(DocumentScreenshotRequest request) => Run(new DocumentScreenshotOperation(Services), request);

    [Fact]
    public void A_part_is_pictured_isometric_shaded_with_edges_zoomed_and_its_view_put_back()
    {
        var users = _part.View;
        var result = Shoot(new DocumentScreenshotRequest { Document = "block.SLDPRT" });
        var picture = Assert.Single(_part.Pictures);
        Assert.Equal((1280, 960), (picture.Width, picture.Height));
        Assert.Equal(5, picture.Display);
        Assert.Equal(1.0, picture.Camera.Scale);
        Assert.Equal(new[] { "standard view 7", "display 5", "hide tree", "zoom to fit", "bitmap 1280 x 960", "show tree", "display 2", "set camera" }, _part.GraphicsCalls);
        Assert.True(users.Same(_part.View));
        Assert.Equal(2, _part.Display);
        Assert.Equal("isometric", result.Orientation);
        Assert.Equal(ImageDisplay.ShadedWithEdges, result.Display);
        Assert.True(result.ZoomedToFit);
        Assert.Equal((1280, 960), (result.WidthPx, result.HeightPx));
        Assert.StartsWith(PathOf("shots"), result.Path);
        Assert.EndsWith(".png", result.Path);
        Assert.Equal(0.25, result.ContentShare, 2);
        Assert.Equal(0.5, result.SpanShare, 2);
        Assert.Equal("#f0f4fa-#96a0be", result.Background);
        Assert.False(result.MarkedDirty);
        Assert.Contains("the view (orientation, zoom and position)", result.Restored);
        Assert.Contains(result.Checks, c => c.StartsWith("not blank"));
        Assert.Contains(result.Checks, c => c.Contains("read back as they were before"));
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "swmcp-screenshot-"), picture.Path);
        Assert.False(File.Exists(picture.Path), "the bitmap SOLIDWORKS wrote is deleted once it is a PNG");
    }

    [Fact]
    public void A_document_that_is_not_active_is_made_active_and_the_active_one_put_back()
    {
        Sw.CurrentDoc = Doc;
        var result = Shoot(new DocumentScreenshotRequest { Document = "block.SLDPRT" });
        Assert.Same(Doc, Sw.CurrentDoc);
        Assert.Contains("the active document (block.SLDDRW)", result.Restored);
        Assert.Contains(result.Checks, c => c.Contains("block.SLDDRW active again afterwards"));
    }

    [Theory]
    [InlineData("front", "standard view 1")]
    [InlineData("TOP", "standard view 5")]
    [InlineData("trimetric", "standard view 8")]
    [InlineData("Detail A", "named view Detail A")]
    public void Orientations_are_standard_views_or_the_models_named_views(string orientation, string call)
    {
        var result = Shoot(new DocumentScreenshotRequest { Orientation = orientation, Display = ImageDisplay.Wireframe, WidthPx = 400, HeightPx = 300 });
        Assert.Equal(call, _part.GraphicsCalls[0]);
        Assert.Equal(1, _part.Pictures.Single().Display);
        Assert.Equal(orientation == "Detail A" ? "Detail A" : orientation.ToLowerInvariant(), result.Orientation);
        Assert.Equal((400, 300), (result.WidthPx, result.HeightPx));
    }

    [Fact]
    public void Current_keeps_the_users_view_and_display_and_does_not_zoom()
    {
        var users = _part.View;
        var result = Shoot(new DocumentScreenshotRequest { Orientation = "current" });
        Assert.Equal(new[] { "bitmap 1280 x 960", "set camera" }, _part.GraphicsCalls);
        Assert.True(users.Same(_part.Pictures.Single().Camera));
        Assert.Equal("current", result.Orientation);
        Assert.Equal(ImageDisplay.HiddenLinesRemoved, result.Display);
        Assert.False(result.ZoomedToFit);
    }

    static Color At(string png, int x, int y)
    {
        using var back = new Bitmap(png);
        return back.GetPixel(x, y);
    }

    [Fact]
    public void A_zoomed_picture_SOLIDWORKS_draws_off_centre_is_re_centred_and_says_so()
    {
        _part.OffsetRight = 150;
        var result = Shoot(new DocumentScreenshotRequest { WidthPx = 800, HeightPx = 600 });
        Assert.Equal(Color.FromArgb(70, 110, 160).ToArgb(), At(result.Path, 400, 300).ToArgb());
        Assert.Equal(Color.FromArgb(70, 110, 160).ToArgb(), At(result.Path, 201, 300).ToArgb());
        Assert.NotEqual(Color.FromArgb(70, 110, 160).ToArgb(), At(result.Path, 650, 300).ToArgb());
        Assert.Contains(result.Checks, c => c.StartsWith("re-centred: SOLIDWORKS drew the view 150 px right of the middle"));
        Assert.Equal(0.25, result.ContentShare, 2);
    }

    [Fact]
    public void A_zoomed_picture_is_taken_with_the_FeatureManager_tree_hidden_and_the_tree_shown_again()
    {
        var result = Shoot(new DocumentScreenshotRequest());
        Assert.False(_part.Pictures.Single().TreeShown);
        Assert.True(_part.TreeShown);
        Assert.Contains("the FeatureManager tree (shown)", result.Restored);
        Assert.Contains(result.Checks, c => c.StartsWith("the FeatureManager tree is shown again (the visible box narrowed from "));
    }

    [Fact]
    public void Wide_content_zoomed_to_fit_is_not_cut_off_by_the_FeatureManager_strip()
    {
        // SaveBMP pictures the strip behind a shown tree too, which pushes wide content off the right edge.
        _part.Content = FakePictureContent.Wide;
        _part.TreeStripPx = 200;
        var result = Shoot(new DocumentScreenshotRequest { WidthPx = 800, HeightPx = 600 });
        var model = Color.FromArgb(70, 110, 160).ToArgb();
        Assert.Equal(model, At(result.Path, 41, 300).ToArgb());
        Assert.Equal(model, At(result.Path, 758, 300).ToArgb());
        Assert.NotEqual(model, At(result.Path, 799, 300).ToArgb());
        Assert.NotEqual(model, At(result.Path, 0, 300).ToArgb());
        Assert.Equal(0.9, result.SpanShare, 2);
    }

    [Fact]
    public void A_tree_the_user_had_hidden_stays_hidden()
    {
        _part.TreeShown = false;
        var result = Shoot(new DocumentScreenshotRequest());
        Assert.DoesNotContain("show tree", _part.GraphicsCalls);
        Assert.False(_part.TreeShown);
        Assert.DoesNotContain(result.Restored, r => r.StartsWith("the FeatureManager tree"));
    }

    [Fact]
    public void A_picture_of_the_current_view_leaves_the_tree_alone()
    {
        Shoot(new DocumentScreenshotRequest { Orientation = "current" });
        Assert.DoesNotContain("hide tree", _part.GraphicsCalls);
        Assert.True(_part.Pictures.Single().TreeShown);
    }

    [Fact]
    public void A_tree_SOLIDWORKS_does_not_show_again_is_verification_failed()
    {
        _part.TreeStaysHidden = true;
        var e = Assert.Throws<SwAgentException>(() => Shoot(new DocumentScreenshotRequest()));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("tree_restored", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_tree_box_that_widens_instead_of_narrowing_is_not_proof_the_tree_is_back()
    {
        _part.TreeShownLeft = 400;
        var e = Assert.Throws<SwAgentException>(() => Shoot(new DocumentScreenshotRequest()));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("tree_restored", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_drawing_view_off_the_sheets_centre_keeps_its_place_in_the_picture()
    {
        // On a sheet the position of each view is the content being checked, so a sheet is never re-centred.
        Sw.CurrentDoc = Doc;
        Doc.Content = FakePictureContent.LineArt;
        Doc.OffsetRight = 150;
        var result = Shoot(new DocumentScreenshotRequest { Document = "block.SLDDRW", WidthPx = 800, HeightPx = 600 });
        Assert.True(result.ZoomedToFit);
        // The outline's left edge, 0.3 x 800 = 240 wide, drawn from (800 - 240) / 2 + 150 = 430.
        Assert.Equal(Color.Black.ToArgb(), At(result.Path, 430, 300).ToArgb());
        Assert.NotEqual(Color.Black.ToArgb(), At(result.Path, 280, 300).ToArgb());
        Assert.DoesNotContain(result.Checks, c => c.StartsWith("re-centred"));
    }

    [Fact]
    public void A_picture_of_the_current_view_is_not_re_centred()
    {
        _part.OffsetRight = 150;
        var result = Shoot(new DocumentScreenshotRequest { Orientation = "current", WidthPx = 800, HeightPx = 600 });
        Assert.Equal(Color.FromArgb(70, 110, 160).ToArgb(), At(result.Path, 650, 300).ToArgb());
        Assert.DoesNotContain(result.Checks, c => c.StartsWith("re-centred"));
    }

    [Fact]
    public void A_sheets_thin_line_art_passes_as_a_drawing_and_would_be_blank_as_a_model()
    {
        Sw.CurrentDoc = Doc;
        Doc.Content = FakePictureContent.LineArt;
        var result = Shoot(new DocumentScreenshotRequest { Document = "block.SLDDRW" });
        Assert.InRange(result.ContentShare, 0.0009, 0.005);
        Assert.Contains(result.Checks, c => c.StartsWith("not blank"));
        _part.Content = FakePictureContent.LineArt;
        var e = Assert.Throws<SwAgentException>(() => Shoot(new DocumentScreenshotRequest { Document = "block.SLDPRT" }));
        Assert.Equal("picture_blank", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_drawing_shows_the_sheet_asked_zoomed_and_the_shown_sheet_comes_back()
    {
        Drw.Sheets.Add(new FakeSheet(new SheetFacts { Name = "Details", WidthMm = 297, HeightMm = 210, Scale = new ScaleRatio(1, 1) }));
        Sw.CurrentDoc = Doc;
        var result = Shoot(new DocumentScreenshotRequest { Document = "block.SLDDRW", Sheet = "Details" });
        var picture = Assert.Single(Doc.Pictures);
        Assert.Equal("Details", picture.Sheet);
        Assert.Equal("Sheet1", Drw.Active);
        Assert.Equal("Details", result.Sheet);
        Assert.Null(result.Orientation);
        Assert.Null(result.Display);
        Assert.Contains("the sheet shown (Sheet1)", result.Restored);
        Assert.Contains(result.Checks, c => c.Contains("Sheet1 is the sheet shown again"));
    }

    [Fact]
    public void Highlight_selects_the_entities_for_the_picture_and_the_users_selection_comes_back()
    {
        var face = _part.Add(ReferenceKind.Feature, new EntityInfo { Name = "Boss-Extrude1" });
        var users = _part.Entities[0];
        _part.Select(users, append: false);
        var result = Shoot(new DocumentScreenshotRequest { Highlight = new List<string> { "Boss-Extrude1" } });
        Assert.Equal(1, _part.Pictures.Single().Selected);
        Assert.Same(users, _part.Selected.Single().Entity);
        Assert.Equal(new[] { "Boss-Extrude1" }, result.Highlighted);
        Assert.Contains(result.Checks, c => c.StartsWith("1 entity of highlight selected"));
        Assert.Contains(result.Checks, c => c.Contains("the selection is back to its 1 item"));
    }

    [Fact]
    public void A_given_path_is_written_and_kept_and_an_existing_one_needs_overwrite()
    {
        string path = PathOf("block.png");
        var result = Shoot(new DocumentScreenshotRequest { Path = path });
        Assert.Equal(path, result.Path);
        using (var png = new Bitmap(path)) Assert.Equal(1280, png.Width);
        var e = Fails(() => Shoot(new DocumentScreenshotRequest { Path = path }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("path", e.Error.Details!["field"]);
        Shoot(new DocumentScreenshotRequest { Path = path, Overwrite = true });
        Assert.Equal("path", Fails(() => Shoot(new DocumentScreenshotRequest { Path = PathOf("block.jpg") })).Error.Details!["field"]);
    }

    [Theory]
    [InlineData(63, 960, "width_px")]
    [InlineData(1280, 4097, "height_px")]
    public void A_size_out_of_range_is_refused_before_anything_changes(int width, int height, string field)
    {
        var e = Fails(() => Shoot(new DocumentScreenshotRequest { WidthPx = width, HeightPx = height }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.Empty(_part.GraphicsCalls);
    }

    [Theory]
    [InlineData("orientation")]
    [InlineData("display")]
    [InlineData("highlight")]
    public void Model_options_are_refused_for_a_drawing(string field)
    {
        var request = new DocumentScreenshotRequest { Document = "block.SLDDRW" };
        if (field == "orientation") request.Orientation = "front";
        if (field == "display") request.Display = ImageDisplay.Shaded;
        if (field == "highlight") request.Highlight = new List<string> { "Boss-Extrude1" };
        var e = Fails(() => Shoot(request));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
    }

    [Fact]
    public void A_sheet_is_refused_for_a_part()
    {
        var e = Fails(() => Shoot(new DocumentScreenshotRequest { Sheet = "Sheet1" }));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
        Assert.Equal("sheet", e.Error.Details!["field"]);
    }

    [Fact]
    public void An_unknown_orientation_lists_what_the_model_has()
    {
        var e = Fails(() => Shoot(new DocumentScreenshotRequest { Orientation = "sideways" }));
        Assert.Equal("orientation", e.Error.Details!["field"]);
        Assert.Contains("Detail A", e.Message);
        Assert.DoesNotContain("*Front", e.Message);
    }

    [Fact]
    public void A_minimised_SOLIDWORKS_is_refused_with_nothing_changed()
    {
        Services.SolidWorksMinimised = () => true;
        var e = Fails(() => Shoot(new DocumentScreenshotRequest()));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("solidworks_minimised", e.Error.Details!["reason"]);
        Assert.Empty(_part.GraphicsCalls);
    }

    [Fact]
    public void The_user_in_a_command_is_busy()
    {
        Sw.OpenCommandTitle = "Extrude";
        var e = Fails(() => Shoot(new DocumentScreenshotRequest()));
        Assert.Equal(ErrorCode.Busy, e.Code);
        Assert.Equal("user_editing", e.Error.Details!["reason"]);
        Assert.Empty(_part.GraphicsCalls);
    }

    [Fact]
    public void A_blank_picture_fails_with_its_file_left_and_the_view_still_put_back()
    {
        var users = _part.View;
        _part.Content = FakePictureContent.Blank;
        var e = Fails(() => Shoot(new DocumentScreenshotRequest { Path = PathOf("blank.png") }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("picture_blank", e.Error.Details!["check"]);
        Assert.True(File.Exists(PathOf("blank.png")));
        Assert.True(users.Same(_part.View));
    }

    [Fact]
    public void A_picture_SOLIDWORKS_does_not_write_fails_and_the_view_is_put_back()
    {
        var users = _part.View;
        _part.BitmapFails = true;
        var e = Fails(() => Shoot(new DocumentScreenshotRequest()));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("SaveBMP answered false", e.Message);
        Assert.True(users.Same(_part.View));
        Assert.Equal(2, _part.Display);
        Assert.True(_part.TreeShown);
    }

    [Fact]
    public void A_previous_document_gone_meanwhile_does_not_hide_why_the_picture_failed()
    {
        Sw.CurrentDoc = Doc;
        _part.BitmapFails = true;
        _part.BeforePicture = () => Doc.InfoFails = true;
        var e = Fails(() => Shoot(new DocumentScreenshotRequest { Document = "block.SLDPRT" }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("SaveBMP answered false", e.Message);
        Assert.Same(Doc, Sw.CurrentDoc);
    }

    [Fact]
    public void A_picture_of_another_size_fails()
    {
        _part.BitmapSize = (640, 480);
        Assert.Equal("picture_size", Fails(() => Shoot(new DocumentScreenshotRequest())).Error.Details!["check"]);
    }

    [Fact]
    public void A_view_SOLIDWORKS_does_not_take_back_fails_naming_it()
    {
        _part.CameraIgnored = true;
        var e = Fails(() => Shoot(new DocumentScreenshotRequest()));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("view_restored", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_picture_that_marks_the_part_dirty_says_so_and_does_not_save_it()
    {
        _part.PictureMarksDirty = true;
        var result = Shoot(new DocumentScreenshotRequest());
        Assert.True(result.MarkedDirty);
        Assert.True(result.Document.Dirty);
        Assert.Empty(_part.Saves);
    }

    [Fact]
    public void The_screenshots_folder_keeps_its_newest_pictures()
    {
        Directory.CreateDirectory(PathOf("shots"));
        for (int i = 0; i < 200; i++)
        {
            string old = Path.Combine(PathOf("shots"), $"old{i:000}.png");
            File.WriteAllText(old, "x");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1).AddMinutes(i));
        }
        var result = Shoot(new DocumentScreenshotRequest());
        Assert.Equal(200, Directory.GetFiles(PathOf("shots"), "*.png").Length);
        Assert.False(File.Exists(Path.Combine(PathOf("shots"), "old000.png")));
        Assert.True(File.Exists(result.Path));
        Assert.Contains(result.Checks, c => c.StartsWith("1 older picture deleted"));
    }
}
