using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SwAgent.AddIn;

/// <summary>
/// Where a document's model view looks from, as numbers, so document.screenshot can put it back and check it is back:
/// IModelView.Orientation3's sixteen ArrayData values, Translation3's three, and Scale2.
/// </summary>
public sealed class ViewCamera
{
    public ViewCamera(double[] orientation, double[] translation, double scale)
    {
        if (orientation.Length != 16) throw new ArgumentException("an orientation is a MathTransform's 16 values", nameof(orientation));
        if (translation.Length != 3) throw new ArgumentException("a translation is a MathVector's 3 values", nameof(translation));
        Orientation = orientation.ToArray();
        Translation = translation.ToArray();
        Scale = scale;
    }

    public IReadOnlyList<double> Orientation { get; }

    public IReadOnlyList<double> Translation { get; }

    public double Scale { get; }

    /// <summary>True when every value of <paramref name="other"/> is within <paramref name="tolerance"/> of this one's.</summary>
    public bool Same(ViewCamera other, double tolerance = 1e-9) =>
        Math.Abs(Scale - other.Scale) <= tolerance &&
        Orientation.Zip(other.Orientation, (a, b) => Math.Abs(a - b)).All(d => d <= tolerance) &&
        Translation.Zip(other.Translation, (a, b) => Math.Abs(a - b)).All(d => d <= tolerance);

    public override string ToString() => string.Format(CultureInfo.InvariantCulture, "orientation [{0}], translation [{1}], scale {2:0.######}",
        string.Join(" ", Orientation.Select(v => v.ToString("0.####", CultureInfo.InvariantCulture))),
        string.Join(" ", Translation.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture))), Scale);
}

/// <summary>
/// What document.screenshot needs of a document's window (design 1125, Screenshots): its model view's camera and display
/// mode, standard and named views, zoom to fit, and SOLIDWORKS' own picture of it. UI thread only. Covered by the 10.A live
/// run, not by unit tests.
/// </summary>
public interface ISwGraphics
{
    /// <summary>The active model view's camera; null when the document has no model view (IModelDoc2.ActiveView is null).</summary>
    ViewCamera? Camera();

    /// <summary>Puts the active model view's camera back (Orientation3, Scale2, Translation3 from MathUtility values) and redraws.</summary>
    void SetCamera(ViewCamera camera);

    /// <summary>The active model view's display mode (IModelView.DisplayMode, swViewDisplayMode_e); 0 when there is no model view.</summary>
    int DisplayMode();

    /// <summary>Sets the active model view's display mode (swViewDisplayMode_e).</summary>
    void SetDisplayMode(int mode);

    /// <summary>The model's named views (IModelDoc2.GetModelViewNames), the standard ones included as SOLIDWORKS names them.</summary>
    IReadOnlyList<string> NamedViews();

    /// <summary>Shows a standard view (IModelDoc2.ShowNamedView2 with its swStandardViews_e id).</summary>
    void ShowStandardView(int view);

    /// <summary>Shows a named view (IModelDoc2.ShowNamedView2 with the name and id -1).</summary>
    void ShowNamedView(string name);

    /// <summary>Zooms the view to fit the model or the sheet (IModelDoc2.ViewZoomtofit2).</summary>
    void ZoomToFit();

    /// <summary>Writes SOLIDWORKS' picture of the active view as a bitmap of this size (IModelDoc2.SaveBMP); SOLIDWORKS' answer.</summary>
    bool SaveBitmap(string path, int width, int height);

    /// <summary>
    /// The active model view's visible graphics area in screen pixels, left, top, right, bottom (IModelView.GetVisibleBox);
    /// null when there is no model view. It widens when the FeatureManager tree is hidden, which is how its state is read.
    /// </summary>
    IReadOnlyList<int>? VisibleBox();

    /// <summary>Hides or shows the FeatureManager tree beside the graphics area (IModelDocExtension.HideFeatureManager, which always answers true).</summary>
    void HideFeatureManager(bool hide);
}
