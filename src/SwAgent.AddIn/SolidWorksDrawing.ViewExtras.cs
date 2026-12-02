using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Auxiliary, broken and cropped views (design 1142, plan 12.E), through IDrawingDoc, IView and IBreakLine. An edge is
/// selected through its view or by its own Select4, a view by its name, a profile's segments one by one: nothing is
/// picked by sheet coordinates and no array of objects is passed. Profiles are drawn in the view's own sketch
/// (ViewCutGeometry.ToViewSketch). How each call is asked is ViewExtraRecipes'. Covered by 12.E's diagnostic pass and the
/// extras live suite, not by unit tests.
/// </summary>
internal sealed partial class SolidWorksDrawing
{
    // 12.E pass: recipe 0 (the edge selected through its parent) makes it; it faces toward the side it is put on; its label does not read back (#91), nor does FlipView (#92).
    public string? AuxiliaryView(string parent, object edge, SheetPoint at, bool aligned, string label, bool flip, int recipe)
    {
        var v = View(parent);
        if (v.Sheet?.GetName() is string sheet) ShowSheet(sheet);
        var before = new HashSet<string>(AllViews().Select(x => x.GetName2()), StringComparer.Ordinal);
        _doc.ClearSelection2(true);
        try
        {
            if (!SelectEdge(v, edge, recipe)) return null;
            if (recipe == 3)
            {
                if (!_drawing.CreateAuxiliaryViewAt(at.X / Mm, at.Y / Mm, 0, !aligned)) return null;
                return AllViews().Select(x => x.GetName2()).FirstOrDefault(n => !before.Contains(n));
            }
            return (_drawing.CreateAuxiliaryViewAt2(at.X / Mm, at.Y / Mm, 0, !aligned, label, true, flip) as IView)?.GetName2();
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }

    /// <summary>Selects an auxiliary view's edge as its recipe says: through the view (0 and 3), or by IEntity.Select4 with the view in its SelectData and mark 0 (1) or 1 (2).</summary>
    bool SelectEdge(IView view, object edge, int recipe)
    {
        if (recipe == 0 || recipe == 3) return view.SelectEntity(edge, false);
        if (!(edge is IEntity entity) || !(_doc.SelectionManager is ISelectionMgr manager) || !(manager.CreateSelectData() is SelectData data)) return false;
        data.View = (View)view;
        data.Mark = recipe == 1 ? 0 : 1;
        return entity.Select4(false, data);
    }

    public AuxiliaryFacts? ReadAuxiliary(string view)
    {
        var v = Find(view);
        if (v == null || v.Type != (int)swDrawingViewTypes_e.swDrawingAuxiliaryView) return null;
        return new AuxiliaryFacts { Label = (v.GetProjectionArrow() as IProjectionArrow)?.GetLabel(), Flipped = v.FlipView, Alignment = v.GetAlignment() };
    }

    // 12.E diagnostic pass (run 20261202-154310-054): positions are in the view's own sketch (frame 1); swBreakLineVertical shortens x; BreakLineGap's unit is unmeasured (#93); a broken view's polylines and outline do not leave the band out.
    public bool Break(string view, BreakSpec spec)
    {
        var v = View(view);
        if (v.Sheet?.GetName() is string sheet) ShowSheet(sheet);
        var t = Transform(view) ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gives no transform for {view}");
        var position = v.Position is double[] p && p.Length >= 2 ? new SheetPoint(p[0] * Mm, p[1] * Mm) : new SheetPoint();
        double a = ViewExtraRecipes.ToSolidWorks(spec.Frame, spec.FromMm, t, spec.Orientation, position);
        double b = ViewExtraRecipes.ToSolidWorks(spec.Frame, spec.ToMm, t, spec.Orientation, position);
        int before = BreakLineObjects(v).Count;
        _doc.ClearSelection2(true);
        try
        {
            if (!_doc.Extension.SelectByID2(view, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0)) return false;
            v.InsertBreak3(ViewExtraRecipes.Lines(spec.Orientation), a, b, ViewExtraRecipes.Style(spec.Style), 1, false);
            if (BreakLineObjects(v).Count <= before) return false;
            if (spec.GapRaw is double gap) v.BreakLineGap = gap;
            _doc.ClearSelection2(true);
            if (!_doc.Extension.SelectByID2(view, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0))
            {
                DeleteBreakLines(v);
                return false;
            }
            _drawing.BreakView();
            _doc.GraphicsRedraw2();
            if (v.IsBroken()) return true;
            DeleteBreakLines(v);
            return false;
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }

    static List<IBreakLine> BreakLineObjects(IView v) =>
        v.GetBreakLines() is object[] lines ? lines.OfType<IBreakLine>().ToList() : new List<IBreakLine>();

    public IReadOnlyList<BreakLineFacts> BreakLines(string view) =>
        BreakLineObjects(View(view)).Select(l => new BreakLineFacts { Orientation = l.Orientation, Style = l.Style, Position1 = l.GetPosition(0), Position2 = l.GetPosition(1) }).ToList();

    public double BreakGap(string view) => View(view).BreakLineGap;

    public void SetBreakGap(string view, double raw)
    {
        View(view).BreakLineGap = raw;
        _doc.GraphicsRedraw2();
    }

    public bool Unbreak(string view)
    {
        var v = View(view);
        if (v.Sheet?.GetName() is string sheet) ShowSheet(sheet);
        _doc.ClearSelection2(true);
        try
        {
            if (v.IsBroken() && _doc.Extension.SelectByID2(view, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0)) _drawing.UnBreakView();
            bool none = DeleteBreakLines(v);
            _doc.GraphicsRedraw2();
            return none && !v.IsBroken();
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }

    /// <summary>Deletes every break line a view holds, one at a time; true when none is left.</summary>
    bool DeleteBreakLines(IView v)
    {
        foreach (var line in BreakLineObjects(v))
        {
            _doc.ClearSelection2(true);
            if (line.Select(false, null)) _doc.Extension.DeleteSelection2(0);
        }
        _doc.ClearSelection2(true);
        return BreakLineObjects(v).Count == 0;
    }

    // 12.E pass: Crop crops; a cropped view's polylines lie inside the profile; a crop comes off by nothing (#94).
    public int? Crop(string view, CropProfile profile, int recipe)
    {
        var v = View(view);
        var segments = new List<ISketchSegment>();
        var first = DrawInView(view, (sketch, position, scale) =>
        {
            if (profile.Centre is SheetPoint c)
            {
                var o = ViewCutGeometry.ToViewSketch(position, scale, c);
                return sketch.CreateCircleByRadius(o.X / Mm, o.Y / Mm, 0, profile.RadiusMm / scale / Mm);
            }
            var a = ViewCutGeometry.ToViewSketch(position, scale, profile.CornerA!);
            var b = ViewCutGeometry.ToViewSketch(position, scale, profile.CornerB!);
            if (!(sketch.CreateCornerRectangle(a.X / Mm, a.Y / Mm, 0, b.X / Mm, b.Y / Mm, 0) is object[] made)) return null;
            segments.AddRange(made.OfType<ISketchSegment>());
            return segments.FirstOrDefault() as SketchSegment;
        });
        if (first == null) return null;
        if (segments.Count == 0) segments.Add(first);
        try
        {
            _doc.ClearSelection2(true);
            bool all = true;
            for (int i = 0; i < segments.Count; i++) all &= segments[i].Select4(i > 0, null);
            int? answer = all ? (recipe == 0 ? v.Crop() : v.Crop2(false, false, 0)) : (int?)null;
            if (answer != ViewExtraRecipes.CropNoError) DeleteSegments(segments);
            _doc.GraphicsRedraw2();
            return answer;
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }

    /// <summary>Deletes sketch segments the add-in drew, selecting them together.</summary>
    void DeleteSegments(IReadOnlyList<ISketchSegment> segments)
    {
        _doc.ClearSelection2(true);
        bool any = false;
        for (int i = 0; i < segments.Count; i++) any |= segments[i].Select4(any, null);
        if (any) _doc.Extension.DeleteSelection2(0);
        _doc.ClearSelection2(true);
    }

    public void EndCommand(string view, int recipe)
    {
        var v = Find(view);
        string? sheet = v?.Sheet?.GetName() ?? ActiveSheet();
        switch (recipe)
        {
            case 0:
                _doc.ClearSelection2(true);
                if (sheet != null) _drawing.ActivateSheet(sheet);
                break;
            case 1:
                if (_drawing.GetFirstView() is IView sheetView) _drawing.ActivateView(sheetView.GetName2());
                break;
            case 2:
                _doc.EditRebuild3();
                break;
            default:
                _doc.ClearSelection2(true);
                _doc.Extension.SelectByID2(view, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
                _doc.ClearSelection2(true);
                break;
        }
        _doc.GraphicsRedraw2();
    }

    public SheetBox? Outline(string view) =>
        View(view).GetOutline() is double[] o && o.Length >= 4 ? new SheetBox { Min = new SheetPoint(o[0] * Mm, o[1] * Mm), Max = new SheetPoint(o[2] * Mm, o[3] * Mm) } : null;

    public bool Uncrop(string view, int recipe)
    {
        var v = View(view);
        if (v.Sheet?.GetName() is string sheet) ShowSheet(sheet);
        _doc.ClearSelection2(true);
        try
        {
            switch (recipe)
            {
                case 0:
                    if (CutLabels(view).Count > 0 || !(v.GetSketch() is ISketch sketch) || !(sketch.GetSketchSegments() is object[] items)) return false;
                    var segments = items.OfType<ISketchSegment>().ToList();
                    if (segments.Count == 0 || !Activate(view)) return false;
                    for (int i = 0; i < segments.Count; i++)
                    {
                        if (!segments[i].Select4(i > 0, null)) return false;
                    }
                    _doc.Extension.DeleteSelection2(0);
                    break;
                case 1:
                    v.Crop();
                    break;
                default:
                    _doc.EditUndo2(1);
                    break;
            }
            _doc.GraphicsRedraw2();
            return !v.IsCropped();
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }
}
