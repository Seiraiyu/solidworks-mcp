using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// How table.revision, table.add_revision and table.hole ask SOLIDWORKS 2027 (plan 12.F). Before the diagnostic pass
/// (Task 8) every candidate is tried in order. Task 9 pins what the pass found, records each recipe that crashed or hung
/// SOLIDWORKS (never asked again), and names the kinds and options 2027 cannot do, each with its issue. The numbers are
/// SOLIDWORKS' own (swTableAnnotationType_e, swTableColumnTypes_e, swUserPreference…_e), written out because Core does
/// not see the interop; AddIn.Tests checks them against it.
/// </summary>
public static class TableRecipes
{
    static readonly string[] RevisionTableCandidates =
    {
        "ISheet.InsertRevisionTable2 with the standard revision template found in the user's revision table template folders, circle symbols, zone cells not updated",
        "ISheet.InsertRevisionTable2 with no template (SOLIDWORKS' own default), circle symbols, zone cells not updated",
    };

    static readonly string[] RevisionCandidates =
    {
        "IRevisionTableAnnotation.AddRevision(revision); description, date and approved written cell by cell (ITableAnnotation.set_Text) on its row",
        "as 0, with the drawing's 'add a revision symbol on a new revision' option (swDrawingEnableSymbolAddingNewRevision) off for the call and put back",
        "as 0, with SOLIDWORKS' own 'add a revision symbol on a new revision' option off for the call and put back",
    };

    static readonly string[] HoleTableCandidates =
    {
        "the origin vertex selected through the view with mark 1, the holes (or the face) with mark 2; IView.InsertHoleTable2, tags from A",
        "the origin with mark 0, then the holes with mark 0, in that order; IView.InsertHoleTable2",
        "the origin with mark 2, the holes with mark 1; IView.InsertHoleTable2",
        "the origin with mark 1, the holes with mark 4; IView.InsertHoleTable2",
    };

    static readonly (int Origin, int Holes)[] HoleMarks = { (1, 2), (0, 0), (2, 1), (1, 4) };

    /// <summary>
    /// The template file names SOLIDWORKS installs. The 12.F pass found neither in the template folders on seiraiyu2, so
    /// SOLIDWORKS' own default template was used for both (it gives the columns asked for); they are kept for installs that have them.
    /// </summary>
    public const string RevisionTemplateFile = "standard revision block.sldrevtbt";

    public const string HoleTemplateFile = "standard hole table--letters.sldholtbt";

    /// <summary>swTableAnnotationType_e.</summary>
    public const int TypeHole = 1, TypeBom = 2, TypeRevision = 3;

    /// <summary>swTableColumnTypes_e: a hole table's columns.</summary>
    public const int HoleX = 101, HoleY = 102, HoleTag = 103, HoleQuantity = 104, HoleSize = 105;

    /// <summary>swTableColumnTypes_e: a revision table's columns.</summary>
    public const int RevisionZone = 301, RevisionColumn = 302, RevisionDescription = 303, RevisionDate = 304, RevisionApproved = 305;

    /// <summary>swUserPreferenceToggle_e.swDrawingEnableSymbolAddingNewRevision.</summary>
    public const int SymbolOnNewRevision = 605;

    /// <summary>swUserPreferenceStringValue_e: hole and revision template folders, and the property a revision table drives.</summary>
    public const int HoleTemplateFolders = 33, RevisionTemplateFolders = 35, RevisionPropertyName = 36;

    /// <summary>swUserPreferenceIntegerValue_e: the length unit and its decimal places.</summary>
    public const int UnitsLinear = 47, UnitsLinearDecimals = 49;

    /// <summary>swRevisionTableSymbolShape_e.swRevisionTable_CircleSymbol.</summary>
    public const int CircleSymbol = 1;

    // Pinned by 12.F's diagnostic pass (SOLIDWORKS 2027 SP0, 2026-12-02, run 20261202-164415-505-table-diagnostics):
    // revision table 0, revision 0, hole table 0 (marks 1/2). No call left a command open, and nothing crashed.
    static readonly Dictionary<TableCallKind, int> Pinned = new Dictionary<TableCallKind, int>
    {
        [TableCallKind.RevisionTable] = 0,
        [TableCallKind.Revision] = 0,
        [TableCallKind.HoleTable] = 0,
    };

    /// <summary>Recipes that crashed or hung SOLIDWORKS, with the run that found it: never asked again.</summary>
    static readonly Dictionary<(TableCallKind Kind, int Index), string> Crashed = new Dictionary<(TableCallKind, int), string>();

    /// <summary>
    /// What SOLIDWORKS 2027 cannot do, with why and the issue: a kind by its wire name (revision_table, revision,
    /// hole_table), or an option (date, approved, holes, face, revision_property). Filled by Task 9.
    /// </summary>
    static readonly Dictionary<string, string> Gaps = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // The pass and its follow-up probe: rows read back as written, but the drawing had no custom property at all
        // after AddRevision, a rebuild or a save, though SOLIDWORKS names Revision as the one it drives.
        ["revision_property"] = "SOLIDWORKS 2027 SP0 adds the revision row but does not update the drawing's Revision custom property (12.F diagnostic pass, #97)",
    };

    /// <summary>1, or -1 where the pass found a hole table measuring X against the view's right. Pinned by the pass.</summary>
    public static readonly int HoleXSign = 1;

    /// <summary>1, or -1 where the pass found a hole table measuring Y against the view's up. Pinned by the pass.</summary>
    public static readonly int HoleYSign = 1;

    /// <summary>True when the pass found the revision property following AddRevision only after the drawing is rebuilt.</summary>
    public static readonly bool RevisionPropertyAfterRebuild = false;

    static string[] Candidates(TableCallKind kind) => kind switch
    {
        TableCallKind.RevisionTable => RevisionTableCandidates,
        TableCallKind.Revision => RevisionCandidates,
        _ => HoleTableCandidates,
    };

    public static int Count(TableCallKind kind) => Candidates(kind).Length;

    public static string Say(TableCallKind kind, int index) => $"{WireNames.ForEnum(kind)} recipe {index}: {Candidates(kind)[index]}";

    /// <summary>The recipes to try for a kind, in order: none for a gap, the pinned one, or every candidate that has not crashed.</summary>
    public static IReadOnlyList<int> For(TableCallKind kind)
    {
        if (Gap(kind) != null) return Array.Empty<int>();
        if (Pinned.TryGetValue(kind, out int pinned)) return new[] { pinned };
        return Enumerable.Range(0, Count(kind)).Where(i => !Crashed.ContainsKey((kind, i))).ToList();
    }

    /// <summary>The one recipe an operation uses for a kind (the first of <see cref="For"/>); null when 2027 cannot do it.</summary>
    public static int? Use(TableCallKind kind) => For(kind).Count > 0 ? For(kind)[0] : (int?)null;

    /// <summary>Why 2027 cannot do a kind, naming its issue; null when it can.</summary>
    public static string? Gap(TableCallKind kind) => Gaps.TryGetValue(WireNames.ForEnum(kind), out var gap) ? gap : null;

    /// <summary>Why 2027 cannot do an option, naming its issue; null when it can.</summary>
    public static string? OptionGap(string option) => Gaps.TryGetValue(option, out var gap) ? gap : null;

    /// <summary>Why diag.tables may not try a recipe; null when it may.</summary>
    public static string? Refusal(TableCallKind kind, int index)
    {
        if (index < 0 || index >= Count(kind)) return $"{WireNames.ForEnum(kind)} recipe is 0 to {Count(kind) - 1}, not {index}";
        return Crashed.TryGetValue((kind, index), out var run) ? $"{Say(kind, index)} crashed or hung SOLIDWORKS ({run}) and is never asked again" : null;
    }

    /// <summary>
    /// The user's SOLIDWORKS preference a revision recipe needs set for its call (recipe 2: 'add a revision symbol on a new
    /// revision' off), applied by the caller through the journalled ScopedPreferences so that it is put back on failure and,
    /// after a crash, at the next load; empty for every other recipe.
    /// </summary>
    public static IReadOnlyList<PreferenceSetting> SymbolPreferenceOff(int revisionRecipe) => revisionRecipe == 2
        ? new[] { new PreferenceSetting("swDrawingEnableSymbolAddingNewRevision", PreferenceKind.Toggle, SymbolOnNewRevision, 0) }
        : Array.Empty<PreferenceSetting>();

    /// <summary>The marks a hole recipe selects the origin and the holes with.</summary>
    public static (int Origin, int Holes) Marks(int recipe) => HoleMarks[recipe];

    /// <summary>A swLengthUnit_e's short name, as results say a table's unit.</summary>
    public static string UnitName(int swLengthUnit) => swLengthUnit switch
    {
        0 => "mm",
        1 => "cm",
        2 => "m",
        3 => "in",
        4 => "ft",
        5 => "ft-in",
        6 => "Å",
        7 => "nm",
        8 => "µm",
        9 => "mil",
        10 => "µin",
        _ => $"unit {swLengthUnit}",
    };
}
