using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class SurfaceContractTests
{
    [Fact]
    public void The_surface_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), OperationFamilies.DefaultDeadline("surface"));
    }

    [Theory]
    [InlineData("surface.extrude", "sw_surface_extrude")]
    [InlineData("surface.revolve", "sw_surface_revolve")]
    [InlineData("surface.sweep", "sw_surface_sweep")]
    [InlineData("surface.loft", "sw_surface_loft")]
    [InlineData("surface.planar", "sw_surface_planar")]
    public void Each_surface_is_a_change_answering_a_feature(string name, string tool)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("surface", op.Family);
        Assert.False(op.ReadOnly);
        Assert.Equal(typeof(FeatureResult), op.ResultType);
        Assert.Equal(tool, op.ToolName);
    }

    [Fact]
    public void An_extrude_names_its_end_and_depth_and_has_no_caps()
    {
        string json = JsonCodec.Serialize(new SurfaceExtrudeRequest
        {
            Sketch = "Sketch2", End = ExtrudeEnd.MidPlane, DepthMm = 20,
        });
        Assert.Contains("\"sketch\":\"Sketch2\"", json);
        Assert.Contains("\"end\":\"mid_plane\"", json);
        Assert.Contains("\"depth_mm\":20", json);
        // cap_ends is out of 11.D: SOLIDWORKS 2027 capped only one end (issue #78).
        Assert.Null(typeof(SurfaceExtrudeRequest).GetProperty("CapEnds"));
        Assert.DoesNotContain("\"direction2\"", json);
        string second = JsonCodec.Serialize(new SurfaceExtrudeRequest
        {
            Sketch = "Sketch2", DepthMm = 20, Direction2 = new SurfaceExtrudeDirection { End = ExtrudeEnd.UpToSurface, UpTo = "top" },
        });
        Assert.Contains("\"direction2\":{\"end\":\"up_to_surface\",\"up_to\":\"top\"}", second);
    }

    [Fact]
    public void Revolve_sweep_loft_and_planar_round_trip()
    {
        Assert.Contains("\"axis\":\"r1.sketch_entity.AQ\"", JsonCodec.Serialize(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = "r1.sketch_entity.AQ", AngleDeg = 90 }));
        string sweep = JsonCodec.Serialize(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3", Guides = new List<string> { "Sketch4" } });
        Assert.Contains("\"profile\":\"Sketch2\"", sweep);
        Assert.Contains("\"guides\":[\"Sketch4\"]", sweep);
        Assert.Contains("\"profiles\":[\"Sketch2\",\"Sketch3\"]", JsonCodec.Serialize(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2", "Sketch3" } }));
        string planar = JsonCodec.Serialize(new SurfacePlanarRequest { Edges = new List<string> { "r1.edge.AQ" } });
        Assert.Contains("\"edges\":[\"r1.edge.AQ\"]", planar);
        Assert.DoesNotContain("\"sketch\"", planar);
        var back = JsonCodec.Deserialize<SurfaceRevolveRequest>("{\"sketch\":\"Sketch2\",\"axis\":\"axis1\",\"angle_deg\":90,\"reverse\":true}");
        Assert.Equal((90.0, true), (back.AngleDeg!.Value, back.Reverse!.Value));
    }
}
