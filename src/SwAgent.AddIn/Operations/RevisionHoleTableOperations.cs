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
