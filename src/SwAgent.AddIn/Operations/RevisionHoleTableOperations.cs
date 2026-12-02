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
        string name = drawing.InsertRevisionTable(_sheet, request.At, request.Anchor ?? TableAnchor.TopRight, recipe)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made no revision table on {_sheet}", new JsonObject { ["sheet"] = _sheet });
        var made = DrawingTables.Read(drawing, _sheet, name)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS answered with the table {name}, but {_sheet} has no table of that name", new JsonObject { ["table"] = name });
        MadeTable(doc, drawing, tx, made);
        TableCalls.EndCommand(Services, drawing, _sheet, context, Name);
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
        int id = drawing.AddRevision(_sheet, _name, _revision, request.Description, request.Date, request.Approved, recipe)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS added no revision to {_name}", new JsonObject { ["table"] = _name, ["revision"] = _revision });
        tx.Edited(new ChangedItem { Name = _name + "@" + _sheet, Property = "revision", Before = last ?? "", After = _revision }, () =>
        {
            if (!drawing.DeleteRevision(_sheet, _name, id))
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not delete revision {_revision} from {_name}");
            if (PropertyValue(drawing, _property) == before) return;
            bool back = before != null ? drawing.SetProperty(_property, before) : drawing.DeleteProperty(_property);
            if (!back) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not put the property {_property} back to {before ?? "none"}");
        });
        TableCalls.EndCommand(Services, drawing, _sheet, context, Name);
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
