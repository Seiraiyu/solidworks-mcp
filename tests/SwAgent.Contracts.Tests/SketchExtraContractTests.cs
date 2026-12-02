using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class SketchExtraContractTests
{
    [Fact]
    public void Sketch_create_3d_is_a_sketch_change_answering_a_sketch()
    {
        var op = OperationCatalog.Find("sketch.create_3d")!;
        Assert.Equal("sketch", op.Family);
        Assert.False(op.ReadOnly);
        Assert.Equal(typeof(SketchCreateResult), op.ResultType);
        Assert.Equal("sw_sketch_create_3d", op.ToolName);
    }

    [Fact]
    public void A_3d_sketch_request_names_its_shapes_plainly_and_its_points_in_the_part()
    {
        var request = new SketchCreate3dRequest
        {
            Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "x", Start = new Point3(0, 0, 0), End = new Point3(100, 0, 0) } },
            Points = new List<Sketch3dPoint> { new Sketch3dPoint { Id = "p", At = new Point3(1, 2, 3) } },
            Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.AlongX, Entities = new List<string> { "x" } } },
        };
        string json = JsonCodec.Serialize(request);
        Assert.Contains("\"lines\":[{\"id\":\"x\",\"start\":{\"x\":0,\"y\":0,\"z\":0}", json);
        Assert.Contains("\"type\":\"along_x\"", json);
        var geometry = request.Geometry();
        Assert.Same(request.Lines, geometry.Lines3);
        Assert.Same(request.Points, geometry.Points3);
        Assert.Null(geometry.Lines);
    }

    [Theory]
    [InlineData(SketchRelationType.AlongX, "along_x")]
    [InlineData(SketchRelationType.AlongY, "along_y")]
    [InlineData(SketchRelationType.AlongZ, "along_z")]
    [InlineData(SketchRelationType.OnPlane, "on_plane")]
    public void The_3d_relations_have_wire_names(SketchRelationType type, string wire) => Assert.Equal(wire, WireNames.ForEnum(type));

    [Fact]
    public void Geometry_takes_3d_shapes_converts_and_offsets_by_their_wire_names()
    {
        string json = JsonCodec.Serialize(new SketchGeometry
        {
            Lines3 = new List<Sketch3dLine> { new Sketch3dLine { Id = "a", End = new Point3(1, 0, 0) } },
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { "r1.face.AQ" } } },
            Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "c" }, DistanceMm = 5, BothDirections = true } },
        });
        Assert.Contains("\"lines3\":[", json);
        Assert.Contains("\"converts\":[{\"id\":\"c\",\"entities\":[\"r1.face.AQ\"]}]", json);
        Assert.Contains("\"distance_mm\":5", json);
        Assert.Contains("\"both_directions\":true", json);
        Assert.DoesNotContain("\"reverse\"", json);
        Assert.DoesNotContain("\"chain\"", json);
    }

    [Fact]
    public void Sketch_create_hands_its_converts_and_offsets_to_its_geometry()
    {
        var request = new SketchCreateRequest
        {
            On = "front",
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { "r1.edge.AQ" } } },
            Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "c" }, DistanceMm = 2 } },
        };
        Assert.Same(request.Converts, request.Geometry().Converts);
        Assert.Same(request.Offsets, request.Geometry().Offsets);
    }

    [Fact]
    public void A_3d_sketch_reads_with_three_d_and_part_coordinates_only()
    {
        var read = new SketchReadResult
        {
            Sketch = new SketchSummary { Name = "3DSketch1", ThreeD = true },
            Segments = new List<SketchSegmentInfo> { new SketchSegmentInfo { Name = "Line1", Start3 = new Point3(0, 0, 0), End3 = new Point3(0, 0, 40), LengthMm = 40 } },
            Points = new List<SketchPointInfo> { new SketchPointInfo { At3 = new Point3(0, 0, 40) } },
        };
        string json = JsonCodec.Serialize(read);
        Assert.Contains("\"three_d\":true", json);
        Assert.Contains("\"start3\":{", json);
        Assert.Contains("\"at3\":{", json);
        Assert.DoesNotContain("\"at\":", json);
        Assert.DoesNotContain("\"start\":", json);
        Assert.DoesNotContain("\"three_d\"", JsonCodec.Serialize(new SketchSummary { Name = "Sketch1" }));
    }

    [Fact]
    public void A_sketch_result_lists_its_checks_only_when_it_has_some()
    {
        Assert.DoesNotContain("\"checks\"", JsonCodec.Serialize(new SketchCreateResult()));
        Assert.Contains("\"checks\":[\"c: 4 segments\"]", JsonCodec.Serialize(new SketchCreateResult { Checks = new List<string> { "c: 4 segments" } }));
    }
}
