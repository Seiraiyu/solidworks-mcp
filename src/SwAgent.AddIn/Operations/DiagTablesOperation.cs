using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// diag.tables (plan 12.F's diagnostic pass): one revision table, revision row or hole table with one recipe, logged
/// before SOLIDWORKS is asked so that a crash names it. What was made is read back raw, then undone unless keep.
/// </summary>
public sealed class DiagTablesOperation : Operation<DiagTablesRequest, DiagTablesResult>
{
    readonly AddInServices _services;

    public DiagTablesOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DiagTablesResult Run(DiagTablesRequest request, IOperationContext context)
    {
        DiagGate.Require(_services);
        var (doc, drawing) = DocumentLocator.FindDrawing(_services.SolidWorks, request.Document, Name);
        DrawingChangeGuard.Require(_services.SolidWorks, doc, drawing, Name);
        if (TableRecipes.Refusal(request.Kind, request.Recipe) is string why) throw Invalid("/recipe", why);
        var result = new DiagTablesResult { Recipe = TableRecipes.Say(request.Kind, request.Recipe) };
        var (unit, decimals) = drawing.LengthUnits();
        result.Unit = unit;
        result.Decimals = decimals;
        try
        {
            switch (request.Kind)
            {
                case TableCallKind.RevisionTable:
                    RevisionTable(doc, drawing, request, result, context);
                    break;
                case TableCallKind.Revision:
                    Revision(doc, drawing, request, result, context);
                    break;
                default:
                    HoleTable(doc, drawing, request, result, context);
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
                result.Said.Add($"letting go of a view failed: {e.GetType().Name}: {e.Message}");
            }
        }
        context.Log.Info($"{Name} {WireNames.ForEnum(request.Kind)}: {result.Recipe}: made {result.Made}; command {result.CommandOpen ?? "none"} -> {result.CommandAfterEnd ?? "-"}; undone: {result.Undone}");
        return result;
    }

    protected override void Verify(DiagTablesRequest request, DiagTablesResult result, IOperationContext context)
    {
    }

    /// <summary>The command SOLIDWORKS left open, and what is open after the add-in's end-command recipe ran.</summary>
    void Commands(ISwDrawing drawing, string sheet, DiagTablesResult result, IOperationContext context)
    {
        result.CommandOpen = _services.SolidWorks.OpenCommand();
        if (result.CommandOpen == null) return;
        foreach (int end in ViewExtraRecipes.EndCommand())
        {
            // Logged before SOLIDWORKS is asked, so a crash names the recipe it was trying.
            context.Log.Info($"{Name}: trying {ViewExtraRecipes.SayEndCommand(end)} ('{result.CommandOpen}' open)");
            drawing.EndCommand(sheet, end);
        }
        result.CommandAfterEnd = _services.SolidWorks.OpenCommand() ?? "none";
    }

    static void Read(ISwDrawing drawing, string sheet, string name, DiagTablesResult result)
    {
        var t = DrawingTables.Read(drawing, sheet, name);
        if (t == null)
        {
            result.Said.Add($"{name} is not on {sheet}");
            return;
        }
        result.Table = name;
        result.Kind = t.Bom ? "bom" : t.Revision ? "revision" : t.Hole ? "hole" : "other";
        result.Columns = new List<string>(t.Columns);
        result.ColumnTypes = new List<int>(t.ColumnTypes);
        result.Rows = t.Rows.Select(r => string.Join(" | ", r.Cells)).ToList();
        result.CurrentRevision = t.CurrentRevision;
        result.RevisionIds = new List<int>(t.RevisionIds);
        result.Position = t.Position;
        result.Notes = drawing.TableNotes(sheet, name);
    }

    static string? Property(ISwDrawing drawing, string name) =>
        drawing.Properties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    void RevisionTable(ISwDocument doc, ISwDrawing drawing, DiagTablesRequest request, DiagTablesResult result, IOperationContext context)
    {
        string sheet = request.Sheet == null ? drawing.ActiveSheet() ?? drawing.SheetNames()[0] : _services.References.ResolveSheet(doc, drawing, request.Sheet, "/sheet");
        result.Said.Add($"revision table before: {drawing.RevisionTableOf(sheet) ?? "none"}");
        context.Log.Info($"{Name} revision_table: trying {result.Recipe} on {sheet} at {request.At?.ToString() ?? "the format's anchor"}");
        string? name = drawing.InsertRevisionTable(sheet, request.At, request.Anchor ?? TableAnchor.TopRight, request.Recipe);
        result.Made = name != null;
        Commands(drawing, sheet, result, context);
        if (name == null)
        {
            result.Undone = "nothing made";
            return;
        }
        Read(drawing, sheet, name, result);
        result.Said.Add($"revision table after: {drawing.RevisionTableOf(sheet) ?? "none"}");
        if (request.Keep == true)
        {
            result.Undone = "kept";
            return;
        }
        bool deleted = drawing.DeleteTables(sheet, new[] { name }) && DrawingTables.Read(drawing, sheet, name) == null;
        result.Undone = deleted ? $"{name} deleted" : $"{name} NOT deleted";
    }

    void Revision(ISwDocument doc, ISwDrawing drawing, DiagTablesRequest request, DiagTablesResult result, IOperationContext context)
    {
        if (request.Table == null) throw Invalid("/table", "/table: name the revision table");
        var t = _services.References.ResolveTable(doc, drawing, request.Table, "/table");
        string property = drawing.RevisionProperty();
        result.RevisionProperty = property;
        result.PropertyBefore = Property(drawing, property);
        string last = t.Rows.Count == 0 ? "" : DrawingTables.Cell(t, t.Rows[t.Rows.Count - 1], TableRecipes.RevisionColumn) ?? "";
        string revision = request.Revision ?? RevisionScheme.Next(last) ?? "A";
        var settings = TableRecipes.SymbolPreferenceOff(request.Recipe);
        // The user's own SOLIDWORKS preference: changed only through the journalled scope, which puts it back when the call
        // ends or throws and, after a crash, at the next load.
        var preferences = settings.Count == 0 ? null : _services.ExportPreferences
            ?? throw new SwAgentException(ErrorCode.ApiError, $"{result.Recipe} sets a SOLIDWORKS preference for the call, but the scoped preferences are not set up in this add-in load; nothing was asked");
        int? id;
        using (preferences?.Apply(Name, settings))
        {
            if (preferences != null) result.Said.Add("preferences for the call: " + string.Join(", ", preferences.ReadBack(settings)));
            context.Log.Info($"{Name} revision: trying {result.Recipe} on {t.Name}: {revision}");
            id = drawing.AddRevision(t.Sheet, t.Name, revision, request.Recipe);
            result.Made = id != null;
            if (id != null) result.Said.Add($"cells written: {drawing.WriteRevision(t.Sheet, t.Name, id.Value, request.Description, request.Date, request.Approved)}");
            Commands(drawing, t.Sheet, result, context);
        }
        if (preferences != null) result.Said.Add("preferences after: " + string.Join(", ", preferences.ReadBack(settings)));
        Read(drawing, t.Sheet, t.Name, result);
        result.PropertyAfter = Property(drawing, property);
        if (!doc.Rebuild(false)) result.Said.Add("the drawing's rebuild reported failure");
        result.PropertyAfterRebuild = Property(drawing, property);
        result.Properties = drawing.Properties().Select(p => $"{p.Name} = {p.Value} ({p.Resolved})").ToList();
        result.Said.Add("property used as revision: " + drawing.RevisionPropertySources());
        if (id == null)
        {
            result.Undone = "nothing made";
            return;
        }
        result.Said.Add($"row id {id}");
        if (request.Keep == true)
        {
            result.Undone = "kept";
            return;
        }
        bool off = drawing.DeleteRevision(t.Sheet, t.Name, id.Value);
        if (Property(drawing, property) != result.PropertyBefore)
        {
            if (result.PropertyBefore != null) drawing.SetProperty(property, result.PropertyBefore);
            else drawing.DeleteProperty(property);
        }
        result.Undone = $"DeleteRevision {off}; rows now {DrawingTables.Read(drawing, t.Sheet, t.Name)?.Rows.Count}; {property} now {Property(drawing, property) ?? "none"} (was {result.PropertyBefore ?? "none"})";
    }

    void HoleTable(ISwDocument doc, ISwDrawing drawing, DiagTablesRequest request, DiagTablesResult result, IOperationContext context)
    {
        if (request.View == null || request.Origin == null) throw Invalid("/view", "a hole table needs view and origin");
        var refs = _services.References;
        string view = refs.ResolveView(doc, drawing, request.View, "/view");
        var t = drawing.Transform(view) ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gives no transform for {view}");
        var shown = new ShownEntities(refs, drawing);
        var origin = ViewEntities.ResolveShown(shown, refs, doc, drawing, request.Origin, "/origin", ReferenceKind.Vertex);
        var originAt = refs.Describe(origin.Model, origin.Own).Origin ?? throw Invalid("/origin", "/origin: the vertex has no position");
        var picked = new List<object>();
        var holes = new List<EntityInfo>();
        if (request.Face != null)
        {
            var face = ViewEntities.ResolveShown(shown, refs, doc, drawing, request.Face, "/face", ReferenceKind.Face);
            picked.Add(face.Entity);
            holes.AddRange(TableHoles.OnFace(refs, drawing, view, face.Model, refs.Describe(face.Model, face.Own)).Select(h => h.Info));
        }
        var given = request.Holes ?? new List<ViewEntity>();
        for (int i = 0; i < given.Count; i++)
        {
            var e = ViewEntities.ResolveShown(shown, refs, doc, drawing, given[i], $"/holes/{i}", ReferenceKind.Edge, ReferenceKind.Face);
            picked.Add(e.Entity);
            holes.Add(refs.Describe(e.Model, e.Own));
        }
        result.Expected = holes.Where(h => h.Origin != null && h.RadiusMm != null)
            .Select(h => HoleTableGeometry.Expected(t, originAt, h.Origin!, h.RadiusMm!.Value, h.Reference ?? "hole", TableRecipes.HoleXSign, TableRecipes.HoleYSign).ToString()).ToList();
        string sheet = drawing.ReadView(view)!.Sheet;
        context.Log.Info($"{Name} hole_table: trying {result.Recipe} on {view}: origin {originAt}, {picked.Count} selected, {holes.Count} holes expected");
        string? name = drawing.InsertHoleTable(view, origin.Entity, picked, request.At, request.Anchor ?? TableAnchor.TopLeft, request.Recipe);
        result.Made = name != null;
        Commands(drawing, sheet, result, context);
        if (name == null)
        {
            result.Undone = "nothing made";
            return;
        }
        Read(drawing, sheet, name, result);
        if (request.Keep == true)
        {
            result.Undone = "kept";
            return;
        }
        bool deleted = drawing.DeleteTables(sheet, new[] { name }) && DrawingTables.Read(drawing, sheet, name) == null;
        result.Undone = deleted ? $"{name} deleted" : $"{name} NOT deleted";
    }

    static SwAgentException Invalid(string field, string message) =>
        new SwAgentException(ErrorCode.InvalidArgument, message, new JsonObject { ["field"] = field });
}
