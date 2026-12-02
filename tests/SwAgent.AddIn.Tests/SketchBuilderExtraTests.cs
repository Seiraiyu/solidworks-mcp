using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class SketchBuilderExtraTests : DocumentTestBase
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);
    static Point2 P(double x, double y) => new Point2(x, y);

    (FakeDocument Doc, string Face, string Edge) Part()
    {
        var doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        doc.MassProperties = new ModelMassResult();
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Name = "top", Geometry = GeometryType.Plane, Normal = new Vector3(0, 0, 1) });
        doc.Curves[face] = new List<ModelCurve>
        {
            ModelCurve.Line(Q(0, 0, 10), Q(40, 0, 10)), ModelCurve.Line(Q(40, 0, 10), Q(40, 20, 10)),
            ModelCurve.Line(Q(40, 20, 10), Q(0, 20, 10)), ModelCurve.Line(Q(0, 20, 10), Q(0, 0, 10)),
        };
        var edge = doc.Add(ReferenceKind.Edge, new EntityInfo { Name = "Edge1", Geometry = GeometryType.Line });
        doc.Curves[edge] = new List<ModelCurve> { ModelCurve.Line(Q(0, 0, 0), Q(30, 0, 40)) };
        return (doc, Services.References.Describe(doc, face).Reference!, Services.References.Describe(doc, edge).Reference!);
    }

    BuiltSketch Draw(FakeDocument doc, SketchGeometry g, bool threeD = false)
    {
        var draft = SketchDraft.Check(g, "", threeD);
        var external = Sketches.ResolveExternal(Services.References, doc, draft);
        var editor = threeD ? doc.NewSketch3d() : doc.NewSketch(doc.StandardPlane(0)!);
        var built = new BuiltSketch();
        SketchBuilder.Draw(editor, draft, t => external[t.Field], built);
        editor.Close();
        return built;
    }

    [Fact]
    public void Draws_3d_lines_splines_and_points_and_relates_their_ends()
    {
        var (doc, _, _) = Part();
        var built = Draw(doc, new SketchGeometry
        {
            Lines3 = new List<Sketch3dLine> { new Sketch3dLine { Id = "x", Start = Q(0, 0, 0), End = Q(100, 0, 0) }, new Sketch3dLine { Id = "z", Start = Q(100, 0, 0), End = Q(100, 0, 40) } },
            Splines3 = new List<Sketch3dSpline> { new Sketch3dSpline { Id = "s", Points = new List<Point3> { Q(0, 0, 0), Q(5, 5, 5) } } },
            Points3 = new List<Sketch3dPoint> { new Sketch3dPoint { Id = "p", At = Q(1, 2, 3) } },
            Relations = new List<SketchRelationItem>
            {
                new SketchRelationItem { Type = SketchRelationType.AlongX, Entities = new List<string> { "x" } },
                new SketchRelationItem { Type = SketchRelationType.Coincident, Entities = new List<string> { "x.end", "z.start" } },
            },
        }, threeD: true);
        Assert.Equal(new[] { "x", "z", "s", "p" }, built.Order);
        var sketch = doc.Sketches.Single();
        Assert.Equal(3, sketch.Segments.Count);
        Assert.Equal(SketchRelationType.AlongX, sketch.Relations[0].Type);
        Assert.Equal("Line1.end", ((FakeEntity)sketch.Relations[1].Entities[0]).Info.Name);
    }

    [Fact]
    public void A_convert_makes_one_segment_per_curve_named_by_number()
    {
        var (doc, face, _) = Part();
        var built = Draw(doc, new SketchGeometry
        {
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { face } } },
            Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.Fix, Entities = new List<string> { "c.2" } } },
        });
        Assert.Equal(4, built.Drawn["c"].Count);
        Assert.Equal(4, built.Derived["c"].Count);
        Assert.Equal(4, built.DerivedCounts().Lines);
        Assert.Same(built.Drawn["c"][1], doc.Sketches.Single().Relations.Single().Entities[0]);
    }

    [Fact]
    public void An_offset_takes_what_was_drawn_before_it_and_references()
    {
        var (doc, _, edge) = Part();
        var built = Draw(doc, new SketchGeometry
        {
            Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "outline", Corner1 = P(0, 0), Corner2 = P(40, 20) } },
            Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "outline", edge }, DistanceMm = 5 } },
        });
        Assert.Equal(5, built.Drawn["o"].Count);
        Assert.Equal(new[] { "outline", "o" }, built.Order);
        Assert.Equal(9, doc.Sketches.Single().Segments.Count);
    }

    [Fact]
    public void Naming_a_convert_that_made_several_segments_by_its_id_alone_is_refused_with_their_count()
    {
        var (doc, face, _) = Part();
        var e = Assert.Throws<SwAgentException>(() => Draw(doc, new SketchGeometry
        {
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { face } } },
            Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.Fix, Entities = new List<string> { "c" } } },
        }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/relations/0/entities/0", e.Error.Details!["field"]);
        Assert.Contains("c.1 to c.4", e.Message);
        e = Assert.Throws<SwAgentException>(() => Draw(doc, new SketchGeometry
        {
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { face } } },
            Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.Fix, Entities = new List<string> { "c.5" } } },
        }));
        Assert.Contains("made 4 segments", e.Message);
    }

    [Fact]
    public void A_convert_that_makes_nothing_names_its_field()
    {
        var (doc, face, _) = Part();
        doc.ConvertMakesNothing = true;
        var e = Assert.Throws<SwAgentException>(() => Draw(doc, new SketchGeometry { Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { face } } } }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Equal("/converts/0", e.Error.Details!["field"]);
    }
}
