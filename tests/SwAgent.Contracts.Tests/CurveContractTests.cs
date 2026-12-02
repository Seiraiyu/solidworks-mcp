using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class CurveContractTests
{
    [Fact]
    public void The_curve_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), OperationFamilies.DefaultDeadline("curve"));
    }

    [Theory]
    [InlineData("curve.helix", "sw_curve_helix")]
    [InlineData("curve.through_points", "sw_curve_through_points")]
    [InlineData("curve.projected", "sw_curve_projected")]
    [InlineData("curve.composite", "sw_curve_composite")]
    [InlineData("curve.split_line", "sw_curve_split_line")]
    public void Each_curve_is_a_change_answering_a_feature(string name, string tool)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("curve", op.Family);
        Assert.False(op.ReadOnly);
        Assert.Equal(typeof(FeatureResult), op.ResultType);
        Assert.Equal(tool, op.ToolName);
    }

    [Fact]
    public void The_cosmetic_thread_is_a_feature()
    {
        var op = OperationCatalog.Find("feature.cosmetic_thread")!;
        Assert.Equal("feature", op.Family);
        Assert.Equal(typeof(FeatureResult), op.ResultType);
        Assert.Equal("sw_feature_cosmetic_thread", op.ToolName);
    }

    [Theory]
    [InlineData(HelixMode.PitchAndRevolutions, "pitch_and_revolutions")]
    [InlineData(HelixMode.HeightAndRevolutions, "height_and_revolutions")]
    [InlineData(HelixMode.HeightAndPitch, "height_and_pitch")]
    [InlineData(HelixMode.Spiral, "spiral")]
    public void Helix_modes_have_wire_names(HelixMode mode, string wire) => Assert.Equal(wire, WireNames.ForEnum(mode));

    [Theory]
    [InlineData(ThreadEnd.Blind, "blind")]
    [InlineData(ThreadEnd.Through, "through")]
    [InlineData(ThreadEnd.UpToNext, "up_to_next")]
    public void Thread_ends_have_wire_names(ThreadEnd end, string wire) => Assert.Equal(wire, WireNames.ForEnum(end));

    [Fact]
    public void A_helix_names_its_numbers_in_mm_and_degrees()
    {
        string json = JsonCodec.Serialize(new CurveHelixRequest { Sketch = "Sketch2", Mode = HelixMode.Spiral, PitchMm = 2, Revolutions = 3, StartAngleDeg = 90 });
        Assert.Contains("\"sketch\":\"Sketch2\"", json);
        Assert.Contains("\"mode\":\"spiral\"", json);
        Assert.Contains("\"pitch_mm\":2", json);
        Assert.Contains("\"revolutions\":3", json);
        Assert.Contains("\"start_angle_deg\":90", json);
        Assert.DoesNotContain("\"height_mm\"", json);
        Assert.DoesNotContain("\"taper_deg\"", json);
    }

    [Fact]
    public void Curves_through_points_projected_composite_and_split_lines_round_trip()
    {
        var points = new CurveThroughPointsRequest { Points = new List<Point3> { new Point3(0, 0, 0), new Point3(10, 5, 0) }, Closed = true };
        Assert.Contains("\"points\":[{\"x\":0,\"y\":0,\"z\":0},{\"x\":10,\"y\":5,\"z\":0}]", JsonCodec.Serialize(points));
        Assert.Contains("\"closed\":true", JsonCodec.Serialize(points));
        string projected = JsonCodec.Serialize(new CurveProjectedRequest { Sketch = "Sketch2", OntoFaces = new List<string> { "r1.face.AQ" } });
        Assert.Contains("\"onto_faces\":[\"r1.face.AQ\"]", projected);
        Assert.DoesNotContain("\"onto_sketch\"", projected);
        Assert.Contains("\"entities\":[\"r1.edge.AQ\",\"Helix/Spiral1\"]", JsonCodec.Serialize(new CurveCompositeRequest { Entities = new List<string> { "r1.edge.AQ", "Helix/Spiral1" } }));
        string split = JsonCodec.Serialize(new CurveSplitLineRequest { Sketch = "Sketch3", Faces = new List<string> { "r1.face.AQ" }, BothDirections = true });
        Assert.Contains("\"both_directions\":true", split);
        var back = JsonCodec.Deserialize<CurveSplitLineRequest>(split)!;
        Assert.Equal("Sketch3", back.Sketch);
    }

    [Fact]
    public void A_cosmetic_thread_names_its_standard_size_and_end()
    {
        string json = JsonCodec.Serialize(new FeatureCosmeticThreadRequest { Edge = "r1.edge.AQ", Standard = HoleStandard.AnsiMetric, Size = "M8x1.25", End = ThreadEnd.Blind, DepthMm = 8 });
        Assert.Contains("\"standard\":\"ansi_metric\"", json);
        Assert.Contains("\"size\":\"M8x1.25\"", json);
        Assert.Contains("\"end\":\"blind\"", json);
        Assert.Contains("\"depth_mm\":8", json);
        Assert.DoesNotContain("diameter_mm", json);
        Assert.Contains("\"major_diameter_mm\":9", JsonCodec.Serialize(new FeatureCosmeticThreadRequest { Edge = "e", MajorDiameterMm = 9 }));
    }
}
