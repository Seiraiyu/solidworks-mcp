using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PictureFileTests : IDisposable
{
    readonly string _dir = TempDir.Create();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A picture as SOLIDWORKS draws one: a background (plain, or a gradient from top to bottom) and, optionally, a filled box.</summary>
    static Bitmap Picture(int width, int height, Color top, Color bottom, Rectangle? box = null, Color? boxColour = null)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        for (int y = 0; y < height; y++)
        {
            double t = height == 1 ? 0 : (double)y / (height - 1);
            var row = Color.FromArgb((int)Math.Round(top.R + (bottom.R - top.R) * t), (int)Math.Round(top.G + (bottom.G - top.G) * t), (int)Math.Round(top.B + (bottom.B - top.B) * t));
            for (int x = 0; x < width; x++) bitmap.SetPixel(x, y, row);
        }
        if (box != null)
        {
            using var g = Graphics.FromImage(bitmap);
            using var brush = new SolidBrush(boxColour ?? Color.SteelBlue);
            g.FillRectangle(brush, box.Value);
        }
        return bitmap;
    }

    /// <summary>The picture written as SOLIDWORKS' SaveBMP writes it, then as PNG through WritePng; the PNG's path.</summary>
    string Written(Bitmap picture, string name = "shot")
    {
        string bmp = Path.Combine(_dir, name + ".bmp");
        string png = Path.Combine(_dir, name + ".png");
        using (picture) picture.Save(bmp, ImageFormat.Bmp);
        PictureFile.WritePng(bmp, png);
        return png;
    }

    static readonly DateTime LongAgo = DateTime.UtcNow.AddMinutes(-1);

    [Fact]
    public void A_bitmap_becomes_a_PNG_of_the_same_size_and_pixels()
    {
        string png = Written(Picture(64, 48, Color.White, Color.White, new Rectangle(10, 10, 20, 20), Color.Red));
        var head = File.ReadAllBytes(png).Take(8).ToArray();
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, head);
        using var back = new Bitmap(png);
        Assert.Equal(64, back.Width);
        Assert.Equal(48, back.Height);
        Assert.Equal(Color.Red.ToArgb(), back.GetPixel(15, 15).ToArgb());
        Assert.Equal(Color.White.ToArgb(), back.GetPixel(0, 0).ToArgb());
    }

    [Fact]
    public void A_model_on_a_plain_background_is_measured_and_passes()
    {
        string png = Written(Picture(200, 100, Color.White, Color.White, new Rectangle(50, 20, 100, 60)));
        var facts = PictureFile.Check(png, 200, 100, LongAgo, zoomedToFit: true);
        Assert.Equal("#ffffff", facts.Background);
        Assert.Equal(100.0 * 60 / (200 * 100), facts.ContentShare, 6);
        Assert.Equal(0.6, facts.SpanShare, 6);
        Assert.Equal(200, facts.Width);
        Assert.Equal(100, facts.Height);
        Assert.True(facts.Bytes > 0);
        Assert.Contains(facts.Checks, c => c.Contains("200 × 100 pixels as asked"));
        Assert.Contains(facts.Checks, c => c.StartsWith("not blank: 30.0% of its pixels differ from the background #ffffff, spanning 60% of the picture"));
    }

    [Fact]
    public void A_gradient_background_counts_as_background()
    {
        string png = Written(Picture(200, 150, Color.FromArgb(230, 235, 245), Color.FromArgb(90, 100, 140), new Rectangle(60, 40, 80, 70), Color.Orange));
        var facts = PictureFile.Check(png, 200, 150, LongAgo, zoomedToFit: true);
        Assert.Equal("#e6ebf5-#5a648c", facts.Background);
        Assert.Equal(80.0 * 70 / (200 * 150), facts.ContentShare, 6);
    }

    [Fact]
    public void A_model_touching_the_left_edge_still_counts()
    {
        var m = PictureFile.Measure(Pixels(Picture(100, 100, Color.White, Color.White, new Rectangle(0, 30, 50, 40))), 100, 100);
        Assert.Equal("#ffffff", m.Background);
        Assert.Equal(0.2, m.ContentShare, 6);
        Assert.Equal(0.5, m.SpanShare, 6);
    }

    [Fact]
    public void A_uniform_picture_is_blank()
    {
        string png = Written(Picture(120, 90, Color.Black, Color.Black));
        var e = Assert.Throws<SwAgentException>(() => PictureFile.Check(png, 120, 90, LongAgo, zoomedToFit: false));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("picture_blank", e.Error.Details!["check"]);
        Assert.Contains("is blank", e.Message);
        Assert.True(File.Exists(png));
    }

    [Fact]
    public void A_bare_gradient_is_blank()
    {
        string png = Written(Picture(120, 90, Color.FromArgb(230, 235, 245), Color.FromArgb(90, 100, 140)));
        var e = Assert.Throws<SwAgentException>(() => PictureFile.Check(png, 120, 90, LongAgo, zoomedToFit: true));
        Assert.Equal("picture_blank", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_speck_is_too_small_when_zoomed_to_fit_but_not_otherwise()
    {
        Bitmap Speck() => Picture(200, 200, Color.White, Color.White, new Rectangle(90, 90, 40, 40));
        var zoomed = Assert.Throws<SwAgentException>(() => PictureFile.Check(Written(Speck(), "a"), 200, 200, LongAgo, zoomedToFit: true));
        Assert.Equal("picture_span", zoomed.Error.Details!["check"]);
        var facts = PictureFile.Check(Written(Speck(), "b"), 200, 200, LongAgo, zoomedToFit: false);
        Assert.Equal(0.2, facts.SpanShare, 6);
    }

    /// <summary>A drawing sheet as SOLIDWORKS draws one: white, with one view's outline in thin black lines.</summary>
    static Bitmap Sheet(int width, int height, Rectangle outline, int line = 2)
    {
        var bitmap = Picture(width, height, Color.White, Color.White);
        using var g = Graphics.FromImage(bitmap);
        using var pen = new Pen(Color.Black, line) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
        g.DrawRectangle(pen, outline);
        return bitmap;
    }

    [Fact]
    public void A_sparse_drawing_sheet_passes_with_the_drawing_thresholds_but_not_as_a_model()
    {
        // About 0.2% of the pixels and 20% of the width, as the 10.A live run's A3 sheet with one view measured.
        Bitmap Sparse() => Sheet(1000, 1000, new Rectangle(400, 420, 200, 150));
        var facts = PictureFile.Check(Written(Sparse(), "drawing"), 1000, 1000, LongAgo, zoomedToFit: true, drawing: true);
        Assert.InRange(facts.ContentShare, PictureFile.MinDrawingContentShare, PictureFile.MinContentShare);
        Assert.InRange(facts.SpanShare, PictureFile.MinDrawingSpanShare, PictureFile.MinSpanShare);
        var model = Assert.Throws<SwAgentException>(() => PictureFile.Check(Written(Sparse(), "model"), 1000, 1000, LongAgo, zoomedToFit: true));
        Assert.Equal("picture_blank", model.Error.Details!["check"]);
    }

    [Fact]
    public void The_drawing_thresholds_are_below_the_models_and_still_refuse_a_blank_sheet_or_a_dot()
    {
        Assert.True(PictureFile.MinDrawingContentShare < PictureFile.MinContentShare);
        Assert.True(PictureFile.MinDrawingSpanShare < PictureFile.MinSpanShare);
        var blank = Assert.Throws<SwAgentException>(() => PictureFile.Check(Written(Picture(400, 300, Color.White, Color.White), "blank"), 400, 300, LongAgo, zoomedToFit: true, drawing: true));
        Assert.Equal("picture_blank", blank.Error.Details!["check"]);
        var dot = Assert.Throws<SwAgentException>(() => PictureFile.Check(Written(Picture(1000, 1000, Color.White, Color.White, new Rectangle(490, 490, 40, 40), Color.Black), "dot"), 1000, 1000, LongAgo, zoomedToFit: true, drawing: true));
        Assert.Equal("picture_span", dot.Error.Details!["check"]);
    }

    [Fact]
    public void A_zoomed_picture_drawn_off_centre_is_moved_to_the_middle_over_its_background()
    {
        // SaveBMP pictures the document's whole frame, FeatureManager strip included, so a zoomed model comes out right of centre.
        Color top = Color.FromArgb(230, 235, 245), bottom = Color.FromArgb(90, 100, 140);
        string bmp = Path.Combine(_dir, "off.bmp"), png = Path.Combine(_dir, "off.png");
        using (var picture = Picture(200, 100, top, bottom, new Rectangle(120, 20, 60, 40), Color.Orange)) picture.Save(bmp, ImageFormat.Bmp);
        var moved = PictureFile.WritePng(bmp, png, centre: true);
        Assert.Equal((-50, 10), moved);
        using var back = new Bitmap(png);
        Assert.Equal(Color.Orange.ToArgb(), back.GetPixel(70, 30).ToArgb());
        Assert.Equal(Color.Orange.ToArgb(), back.GetPixel(129, 69).ToArgb());
        using var expected = Picture(200, 100, top, bottom);
        foreach (var (x, y) in new[] { (150, 25), (179, 59), (69, 50), (100, 29), (100, 70) })
            Assert.Equal(expected.GetPixel(x, y).ToArgb(), back.GetPixel(x, y).ToArgb());
        var m = PictureFile.Measure(Pixels(new Bitmap(png)), 200, 100);
        Assert.Equal(60.0 * 40 / (200 * 100), m.ContentShare, 6);
    }

    [Fact]
    public void A_picture_not_zoomed_is_written_as_drawn()
    {
        string bmp = Path.Combine(_dir, "user.bmp"), png = Path.Combine(_dir, "user.png");
        using (var picture = Picture(200, 100, Color.White, Color.White, new Rectangle(120, 20, 60, 40), Color.Red)) picture.Save(bmp, ImageFormat.Bmp);
        Assert.Equal((0, 0), PictureFile.WritePng(bmp, png));
        using var back = new Bitmap(png);
        Assert.Equal(Color.Red.ToArgb(), back.GetPixel(120, 20).ToArgb());
    }

    [Fact]
    public void Content_cut_by_an_edge_is_not_moved_along_that_edge_and_a_blank_picture_not_at_all()
    {
        var (pixels, dx, dy) = PictureFile.Centre(Pixels(Picture(200, 100, Color.White, Color.White, new Rectangle(150, 10, 50, 40), Color.Red)), 200, 100);
        Assert.Equal((0, 20), (dx, dy));
        Assert.Equal(Color.Red.ToArgb(), pixels[35 * 200 + 199]);
        Assert.Equal(Color.White.ToArgb(), pixels[25 * 200 + 199]);
        var blank = PictureFile.Centre(Pixels(Picture(50, 50, Color.White, Color.White)), 50, 50);
        Assert.Equal((0, 0), (blank.Dx, blank.Dy));
    }

    [Fact]
    public void A_picture_of_another_size_fails()
    {
        string png = Written(Picture(100, 80, Color.White, Color.White, new Rectangle(10, 10, 80, 60)));
        var e = Assert.Throws<SwAgentException>(() => PictureFile.Check(png, 1280, 960, LongAgo, zoomedToFit: true));
        Assert.Equal("picture_size", e.Error.Details!["check"]);
        Assert.Equal("1280 × 960", e.Error.Details["expected"]);
        Assert.Equal("100 × 80", e.Error.Details["measured"]);
    }

    [Fact]
    public void A_file_that_is_not_a_PNG_fails()
    {
        string bmp = Path.Combine(_dir, "shot.bmp");
        using (var picture = Picture(50, 50, Color.White, Color.White, new Rectangle(5, 5, 40, 40))) picture.Save(bmp, ImageFormat.Bmp);
        var e = Assert.Throws<SwAgentException>(() => PictureFile.Check(bmp, 50, 50, LongAgo, zoomedToFit: true));
        Assert.Equal("file_format", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_file_older_than_the_call_was_not_written_by_it()
    {
        string png = Written(Picture(50, 50, Color.White, Color.White, new Rectangle(5, 5, 40, 40)));
        var e = Assert.Throws<SwAgentException>(() => PictureFile.Check(png, 50, 50, DateTime.UtcNow.AddMinutes(5), zoomedToFit: true));
        Assert.Equal("file_written", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_new_path_is_the_title_and_the_time_in_the_folder()
    {
        var at = new DateTime(2026, 12, 2, 14, 5, 6, 789, DateTimeKind.Utc);
        Assert.Equal(Path.Combine(_dir, "block-20261202-140506-789.png"), ScreenshotFolder.NewPath(_dir, "block.SLDPRT", at));
        Assert.Equal(Path.Combine(_dir, "a_b-20261202-140506-789.png"), ScreenshotFolder.NewPath(_dir, "a|b", at));
        Assert.Equal(Path.Combine(_dir, "document-20261202-140506-789.png"), ScreenshotFolder.NewPath(_dir, "", at));
        Assert.EndsWith(Path.Combine("solidworks-mcp", "screenshots"), ScreenshotFolder.Default);
    }

    [Fact]
    public void The_folder_keeps_its_newest_pictures_and_nothing_else_is_touched()
    {
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 5; i++)
        {
            string f = Path.Combine(_dir, $"p{i}.png");
            File.WriteAllText(f, "x");
            File.SetLastWriteTimeUtc(f, start.AddMinutes(i));
        }
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "kept");
        var deleted = ScreenshotFolder.Prune(_dir, keep: 3);
        Assert.Equal(new[] { "p1.png", "p0.png" }, deleted.Select(Path.GetFileName).ToArray());
        Assert.Equal(new[] { "notes.txt", "p2.png", "p3.png", "p4.png" }, Directory.GetFiles(_dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Empty(ScreenshotFolder.Prune(Path.Combine(_dir, "none")));
    }

    static int[] Pixels(Bitmap bitmap)
    {
        using (bitmap)
        {
            var pixels = new int[bitmap.Width * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++) pixels[y * bitmap.Width + x] = bitmap.GetPixel(x, y).ToArgb();
            }
            return pixels;
        }
    }
}
