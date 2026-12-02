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
    [InlineData("sw_mate_profile_center", false)]
    [InlineData("sw_mate_gear", false)]
    [InlineData("sw_mate_rack_pinion", false)]
    [InlineData("sw_mate_screw", false)]
    [InlineData("sw_mate_cam", false)]
    [InlineData("sw_mate_hinge", false)]
    [InlineData("sw_mate_slot", false)]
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
        foreach (var name in new[] { "sw_mate_symmetric", "sw_mate_profile_center" })
        {
            var description = SwAgent.Contracts.OperationCatalog.Find(ToolCatalog.All.Single(t => t.Name == name).Operation!)!.Description;
            Assert.Contains("0.001 mm", description);
            Assert.Contains("put back", description);
            Assert.Contains("selection", description);
        }
    }

    static string DescriptionOf(string tool) =>
        SwAgent.Contracts.OperationCatalog.Find(ToolCatalog.All.Single(t => t.Name == tool).Operation!)!.Description;

    [Fact]
    public void The_mechanical_mate_tools_say_how_they_are_checked_and_put_back()
    {
        foreach (var name in new[] { "sw_mate_gear", "sw_mate_rack_pinion", "sw_mate_screw", "sw_mate_cam", "sw_mate_hinge", "sw_mate_slot" })
        {
            Assert.Contains("put back", DescriptionOf(name));
            Assert.Contains("selection", DescriptionOf(name));
        }
        foreach (var name in new[] { "sw_mate_gear", "sw_mate_screw" })
            Assert.Contains("IDragOperator", DescriptionOf(name));
    }

    [Theory]
    [InlineData("sw_mate_cam", "#67")]
    [InlineData("sw_mate_hinge", "#68")]
    [InlineData("sw_mate_rack_pinion", "#69")]
    [InlineData("sw_mate_gear", "#70")]
    [InlineData("sw_mate_slot", "#72")]
    public void Each_gap_SOLIDWORKS_2027_leaves_is_named_with_its_issue(string tool, string issue) =>
        Assert.Contains(issue, DescriptionOf(tool));
}