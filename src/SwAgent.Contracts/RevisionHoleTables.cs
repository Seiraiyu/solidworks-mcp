using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("Which table call diag.tables asks (plan 12.F's diagnostic pass).")]
public enum TableCallKind
{
    [Description("A revision table on a sheet (ISheet.InsertRevisionTable2).")]
    RevisionTable,

    [Description("A row added to a revision table (IRevisionTableAnnotation.AddRevision).")]
    Revision,

    [Description("A hole table of a view (IView.InsertHoleTable2).")]
    HoleTable,
}

[Operation("table.revision", typeof(TableResult))]
[Description("Puts a revision table on a sheet (ISheet.InsertRevisionTable2) from SOLIDWORKS' standard revision template, with circle revision symbols: at (sheet mm) puts its anchor corner there, the sheet format's revision anchor when absent. SOLIDWORKS takes one per sheet, so a sheet that has one is refused (add rows with table.add_revision, or delete it with table.delete). Checked by reading it back, not by SOLIDWORKS' answer: the sheet's revision table is this one, it reads as a revision table with a revision and a description column, and no command is left open (any SOLIDWORKS leaves open is ended first). Otherwise the table is deleted again (rolled back). The models are unchanged." + DrawingChangeText.Waits)]
public sealed class TableRevisionRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension (e.g. part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("The sheet: a reference (r1.sheet.…) or its name. The active sheet when absent.")]
    public string? Sheet { get; set; }

    [Description("Where the table's anchor corner goes, sheet mm. The sheet format's revision anchor when absent.")]
    public SheetPoint? At { get; set; }

    [Description("Which corner of the table is at at: top_left, top_right, bottom_left or bottom_right; top_right when absent.")]
    public TableAnchor? Anchor { get; set; }
}

[Operation("table.add_revision", typeof(TableAddRevisionResult))]
[Description("Adds a revision to a revision table (IRevisionTableAnnotation.AddRevision), then writes its description, and its date and approval when given, into its row's cells one at a time. revision defaults to the next after the table's last row: letters A, B … Z, AA, or numbers 1, 2 … keeping their width; A for an empty table; a last revision that is neither needs revision given. A revision already in the table is refused. Checked by reading the table back, not by SOLIDWORKS' answer: one more row, whose revision, description, and date and approval when given, read back as written; and no command is left open (SOLIDWORKS can start placing a revision symbol; it is ended first). Otherwise the row is deleted with its symbols (rolled back). On SOLIDWORKS 2027 SP0 the revision table does not update the drawing's Revision custom property (#97), and its current revision lags after a row is deleted, so neither is checked: the property is read back and reported, not relied on. The models are unchanged." + DrawingChangeText.Waits)]
public sealed class TableAddRevisionRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The revision table: a reference (r1.table.…) or its name (with @sheet when names repeat).")]
    public string Table { get; set; } = "";

    [Required]
    [Description("What changed, for the description cell. Not empty.")]
    public string Description { get; set; } = "";

    [Description("The revision (B, 02). The next after the table's last when absent.")]
    public string? Revision { get; set; }

    [Description("The date cell's text, as it should read (2026-12-02). SOLIDWORKS' own date when absent.")]
    public string? Date { get; set; }

    [Description("The approved cell's text (initials). Empty when absent.")]
    public string? Approved { get; set; }
}

[Description("The revision added.")]
public sealed class TableAddRevisionResult : IDrawingChangeResult
{
    [Required]
    [Description("The revision table, as read back, with the new row last.")]
    public TableInfo Table { get; set; } = new TableInfo();

    [Required]
    [Description("The revision added.")]
    public string Revision { get; set; } = "";

    [Description("Its row among the table's rows, from 0.")]
    public int Row { get; set; }

    [Required]
    [Description("The drawing custom property the table drives (Revision by default).")]
    public string Property { get; set; } = "";

    [Description("That property's value, read back for information only: SOLIDWORKS 2027 SP0 does not update it (#97), so it is not checked and may be absent or an older revision.")]
    public string? PropertyValue { get; set; }

    [Required]
    [Description("What changed in the drawing: changed holds the table's revision; tables before and after; models each model shown, unchanged.")]
    public DrawingChange Change { get; set; } = new DrawingChange();
}

[Operation("table.hole", typeof(TableHoleResult))]
[Description("Puts a hole table on a drawing for a view of a part (IView.InsertHoleTable2, SOLIDWORKS' standard hole template, tags from A): origin is a vertex the view shows (the X and Y datum), selected through the view with its mark first; then either holes (their circular edges or cylindrical faces, each a hole the view sees end on) or face (a planar face: every hole whose circle the view shows on it). Same-size holes and tags are not combined, so each row is one hole. at (sheet mm) puts its anchor corner there. A view of an assembly is refused (draw the part). Checked by reading the cells back, never by SOLIDWORKS' answer: one row per hole asked, tags unique, each row's X and Y the hole centre's offset from origin along the view's right and up, and its size the hole's diameter, all worked out from the model and compared as numbers in the drawing's unit to the precision each cell shows (a size of Ø6 is ±0.5 of the unit); no command is left open. Otherwise the table is deleted again (rolled back). SOLIDWORKS making no table, or none with rows, is operation_failed. The models are unchanged." + DrawingChangeText.Waits)]
public sealed class TableHoleRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The view of the part: a reference (r1.view.…) or its name (Drawing View1).")]
    public string View { get; set; } = "";

    [Required]
    [Description("The origin: a vertex the view shows, a ViewEntity of view.")]
    public ViewEntity Origin { get; set; } = new ViewEntity();

    [Description("The holes, each a circular edge or a cylindrical face the view shows (ViewEntity of view). Give holes or face, not both.")]
    public List<ViewEntity>? Holes { get; set; }

    [Description("A planar face the view shows: every hole ending in it is listed. Give holes or face, not both.")]
    public ViewEntity? Face { get; set; }

    [Description("Where the table's anchor corner goes, sheet mm. The sheet format's hole table anchor when absent.")]
    public SheetPoint? At { get; set; }

    [Description("Which corner of the table is at at; top_left when absent.")]
    public TableAnchor? Anchor { get; set; }
}

[Description("One row of a hole table, read back, beside the hole it lists as the model gives it.")]
public sealed class HoleTableRow
{
    [Required]
    [Description("Its tag (A1).")]
    public string Tag { get; set; } = "";

    [Description("Its X cell, mm.")]
    public double XMm { get; set; }

    [Description("Its Y cell, mm.")]
    public double YMm { get; set; }

    [Description("Its size cell's diameter, mm.")]
    public double DiameterMm { get; set; }

    [Description("The hole centre's X from the origin along the view's right, from the model, mm.")]
    public double ExpectedXMm { get; set; }

    [Description("The hole centre's Y from the origin along the view's up, from the model, mm.")]
    public double ExpectedYMm { get; set; }

    [Description("The hole's diameter, from the model, mm.")]
    public double ExpectedDiameterMm { get; set; }

    [Description("The hole: its circle's or cylinder's reference in the part.")]
    public string? Hole { get; set; }
}

[Description("The hole table made, row by row against the model.")]
public sealed class TableHoleResult : IDrawingChangeResult
{
    [Required]
    [Description("The table, as read back.")]
    public TableInfo Table { get; set; } = new TableInfo();

    [Required]
    [Description("Each row beside its hole.")]
    public List<HoleTableRow> Holes { get; set; } = new List<HoleTableRow>();

    [Required]
    [Description("The unit the cells are in (mm, in, …).")]
    public string Units { get; set; } = "";

    [Required]
    [Description("What changed in the drawing: created holds the table; tables before and after; models each model shown, unchanged.")]
    public DrawingChange Change { get; set; } = new DrawingChange();
}
