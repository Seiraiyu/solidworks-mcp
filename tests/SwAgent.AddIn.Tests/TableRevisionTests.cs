using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.F, Task 11.</summary>
public class TableRevisionTests : TablesTestBase
{
    TableResult Make(string? sheet = null, SheetPoint? at = null) =>
        Run(new TableRevisionOperation(Services), new TableRevisionRequest { Sheet = sheet, At = at });

    [Fact]
    public void A_sheet_gets_one_revision_table_read_back()
    {
        var r = Make("Sheet1");
        Assert.Equal(TableKind.Revision, r.Table.Kind);
        Assert.Empty(r.Table.Rows);
        Assert.Equal(r.Table.Name, Drw.RevisionTableOf("Sheet1"));
        Assert.Single(r.Change.Created);
        Assert.Equal(1, r.Change.TablesAfter);
    }

    [Fact]
    public void A_sheet_that_has_one_is_refused_before_SOLIDWORKS_is_asked()
    {
        Make();
        var e = Fails(() => Make());
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("one per sheet", e.Message);
        Assert.Equal(new[] { "revision_table 0" }, Drw.Recipes);
    }

    [Fact]
    public void A_place_off_the_sheet_is_refused() =>
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Make(at: new SheetPoint(900, 10))).Code);

    [Fact]
    public void SOLIDWORKS_making_nothing_is_operation_failed()
    {
        Drw.RevisionTableFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Make()).Code);
    }

    [Fact]
    public void A_command_left_open_is_ended()
    {
        Drw.RevisionTableLeavesCommand = "Revision Table";
        Make();
        Assert.Null(Sw.OpenCommandTitle);
    }

    [Fact]
    public void A_command_that_stays_open_rolls_the_table_back()
    {
        Drw.RevisionTableLeavesCommand = "Revision Table";
        Drw.EndCommandCloses = 99;
        var e = Fails(() => Make());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("command", e.Message);
        Assert.Empty(Drw.Tabled);
    }

    [Fact]
    public void A_command_left_open_when_SOLIDWORKS_makes_nothing_is_ended()
    {
        Drw.RevisionTableLeavesCommand = "Revision Table";
        Drw.RevisionTableFails = true;
        var e = Fails(() => Make());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Null(Sw.OpenCommandTitle);
        Assert.Equal(new[] { 0 }, Drw.EndCommands);
        Assert.False(e.Error.Details!.ContainsKey("command_open"));
    }

    [Fact]
    public void A_command_that_stays_open_when_SOLIDWORKS_makes_nothing_is_reported()
    {
        Drw.RevisionTableLeavesCommand = "Revision Table";
        Drw.RevisionTableFails = true;
        Drw.EndCommandCloses = 99;
        var e = Fails(() => Make());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("Revision Table", (string)e.Error.Details!["command_open"]!);
    }
}
