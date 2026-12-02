using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class SurfaceEditContractTests
{
    [Theory]
    [InlineData("surface.offset", "sw_surface_offset")]
    [InlineData("surface.knit", "sw_surface_knit")]
    [InlineData("surface.trim", "sw_surface_trim")]
    [InlineData("surface.fill", "sw_surface_fill")]
    [InlineData("surface.thicken", "sw_surface_thicken")]
    public void Each_surface_edit_is_a_change_answering_a_feature(string name, string tool)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("surface", op.Family);
        Assert.False(op.ReadOnly);
        Assert.Equal(typeof(FeatureResult), op.ResultType);
        Assert.Equal(tool, op.ToolName);
    }

    [Fact]
    public void Offset_and_knit_round_trip()
    {
        string offset = JsonCodec.Serialize(new SurfaceOffsetRequest { Faces = new List<string> { "r1.face.AQ" }, DistanceMm = 5, Reverse = true });
        Assert.Contains("\"faces\":[\"r1.face.AQ\"]", offset);
        Assert.Contains("\"distance_mm\":5", offset);
        Assert.Contains("\"reverse\":true", offset);
        string knit = JsonCodec.Serialize(new SurfaceKnitRequest { Bodies = new List<string> { "walls", "floor" }, FormSolid = true, GapToleranceMm = 0.01 });
        Assert.Contains("\"bodies\":[\"walls\",\"floor\"]", knit);
        Assert.Contains("\"form_solid\":true", knit);
        Assert.Contains("\"gap_tolerance_mm\":0.01", knit);
    }

    [Fact]
    public void Trim_fill_and_thicken_round_trip()
    {
        string trim = JsonCodec.Serialize(new SurfaceTrimRequest { Bodies = new List<string> { "Surface-Plane1" }, Tool = "Plane1", Keep = new List<Point3> { new Point3(85, 160, 0) } });
        Assert.Contains("\"tool\":\"Plane1\"", trim);
        Assert.Contains("\"keep\":[{\"x\":85,\"y\":160,\"z\":0}]", trim);
        string fill = JsonCodec.Serialize(new SurfaceFillRequest { Edges = new List<string> { "r1.edge.AQ" }, Continuity = FillContinuity.Curvature, Merge = true });
        Assert.Contains("\"continuity\":\"curvature\"", fill);
        Assert.Contains("\"merge\":true", fill);
        string thicken = JsonCodec.Serialize(new SurfaceThickenRequest { Body = "pad", ThicknessMm = 2, Side = ThickenSide.Both });
        Assert.Contains("\"body\":\"pad\"", thicken);
        Assert.Contains("\"thickness_mm\":2", thicken);
        Assert.Contains("\"side\":\"both\"", thicken);
        Assert.DoesNotContain("form_solid_from_enclosed", thicken);
        var back = JsonCodec.Deserialize<SurfaceThickenRequest>("{\"body\":\"box\",\"form_solid_from_enclosed\":true}");
        Assert.Equal(("box", true), (back!.Body, back.FormSolidFromEnclosed!.Value));
    }
}
