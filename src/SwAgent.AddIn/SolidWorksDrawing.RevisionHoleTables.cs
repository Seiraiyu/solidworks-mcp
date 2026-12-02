using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using TableAnchor = SwAgent.Contracts.TableAnchor;

namespace SwAgent.AddIn;

/// <summary>
/// Revision and hole tables (design 1142, plan 12.F), through ISheet, IRevisionTableAnnotation, IView and IHoleTable. A
/// vertex, an edge or a face is selected through its view by IEntity.Select4 with a mark; cells are written one at a time
/// (ITableAnnotation.set_Text); nothing is picked by sheet coordinates and no array of objects is passed. How each call
/// is asked is TableRecipes'. Covered by 12.F's diagnostic pass and the extras live suite, not by unit tests.
/// </summary>
internal sealed partial class SolidWorksDrawing
{
    /// <summary>A sheet's table annotation of that name, or null.</summary>
    ITableAnnotation? TableNamed(string sheet, string table) =>
        TablesOf(sheet).FirstOrDefault(t => string.Equals(t.Name, table, StringComparison.Ordinal)).Table;

    public string? RevisionTableOf(string sheet) =>
        (_drawing.get_Sheet(sheet) as ISheet)?.RevisionTable is ITableAnnotation t ? t.GetAnnotation()?.GetName() : null;

    // 12.F diagnostic pass (run 20261202-164415-505): recipe 0 makes it at the sheet format's anchor with SOLIDWORKS' default
    // template (no template file in the user's folders); its columns are 301 to 305 (zone, rev., description, date, approved).
    public string? InsertRevisionTable(string sheet, SheetPoint? at, TableAnchor anchor, int recipe)
    {
        var s = _drawing.get_Sheet(sheet) as ISheet ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gives no sheet {sheet}");
        ShowSheet(sheet);
        _doc.ClearSelection2(true);
        try
        {
            string template = recipe == 0 ? TableTemplate(TableRecipes.RevisionTemplateFolders, TableRecipes.RevisionTemplateFile) : "";
            var made = s.InsertRevisionTable2(at == null, (at?.X ?? 0) / Mm, (at?.Y ?? 0) / Mm, AnchorType(anchor), template, TableRecipes.CircleSymbol, false);
            return (made as ITableAnnotation)?.GetAnnotation()?.GetName();
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }

    // 12.F pass: recipe 0; it leaves nothing open (the symbol option needed no change); description, date and approved read
    // back as written, and with no date SOLIDWORKS writes today's (12/2/2026). The revision property is NOT updated (#97),
    // and CurrentRevision lags after a row is deleted: callers check the rows read back. The cells are written by
    // WriteRevision, after the caller has recorded the row, so a failure writing them deletes it (12.F review).
    public int? AddRevision(string sheet, string table, string revision, int recipe)
    {
        var t = TableNamed(sheet, table);
        if (!(t is IRevisionTableAnnotation rev)) return null;
        ShowSheet(sheet);
        _doc.ClearSelection2(true);
        bool? drawingWas = null;
        try
        {
            // Recipe 2's preference is the user's SOLIDWORKS one: the caller turns it off around this call through the
            // journalled ScopedPreferences (TableRecipes.SymbolPreferenceOff), so a crash still puts it back at the next load.
            if (recipe == 1)
            {
                drawingWas = _doc.Extension.GetUserPreferenceToggle(TableRecipes.SymbolOnNewRevision, 0);
                _doc.Extension.SetUserPreferenceToggle(TableRecipes.SymbolOnNewRevision, 0, false);
            }
            int id = rev.AddRevision(revision);
            return id < 0 ? (int?)null : id;
        }
        finally
        {
            if (drawingWas is bool d) _doc.Extension.SetUserPreferenceToggle(TableRecipes.SymbolOnNewRevision, 0, d);
            _doc.ClearSelection2(true);
        }
    }

    public bool WriteRevision(string sheet, string table, int id, string? description, string? date, string? approved)
    {
        var t = TableNamed(sheet, table);
        if (!(t is IRevisionTableAnnotation rev)) return false;
        ShowSheet(sheet);
        int row = rev.GetRowNumberForId(id);
        if (row < 0) return false;
        Write(t!, row, TableRecipes.RevisionDescription, description);
        Write(t!, row, TableRecipes.RevisionDate, date);
        Write(t!, row, TableRecipes.RevisionApproved, approved);
        return true;
    }

    /// <summary>Writes <paramref name="text"/> into <paramref name="row"/>'s cell under the first column of <paramref name="type"/>; nothing when text is null or there is no such column.</summary>
    static void Write(ITableAnnotation t, int row, int type, string? text)
    {
        if (text == null) return;
        for (int c = 0; c < t.ColumnCount; c++)
        {
            if (t.GetColumnType2(c, false) != type) continue;
            t.set_Text(row, c, text);
            return;
        }
    }

    public bool DeleteRevision(string sheet, string table, int id)
    {
        if (!(TableNamed(sheet, table) is IRevisionTableAnnotation rev)) return false;
        ShowSheet(sheet);
        return rev.DeleteRevision(id, true);
    }

    public string RevisionProperty()
    {
        string own = _doc.Extension.GetUserPreferenceString(TableRecipes.RevisionPropertyName, 0) ?? "";
        if (own.Trim().Length > 0) return own.Trim();
        string sw = _sw.GetUserPreferenceStringValue(TableRecipes.RevisionPropertyName) ?? "";
        return sw.Trim().Length > 0 ? sw.Trim() : "Revision";
    }

    public string RevisionPropertySources() =>
        $"drawing '{_doc.Extension.GetUserPreferenceString(TableRecipes.RevisionPropertyName, 0)}'; SOLIDWORKS '{_sw.GetUserPreferenceStringValue(TableRecipes.RevisionPropertyName)}'";

    // 12.F pass: marks 1/2 make it; its cells are in mm to 2 decimals with trailing zeros suppressed (20, 15), sizes read
    // <MOD-DIAM>6.00 THRU; X runs right and Y up from the origin; one row per hole with combine off.
    public string? InsertHoleTable(string view, object origin, IReadOnlyList<object> holes, SheetPoint? at, TableAnchor anchor, int recipe)
    {
        var v = View(view);
        if (v.Sheet?.GetName() is string sheet) ShowSheet(sheet);
        var (originMark, holeMark) = TableRecipes.Marks(recipe);
        _doc.ClearSelection2(true);
        try
        {
            if (!SelectMarked(v, origin, originMark, false)) return null;
            foreach (var h in holes)
                if (!SelectMarked(v, h, holeMark, true)) return null;
            string template = TableTemplate(TableRecipes.HoleTemplateFolders, TableRecipes.HoleTemplateFile);
            var made = v.InsertHoleTable2(at == null, (at?.X ?? 0) / Mm, (at?.Y ?? 0) / Mm, AnchorType(anchor), "A", template);
            if (made == null) return null;
            if ((made as IHoleTableAnnotation)?.HoleTable is IHoleTable table)
            {
                table.CombineSameSize = false;
                table.CombineTags = false;
            }
            return (made as ITableAnnotation)?.GetAnnotation()?.GetName();
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }

    /// <summary>Selects an entity through <paramref name="view"/> with <paramref name="mark"/> (IEntity.Select4 with the view in its SelectData).</summary>
    bool SelectMarked(IView view, object entity, int mark, bool append)
    {
        if (!(entity is IEntity e) || !(_doc.SelectionManager is ISelectionMgr manager) || !(manager.CreateSelectData() is SelectData data)) return false;
        data.View = (View)view;
        data.Mark = mark;
        return e.Select4(append, data);
    }

    public (int Unit, int Decimals) LengthUnits() =>
        (_doc.Extension.GetUserPreferenceInteger(TableRecipes.UnitsLinear, 0), _doc.Extension.GetUserPreferenceInteger(TableRecipes.UnitsLinearDecimals, 0));

    public string TableNotes(string sheet, string table)
    {
        var t = TableNamed(sheet, table);
        if (t == null) return "no such table";
        var said = new List<string> { $"type {t.Type}", $"header rows {t.GetHeaderCount()}" };
        if (t is IRevisionTableAnnotation rev)
        {
            said.Add($"current revision {rev.CurrentRevision}");
            said.Add($"revision template {TableTemplate(TableRecipes.RevisionTemplateFolders, TableRecipes.RevisionTemplateFile)}");
        }
        if ((t as IHoleTableAnnotation)?.HoleTable is IHoleTable h)
        {
            said.Add($"hole template {TableTemplate(TableRecipes.HoleTemplateFolders, TableRecipes.HoleTemplateFile)}");
            said.Add($"location precision use-doc {h.GetHoleLocationUseDocPrecision()} decimals {h.GetHoleLocationPrecision()}");
            said.Add($"combine same size {h.CombineSameSize}; combine tags {h.CombineTags}; tag style {h.TagStyle}");
            if (h.DatumOrigin?.GetAxisPoints2() is double[] axis)
                said.Add("datum origin axis points (sheet mm) " + string.Join(", ", axis.Select(x => (x * Mm).ToString("0.###", CultureInfo.InvariantCulture))));
        }
        return string.Join("; ", said);
    }
}
