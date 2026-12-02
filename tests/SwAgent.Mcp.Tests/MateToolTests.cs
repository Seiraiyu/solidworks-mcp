using System.Linq;
using SwAgent.Mcp.Server;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class MateToolTests
{
    [Theory]
    [InlineData("sw_mate_add", false)]
    [InlineData("sw_mate_edit", false)]
    [InlineData("sw_mate_delete", false)]
    [InlineData("sw_mate_list", true)]
    [InlineData("sw_assembly_dof", true)]
    [InlineData("sw_mate_symmetric", false)]
    [InlineData("sw_mate_width", false)]
    [InlineData("sw_mate_profile_center", false)]
    public void Each_mate_operation_is_one_tool(string name, bool readOnly)
    {
        var tool = Assert.Single(ToolCatalog.All, t => t.Name == name);
        Assert.Equal(readOnly, tool.ReadOnly);
    }

    [Fact]
    public void The_mate_tool_says_its_units_its_entity_forms_and_its_rollback()
    {
        var tool = ToolCatalog.All.Single(t => t.Name == "sw_mate_add");
        var add = SwAgent.Contracts.OperationCatalog.Find(tool.Operation!)!.Description;
        Assert.Contains("mm", add);
        Assert.Contains("name@component", add);
        Assert.Contains("put back", add);
    }

    [Fact]
    public void The_advanced_mate_tools_say_what_they_measure_and_that_the_selection_comes_back()
    {
        foreach (var name in new[] { "sw_mate_symmetric", "sw_mate_width", "sw_mate_profile_center" })
        {
            var description = SwAgent.Contracts.OperationCatalog.Find(ToolCatalog.All.Single(t => t.Name == name).Operation!)!.Description;
            Assert.Contains("0.001 mm", description);
            Assert.Contains("put back", description);
            Assert.Contains("selection", description);
        }
    }
}
