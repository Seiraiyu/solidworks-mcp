using SwAgent.Contracts;
using SwAgent.Mcp.Server;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class PackAndGoToolTests
{
    [Fact]
    public void Pack_and_go_is_one_tool_that_writes() =>
        Assert.False(Assert.Single(ToolCatalog.All, t => t.Name == "sw_document_pack_and_go").ReadOnly);

    [Fact]
    public void Diag_pack_and_go_is_no_tool() => Assert.DoesNotContain(ToolCatalog.All, t => t.Name == "sw_diag_pack_and_go");

    [Fact]
    public void Its_description_says_what_is_refused_and_how_copies_are_checked()
    {
        string d = OperationCatalog.Find("document.pack_and_go")!.Description;
        Assert.Contains("unsaved changes", d);
        Assert.Contains("Checked on disk", d);
        Assert.Contains("deletes every file", d);
    }
}
