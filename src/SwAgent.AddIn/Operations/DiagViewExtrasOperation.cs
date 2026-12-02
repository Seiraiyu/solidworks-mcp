using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// diag.view_extras (plan 12.E's diagnostic pass): one auxiliary view, break, crop or uncrop with one recipe, logged before
/// SOLIDWORKS is asked so that a crash names it. What was made is read back raw, then undone unless keep.
/// </summary>
public sealed class DiagViewExtrasOperation : Operation<DiagViewExtrasRequest, DiagViewExtrasResult>
{
    readonly AddInServices _services;

    public DiagViewExtrasOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DiagViewExtrasResult Run(DiagViewExtrasRequest request, IOperationContext context)
    {
        DiagGate.Require(_services);
        var (doc, drawing) = DocumentLocator.FindDrawing(_services.SolidWorks, request.Document, Name);
        DrawingChangeGuard.Require(_services.SolidWorks, doc, drawing, Name);
        if (ViewExtraRecipes.Refusal(request.Kind, request.Recipe) is string why) throw Invalid("/recipe", why);
        string view = _services.References.ResolveView(doc, drawing, request.View, "/view");
        var facts = drawing.ReadView(view)!;
        var t = drawing.Transform(view) ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gives no transform for {view}");
        var result = new DiagViewExtrasResult
        {
            Recipe = ViewExtraRecipes.Say(request.Kind, request.Recipe), View = view, ViewsBefore = DrawingReader.ViewCount(drawing),
            ExtentsBefore = DrawingReader.Extents(drawing, facts),
        };
        try
        {
            switch (request.Kind)
            {
                case ViewExtraKind.Auxiliary:
                    Auxiliary(doc, drawing, view, request, result, context);
                    break;
                case ViewExtraKind.Break:
                    Break(drawing, view, t, facts.Position, request, result, context);
                    break;
                case ViewExtraKind.Crop:
                    Crop(drawing, view, t, request, result, context);
                    break;
                default:
                    // Logged before SOLIDWORKS is asked, so a crash names the recipe it was trying.
                    context.Log.Info($"{Name} uncrop: trying {result.Recipe} on {view}");
                    result.Made = drawing.Uncrop(view, request.Recipe);
                    Read(drawing, view, result);
                    result.Undone = "nothing: an uncrop is not undone";
                    break;
            }
        }
        finally
        {
            try
            {
                drawing.Settle(adopt: true);
            }
            catch (Exception e)
            {
                result.Notes.Add($"letting go of a view failed: {e.GetType().Name}: {e.Message}");
            }
        }
        result.ViewsAfter = DrawingReader.ViewCount(drawing);
        context.Log.Info($"{Name} {WireNames.ForEnum(request.Kind)}: {result.Recipe}: made {result.Made}; undone: {result.Undone}");
        return result;
    }

    protected override void Verify(DiagViewExtrasRequest request, DiagViewExtrasResult result, IOperationContext context)
    {
    }

    void Auxiliary(ISwDocument doc, ISwDrawing drawing, string view, DiagViewExtrasRequest request, DiagViewExtrasResult result, IOperationContext context)
    {
        if (request.Edge == null) throw Invalid("/edge", "/edge: name the straight edge the view looks square to");
        if (request.At == null) throw Invalid("/at", "/at: say where the view goes");
        var edge = ViewEntities.ResolveShown(_services.References, doc, drawing, request.Edge, "/edge", ReferenceKind.Edge);
        bool aligned = request.Aligned ?? true, flip = request.Flip == true;
        string label = request.Label ?? "A";
        context.Log.Info($"{Name} auxiliary: trying {result.Recipe} on {view} at {request.At}, aligned {aligned}, flip {flip}, label {label}");
        string? made = drawing.AuxiliaryView(view, edge.Entity, request.At, aligned, label, flip, request.Recipe);
        result.Made = made != null;
        if (made == null)
        {
            result.Undone = "nothing made";
            return;
        }
        string? command = _services.SolidWorks.OpenCommand();
        result.Notes.Add($"command open after it was made: {command ?? "none"}");
        for (int end = 0; command != null && end < ViewExtraRecipes.EndCommandCount; end++)
        {
            // Logged before SOLIDWORKS is asked, so a crash names the recipe it was trying.
            context.Log.Info($"{Name} auxiliary: trying {ViewExtraRecipes.SayEndCommand(end)} on {made} ('{command}' open)");
            drawing.EndCommand(made, end);
            command = _services.SolidWorks.OpenCommand();
            result.Notes.Add($"{ViewExtraRecipes.SayEndCommand(end)}: command open after: {command ?? "none"}");
        }
        Read(drawing, made, result);
        if (drawing.ReadAuxiliary(made) is AuxiliaryFacts aux)
        {
            result.Label = aux.Label;
            result.Flipped = aux.Flipped;
            result.Alignment = aux.Alignment;
        }
        else
        {
            result.Notes.Add("ReadAuxiliary gave nothing: the view does not read as auxiliary");
        }
        if (request.Keep == true)
        {
            result.Undone = "kept";
            return;
        }
        bool deleted = drawing.DeleteViews(new[] { made }) && drawing.ReadView(made) == null;
        result.Undone = deleted ? $"{made} deleted" : $"{made} NOT deleted";
    }

    void Break(ISwDrawing drawing, string view, ViewTransform t, SheetPoint position, DiagViewExtrasRequest request, DiagViewExtrasResult result, IOperationContext context)
    {
        if (request.Orientation == null || request.FromMm == null || request.ToMm == null)
            throw Invalid("/orientation", "a break needs orientation, from_mm and to_mm");
        var o = request.Orientation.Value;
        var spec = new BreakSpec
        {
            Orientation = o, FromMm = request.FromMm.Value, ToMm = request.ToMm.Value, Style = request.Style ?? BreakStyle.Straight,
            GapRaw = request.GapMm / 1000, Frame = request.Recipe,
        };
        double gapBefore = drawing.BreakGap(view);
        result.Notes.Add(FormattableString.Invariant($"gap before {gapBefore}; transform before {t}; position before {position}"));
        context.Log.Info(FormattableString.Invariant($"{Name} break: trying {result.Recipe} on {view}, {WireNames.ForEnum(o)} {spec.FromMm}..{spec.ToMm} mm, gap {(request.GapMm is double g ? g + " (as sheet metres / 1000)" : "the view's")}"));
        result.Made = drawing.Break(view, spec);
        Read(drawing, view, result);
        result.GapRaw = drawing.BreakGap(view);
        foreach (var line in drawing.BreakLines(view))
        {
            string As(int frame) => FormattableString.Invariant(
                $"{ViewExtraRecipes.FromSolidWorks(frame, line.Position1, t, o, position):0.###}..{ViewExtraRecipes.FromSolidWorks(frame, line.Position2, t, o, position):0.###}");
            result.BreakLines.Add(new DiagBreakLine
            {
                Orientation = line.Orientation, Style = line.Style, Raw1 = line.Position1, Raw2 = line.Position2,
                AsModelMm = $"sheet frame {As(0)}; sketch frame {As(1)}; model frame {As(2)}",
            });
        }
        if (request.Keep == true)
        {
            result.Undone = "kept";
            return;
        }
        bool unbroken = drawing.Unbreak(view);
        drawing.SetBreakGap(view, gapBefore);
        result.Undone = FormattableString.Invariant($"unbreak {unbroken}: broken now {drawing.ReadView(view)?.Broken}, lines {drawing.BreakLines(view).Count}, gap {drawing.BreakGap(view)}");
    }

    void Crop(ISwDrawing drawing, string view, ViewTransform t, DiagViewExtrasRequest request, DiagViewExtrasResult result, IOperationContext context)
    {
        var model = drawing.ModelOf(view) ?? throw Invalid("/view", $"{view} shows no model that is loaded");
        CropProfile profile;
        if (request.Circle is CropCircle c)
        {
            var centre = ModelPlaces.Resolve(_services.References, model, c.Centre, "/circle/centre");
            profile = new CropProfile { Centre = ViewGeometry.ToSheet(t, centre.Point), RadiusMm = c.RadiusMm * t.Scale };
        }
        else if (request.Rectangle is CropRectangle r)
        {
            var a = ModelPlaces.Resolve(_services.References, model, r.CornerA, "/rectangle/corner_a");
            var b = ModelPlaces.Resolve(_services.References, model, r.CornerB, "/rectangle/corner_b");
            profile = new CropProfile { CornerA = ViewGeometry.ToSheet(t, a.Point), CornerB = ViewGeometry.ToSheet(t, b.Point) };
        }
        else
        {
            throw Invalid("/circle", "a crop needs circle or rectangle");
        }
        int undo = request.UndoRecipe ?? 0;
        if (ViewExtraRecipes.Refusal(ViewExtraKind.Uncrop, undo) is string no) throw Invalid("/undo_recipe", no);
        context.Log.Info($"{Name} crop: trying {result.Recipe} on {view}, {(profile.Centre != null ? $"circle {profile.Centre} r {profile.RadiusMm}" : $"rectangle {profile.CornerA} {profile.CornerB}")}");
        result.CropAnswer = drawing.Crop(view, profile, request.Recipe);
        result.Notes.Add($"SOLIDWORKS answered {ViewExtraRecipes.CropAnswer(result.CropAnswer)}");
        Read(drawing, view, result);
        result.Made = result.CropAnswer == ViewExtraRecipes.CropNoError && result.Cropped == true;
        if (request.Keep == true || result.Cropped != true)
        {
            result.Undone = request.Keep == true ? "kept" : "nothing to undo";
            return;
        }
        context.Log.Info($"{Name} crop: undoing with {ViewExtraRecipes.Say(ViewExtraKind.Uncrop, undo)}");
        bool off = drawing.Uncrop(view, undo);
        var after = drawing.ReadView(view);
        result.Undone = $"{ViewExtraRecipes.Say(ViewExtraKind.Uncrop, undo)}: {off}; cropped now {after?.Cropped}; extents {(after == null ? "none" : DrawingReader.Extents(drawing, after)?.ToString() ?? "nothing drawn")}";
    }

    /// <summary>The view as SOLIDWORKS holds it after the call, into the result; polylines that do not read are noted, not thrown.</summary>
    static void Read(ISwDrawing drawing, string view, DiagViewExtrasResult result)
    {
        var facts = drawing.ReadView(view);
        if (facts == null)
        {
            result.Notes.Add($"{view} is not on the drawing");
            return;
        }
        result.View = view;
        result.Type = WireNames.ForEnum(facts.Type);
        result.Parent = facts.Parent;
        result.Position = facts.Position;
        result.Broken = facts.Broken;
        result.Cropped = facts.Cropped;
        if (drawing.Transform(view) is ViewTransform t)
        {
            result.Transform = t.ToString();
            result.Facing = ViewGeometry.Facing(t);
        }
        try
        {
            result.ExtentsAfter = DrawingReader.Extents(drawing, facts);
            result.Notes.Add($"outline (IView.GetOutline) {drawing.Outline(view)?.ToString() ?? "none"}");
            // Each polyline's own box, so a view whose extents read oddly (a broken one) shows what SOLIDWORKS drew.
            var lines = ViewGeometry.DrawnPolylines(drawing.Polylines(view), facts.Position, (double)facts.Scale.Numerator / facts.Scale.Denominator);
            result.Notes.Add($"{lines.Count} polylines: " + string.Join("; ", lines.Take(24).Select(l => l.Count == 0 ? "empty"
                : FormattableString.Invariant($"{l.Count} pts ({l.Min(p => p.X):0.###}, {l.Min(p => p.Y):0.###})..({l.Max(p => p.X):0.###}, {l.Max(p => p.Y):0.###})"))));
        }
        catch (FormatException e)
        {
            result.Notes.Add($"its polylines do not read: {e.Message}");
        }
        catch (SwAgentException e)
        {
            result.Notes.Add($"its polylines do not read: {e.Message}");
        }
    }

    static SwAgentException Invalid(string field, string message) =>
        new SwAgentException(ErrorCode.InvalidArgument, message, new JsonObject { ["field"] = field });
}
