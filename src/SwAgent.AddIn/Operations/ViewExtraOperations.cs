using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What view.auxiliary, view.break and view.crop share: refusing, before anything is changed, what SOLIDWORKS 2027 cannot do, and the view named.</summary>
static class ViewExtras
{
    /// <summary>The recipe an operation uses for <paramref name="kind"/> (ViewExtraRecipes); operation_failed naming the gap and its issue when 2027 cannot do it.</summary>
    public static int Recipe(ViewExtraKind kind, string what)
    {
        if (ViewExtraRecipes.Gap(kind) is string gap)
            throw new SwAgentException(ErrorCode.OperationFailed, $"the add-in makes no {what}: {gap}. Nothing was changed", new JsonObject { ["gap"] = WireNames.ForEnum(kind) });
        return ViewExtraRecipes.Use(kind)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"the add-in has no way left to ask SOLIDWORKS for {what}: every recipe crashed it. Nothing was changed", new JsonObject { ["gap"] = WireNames.ForEnum(kind) });
    }

    /// <summary>invalid_argument naming the field when an option given is one 2027 cannot do (ViewExtraRecipes.OptionGap).</summary>
    public static void Option(bool given, string option, string field)
    {
        if (given && ViewExtraRecipes.OptionGap(option) is string gap)
            throw ViewRequests.Invalid(field, $"{field}: {gap}; leave it out");
    }

    /// <summary>The view named, as SOLIDWORKS holds it now, which must be one of <paramref name="types"/>.</summary>
    public static ViewFacts Of(ISwDrawing drawing, string name, string field, string what, params ViewType[] types)
    {
        var facts = drawing.ReadView(name)!;
        if (!types.Contains(facts.Type))
            throw ViewRequests.Invalid(field, $"{field}: {name} is a {WireNames.ForEnum(facts.Type)} view; {what} {string.Join(", ", types.Select(t => WireNames.ForEnum(t)))} views");
        return facts;
    }
}

public sealed class ViewAuxiliaryOperation : DrawingChangeOperation<ViewAuxiliaryRequest, ViewAuxiliaryResult>
{
    /// <summary>The gap between what a parent draws and an auxiliary view placed beside it, sheet mm.</summary>
    public const double GapMm = 20;

    public ViewAuxiliaryOperation(AddInServices services)
        : base(services)
    {
    }

    string _parent = "";
    SheetPoint _at = new SheetPoint();
    AuxiliarySight? _sight;
    Point3 _middle = new Point3();
    Vector3 _axis = new Vector3();
    bool _aligned;
    bool _flip;

    protected override string? DocumentOf(ViewAuxiliaryRequest request) => request.Document;

    protected override ViewAuxiliaryResult Change(ISwDocument doc, ISwDrawing drawing, ViewAuxiliaryRequest request, ModelTransaction tx, IOperationContext context)
    {
        int recipe = ViewExtras.Recipe(ViewExtraKind.Auxiliary, "auxiliary view");
        _parent = View(doc, drawing, request.Parent, "/parent");
        var (parent, model, t) = ViewCuts.Parent(drawing, _parent, "make an auxiliary view of");
        if (request.Edge == null) throw ViewRequests.Invalid("/edge", "/edge: name the straight edge of the parent the view looks square to");
        var edge = ViewEntities.ResolveShown(Services.References, doc, drawing, request.Edge, "/edge", ReferenceKind.Edge);
        if (edge.View != _parent) throw ViewRequests.Invalid("/edge/view", $"/edge/view: the edge must be one {_parent} shows, not one of {edge.View}");
        var info = Services.References.Describe(edge.Model, edge.Own);
        if (info.Geometry != GeometryType.Line || info.Origin == null || info.Axis == null)
            throw ViewRequests.Invalid("/edge", $"/edge: an auxiliary view looks square to a straight edge, and this is a {WireNames.ForEnum(info.Geometry)} {WireNames.ForEnum(info.Kind)}");
        _middle = info.Origin;
        _axis = info.Axis;
        ViewExtras.Option(request.Label != null, "label", "/label");
        ViewExtras.Option(request.Flip == true, "flip", "/flip");
        ViewExtras.Option(request.Aligned == false, "aligned_false", "/aligned");
        _aligned = request.Aligned ?? true;
        _flip = request.Flip == true;
        var extents = DrawingReader.Extents(drawing, parent) ?? throw ViewRequests.Invalid("/parent", $"/parent: {_parent} draws nothing");
        var away = ViewExtrasGeometry.SightAway(t, _middle, _axis, extents)
            ?? throw ViewRequests.Invalid("/edge", $"/edge: {_parent} draws the edge end on (as a point), so no view looks square to it across the sheet; name an edge it draws as a line");
        var sheet = drawing.ReadSheet(parent.Sheet)!;
        if (request.At is SheetPoint asked)
        {
            ViewRequests.OnSheet(asked, sheet, "/at");
            _sight = ViewExtrasGeometry.Sight(t, _middle, _axis, asked)
                ?? throw ViewRequests.Invalid("/at", FormattableString.Invariant($"/at: ({asked.X:0.###}, {asked.Y:0.###}) lies on the edge's drawn line through {away.Middle}; put the view to one side of it"));
            _at = asked;
        }
        else
        {
            var box = model.BoundingBox(precise: true) ?? throw ViewRequests.Invalid("/at", $"/at: {_parent}'s model gives no bounding box to place the view by; give at");
            _sight = away;
            _at = ViewExtrasGeometry.AuxiliaryPlace(away, extents, ViewGeometry.Depth(t, box), GapMm);
            ViewRequests.OnSheet(_at, sheet, "/at");
        }
        string label = ViewCuts.Label(drawing, request.Label);
        string described = EntityFilter.Describe(info);
        ViewCuts.Show(drawing, parent.Sheet);
        context.Log.Info($"view.auxiliary: {ViewExtraRecipes.Say(ViewExtraKind.Auxiliary, recipe)}; {_parent} square to the {described}, at {_at}, aligned {_aligned}, flip {_flip}, label {label}");
        // SOLIDWORKS 2027 leaves its Auxiliary View command open after CreateAuxiliaryViewAt2, and an open command is the
        // user's to every later call (extras live run 20261202-155514-769). It is ended on every path, as the table calls
        // do (#100): after a view is made, and also when SOLIDWORKS made none or recording it failed, before the failure
        // reaches the rollback. It is ended against the parent, the view that exists whatever was made, on its sheet.
        string name = TableCalls.Ended(Services, drawing, _parent, context, Name, () =>
        {
            string made = drawing.AuxiliaryView(_parent, edge.Entity, _at, _aligned, label, _flip, recipe)
                ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made no auxiliary view of {_parent} square to the {described}; nothing was left on the drawing", new JsonObject { ["parent"] = _parent });
            MadeView(doc, drawing, tx, made);
            return made;
        });
        // Put it where asked, as view.detail does: SOLIDWORKS keeps an aligned view on its projection line, so only its
        // distance along that line is moved; one not aligned is moved to at.
        if (drawing.ReadView(name) is ViewFacts made)
        {
            if (_aligned)
            {
                double along = ViewExtrasGeometry.AlongSight(_sight, _at, made.Position);
                if (Math.Abs(along) > ViewGeometry.PositionToleranceMm)
                {
                    context.Log.Info(FormattableString.Invariant($"view.auxiliary: {name} landed {along:0.###} mm along its projection line from {_at}; moving it back"));
                    drawing.SetPosition(name, new SheetPoint(made.Position.X - along * _sight.OffX, made.Position.Y - along * _sight.OffY));
                }
            }
            else if (!ViewGeometry.Near(made.Position, _at))
            {
                drawing.SetPosition(name, _at);
            }
        }
        return new ViewAuxiliaryResult
        {
            View = new ViewInfo { Name = name, Sheet = parent.Sheet },
            Label = label,
            Edge = described,
            Aligned = _aligned,
            Flipped = _flip,
            ModelUnsaved = model.Info().Dirty,
        };
    }

    /// <summary>
    /// Design 1142, Auxiliary, break and crop views: an auxiliary view of the parent at its scale, facing square to the edge
    /// and in the parent's view plane (0.01°), on the side asked, on its projection line when aligned, its label and flip
    /// read back, drawing within the model's box projected through its transform.
    /// </summary>
    protected override void Check(ISwDocument doc, ISwDrawing drawing, ViewAuxiliaryRequest request, ViewAuxiliaryResult result)
    {
        string name = result.View.Name;
        var sight = _sight!;
        var facts = drawing.ReadView(name) ?? throw ViewCreateOperation.Failed(name, "exists", "the view on its sheet", "no such view");
        if (facts.Type != ViewType.Auxiliary) throw ViewCreateOperation.Failed(name, "type", "auxiliary", WireNames.ForEnum(facts.Type));
        if (facts.Parent != _parent) throw ViewCreateOperation.Failed(name, "parent", _parent, facts.Parent ?? "none");
        var parent = drawing.ReadView(_parent)!;
        if (!DrawingReader.SameScale(facts.Scale, parent.Scale)) throw ViewCreateOperation.Failed(name, "scale", $"{_parent}'s, {parent.Scale}", facts.Scale.ToString());
        var parentT = drawing.Transform(_parent)!;
        var t = ViewChecks.Scale(drawing, name, parentT.Scale);
        int side = ViewExtraRecipes.AuxiliaryFacesSide * (_flip ? -1 : 1);
        if (ViewExtrasGeometry.SightMismatch(parentT, t, _axis, sight, side) is string why)
            throw ViewCreateOperation.Failed(name, "sight", $"facing square to the edge, in {_parent}'s view plane", why);
        if (_aligned)
        {
            if (ViewExtrasGeometry.ProjectionLineMismatch(sight, t, _middle) is string off)
                throw ViewCreateOperation.Failed(name, "alignment", $"on {_parent}'s projection line", off);
            double along = ViewExtrasGeometry.AlongSight(sight, _at, facts.Position);
            if (Math.Abs(along) > ViewGeometry.PositionToleranceMm)
                throw ViewCreateOperation.Failed(name, "position", $"{_at} along its projection line", FormattableString.Invariant($"{facts.Position}, {along:0.###} mm along the line from it"));
        }
        else if (!ViewGeometry.Near(facts.Position, _at))
        {
            throw ViewCreateOperation.Failed(name, "position", _at.ToString(), facts.Position.ToString());
        }
        var aux = drawing.ReadAuxiliary(name) ?? throw ViewCreateOperation.Failed(name, "auxiliary", "an auxiliary view's arrow", "none");
        if (ViewExtraRecipes.LabelReadsBack && !string.Equals(aux.Label, result.Label, StringComparison.OrdinalIgnoreCase))
            throw ViewCreateOperation.Failed(name, "label", result.Label ?? "", aux.Label ?? "none");
        if (!ViewExtraRecipes.LabelReadsBack) result.Label = null;
        if (aux.Flipped != _flip) throw ViewCreateOperation.Failed(name, "flip", _flip ? "flipped" : "not flipped", aux.Flipped ? "flipped" : "not flipped");
        ViewChecks.Drawn(drawing, name, parentT.Scale, null);
        if (Services.SolidWorks.OpenCommand() is string command)
            throw ViewCreateOperation.Failed(name, "command", "no command left open", $"'{command}' still open");
        result.Facing = ViewGeometry.Facing(t);
        result.View = Describe(doc, drawing, name);
    }
}

public sealed class ViewBreakOperation : DrawingChangeOperation<ViewBreakRequest, ViewBreakResult>
{
    public ViewBreakOperation(AddInServices services)
        : base(services)
    {
    }

    string _view = "";
    int _frame;
    ViewTransform? _t;
    SheetPoint _position = new SheetPoint();
    SheetBox? _before;
    Dictionary<string, double> _dimensions = new Dictionary<string, double>();

    protected override string? DocumentOf(ViewBreakRequest request) => request.Document;

    static Dictionary<string, double> Dimensions(ISwDrawing drawing, string sheet, string view) =>
        drawing.Annotations(sheet, view).Where(a => a.Kind == AnnotationKind.Dimension && a.Value != null).ToDictionary(a => a.Name, a => a.Value!.Value);

    protected override ViewBreakResult Change(ISwDocument doc, ISwDrawing drawing, ViewBreakRequest request, ModelTransaction tx, IOperationContext context)
    {
        _frame = ViewExtras.Recipe(ViewExtraKind.Break, "break");
        _view = View(doc, drawing, request.View, "/view");
        var facts = ViewExtras.Of(drawing, _view, "/view", "view.break breaks", ViewType.Model, ViewType.Projected, ViewType.Auxiliary);
        if (facts.Broken)
            throw ViewRequests.Invalid("/view", $"/view: {_view} is broken already, and a view takes one break here: take it out with view.set broken: false, then break it once across the wider band");
        if (facts.Cropped)
            throw ViewRequests.Invalid("/view", $"/view: {_view} is cropped, and a cropped view is not broken here: take the crop off with view.set cropped: false first");
        var style = request.Style ?? BreakStyle.Straight;
        ViewExtras.Option(request.GapMm != null, "gap_mm", "/gap_mm");
        ViewExtras.Option(request.Style != null, WireNames.ForEnum(style), "/style");
        if (request.GapMm is double g && !(g > 0 && g <= 100))
            throw ViewRequests.Invalid("/gap_mm", FormattableString.Invariant($"/gap_mm: the gap is more than 0 and at most 100 sheet mm, not {g}"));
        var model = drawing.ModelOf(_view) ?? throw ViewRequests.Invalid("/view", $"/view: {_view} shows no model that is loaded");
        _t = drawing.Transform(_view) ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gives no transform for {_view}");
        _position = facts.Position;
        var box = model.BoundingBox(precise: true) ?? throw ViewRequests.Invalid("/view", $"/view: {_view}'s model gives no bounding box to place the band in");
        var span = ViewExtrasGeometry.ModelSpan(_t, box, request.Orientation);
        if (ViewExtrasGeometry.BandOutside(request.FromMm, request.ToMm, span) is string outside) throw ViewRequests.Invalid("/from_mm", $"/from_mm: {outside}");
        _before = DrawingReader.Extents(drawing, facts) ?? throw ViewRequests.Invalid("/view", $"/view: {_view} draws nothing to break");
        _dimensions = Dimensions(drawing, facts.Sheet, _view);
        double gapBefore = drawing.BreakGap(_view);
        var spec = new BreakSpec
        {
            Orientation = request.Orientation, FromMm = request.FromMm, ToMm = request.ToMm, Style = style, Frame = _frame,
            GapRaw = request.GapMm is double gap ? ViewExtraRecipes.GapRaw(gap, _t.Scale) : (double?)null,
        };
        ViewCuts.Show(drawing, facts.Sheet);
        context.Log.Info(FormattableString.Invariant($"view.break: {ViewExtraRecipes.Say(ViewExtraKind.Break, _frame)}; {_view} {WireNames.ForEnum(request.Orientation)} {request.FromMm}..{request.ToMm} mm, {WireNames.ForEnum(style)}, gap {(request.GapMm?.ToString() ?? "the view's")}"));
        if (!drawing.Break(_view, spec))
        {
            throw new SwAgentException(ErrorCode.OperationFailed, FormattableString.Invariant($"SOLIDWORKS made no break in {_view} from {request.FromMm} to {request.ToMm} mm; nothing was left on the drawing"),
                new JsonObject { ["view"] = _view });
        }
        tx.Edited(new ChangedItem { Name = _view, Property = "broken", Before = "false", After = FormattableString.Invariant($"{WireNames.ForEnum(request.Orientation)} {request.FromMm}..{request.ToMm} mm") }, () =>
        {
            bool unbroken = drawing.Unbreak(_view);
            drawing.SetBreakGap(_view, gapBefore);
            if (!unbroken || drawing.ReadView(_view)?.Broken != false)
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not take the break out of {_view}");
        });
        return new ViewBreakResult { View = new ViewInfo { Name = _view, Sheet = facts.Sheet }, Orientation = request.Orientation, ModelUnsaved = model.Info().Dirty };
    }

    /// <summary>
    /// Design 1142: the view reads broken with one break whose positions read back as the band and whose style and gap are
    /// as asked; its dimensions keep their values. It draws as long as before less the band at its scale plus the gap, as
    /// tall across, where SOLIDWORKS gives a broken view's drawing to read; 2027 does not (12.E's pass, plan deviation 7), so
    /// there the length is the one it should draw.
    /// </summary>
    protected override void Check(ISwDocument doc, ISwDrawing drawing, ViewBreakRequest request, ViewBreakResult result)
    {
        var facts = drawing.ReadView(_view) ?? throw ViewCreateOperation.Failed(_view, "exists", "the view on its sheet", "no such view");
        if (!facts.Broken) throw ViewCreateOperation.Failed(_view, "broken", "broken", "not broken");
        var lines = drawing.BreakLines(_view);
        if (lines.Count != 1) throw ViewCreateOperation.Failed(_view, "break_lines", "one break", $"{lines.Count}");
        var line = lines[0];
        var o = request.Orientation;
        if (line.Orientation != ViewExtraRecipes.Lines(o))
            throw ViewCreateOperation.Failed(_view, "orientation", WireNames.ForEnum(o), ViewExtraRecipes.OrientationOf(line.Orientation) is BreakOrientation read ? WireNames.ForEnum(read) : $"SOLIDWORKS orientation {line.Orientation}");
        var style = request.Style ?? BreakStyle.Straight;
        if (line.Style != ViewExtraRecipes.Style(style))
            throw ViewCreateOperation.Failed(_view, "style", WireNames.ForEnum(style), ViewExtraRecipes.StyleOf(line.Style) is BreakStyle s ? WireNames.ForEnum(s) : $"SOLIDWORKS style {line.Style}");
        var t = _t!;
        // Read in the frame the positions were given in, through the transform and position the view had then (12.E's pass).
        double a = ViewExtraRecipes.FromSolidWorks(_frame, line.Position1, t, o, _position);
        double b = ViewExtraRecipes.FromSolidWorks(_frame, line.Position2, t, o, _position);
        double from = Math.Min(a, b), to = Math.Max(a, b);
        if (Math.Abs(from - request.FromMm) > ViewGeometry.PositionToleranceMm || Math.Abs(to - request.ToMm) > ViewGeometry.PositionToleranceMm)
            throw ViewCreateOperation.Failed(_view, "band", FormattableString.Invariant($"{request.FromMm:0.###}..{request.ToMm:0.###} mm"), FormattableString.Invariant($"{from:0.###}..{to:0.###} mm"));
        double gap = ViewExtraRecipes.GapMm(drawing.BreakGap(_view), t.Scale);
        if (request.GapMm is double asked && Math.Abs(gap - asked) > ViewGeometry.PositionToleranceMm)
            throw ViewCreateOperation.Failed(_view, "gap", FormattableString.Invariant($"{asked:0.###} mm"), FormattableString.Invariant($"{gap:0.###} mm"));
        double band = (request.ToMm - request.FromMm) * t.Scale;
        double expected = ViewExtrasGeometry.Along(_before!, o) - band + gap;
        if (ViewExtraRecipes.BrokenViewDrawsReadable)
        {
            var after = DrawingReader.Extents(drawing, facts) ?? throw ViewCreateOperation.Failed(_view, "extents", "edges drawn", "nothing drawn");
            if (ViewExtrasGeometry.BrokenMismatch(_before!, after, o, band, gap) is string why)
                throw ViewCreateOperation.Failed(_view, "extents", FormattableString.Invariant($"{_before} less the {band:0.###} mm band plus the {gap:0.###} mm gap"), why);
            expected = ViewExtrasGeometry.Along(after, o);
        }
        var now = Dimensions(drawing, facts.Sheet, _view);
        foreach (var d in _dimensions)
        {
            if (!now.TryGetValue(d.Key, out double value) || Math.Abs(value - d.Value) > 0.001)
                throw ViewCreateOperation.Failed(_view, "dimension", FormattableString.Invariant($"{d.Key} still {d.Value:0.###}"), now.ContainsKey(d.Key) ? FormattableString.Invariant($"{value:0.###}") : "gone");
        }
        var (sheetFrom, sheetTo) = ViewExtrasGeometry.BandOnSheet(t, o, request.FromMm, request.ToMm);
        result.FromMm = from;
        result.ToMm = to;
        result.SheetFromMm = sheetFrom;
        result.SheetToMm = sheetTo;
        result.Style = ViewExtraRecipes.StyleOf(line.Style) ?? style;
        result.GapMm = gap;
        result.LengthBeforeMm = ViewExtrasGeometry.Along(_before!, o);
        result.LengthAfterMm = expected;
        result.Dimensions = _dimensions.Select(d => FormattableString.Invariant($"{d.Key} {now[d.Key]:0.###}")).ToList();
        result.View = Describe(doc, drawing, _view);
    }
}

/// <summary>
/// view.crop. On SOLIDWORKS 2027 SP0 nothing takes a crop off again (12.E's diagnostic pass, #94), so a failed crop could
/// not be rolled back: design 1142 Q-A (Q1606) makes it a stated gap, refused before anything is drawn. The seam
/// (ISwDrawing.Crop, Uncrop) and diag.view_extras stay, so the crop can be offered once a way to take one off is found.
/// </summary>
public sealed class ViewCropOperation : DrawingChangeOperation<ViewCropRequest, ViewCropResult>
{
    public ViewCropOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(ViewCropRequest request) => request.Document;

    protected override ViewCropResult Change(ISwDocument doc, ISwDrawing drawing, ViewCropRequest request, ModelTransaction tx, IOperationContext context)
    {
        ViewExtras.Recipe(ViewExtraKind.Crop, "crop");
        if (ViewExtraRecipes.RollbackUncrop() == null)
            throw new SwAgentException(ErrorCode.OperationFailed, "the add-in makes no crop: it has no way to take one off again, so a failed crop could not be rolled back. Nothing was changed", new JsonObject { ["gap"] = "crop" });
        throw new SwAgentException(ErrorCode.OperationFailed, "the add-in makes no crop yet: a way to take a crop off was found, but view.crop has not been built on it. Nothing was changed", new JsonObject { ["gap"] = "crop" });
    }

    protected override void Check(ISwDocument doc, ISwDrawing drawing, ViewCropRequest request, ViewCropResult result)
    {
    }
}