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
        string name = drawing.AuxiliaryView(_parent, edge.Entity, _at, _aligned, label, _flip, recipe)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made no auxiliary view of {_parent} square to the {described}; nothing was left on the drawing", new JsonObject { ["parent"] = _parent });
        MadeView(doc, drawing, tx, name);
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
        result.Facing = ViewGeometry.Facing(t);
        result.View = Describe(doc, drawing, name);
    }
}
