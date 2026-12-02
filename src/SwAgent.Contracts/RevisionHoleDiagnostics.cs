using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("diag.tables", typeof(DiagTablesResult), Internal = true)]
[Description("Live testing only (plan 12.F's diagnostic pass): one revision table, revision row or hole table with one recipe (the add-in's TableRecipes), logged before SOLIDWORKS is asked so that a crash names it. What it made is read back raw: the table's name, kind, columns and their types, its rows' cells as shown, a revision table's current revision and row ids, the drawing's revision property before, after, and after the drawing is rebuilt, the command SOLIDWORKS left open and whether the add-in's end-command recipe ended it, the drawing's length unit and decimals, and the table's notes (template, precision, combine flags, datum origin). For a hole table, also the rows the add-in works out from the model. Then it is undone unless keep: a table deleted, a revision row deleted and the property put back. A recipe that crashed SOLIDWORKS before is refused. Refused unless diagnostics are on.")]
public sealed class DiagTablesRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Description("revision_table, revision or hole_table.")]
    public TableCallKind Kind { get; set; }

    [Description("The recipe's index (TableRecipes).")]
    public int Recipe { get; set; }

    [Description("revision_table: the sheet; the active sheet when absent.")]
    public string? Sheet { get; set; }

    [Description("revision_table and hole_table: where the anchor corner goes, sheet mm; the format's anchor when absent.")]
    public SheetPoint? At { get; set; }

    [Description("revision_table and hole_table: which corner is at at.")]
    public TableAnchor? Anchor { get; set; }

    [Description("revision: the revision table, a reference or a name.")]
    public string? Table { get; set; }

    [Description("revision: the revision; the next after the table's last when absent.")]
    public string? Revision { get; set; }

    [Description("revision: the description cell.")]
    public string? Description { get; set; }

    [Description("revision: the date cell.")]
    public string? Date { get; set; }

    [Description("revision: the approved cell.")]
    public string? Approved { get; set; }

    [Description("hole_table: the view, a reference or a name.")]
    public string? View { get; set; }

    [Description("hole_table: the origin vertex, shown by view.")]
    public ViewEntity? Origin { get; set; }

    [Description("hole_table: the holes, circular edges or cylindrical faces shown by view.")]
    public List<ViewEntity>? Holes { get; set; }

    [Description("hole_table: a planar face whose holes are listed.")]
    public ViewEntity? Face { get; set; }

    [Description("True to keep what was made.")]
    public bool? Keep { get; set; }
}

[Description("What one table call made, read back raw.")]
public sealed class DiagTablesResult
{
    [Required]
    [Description("The recipe, in words.")]
    public string Recipe { get; set; } = "";

    [Description("True when SOLIDWORKS made something.")]
    public bool Made { get; set; }

    [Description("The table's name.")]
    public string? Table { get; set; }

    [Description("bom, revision, hole or other, as read.")]
    public string? Kind { get; set; }

    [Required]
    [Description("Its column titles.")]
    public List<string> Columns { get; set; } = new List<string>();

    [Required]
    [Description("Its column types (swTableColumnTypes_e).")]
    public List<int> ColumnTypes { get; set; } = new List<int>();

    [Required]
    [Description("Each row's cells as shown, joined by ' | '.")]
    public List<string> Rows { get; set; } = new List<string>();

    [Description("A revision table's current revision.")]
    public string? CurrentRevision { get; set; }

    [Required]
    [Description("A revision table's row ids.")]
    public List<int> RevisionIds { get; set; } = new List<int>();

    [Description("revision: the property the table drives.")]
    public string? RevisionProperty { get; set; }

    [Description("revision: its value before.")]
    public string? PropertyBefore { get; set; }

    [Description("revision: its value straight after.")]
    public string? PropertyAfter { get; set; }

    [Description("revision: its value after the drawing was rebuilt.")]
    public string? PropertyAfterRebuild { get; set; }

    [Required]
    [Description("revision: every custom property of the drawing after the rebuild, as name = value (resolved).")]
    public List<string> Properties { get; set; } = new List<string>();

    [Description("The command SOLIDWORKS left open after the call; absent when none.")]
    public string? CommandOpen { get; set; }

    [Description("The command open after the end-command recipe ran (none when it ended it); absent when none was open.")]
    public string? CommandAfterEnd { get; set; }

    [Description("Where SOLIDWORKS says the table is, sheet mm.")]
    public SheetPoint? Position { get; set; }

    [Description("The drawing's length unit (swLengthUnit_e).")]
    public int Unit { get; set; }

    [Description("The drawing's length decimals.")]
    public int Decimals { get; set; }

    [Description("The table's notes: template, precision, combine flags, datum origin.")]
    public string? Notes { get; set; }

    [Required]
    [Description("hole_table: the rows the add-in works out from the model.")]
    public List<string> Expected { get; set; } = new List<string>();

    [Required]
    [Description("Anything else seen.")]
    public List<string> Said { get; set; } = new List<string>();

    [Required]
    [Description("How it was undone.")]
    public string Undone { get; set; } = "";
}
