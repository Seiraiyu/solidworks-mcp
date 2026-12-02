using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class SketchCreate3dTests : DocumentTestBase
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    FakeDocument Part()
    {
        var doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        doc.MassProperties = new ModelMassResult();
        return doc;
    }

    /// <summary>Three edges of a 100 x 60 x 40 box from the origin, along x, y and z, dimensioned.</summary>
    internal static SketchCreate3dRequest Corner() => new SketchCreate3dRequest
    {
        Lines = new List<Sketch3dLine>
        {
            new Sketch3dLine { Id = "x", Start = Q(0, 0, 0), End = Q(100, 0, 0) },
            new Sketch3dLine { Id = "y", Start = Q(0, 0, 0), End = Q(0, 60, 0) },
            new Sketch3dLine { Id = "z", Start = Q(0, 0, 0), End = Q(0, 0, 40) },
        },
        Points = new List<Sketch3dPoint> { new Sketch3dPoint { Id = "p", At = Q(100, 60, 40) } },
        Relations = new List<SketchRelationItem>
        {
            new SketchRelationItem { Type = SketchRelationType.AlongX, Entities = new List<string> { "x" } },
            new SketchRelationItem { Type = SketchRelationType.AlongY, Entities = new List<string> { "y" } },
            new SketchRelationItem { Type = SketchRelationType.AlongZ, Entities = new List<string> { "z" } },
            new SketchRelationItem { Type = SketchRelationType.Coincident, Entities = new List<string> { "x.start", "origin" } },
        },
        Dimensions = new List<SketchDimensionItem>
        {
            new SketchDimensionItem { Name = "length", Entities = new List<string> { "x" }, Value = 100 },
            new SketchDimensionItem { Name = "width", Entities = new List<string> { "y" }, Value = 60 },
            new SketchDimensionItem { Name = "height", Entities = new List<string> { "z" }, Value = 40 },
        },
    };

    SketchCreateResult Create(SketchCreate3dRequest request) => Run(new SketchCreate3dOperation(Services), request);

    [Fact]
    public void Draws_a_3d_sketch_in_one_call_and_closes_it()
    {
        var doc = Part();
        var result = Create(Corner());
        var sketch = doc.Sketches.Single();
        Assert.True(sketch.ThreeD);
        Assert.True(doc.Editors.Single().Closed);
        Assert.Equal("3DSketch1", result.Sketch.Name);
        Assert.True(result.Sketch.ThreeD);
        Assert.StartsWith("r1.sketch.", result.Sketch.Reference);
        Assert.Equal("3DSketch1", result.Change.Created.Single().Name);
        Assert.Equal(new[] { "x", "y", "z", "p" }, result.Ids.Select(i => i.Id));
        Assert.Equal(new[] { "length@3DSketch1", "width@3DSketch1", "height@3DSketch1" }, result.Dimensions.Select(d => d.Name));
        Assert.Equal(new[] { SketchRelationType.AlongX, SketchRelationType.AlongY, SketchRelationType.AlongZ, SketchRelationType.Coincident }, sketch.Relations.Select(r => r.Type));
        Assert.Null(result.Checks);
    }

    [Fact]
    public void A_name_is_given_to_the_sketch_and_must_be_free()
    {
        var doc = Part();
        var request = Corner();
        request.Name = "frame";
        Assert.Equal("frame", Create(request).Sketch.Name);
        Assert.Equal("name", Fails(() => Create(request)).Error.Details!["field"]);
    }

    [Fact]
    public void A_point_the_solver_moved_is_a_failed_check_and_nothing_is_left()
    {
        var doc = Part();
        doc.Sketch3dMisplaces = 0.01;
        var e = Fails(() => Create(Corner()));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("placed", e.Error.Details!["check"]);
        Assert.Equal("/lines/0", e.Error.Details!["field"]);
        Assert.Empty(doc.Sketches);
    }

    [Fact]
    public void An_over_defined_3d_sketch_is_rolled_back()
    {
        var doc = Part();
        doc.SketchOverDefines = true;
        Assert.Equal(ErrorCode.VerificationFailed, Fails(() => Create(Corner())).Code);
        Assert.Empty(doc.Sketches);
    }

    [Fact]
    public void Relations_and_dimensions_that_need_a_plane_are_refused_before_anything_is_drawn()
    {
        var doc = Part();
        var request = Corner();
        request.Relations!.Add(new SketchRelationItem { Type = SketchRelationType.Horizontal, Entities = new List<string> { "x" } });
        Assert.Equal("/relations/4/type", Fails(() => Create(request)).Error.Details!["field"]);
        request = Corner();
        request.Dimensions![0].Kind = DimensionKind.Vertical;
        Assert.Equal("/dimensions/0/kind", Fails(() => Create(request)).Error.Details!["field"]);
        Assert.Empty(doc.Sketches);
    }
}
