using System.Collections.Generic;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.F, Task 4: revision and hole tables read as their kinds; table.read and table.delete take them.</summary>
public class TableKindReadTests : DrawingTestBase
{
    void Put(TableFacts t) => Drw.Tabled.Add(t);

    [Fact]
    public void Each_kind_reads_as_itself()
    {
        Put(new TableFacts { Name = "Revision Table1", Sheet = "Sheet1", Revision = true, CurrentRevision = "B", Columns = { "REV.", "DESCRIPTION" }, ColumnTypes = { 302, 303 } });
        Put(new TableFacts { Name = "Hole Table1", Sheet = "Sheet1", Hole = true, Columns = { "TAG", "X LOC", "Y LOC", "SIZE" }, ColumnTypes = { 103, 101, 102, 105 } });
        Put(new TableFacts { Name = "General Table1", Sheet = "Sheet1" });
        var read = Run(new TableReadOperation(Services), new TableReadRequest()).Tables;
        Assert.Equal(new[] { TableKind.Revision, TableKind.Hole, TableKind.Other }, read.ConvertAll(t => t.Kind));
        Assert.Equal("B", read[0].CurrentRevision);
        Assert.Null(read[1].CurrentRevision);
    }

    [Fact]
    public void A_cell_is_found_by_its_column_type()
    {
        var t = new TableFacts { Name = "r", Sheet = "Sheet1", Revision = true, ColumnTypes = { 301, 302, 303 } };
        var row = new TableRow { Cells = new List<string> { "", "A", "First issue" } };
        Assert.Equal("A", DrawingTables.Cell(t, row, 302));
        Assert.Equal("First issue", DrawingTables.Cell(t, row, 303));
        Assert.Null(DrawingTables.Cell(t, row, 305));
    }

    [Fact]
    public void Revision_and_hole_tables_are_deleted_as_any_table()
    {
        Put(new TableFacts { Name = "Revision Table1", Sheet = "Sheet1", Revision = true });
        Put(new TableFacts { Name = "Hole Table1", Sheet = "Sheet1", Hole = true });
        var deleted = Run(new TableDeleteOperation(Services), new TableDeleteRequest { Tables = { "Revision Table1", "Hole Table1" } });
        Assert.Equal(new[] { "Revision Table1@Sheet1", "Hole Table1@Sheet1" }, deleted.Deleted);
        Assert.Empty(Drw.Tabled);
    }
}
