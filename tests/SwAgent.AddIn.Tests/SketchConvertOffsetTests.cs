using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class SketchConvertOffsetTests : DocumentTestBase
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);
    static Point2 P(double x, double y) => new Point2(x, y);

    FakeDocument _doc = null!;
    string _top = "", _edge = "";

    /// <summary>A part with a 40 x 20 face at z 10 (its outer loop counterclockwise from the origin) and an edge from the origin to (30, 0, 40).</summary>
    FakeDocument Part()
    {
        _doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        _doc.MassProperties = new ModelMassResult();
        var face = _doc.Add(ReferenceKind.Face, new EntityInfo { Name = "top", Geometry = GeometryType.Plane, Normal = new Vector3(0, 0, 1) });
        _doc.Curves[face] = new List<ModelCurve>
        {
            ModelCurve.Line(Q(0, 0, 10), Q(40, 0, 10)), ModelCurve.Line(Q(40, 0, 10), Q(40, 20, 10)),
            ModelCurve.Line(Q(40, 20, 10), Q(0, 20, 10)), ModelCurve.Line(Q(0, 20, 10), Q(0, 0, 10)),
        };
        var edge = _doc.Add(ReferenceKind.Edge, new EntityInfo { Name = "Edge1", Geometry = GeometryType.Line });
        _doc.Curves[edge] = new List<ModelCurve> { ModelCurve.Line(Q(0, 0, 0), Q(30, 0, 40)) };
        _top = Services.References.Describe(_doc, face).Reference!;
        _edge = Services.References.Describe(_doc, edge).Reference!;
        return _doc;
    }

    SketchCreateResult Create(SketchCreateRequest request) => Run(new SketchCreateOperation(Services), request);

    SketchCreateRequest Convert(params string[] entities) => new SketchCreateRequest
    {
        On = "front",
        Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = entities.ToList() } },
    };

    [Fact]
    public void A_faces_loop_converted_onto_a_parallel_plane_is_120_mm()
    {
        Part();
        var result = Create(Convert(_top));
        Assert.Equal(4, result.Ids.Single(i => i.Id == "c").References.Count);
        Assert.Contains(result.Checks!, c => c.StartsWith("c: 4 segments, 120 mm"));
        Assert.Equal(4, _doc.Sketches.Single().Segments.Count);
    }

    [Fact]
    public void An_edge_converted_onto_the_plane_is_as_long_as_its_shadow()
    {
        Part();
        var result = Create(Convert(_edge));
        Assert.Contains(result.Checks!, c => c.StartsWith("c: 1 segments, 30 mm"));
    }

    [Fact]
    public void A_convert_of_the_wrong_length_is_rolled_back()
    {
        Part();
        _doc.ConvertLengthError = 0.001;
        var e = Fails(() => Create(Convert(_top)));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("convert_length", e.Error.Details!["check"]);
        Assert.Equal("/converts/0", e.Error.Details!["field"]);
        Assert.Empty(_doc.Sketches);
    }

    [Fact]
    public void A_convert_that_makes_nothing_is_operation_failed_and_rolled_back()
    {
        Part();
        _doc.ConvertMakesNothing = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Create(Convert(_top))).Code);
        Assert.Empty(_doc.Sketches);
    }

    [Fact]
    public void An_offset_of_the_converted_loop_lies_5_mm_out_and_can_be_related()
    {
        Part();
        var request = Convert(_top);
        request.Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "c" }, DistanceMm = 5 } };
        request.Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.Parallel, Entities = new List<string> { "o.1", "c.1" } } };
        var result = Create(request);
        Assert.Equal(4, result.Ids.Single(i => i.Id == "o").References.Count);
        Assert.Contains(result.Checks!, c => c.StartsWith("o: 4 segments, each middle 5 mm"));
        Assert.Equal(8, _doc.Sketches.Single().Segments.Count);
    }

    [Fact]
    public void An_offset_that_lands_off_its_distance_is_rolled_back()
    {
        Part();
        _doc.OffsetError = 0.1;
        var e = Fails(() => Create(new SketchCreateRequest
        {
            On = "front",
            Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = P(0, 0), Corner2 = P(40, 20) } },
            Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "r" }, DistanceMm = 5 } },
        }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("offset_distance", e.Error.Details!["check"]);
        Assert.Empty(_doc.Sketches);
    }

    [Fact]
    public void Modify_offsets_the_sketchs_own_entities_and_refuses_to_convert_them()
    {
        Part();
        var plate = Create(new SketchCreateRequest { On = "front", Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = P(0, 0), Corner2 = P(40, 20) } } });
        string bottom = plate.Ids.Single().References[0];
        var modify = new SketchModifyOperation(Services);
        var result = Run(modify, new SketchModifyRequest { Sketch = "Sketch1", Add = new SketchGeometry { Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { bottom }, DistanceMm = 2, Chain = false } } } });
        Assert.Contains(result.Checks!, c => c.StartsWith("o: 1 segments"));
        Assert.Equal("5 segments, 0 dimensions", result.Change.Changed.Single().After);
        var e = Fails(() => Run(modify, new SketchModifyRequest { Sketch = "Sketch1", Add = new SketchGeometry { Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { bottom } } } } }));
        Assert.Equal("/add/converts/0/entities/0", e.Error.Details!["field"]);
    }

    [Fact]
    public void A_3d_sketch_converts_without_projecting()
    {
        Part();
        var result = Run(new SketchCreate3dOperation(Services), new SketchCreate3dRequest { Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { _edge } } } });
        Assert.Contains(result.Checks!, c => c.StartsWith("c: 1 segments, 50 mm"));
    }
}
