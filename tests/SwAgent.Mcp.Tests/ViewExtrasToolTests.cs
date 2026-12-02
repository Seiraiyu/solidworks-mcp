using SwAgent.Contracts;
using SwAgent.Mcp.Server;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class ViewExtrasToolTests
{
    [Theory]
    [InlineData("sw_view_auxiliary")]
    [InlineData("sw_view_break")]
    [InlineData("sw_view_crop")]
    public void Each_is_one_tool_that_writes(string name) =>
        Assert.False(Assert.Single(ToolCatalog.All, t => t.Name == name).ReadOnly);

    [Fact]
    public void Diag_view_extras_is_no_tool() => Assert.DoesNotContain(ToolCatalog.All, t => t.Name == "sw_diag_view_extras");

    [Fact]
    public void View_set_says_it_takes_breaks_and_crops_out() =>
        Assert.Contains("cropped: false", OperationCatalog.Find("view.set")!.Description);
}
