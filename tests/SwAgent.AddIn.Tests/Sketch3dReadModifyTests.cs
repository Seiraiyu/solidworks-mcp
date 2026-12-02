using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class Sketch3dReadModifyTests : DocumentTestBase
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    FakeDocument Part()
    {
        var doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        doc.MassProperties = new ModelMassResult();
        return doc;
    }

    SketchReadResult Read(string sketch) => Run(new SketchReadOperation(Services), new SketchReadRequest { Sketch = sketch });

    SketchCreateResult Modify(SketchModifyRequest request) => Run(new SketchModifyOperation(Services), request);

    [Fact]
    public void A_3d_sketch_reads_in_the_parts_coordinates_only()
    {
        Part();
        Run(new SketchCreate3dOperation(Services), SketchCreate3dTests.Corner());
        var read = Read("3DSketch1");
        Assert.True(read.Sketch.ThreeD);
        var z = read.Segments.Single(s => s.End3!.Z == 40);
        Assert.Null(z.Start);
        Assert.Null(z.End);
        Assert.Equal(40, z.LengthMm, 12);
        var p = read.Points.Single();
        Assert.Null(p.At);
        Assert.Equal(Q(100, 60, 40).X, p.At3!.X);
    }

    [Fact]
    public void A_2d_sketch_reads_without_three_d()
    {
        Part();
        Run(new SketchCreateOperation(Services), new SketchCreateRequest { On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = new Point2(0, 0), RadiusMm = 1 } } });
        var read = Read("Sketch1");
        Assert.Null(read.Sketch.ThreeD);
        Assert.Null(read.Segments.Single().Center3);
        Assert.NotNull(read.Segments.Single().Center);
    }

    [Fact]
    public void Modify_adds_3d_lines_to_a_3d_sketch()
    {
        var doc = Part();
        Run(new SketchCreate3dOperation(Services), SketchCreate3dTests.Corner());
        var result = Modify(new SketchModifyRequest
        {
            Sketch = "3DSketch1",
            Add = new SketchGeometry
            {
                Lines3 = new List<Sketch3dLine> { new Sketch3dLine { Id = "d", Start = Q(100, 0, 0), End = Q(100, 60, 0) } },
                Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.AlongY, Entities = new List<string> { "d" } } },
            },
        });
        Assert.Equal("d", result.Ids.Single().Id);
        Assert.Equal(4, doc.Sketches.Single().Segments.Count);
        Assert.True(result.Sketch.ThreeD);
    }

    [Fact]
    public void Modify_refuses_the_other_kinds_shapes()
    {
        var doc = Part();
        Run(new SketchCreate3dOperation(Services), SketchCreate3dTests.Corner());
        Run(new SketchCreateOperation(Services), new SketchCreateRequest { On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = new Point2(0, 0), RadiusMm = 1 } } });
        var flat = new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = new Point2(0, 0), End = new Point2(1, 0) } } };
        Assert.Equal("/add/lines", Fails(() => Modify(new SketchModifyRequest { Sketch = "3DSketch1", Add = flat })).Error.Details!["field"]);
        var space = new SketchGeometry { Lines3 = new List<Sketch3dLine> { new Sketch3dLine { Id = "l", Start = Q(0, 0, 0), End = Q(1, 0, 0) } } };
        Assert.Equal("/add/lines3", Fails(() => Modify(new SketchModifyRequest { Sketch = "Sketch1", Add = space })).Error.Details!["field"]);
        Assert.Equal(3, doc.Sketches.Single(s => s.ThreeD).Segments.Count);
    }
}
