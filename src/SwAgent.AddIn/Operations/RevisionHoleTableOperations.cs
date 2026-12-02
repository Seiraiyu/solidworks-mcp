using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the revision and hole table operations share (plan 12.F).</summary>
static class TableCalls
{
    /// <summary>The recipe for a kind, or operation_failed naming the gap before SOLIDWORKS is asked.</summary>
    public static int Recipe(TableCallKind kind) =>
        TableRecipes.Use(kind) ?? throw new SwAgentException(ErrorCode.OperationFailed, TableRecipes.Gap(kind) ?? $"no {WireNames.ForEnum(kind)} recipe is left to ask",
            new JsonObject { ["kind"] = WireNames.ForEnum(kind) });

    /// <summary>
    /// Ends any command SOLIDWORKS left open after a table call, as 12.E ends the Auxiliary View command
    /// (ViewExtraRecipes.EndCommand, pinned at the selection cleared and the sheet activated again). The check fails if
    /// one stays open (<see cref="NoCommand"/>).
    /// </summary>
    public static void EndCommand(AddInServices services, ISwDrawing drawing, string sheet, IOperationContext context, string operation)
    {
        foreach (int end in ViewExtraRecipes.EndCommand())
        {
            if (!(services.SolidWorks.OpenCommand() is string open)) return;
            context.Log.Info($"{operation}: '{open}' left open; {ViewExtraRecipes.SayEndCommand(end)}");
            drawing.EndCommand(sheet, end);
        }
    }

    /// <summary>
    /// Runs a table call (<paramref name="call"/>: from asking SOLIDWORKS to the change being recorded) and ends any command
    /// it left open on every path (12.F review): when it succeeds, as <see cref="EndCommand"/> (Check then checks none is
    /// open); when it fails, before the failure reaches the rollback, so nothing is left open to refuse later calls as the
    /// user's. A command that stays open after a failure, or ending it failing, is logged and reported in the failure's
    /// details as command_open, never in its place.
    /// </summary>
    public static T Ended<T>(AddInServices services, ISwDrawing drawing, string sheet, IOperationContext context, string operation, Func<T> call)
    {
        T result;
        try
        {
            result = call();
        }
        catch (Exception e)
        {
            string? left;
            try
            {
                EndCommand(services, drawing, sheet, context, operation);
                left = services.SolidWorks.OpenCommand() is string open ? $"'{open}' is still open after it was ended" : null;
            }
            catch (Exception end)
            {
                left = $"ending the command SOLIDWORKS left open failed ({end.GetType().Name}: {end.Message})";
            }
            if (left != null)
            {
                context.Log.Warn($"{operation}: {left}");
                if (e is SwAgentException failed)
                {
                    failed.Error.Details ??= new JsonObject();
                    failed.Error.Details["command_open"] = left;
                }
            }
            throw;
        }
        EndCommand(services, drawing, sheet, context, operation);
        return result;
    }

    /// <summary>verification_failed when a command is still open.</summary>
    public static void NoCommand(AddInServices services, string table)
    {
        if (services.SolidWorks.OpenCommand() is string command) throw Tabling.Failed(table, "command", "no command left open", $"'{command}' still open");
    }
}

public sealed class TableRevisionOperation : DrawingChangeOperation<TableRevisionRequest, TableResult>
{
    public TableRevisionOperation(AddInServices services)
        : base(services)
    {
    }

    string _sheet = "";

    protected override string? DocumentOf(TableRevisionRequest request) => request.Document;

    protected override TableResult Change(ISwDocument doc, ISwDrawing drawing, TableRevisionRequest request, ModelTransaction tx, IOperationContext context)
    {
        _sheet = request.Sheet == null ? drawing.ActiveSheet() ?? drawing.SheetNames()[0] : Sheet(doc, drawing, request.Sheet, "/sheet");
        if (request.At != null) ViewRequests.OnSheet(request.At, drawing.ReadSheet(_sheet)!, "/at");
        if (drawing.RevisionTableOf(_sheet) is string had)
        {
            throw ViewRequests.Invalid("/sheet",
                $"/sheet: {_sheet} already has a revision table ({had}), and SOLIDWORKS takes one per sheet: add rows to it with sw_table_add_revision, or delete it with sw_table_delete first");
        }
        int recipe = TableCalls.Recipe(TableCallKind.RevisionTable);
        var made = TableCalls.Ended(Services, drawing, _sheet, context, Name, () =>
        {
            string called = drawing.InsertRevisionTable(_sheet, request.At, request.Anchor ?? TableAnchor.TopRight, recipe)
                ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made no revision table on {_sheet}", new JsonObject { ["sheet"] = _sheet });
            var read = DrawingTables.Read(drawing, _sheet, called)
                ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS answered with the table {called}, but {_sheet} has no table of that name", new JsonObject { ["table"] = called });
            MadeTable(doc, drawing, tx, read);
            return read;
        });
        string name = made.Name;
        context.Log.Info($"table.revision: {name} on {_sheet} ({TableRecipes.Say(TableCallKind.RevisionTable, recipe)})");
        return new TableResult { Table = DescribeTable(doc, made) };
    }

    /// <summary>Read back: the sheet's revision table is this one, a revision table with revision and description columns; no command open.</summary>
    protected override void Check(ISwDocument doc, ISwDrawing drawing, TableRevisionRequest request, TableResult result)
    {
        string name = result.Table.Name;
        var table = DrawingTables.Read(drawing, _sheet, name) ?? throw Tabling.Failed(name, "exists", $"on {_sheet}", "no such table");
        if (!table.Revision) throw Tabling.Failed(name, "kind", "a revision table", "another kind of table");
        string? of = drawing.RevisionTableOf(_sheet);
        if (!string.Equals(of, name, StringComparison.Ordinal)) throw Tabling.Failed(name, "sheet", $"{_sheet}'s revision table", of ?? "none");
        if (!table.ColumnTypes.Contains(TableRecipes.RevisionColumn) || !table.ColumnTypes.Contains(TableRecipes.RevisionDescription))
            throw Tabling.Failed(name, "columns", "a revision and a description column", string.Join(", ", table.Columns));
        TableCalls.NoCommand(Services, name);
        result.Table = DescribeTable(doc, table);
    }
}

public sealed class TableAddRevisionOperation : DrawingChangeOperation<TableAddRevisionRequest, TableAddRevisionResult>
{
    public TableAddRevisionOperation(AddInServices services)
        : base(services)
    {
    }

    string _sheet = "", _name = "", _revision = "", _property = "";
    int _rowsBefore;

    protected override string? DocumentOf(TableAddRevisionRequest request) => request.Document;

    static string? PropertyValue(ISwDrawing drawing, string name) =>
        drawing.Properties().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    protected override TableAddRevisionResult Change(ISwDocument doc, ISwDrawing drawing, TableAddRevisionRequest request, ModelTransaction tx, IOperationContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Description)) throw ViewRequests.Invalid("/description", "/description: say what changed (not empty)");
        foreach (var (option, value) in new[] { ("date", request.Date), ("approved", request.Approved) })
        {
            if (value != null && TableRecipes.OptionGap(option) is string gap) throw ViewRequests.Invalid("/" + option, $"/{option}: {gap}");
        }
        var t = Table(doc, drawing, request.Table, "/table");
        if (!t.Revision)
        {
            throw ViewRequests.Invalid("/table",
                $"/table: {t.Name} is {(t.Bom ? "a bill of materials" : t.Hole ? "a hole table" : "not a revision table")}; sw_table_add_revision adds rows to a revision table (sw_table_revision makes one)");
        }
        _sheet = t.Sheet;
        _name = t.Name;
        _rowsBefore = t.Rows.Count;
        var revisions = t.Rows.Select(r => (DrawingTables.Cell(t, r, TableRecipes.RevisionColumn) ?? "").Trim()).ToList();
        string? last = revisions.LastOrDefault();
        if (request.Revision != null)
        {
            _revision = request.Revision.Trim();
            if (_revision.Length == 0) throw ViewRequests.Invalid("/revision", "/revision: give a revision, or leave it out for the next");
        }
        else
        {
            _revision = RevisionScheme.Next(last)
                ?? throw ViewRequests.Invalid("/revision", $"/revision: {_name}'s last revision {last} is neither letters nor a number, so the next cannot be worked out; give revision");
        }
        if (revisions.Contains(_revision, StringComparer.Ordinal)) throw ViewRequests.Invalid("/revision", $"/revision: {_revision} is already in {_name}");
        _property = drawing.RevisionProperty();
        string? before = PropertyValue(drawing, _property);
        int recipe = TableCalls.Recipe(TableCallKind.Revision);
        int id = TableCalls.Ended(Services, drawing, _sheet, context, Name, () =>
        {
            int added = drawing.AddRevision(_sheet, _name, _revision, recipe)
                ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS added no revision to {_name}", new JsonObject { ["table"] = _name, ["revision"] = _revision });
            tx.Edited(new ChangedItem { Name = _name + "@" + _sheet, Property = "revision", Before = last ?? "", After = _revision }, () =>
            {
                if (!drawing.DeleteRevision(_sheet, _name, added))
                    throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not delete revision {_revision} from {_name}");
                if (PropertyValue(drawing, _property) == before) return;
                bool back = before != null ? drawing.SetProperty(_property, before) : drawing.DeleteProperty(_property);
                if (!back) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not put the property {_property} back to {before ?? "none"}");
            });
            // The row is recorded above before its cells are written, so a failure from here on deletes it (12.F review).
            if (!drawing.WriteRevision(_sheet, _name, added, request.Description, request.Date, request.Approved))
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS added revision {_revision} to {_name} (id {added}) but gives no row for it to write its cells; the row is deleted",
                    new JsonObject { ["table"] = _name, ["revision"] = _revision, ["id"] = added });
            return added;
        });
        // Only when 12.F's pass found the property following after a rebuild: the drawing is rebuilt, never a model.
        if (TableRecipes.RevisionPropertyAfterRebuild && !doc.Rebuild(false))
            throw new SwAgentException(ErrorCode.OperationFailed, "SOLIDWORKS reported the drawing's rebuild failed");
        context.Log.Info($"table.add_revision: {_revision} in {_name} on {_sheet} (id {id}; {TableRecipes.Say(TableCallKind.Revision, recipe)})");
        return new TableAddRevisionResult { Revision = _revision, Property = _property };
    }

    /// <summary>Read back: one more row, its revision and cells as written; no command open. The revision property is reported (not checked on 2027, #97).</summary>
    protected override void Check(ISwDocument doc, ISwDrawing drawing, TableAddRevisionRequest request, TableAddRevisionResult result)
    {
        var table = DrawingTables.Read(drawing, _sheet, _name) ?? throw Tabling.Failed(_name, "exists", $"on {_sheet}", "no such table");
        if (table.Rows.Count != _rowsBefore + 1) throw Tabling.Failed(_name, "rows", $"{_rowsBefore + 1} rows", $"{table.Rows.Count}");
        var rows = table.Rows.Select((r, i) => (Row: r, Index: i)).Where(x => string.Equals((DrawingTables.Cell(table, x.Row, TableRecipes.RevisionColumn) ?? "").Trim(), _revision, StringComparison.Ordinal)).ToList();
        if (rows.Count != 1) throw Tabling.Failed(_name, "revision", $"one row of revision {_revision}", $"{rows.Count}");
        var (row, index) = rows[0];
        void Same(string check, int column, string? expected)
        {
            if (expected == null) return;
            string read = (DrawingTables.Cell(table, row, column) ?? "").Trim();
            if (!string.Equals(read, expected.Trim(), StringComparison.Ordinal)) throw Tabling.Failed(_name, check, $"'{expected.Trim()}'", $"'{read}'");
        }
        Same("description", TableRecipes.RevisionDescription, request.Description);
        Same("date", TableRecipes.RevisionDate, request.Date);
        Same("approved", TableRecipes.RevisionApproved, request.Approved);
        // 12.F pass (#97): on SOLIDWORKS 2027 SP0 CurrentRevision lags after a row is deleted and the Revision property is
        // never updated, so the rows read back are the check. The property is still read and reported, and checked only
        // where TableRecipes names no gap for it.
        string? value = PropertyValue(drawing, _property);
        if (TableRecipes.OptionGap("revision_property") == null && !string.Equals(value, _revision, StringComparison.Ordinal))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the table {_name} failed its property check: the drawing's {_property} property should read {_revision}, and reads {(value == null ? "nothing (no such property)" : $"'{value}'")}",
                new JsonObject { ["check"] = "property", ["table"] = _name, ["property"] = _property, ["expected"] = _revision, ["measured"] = value });
        }
        TableCalls.NoCommand(Services, _name);
        result.Table = DescribeTable(doc, table);
        result.Row = index;
        result.PropertyValue = value;
    }
}

public sealed class TableHoleOperation : DrawingChangeOperation<TableHoleRequest, TableHoleResult>
{
    public TableHoleOperation(AddInServices services)
        : base(services)
    {
    }

    string _sheet = "";
    List<ExpectedHole> _expected = new List<ExpectedHole>();

    protected override string? DocumentOf(TableHoleRequest request) => request.Document;

    protected override TableHoleResult Change(ISwDocument doc, ISwDrawing drawing, TableHoleRequest request, ModelTransaction tx, IOperationContext context)
    {
        var refs = Services.References;
        string view = View(doc, drawing, request.View, "/view");
        var facts = drawing.ReadView(view)!;
        _sheet = facts.Sheet;
        var model = drawing.ModelOf(view) ?? throw ViewRequests.Invalid("/view", $"/view: {view} shows no model that is loaded");
        if (model.Assembly() != null)
            throw ViewRequests.Invalid("/view", $"/view: {view} shows {model.Info().Title}, an assembly; a hole table here lists a part's holes: make a view of the part and give that (hole tables of assembly views: #98)");
        bool byHoles = request.Holes != null && request.Holes.Count > 0;
        if (byHoles == (request.Face != null)) throw ViewRequests.Invalid("/holes", "/holes: give holes (the holes' circular edges or cylindrical faces) or face (a planar face whose holes are listed), one of them");
        if (byHoles && TableRecipes.OptionGap("holes") is string holesGap) throw ViewRequests.Invalid("/holes", $"/holes: {holesGap}; give face");
        if (!byHoles && TableRecipes.OptionGap("face") is string faceGap) throw ViewRequests.Invalid("/face", $"/face: {faceGap}; give holes");
        var t = drawing.Transform(view) ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gives no transform for {view}");
        var shown = new ShownEntities(refs, drawing);
        var origin = ViewEntities.ResolveShown(shown, refs, doc, drawing, request.Origin, "/origin", ReferenceKind.Vertex);
        if (!string.Equals(origin.View, view, StringComparison.Ordinal)) throw ViewRequests.Invalid("/origin/view", $"/origin/view: the origin must be shown by {view}, not {origin.View}");
        var originAt = refs.Describe(origin.Model, origin.Own).Origin ?? throw ViewRequests.Invalid("/origin", "/origin: the vertex has no position");
        var selected = new List<object>();
        var holes = new List<(EntityInfo Info, string Field)>();
        if (byHoles)
        {
            for (int i = 0; i < request.Holes!.Count; i++)
            {
                string field = $"/holes/{i}";
                var e = ViewEntities.ResolveShown(shown, refs, doc, drawing, request.Holes[i], field, ReferenceKind.Edge, ReferenceKind.Face);
                if (!string.Equals(e.View, view, StringComparison.Ordinal)) throw ViewRequests.Invalid(field + "/view", $"{field}/view: each hole must be shown by {view}, not {e.View}");
                var info = refs.Describe(e.Model, e.Own);
                if (!(info.Geometry == GeometryType.Circle || info.Geometry == GeometryType.Cylinder) || info.Origin == null || info.Axis == null || info.RadiusMm == null)
                    throw ViewRequests.Invalid(field, $"{field}: a hole is named by its circular edge or its cylindrical face, and this is a {Core.EntityFilter.Describe(info)}");
                selected.Add(e.Entity);
                holes.Add((info, field));
            }
        }
        else
        {
            var face = ViewEntities.ResolveShown(shown, refs, doc, drawing, request.Face!, "/face", ReferenceKind.Face);
            if (!string.Equals(face.View, view, StringComparison.Ordinal)) throw ViewRequests.Invalid("/face/view", $"/face/view: the face must be shown by {view}, not {face.View}");
            var info = refs.Describe(face.Model, face.Own);
            if (info.Geometry != GeometryType.Plane) throw ViewRequests.Invalid("/face", $"/face: give a planar face; this is a {Core.EntityFilter.Describe(info)}");
            var found = TableHoles.OnFace(refs, drawing, view, face.Model, info);
            if (found.Count == 0) throw ViewRequests.Invalid("/face", $"/face: {view} shows no hole ending in this face (no circular edge in its plane)");
            selected.Add(face.Entity);
            holes.AddRange(found.Select(f => (f.Info, "/face")));
        }
        _expected = new List<ExpectedHole>();
        foreach (var (info, field) in holes)
        {
            if (!HoleTableGeometry.EndOn(t, info.Axis!)) throw ViewRequests.Invalid(field, $"{field}: {view} does not see this hole end on (its axis is not along the view's line of sight); a hole table lists the holes a view looks into");
            var e = HoleTableGeometry.Expected(t, originAt, info.Origin!, info.RadiusMm!.Value, info.Reference ?? Core.EntityFilter.Describe(info), TableRecipes.HoleXSign, TableRecipes.HoleYSign);
            if (_expected.Any(x => Math.Abs(x.XMm - e.XMm) < 0.001 && Math.Abs(x.YMm - e.YMm) < 0.001))
                throw ViewRequests.Invalid(field, $"{field}: the hole at ({e.XMm:0.###}, {e.YMm:0.###}) is named twice");
            _expected.Add(e);
        }
        if (request.At != null) ViewRequests.OnSheet(request.At, drawing.ReadSheet(_sheet)!, "/at");
        int recipe = TableCalls.Recipe(TableCallKind.HoleTable);
        var made = TableCalls.Ended(Services, drawing, _sheet, context, Name, () =>
        {
            string called = drawing.InsertHoleTable(view, origin.Entity, selected, request.At, request.Anchor ?? TableAnchor.TopLeft, recipe)
                ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made no hole table for {view} (SOLIDWORKS made nothing)", new JsonObject { ["view"] = view });
            var read = DrawingTables.Read(drawing, _sheet, called)
                ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS answered with the table {called}, but {_sheet} has no table of that name", new JsonObject { ["table"] = called });
            MadeTable(doc, drawing, tx, read);
            if (read.Rows.Count == 0) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made the hole table {called} with no rows (SOLIDWORKS found no holes)", new JsonObject { ["table"] = called });
            return read;
        });
        string name = made.Name;
        context.Log.Info($"table.hole: {name} of {view} ({TableRecipes.Say(TableCallKind.HoleTable, recipe)}): {made.Rows.Count} rows; expected {string.Join("; ", _expected)}");
        return new TableHoleResult { Table = DescribeTable(doc, made) };
    }

    /// <summary>Read back: a hole table with tag, X, Y and size columns whose rows are exactly the holes asked, number by number; no command open.</summary>
    protected override void Check(ISwDocument doc, ISwDrawing drawing, TableHoleRequest request, TableHoleResult result)
    {
        string name = result.Table.Name;
        var table = DrawingTables.Read(drawing, _sheet, name) ?? throw Tabling.Failed(name, "exists", $"on {_sheet}", "no such table");
        if (!table.Hole) throw Tabling.Failed(name, "kind", "a hole table", "another kind of table");
        int[] needed = { TableRecipes.HoleTag, TableRecipes.HoleX, TableRecipes.HoleY, TableRecipes.HoleSize };
        if (needed.Any(c => !table.ColumnTypes.Contains(c))) throw Tabling.Failed(name, "columns", "tag, X, Y and size columns", string.Join(", ", table.Columns));
        var (unit, decimals) = drawing.LengthUnits();
        if (TableCells.MmPer(unit) == null) throw Tabling.Failed(name, "units", "a unit whose numbers can be read", TableRecipes.UnitName(unit));
        int precision = table.HolePrecision ?? decimals;
        var rows = table.Rows.Select(r => new HoleCells(
            (DrawingTables.Cell(table, r, TableRecipes.HoleTag) ?? "").Trim(),
            TableCells.Read(DrawingTables.Cell(table, r, TableRecipes.HoleX), unit, precision),
            TableCells.Read(DrawingTables.Cell(table, r, TableRecipes.HoleY), unit, precision),
            TableCells.Diameter(DrawingTables.Cell(table, r, TableRecipes.HoleSize), unit))).ToList();
        var (pairs, mismatch) = HoleTableGeometry.Match(_expected, rows);
        if (mismatch != null)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the table {name} failed its rows check: {mismatch} (read {string.Join("; ", table.Rows.Select(r => string.Join(" | ", r.Cells)))}, in {TableRecipes.UnitName(unit)})",
                new JsonObject
                {
                    ["check"] = "rows", ["table"] = name,
                    ["expected"] = _expected.Select(e => (object?)e.ToString()).ToList(),
                    ["measured"] = table.Rows.Select(r => (object?)string.Join(" | ", r.Cells)).ToList(),
                });
        }
        TableCalls.NoCommand(Services, name);
        result.Table = DescribeTable(doc, table);
        result.Units = TableRecipes.UnitName(unit);
        result.Holes = pairs.Select(p => new HoleTableRow
        {
            Tag = rows[p.Row].Tag, XMm = rows[p.Row].X!.Mm, YMm = rows[p.Row].Y!.Mm, DiameterMm = rows[p.Row].Size!.Mm,
            ExpectedXMm = _expected[p.Hole].XMm, ExpectedYMm = _expected[p.Hole].YMm, ExpectedDiameterMm = _expected[p.Hole].DiameterMm, Hole = _expected[p.Hole].Name,
        }).ToList();
    }
}
