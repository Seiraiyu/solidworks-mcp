using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.F, Task 12.</summary>
public class TableAddRevisionTests : TablesTestBase
{
    readonly string _table;

    public TableAddRevisionTests()
    {
        _table = Drw.InsertRevisionTable("Sheet1", null, TableAnchor.TopRight, 0)!;
        Drw.Recipes.Clear();
    }

    TableAddRevisionResult Add(string description = "First issue", string? revision = null, string? date = null, string? approved = null) =>
        Run(new TableAddRevisionOperation(Services), new TableAddRevisionRequest { Table = _table, Description = description, Revision = revision, Date = date, Approved = approved });

    [Fact]
    public void Revisions_are_added_and_read_back_with_the_property_reported()
    {
        var a = Add("First issue", "A", "2026-12-02", "SL");
        Assert.Equal("A", a.Revision);
        Assert.Equal("Revision", a.Property);
        Assert.Equal("A", a.PropertyValue);
        Assert.Equal(0, a.Row);
        var b = Add("Holes added");
        Assert.Equal("B", b.Revision);
        Assert.Equal("B", b.PropertyValue);
        Assert.Equal(2, b.Table.Rows.Count);
        Assert.Equal("B", b.Table.CurrentRevision);
        Assert.Contains(b.Change.Changed, c => c.Property == "revision" && c.Before == "A" && c.After == "B");
    }

    [Fact]
    public void A_revision_already_in_the_table_and_an_empty_description_are_refused()
    {
        Add("First issue", "A");
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Add("Again", "A")).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Add(" ")).Code);
        Assert.Single(Drw.Tabled.Single().Rows);
    }

    [Fact]
    public void A_last_revision_with_no_next_needs_one_given()
    {
        Add("First issue", "A1");
        var e = Fails(() => Add("Next"));
        Assert.Equal("/revision", e.Error.Details!["field"]);
    }

    [Fact]
    public void Another_kind_of_table_is_refused()
    {
        Drw.Tabled.Add(new TableFacts { Name = "Hole Table9", Sheet = "Sheet1", Hole = true });
        var e = Fails(() => Run(new TableAddRevisionOperation(Services), new TableAddRevisionRequest { Table = "Hole Table9", Description = "x" }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
    }

    [Fact]
    public void A_cell_that_does_not_read_back_rolls_the_row_back()
    {
        Drw.RevisionDescriptionIgnored = true;
        var e = Fails(() => Add("First issue", "A"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("description", e.Message);
        Assert.Empty(Drw.Tabled.Single().Rows);
        Assert.DoesNotContain(Drw.Properties(), p => p.Name == "Revision");
    }

    [Fact]
    public void A_property_that_does_not_follow_is_reported_not_checked_on_2027()
    {
        // 12.F pass and probe (#97): SOLIDWORKS 2027 SP0 adds the row but never updates the Revision property.
        Drw.RevisionPropertyLags = true;
        var a = Add("First issue", "A");
        Assert.Equal("A", a.Revision);
        Assert.Equal("Revision", a.Property);
        Assert.Null(a.PropertyValue);
        Assert.Single(Drw.Tabled.Single().Rows);
    }

    [Fact]
    public void A_current_revision_that_lags_is_not_relied_on()
    {
        // 12.F pass: after a row was deleted and another added, CurrentRevision still read the old one.
        Drw.CurrentRevisionStuckAt = "A";
        Add("First issue", "A");
        var b = Add("Holes added");
        Assert.Equal("B", b.Revision);
        Assert.Equal(2, b.Table.Rows.Count);
    }

    [Fact]
    public void A_row_rolled_back_puts_back_a_property_that_did_follow()
    {
        Drw.SetProperty("Revision", "-");
        Drw.RevisionDescriptionIgnored = true;
        Fails(() => Add("First issue", "A"));
        Assert.Empty(Drw.Tabled.Single().Rows);
        Assert.Equal("-", Drw.Properties().Single(p => p.Name == "Revision").Value);
    }

    [Fact]
    public void A_symbol_command_left_open_is_ended()
    {
        Drw.AddRevisionLeavesCommand = "Revision Symbol";
        var a = Add("First issue", "A");
        Assert.Equal("A", a.Revision);
        Assert.Null(Sw.OpenCommandTitle);
    }

    [Fact]
    public void SOLIDWORKS_adding_nothing_is_operation_failed()
    {
        Drw.AddRevisionFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Add("First issue", "A")).Code);
    }

    [Fact]
    public void A_command_left_open_when_SOLIDWORKS_adds_nothing_is_ended()
    {
        Drw.AddRevisionLeavesCommand = "Revision Symbol";
        Drw.AddRevisionFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Add("First issue", "A")).Code);
        Assert.Null(Sw.OpenCommandTitle);
        Assert.Equal(new[] { 0 }, Drw.EndCommands);
    }

    [Fact]
    public void A_cell_write_that_throws_deletes_the_row_SOLIDWORKS_added()
    {
        Drw.RevisionCellWriteFails = true;
        Assert.ThrowsAny<System.Exception>(() => Add("First issue", "A"));
        Assert.Empty(Drw.Tabled.Single().Rows);
        Assert.Contains("delete revision 1", Drw.Calls);
        Assert.DoesNotContain(Drw.Properties(), p => p.Name == "Revision");
    }

    [Fact]
    public void A_row_SOLIDWORKS_gives_no_number_for_is_operation_failed_and_deleted()
    {
        Drw.RevisionRowNotFound = true;
        var e = Fails(() => Add("First issue", "A"));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Empty(Drw.Tabled.Single().Rows);
        Assert.Contains("delete revision 1", Drw.Calls);
    }

    [Fact]
    public void The_row_is_added_before_its_cells_are_written()
    {
        Add("First issue", "A", "2026-12-02", "SL");
        Assert.Equal(new[] { "revision 0" }, Drw.Recipes);
        Assert.Contains("write revision 1", Drw.Calls);
        var row = Drw.Tabled.Single().Rows.Single();
        Assert.Equal(new[] { "", "A", "First issue", "2026-12-02", "SL" }, row.Cells);
    }
}
