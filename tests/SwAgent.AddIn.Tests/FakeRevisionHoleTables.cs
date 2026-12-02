using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// The fake drawing's revision and hole tables. It behaves as SOLIDWORKS is expected to (and 12.F's pass and the extras
/// suite prove): one revision table per sheet, whose last row's revision is the table's current revision and the
/// drawing's revision property; a hole table listing each hole once, its X and Y from the origin along the view's axes
/// and its size, in the drawing's unit to two decimals. Each way SOLIDWORKS can fail or answer wrongly is a flag.
/// </summary>
sealed partial class FakeDrawing
{
    int _revisionTables, _holeTables, _revisionIds;

    public bool RevisionTableFails { get; set; }

    public bool AddRevisionFails { get; set; }

    /// <summary>When true, WriteRevision leaves the row's description cell empty.</summary>
    public bool RevisionDescriptionIgnored { get; set; }

    /// <summary>When true, the revision property does not follow the table.</summary>
    public bool RevisionPropertyLags { get; set; }

    /// <summary>When set, CurrentRevision reads this whatever is added (as 2027 did after a delete).</summary>
    public string? CurrentRevisionStuckAt { get; set; }

    /// <summary>When set, InsertRevisionTable leaves this command open, whether or not it makes a table.</summary>
    public string? RevisionTableLeavesCommand { get; set; }

    /// <summary>When set, AddRevision leaves this command open (what swDrawingEnableSymbolAddingNewRevision may do), whether or not it adds a row.</summary>
    public string? AddRevisionLeavesCommand { get; set; }

    /// <summary>Runs inside AddRevision, where SOLIDWORKS would add the row: a test reads the preferences then, or throws.</summary>
    public Action? DuringAddRevision { get; set; }

    public bool HoleTableFails { get; set; }

    /// <summary>When set, InsertHoleTable leaves this command open, whether or not it makes a table.</summary>
    public string? HoleTableLeavesCommand { get; set; }

    /// <summary>When set, every hole row's X reads this much off, mm.</summary>
    public double HoleRowsOffByMm { get; set; }

    /// <summary>When true, holes of the same size share one row (what CombineSameSize does when it stays on).</summary>
    public bool HoleRowsCombined { get; set; }

    /// <summary>The drawing's length unit (swLengthUnit_e) and decimals.</summary>
    public (int Unit, int Decimals) Units { get; set; } = (0, 2);

    public string? RevisionTableOf(string sheet) => Tabled.FirstOrDefault(t => t.Revision && t.Sheet == sheet)?.Name;

    public string? InsertRevisionTable(string sheet, SheetPoint? at, TableAnchor anchor, int recipe)
    {
        Recipes.Add($"revision_table {recipe}");
        if (RevisionTableLeavesCommand != null && Sw != null) Sw.OpenCommandTitle = RevisionTableLeavesCommand;
        if (RevisionTableFails) return null;
        var t = new TableFacts
        {
            Name = "Revision Table" + ++_revisionTables, Sheet = sheet, Revision = true, Position = at ?? new SheetPoint(279.4, 215.9),
            Columns = { "ZONE", "REV.", "DESCRIPTION", "DATE", "APPROVED" },
            ColumnTypes = { TableRecipes.RevisionZone, TableRecipes.RevisionColumn, TableRecipes.RevisionDescription, TableRecipes.RevisionDate, TableRecipes.RevisionApproved },
        };
        Tabled.Add(t);
        return t.Name;
    }

    public int? AddRevision(string sheet, string table, string revision, int recipe)
    {
        Recipes.Add($"revision {recipe}");
        var t = Tabled.FirstOrDefault(x => x.Revision && x.Sheet == sheet && x.Name == table);
        if (AddRevisionLeavesCommand != null && Sw != null) Sw.OpenCommandTitle = AddRevisionLeavesCommand;
        if (t == null || AddRevisionFails) return null;
        DuringAddRevision?.Invoke();
        int id = ++_revisionIds;
        // SOLIDWORKS writes today's date into a new row (12.F pass); the other cells start empty.
        t.Rows.Add(new TableRow { Cells = { "", revision, "", "2026-12-02", "" } });
        t.RevisionIds.Add(id);
        t.CurrentRevision = CurrentRevisionStuckAt ?? revision;
        if (!RevisionPropertyLags) Props[RevisionProperty()] = revision;
        return id;
    }

    /// <summary>When true, WriteRevision throws as a failed ITableAnnotation.set_Text would, after the row is added.</summary>
    public bool RevisionCellWriteFails { get; set; }

    /// <summary>When true, WriteRevision finds no row for the id (GetRowNumberForId answering -1).</summary>
    public bool RevisionRowNotFound { get; set; }

    public bool WriteRevision(string sheet, string table, int id, string? description, string? date, string? approved)
    {
        Calls.Add($"write revision {id}");
        if (RevisionCellWriteFails) throw new System.Runtime.InteropServices.COMException("set_Text failed");
        var t = Tabled.FirstOrDefault(x => x.Revision && x.Sheet == sheet && x.Name == table);
        int at = t?.RevisionIds.IndexOf(id) ?? -1;
        if (RevisionRowNotFound || at < 0) return false;
        var cells = t!.Rows[at].Cells;
        if (description != null && !RevisionDescriptionIgnored) cells[2] = description;
        if (date != null) cells[3] = date;
        if (approved != null) cells[4] = approved;
        return true;
    }

    public bool DeleteRevision(string sheet, string table, int id)
    {
        Calls.Add($"delete revision {id}");
        var t = Tabled.FirstOrDefault(x => x.Revision && x.Sheet == sheet && x.Name == table);
        int at = t?.RevisionIds.IndexOf(id) ?? -1;
        if (at < 0) return false;
        t!.Rows.RemoveAt(at);
        t.RevisionIds.RemoveAt(at);
        t.CurrentRevision = t.Rows.Count == 0 ? null : t.Rows[t.Rows.Count - 1].Cells[1];
        if (!RevisionPropertyLags)
        {
            if (t.CurrentRevision == null) Props.Remove(RevisionProperty());
            else Props[RevisionProperty()] = t.CurrentRevision;
        }
        return true;
    }

    public string RevisionProperty() => "Revision";

    public string RevisionPropertySources() => "drawing ''; SOLIDWORKS ''";

    public string? InsertHoleTable(string view, object origin, IReadOnlyList<object> holes, SheetPoint? at, TableAnchor anchor, int recipe)
    {
        Recipes.Add($"hole_table {recipe}");
        var v = View(view);
        if (HoleTableLeavesCommand != null && Sw != null) Sw.OpenCommandTitle = HoleTableLeavesCommand;
        if (HoleTableFails || v.Transform == null || !(origin is FakeEntity o) || o.Info.Origin == null) return null;
        var circles = v.Visible.Select(e => e.Entity).OfType<FakeEntity>().Where(e => e.Info.Geometry == GeometryType.Circle && e.Info.Origin != null && e.Info.Axis != null).ToList();
        var listed = new List<FakeEntity>();
        foreach (var h in holes.OfType<FakeEntity>())
        {
            if (h.Info.Geometry == GeometryType.Plane)
                listed.AddRange(HoleTableGeometry.OnFace(h.Info.Origin!, h.Info.Normal!, h.Info.Box, circles.Select(c => (c.Info.Origin!, c.Info.Axis!)).ToList()).Select(i => circles[i]));
            else listed.Add(h);
        }
        if (listed.Count == 0) return null;
        double per = TableCells.MmPer(Units.Unit) ?? 1;
        string F(double mm) => (mm / per).ToString("F" + Units.Decimals, CultureInfo.InvariantCulture);
        var t = new TableFacts
        {
            Name = "Hole Table" + ++_holeTables, Sheet = v.Facts.Sheet, View = view, Hole = true, Position = at ?? new SheetPoint(20, 200),
            Columns = { "TAG", "X LOC", "Y LOC", "SIZE" },
            ColumnTypes = { TableRecipes.HoleTag, TableRecipes.HoleX, TableRecipes.HoleY, TableRecipes.HoleSize },
        };
        var rows = listed.Select(h => HoleTableGeometry.Expected(v.Transform, o.Info.Origin, h.Info.Origin!, h.Info.RadiusMm ?? 0, "")).ToList();
        if (HoleRowsCombined) rows = rows.GroupBy(r => Math.Round(r.DiameterMm, 6)).Select(g => g.First()).ToList();
        for (int i = 0; i < rows.Count; i++)
            t.Rows.Add(new TableRow { Cells = { "A" + (i + 1).ToString(CultureInfo.InvariantCulture), F(rows[i].XMm + HoleRowsOffByMm), F(rows[i].YMm), "Ø" + (rows[i].DiameterMm / per).ToString("0.###", CultureInfo.InvariantCulture) + " THRU" } });
        Tabled.Add(t);
        return t.Name;
    }

    public (int Unit, int Decimals) LengthUnits() => Units;

    public string TableNotes(string sheet, string table) =>
        Tabled.FirstOrDefault(t => t.Sheet == sheet && t.Name == table) is TableFacts t
            ? $"type {(t.Hole ? 1 : t.Revision ? 3 : 0)}; combine same size {HoleRowsCombined}; combine tags False"
            : "no such table";
}
