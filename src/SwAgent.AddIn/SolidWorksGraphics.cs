using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SwAgent.AddIn;

/// <summary>The real document's window for document.screenshot (design 1125, Screenshots), through IModelDoc2 and its active IModelView.</summary>
internal sealed partial class SolidWorksDocument : ISwGraphics
{
    public ISwGraphics Graphics => this;

    IModelView? View => Doc.ActiveView as IModelView;

    public ViewCamera? Camera()
    {
        var view = View;
        if (view == null) return null;
        if (!(view.Orientation3 is IMathTransform orientation) || !(orientation.ArrayData is double[] o)) return null;
        double[] t = view.Translation3 is IMathVector translation && translation.ArrayData is double[] v ? v : new double[3];
        return new ViewCamera(o, t, view.Scale2);
    }

    public void SetCamera(ViewCamera camera)
    {
        var view = View;
        if (view == null) return;
        var math = (IMathUtility)_sw.GetMathUtility();
        if (math.CreateTransform(camera.Orientation.ToArray()) is MathTransform orientation) view.Orientation3 = orientation;
        view.Scale2 = camera.Scale;
        if (math.CreateVector(camera.Translation.ToArray()) is MathVector translation) view.Translation3 = translation;
        view.GraphicsRedraw(null);
    }

    public int DisplayMode() => View?.DisplayMode ?? 0;

    public void SetDisplayMode(int mode)
    {
        var view = View;
        if (view != null) view.DisplayMode = mode;
    }

    public IReadOnlyList<string> NamedViews() =>
        Doc.GetModelViewNames() is object[] names ? names.OfType<string>().ToList() : new List<string>();

    public void ShowStandardView(int view) => Doc.ShowNamedView2("", view);

    public void ShowNamedView(string name) => Doc.ShowNamedView2(name, -1);

    public void ZoomToFit() => Doc.ViewZoomtofit2();

    public bool SaveBitmap(string path, int width, int height) => Doc.SaveBMP(path, width, height);

    public IReadOnlyList<int>? VisibleBox() =>
        View?.GetVisibleBox() is int[] box && box.Length == 4 ? box.ToList() : null;

    public void HideFeatureManager(bool hide) => Doc.Extension.HideFeatureManager(hide);
}
