using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.F, Task 6: one recipe at a time, read back raw, then undone.</summary>
public class DiagTablesTests : TablesTestBase
{
    AddInServices Diagnostics(bool on = true) =>
        new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 1, NullLog.Instance, diagnosticsEnabled: on));

    DiagTablesResult Diag(DiagTablesRequest request, bool on = true) => Run(new DiagTablesOperation(Diagnostics(on)), request);

    [Fact]
    public void Refused_unless_diagnostics_are_on_and_for_a_recipe_out_of_range()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Diag(new DiagTablesRequest { Kind = TableCallKind.RevisionTable }, on: false)).Code);
        var e = Fails(() => Diag(new DiagTablesRequest { Kind = TableCallKind.HoleTable, Recipe = 9 }));
        Assert.Equal("/recipe", e.Error.Details!["field"]);
        Assert.Empty(Drw.Recipes);
    }

    [Fact]
    public void A_revision_table_is_made_read_back_raw_and_deleted()
    {
        var r = Diag(new DiagTablesRequest { Kind = TableCallKind.RevisionTable, Sheet = "Sheet1" });
        Assert.True(r.Made);
        Assert.Equal("revision", r.Kind);
        Assert.Equal(new[] { 301, 302, 303, 304, 305 }, r.ColumnTypes);
        Assert.Contains("deleted", r.Undone);
        Assert.Empty(Drw.Tabled);
    }

    [Fact]
    public void A_revision_is_added_its_property_read_before_and_after_and_taken_out()
    {
        string table = Drw.InsertRevisionTable("Sheet1", null, TableAnchor.TopRight, 0)!;
        Sw.OpenCommandTitle = null;
        Drw.AddRevisionLeavesCommand = "Revision Symbol";
        var r = Diag(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 1, Table = table, Description = "First issue", Approved = "SL" });
        Assert.True(r.Made);
        Assert.Equal("Revision", r.RevisionProperty);
        Assert.Null(r.PropertyBefore);
        Assert.Equal("A", r.PropertyAfter);
        Assert.Equal("A", r.PropertyAfterRebuild);
        Assert.Equal("Revision Symbol", r.CommandOpen);
        Assert.Equal("none", r.CommandAfterEnd);
        Assert.Equal(" | A | First issue | 2026-12-02 | SL", Assert.Single(r.Rows));
        Assert.Contains("rows now 0", r.Undone);
        Assert.Contains("Revision = A (A)", r.Properties);
        Assert.Contains(r.Said, s => s.StartsWith("property used as revision: drawing ''", System.StringComparison.Ordinal));
        Assert.DoesNotContain(Drw.Properties(), p => p.Name == "Revision");
    }

    [Fact]
    public void Recipe_2_turns_the_users_symbol_preference_off_through_the_journal_and_puts_it_back()
    {
        var prefs = new FakePreferences();
        prefs.Values[(PreferenceKind.Toggle, TableRecipes.SymbolOnNewRevision)] = 1;
        string journal = PathOf("scoped-preferences-journal.json");
        var services = Diagnostics();
        services.ExportPreferences = new ScopedPreferences(prefs, journal, NullLog.Instance);
        string table = Drw.InsertRevisionTable("Sheet1", null, TableAnchor.TopRight, 0)!;
        double? during = null;
        bool journalled = false;
        Drw.DuringAddRevision = () =>
        {
            during = prefs.Get(PreferenceKind.Toggle, TableRecipes.SymbolOnNewRevision);
            journalled = System.IO.File.Exists(journal);
        };
        var r = Run(new DiagTablesOperation(services), new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 2, Table = table });
        Assert.True(r.Made);
        Assert.Equal(0, during);
        Assert.True(journalled);
        Assert.Equal(1, prefs.Get(PreferenceKind.Toggle, TableRecipes.SymbolOnNewRevision));
        Assert.False(System.IO.File.Exists(journal));
    }

    [Fact]
    public void Recipe_2_puts_the_preference_back_when_the_call_throws()
    {
        var prefs = new FakePreferences();
        prefs.Values[(PreferenceKind.Toggle, TableRecipes.SymbolOnNewRevision)] = 1;
        var services = Diagnostics();
        services.ExportPreferences = new ScopedPreferences(prefs, PathOf("scoped-preferences-journal.json"), NullLog.Instance);
        string table = Drw.InsertRevisionTable("Sheet1", null, TableAnchor.TopRight, 0)!;
        Drw.DuringAddRevision = () => throw new System.Runtime.InteropServices.COMException("RPC failed");
        Assert.ThrowsAny<System.Exception>(() => Run(new DiagTablesOperation(services), new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 2, Table = table }));
        Assert.Equal(1, prefs.Get(PreferenceKind.Toggle, TableRecipes.SymbolOnNewRevision));
    }

    [Fact]
    public void Recipe_2_is_refused_without_the_preference_journal()
    {
        string table = Drw.InsertRevisionTable("Sheet1", null, TableAnchor.TopRight, 0)!;
        Assert.Equal(ErrorCode.ApiError, Fails(() => Diag(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 2, Table = table })).Code);
        Assert.DoesNotContain("revision 2", Drw.Recipes);
    }

    [Fact]
    public void A_hole_table_is_made_with_the_rows_the_model_gives_and_deleted()
    {
        var r = Diag(new DiagTablesRequest { Kind = TableCallKind.HoleTable, Recipe = 2, View = PlateFront.Facts.Name, Origin = OnPlate(Corner), Face = OnPlate(FrontFace) });
        Assert.True(r.Made);
        Assert.Equal("hole", r.Kind);
        Assert.Equal(4, r.Rows.Count);
        Assert.Equal(4, r.Expected.Count);
        Assert.Contains(r.Expected, e => e.Contains("(60, 15) Ø6"));
        Assert.Equal(0, r.Unit);
        Assert.Contains("deleted", r.Undone);
        Assert.Equal(new[] { "hole_table 2" }, Drw.Recipes);
    }
}
