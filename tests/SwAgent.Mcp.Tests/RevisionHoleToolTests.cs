using SwAgent.Contracts;
using SwAgent.Mcp.Server;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class RevisionHoleToolTests
{
    [Theory]
    [InlineData("sw_table_revision")]
    [InlineData("sw_table_add_revision")]
    [InlineData("sw_table_hole")]
    public void Each_is_one_tool_that_writes(string name) =>
        Assert.False(Assert.Single(ToolCatalog.All, t => t.Name == name).ReadOnly);

    [Fact]
    public void Diag_tables_is_no_tool() => Assert.DoesNotContain(ToolCatalog.All, t => t.Name == "sw_diag_tables");

    [Fact]
    public void Table_read_names_the_new_kinds() =>
        Assert.Contains("revision", OperationCatalog.Find("table.read")!.Description);
}
