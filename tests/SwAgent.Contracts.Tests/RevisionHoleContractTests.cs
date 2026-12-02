using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

/// <summary>Plan 12.F, Task 10.</summary>
public class RevisionHoleContractTests
{
    [Fact]
    public void Requests_and_results_use_wire_names()
    {
        string add = JsonCodec.Serialize(new TableAddRevisionRequest { Table = "r1.table.x", Description = "First issue", Approved = "SL" });
        Assert.Contains("\"description\":\"First issue\"", add);
        Assert.Contains("\"approved\":\"SL\"", add);
        string hole = JsonCodec.Serialize(new TableHoleRequest { View = "Drawing View1", Origin = new ViewEntity { View = "Drawing View1", Reference = "r1.vertex.a" }, Face = new ViewEntity { View = "Drawing View1", Reference = "r1.face.b" } });
        Assert.Contains("\"origin\":", hole);
        Assert.Contains("\"face\":", hole);
        string row = JsonCodec.Serialize(new HoleTableRow { Tag = "A1", XMm = 20, ExpectedXMm = 20, DiameterMm = 6 });
        Assert.Contains("\"expected_x_mm\":20", row);
        Assert.Contains("\"property_value\":\"B\"", JsonCodec.Serialize(new TableAddRevisionResult { Revision = "B", PropertyValue = "B" }));
    }

    [Theory]
    [InlineData("table.revision")]
    [InlineData("table.add_revision")]
    [InlineData("table.hole")]
    public void Each_is_a_table_operation_that_says_how_it_is_checked(string name)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("table", op.Family);
        Assert.Contains("Checked", op.Description);
        Assert.Contains("rolled back", op.Description);
    }

    [Fact]
    public void Add_revision_says_the_property_is_not_updated_on_2027()
    {
        var op = OperationCatalog.Find("table.add_revision")!;
        Assert.Contains("does not update", op.Description);
        Assert.Contains("#97", op.Description);
    }
}
