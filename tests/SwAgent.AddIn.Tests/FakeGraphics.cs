using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace SwAgent.AddIn.Tests;

/// <summary>What a <see cref="FakeDocument"/>'s picture shows.</summary>
enum FakePictureContent
{
    /// <summary>The model, filling half the picture's width and height in its middle.</summary>
    Model,

    /// <summary>Nothing but SOLIDWORKS' gradient background.</summary>
    Blank,

    /// <summary>A model drawn as a speck, a tenth of the picture across.</summary>
    Speck,

    /// <summary>A wide model, nine tenths of the picture across and half its height.</summary>
    Wide,

    /// <summary>A drawing view's outline in thin black lines, three tenths of the picture across, as on a sheet.</summary>
    LineArt,
}

/// <summary>One picture SaveBitmap took, and the state the document was in at that moment.</summary>
sealed class FakePicture
{
    public FakePicture(string path, int width, int height, ViewCamera camera, int display, int selected, string? sheet, bool treeShown)
    {
        Path = path;
        Width = width;
        Height = height;
        Camera = camera;
        Display = display;
        Selected = selected;
        Sheet = sheet;
        TreeShown = treeShown;
    }

    public string Path { get; }
    public int Width { get; }
    public int Height { get; }
    public ViewCamera Camera { get; }
    public int Display { get; }
    public int Selected { get; }
    public string? Sheet { get; }
    public bool TreeShown { get; }
}

/// <summary>
/// A document's window for document.screenshot's tests: a camera that standard and named views and zoom to fit move, a
/// display mode, and SaveBitmap writing a bitmap as SOLIDWORKS' SaveBMP does (a gradient background with the model in the
/// middle, or blank), recording the state at each picture.
/// </summary>
sealed partial class FakeDocument : ISwGraphics
{
    public ISwGraphics Graphics => this;

    /// <summary>The user's view before any call: looking along a skewed direction, zoomed in, moved.</summary>
    public ViewCamera View { get; set; } = new ViewCamera(
        new[] { 0.8, 0.1, 0.2, 0.0, 0.3, 0.9, 0.1, 0.0, 0.5, 0.2, 0.7, 0.0, 0.0, 0.0, 0.0, 1.0 }, new[] { 0.01, -0.02, 0.0 }, 3.5);

    /// <summary>The display mode, swViewDisplayMode_e; the user's is hidden lines removed (2).</summary>
    public int Display { get; set; } = 2;

    /// <summary>When false, the document has no model view (Camera is null).</summary>
    public bool HasView { get; set; } = true;

    /// <summary>The model's named views; standard views come as SOLIDWORKS names them.</summary>
    public List<string> Named { get; } = new List<string> { "*Front", "*Back", "*Left", "*Right", "*Top", "*Bottom", "*Isometric", "*Trimetric", "*Dimetric", "Detail A" };

    /// <summary>Every graphics call, in order.</summary>
    public List<string> GraphicsCalls { get; } = new List<string>();

    public List<FakePicture> Pictures { get; } = new List<FakePicture>();

    public FakePictureContent Content { get; set; } = FakePictureContent.Model;

    /// <summary>When set, SaveBitmap writes a picture of this size whatever it was asked for.</summary>
    public (int Width, int Height)? BitmapSize { get; set; }

    /// <summary>How many pixels right of the middle SaveBitmap draws the content, as SaveBMP does when the FeatureManager pane is shown.</summary>
    public int OffsetRight { get; set; }

    /// <summary>How many pixels further right SaveBitmap draws the content while the FeatureManager tree is shown (SaveBMP pictures the strip behind it too).</summary>
    public int TreeStripPx { get; set; }

    /// <summary>When true, SaveBitmap answers false and writes nothing.</summary>
    public bool BitmapFails { get; set; }

    /// <summary>When true, SaveBitmap answers true and writes nothing.</summary>
    public bool BitmapWritesNothing { get; set; }

    /// <summary>When true, taking a picture marks the document as having unsaved changes.</summary>
    public bool PictureMarksDirty { get; set; }

    /// <summary>When true, SetCamera leaves the camera where it is (SOLIDWORKS not taking it back).</summary>
    public bool CameraIgnored { get; set; }

    /// <summary>Whether the FeatureManager tree is shown beside the graphics area; the user's is shown.</summary>
    public bool TreeShown { get; set; } = true;

    /// <summary>When true, HideFeatureManager(false) leaves the tree hidden (SOLIDWORKS not showing it again).</summary>
    public bool TreeStaysHidden { get; set; }

    /// <summary>Where the visible box starts while the tree is shown; with it hidden the box starts at 559.</summary>
    public int TreeShownLeft { get; set; } = 800;

    /// <summary>Run as SaveBitmap is called, before it draws: lets a test change the world mid-picture.</summary>
    public Action? BeforePicture { get; set; }

    /// <summary>
    /// The visible box in screen pixels: it starts further right while the FeatureManager tree is shown, and, as SOLIDWORKS'
    /// does, it also moves with the camera (the 10.A live run read 800 267 1427 789 and 808 298 1345 844 with the tree shown).
    /// </summary>
    public IReadOnlyList<int>? VisibleBox()
    {
        if (!HasView) return null;
        int camera = (int)(View.Scale * 10 + View.Orientation[11]);
        return new[] { (TreeShown ? TreeShownLeft : 559) + camera, 267 + camera, 1427, 789 };
    }

    public void HideFeatureManager(bool hide)
    {
        GraphicsCalls.Add(hide ? "hide tree" : "show tree");
        if (hide) TreeShown = false;
        else if (!TreeStaysHidden) TreeShown = true;
    }

    public ViewCamera? Camera() => HasView ? View : null;

    public void SetCamera(ViewCamera camera)
    {
        GraphicsCalls.Add("set camera");
        if (!CameraIgnored) View = camera;
    }

    public int DisplayMode() => HasView ? Display : 0;

    public void SetDisplayMode(int mode)
    {
        GraphicsCalls.Add($"display {mode}");
        Display = mode;
    }

    public IReadOnlyList<string> NamedViews() => Named.ToList();

    public void ShowStandardView(int view)
    {
        GraphicsCalls.Add($"standard view {view}");
        View = Looking(view, View.Scale);
    }

    public void ShowNamedView(string name)
    {
        GraphicsCalls.Add($"named view {name}");
        View = Looking(100 + Named.IndexOf(name), View.Scale);
    }

    public void ZoomToFit()
    {
        GraphicsCalls.Add("zoom to fit");
        View = new ViewCamera(View.Orientation.ToArray(), new[] { 0.0, 0.0, 0.0 }, 1.0);
    }

    public bool SaveBitmap(string path, int width, int height)
    {
        GraphicsCalls.Add($"bitmap {width} x {height}");
        BeforePicture?.Invoke();
        Pictures.Add(new FakePicture(path, width, height, View, Display, Selected.Count, Drw?.Active, TreeShown));
        if (BitmapFails) return false;
        if (PictureMarksDirty) Document.Dirty = true;
        if (BitmapWritesNothing) return true;
        var (w, h) = BitmapSize ?? (width, height);
        using var bitmap = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            using var background = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(240, 244, 250), Color.FromArgb(150, 160, 190), 90f);
            g.FillRectangle(background, 0, 0, w, h);
            if (Content == FakePictureContent.LineArt)
            {
                int bw = (int)(w * 0.3), bh = (int)(h * 0.3);
                using var pen = new Pen(Color.Black, 2) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
                g.DrawRectangle(pen, (w - bw) / 2 + OffsetRight, (h - bh) / 2, bw, bh);
            }
            else if (Content != FakePictureContent.Blank)
            {
                double share = Content == FakePictureContent.Model ? 0.5 : Content == FakePictureContent.Wide ? 0.9 : 0.1;
                int bw = Math.Max(1, (int)(w * share)), bh = Math.Max(1, (int)(h * (Content == FakePictureContent.Wide ? 0.5 : share)));
                using var model = new SolidBrush(Color.FromArgb(70, 110, 160));
                g.FillRectangle(model, (w - bw) / 2 + OffsetRight + (TreeShown ? TreeStripPx : 0), (h - bh) / 2, bw, bh);
            }
        }
        bitmap.Save(path, ImageFormat.Bmp);
        return true;
    }

    /// <summary>A camera looking from <paramref name="marker"/> (a standard view's id, or 100 + a named view's index), at this scale.</summary>
    static ViewCamera Looking(int marker, double scale) =>
        new ViewCamera(new[] { 1.0, 0, 0, 0, 0, 1.0, 0, 0, 0, 0, 1.0, marker, 0, 0, 0, 1.0 }, new[] { 0.0, 0.0, 0.0 }, scale);
}
