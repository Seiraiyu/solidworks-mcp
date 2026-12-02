using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class SketchDraft3dTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);
    static Point2 P(double x, double y) => new Point2(x, y);

    static string FieldOf(System.Action check)
    {
        var e = Assert.Throws<SwAgentException>(check);
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        return (string)e.Error.Details!["field"]!;
    }

    static SketchGeometry Corner() => new SketchGeometry
    {
        Lines3 = new List<Sketch3dLine>
        {
            new Sketch3dLine { Id = "x", Start = Q(0, 0, 0), End = Q(100, 0, 0) },
            new Sketch3dLine { Id = "z", Start = Q(0, 0, 0), End = Q(0, 0, 40) },
        },
        CenterLines3 = new List<Sketch3dCenterLine> { new Sketch3dCenterLine { Id = "c", Start = Q(0, 0, 0), End = Q(0, 60, 0) } },
        Splines3 = new List<Sketch3dSpline> { new Sketch3dSpline { Id = "s", Points = new List<Point3> { Q(0, 0, 0), Q(10, 10, 10), Q(20, 0, 20) } } },
        Points3 = new List<Sketch3dPoint> { new Sketch3dPoint { Id = "p", At = Q(5, 5, 5) } },
        Relations = new List<SketchRelationItem>
        {
            new SketchRelationItem { Type = SketchRelationType.AlongX, Entities = new List<string> { "x" } },
            new SketchRelationItem { Type = SketchRelationType.AlongZ, Entities = new List<string> { "z.start", "z.end" } },
            new SketchRelationItem { Type = SketchRelationType.Coincident, Entities = new List<string> { "x.start", "origin" } },
            new SketchRelationItem { Type = SketchRelationType.OnPlane, Entities = new List<string> { "p", "r1.plane.AQ" } },
        },
        Dimensions = new List<SketchDimensionItem>
        {
            new SketchDimensionItem { Name = "length", Entities = new List<string> { "x" }, Value = 100 },
            new SketchDimensionItem { Entities = new List<string> { "x", "z" }, Value = 90, Kind = DimensionKind.Angle },
        },
    };

    [Fact]
    public void A_3d_sketch_counts_its_lines_centerlines_and_splines()
    {
        var d = SketchDraft.Check(Corner(), "", threeD: true);
        Assert.True(d.ThreeD);
        Assert.Equal(2, d.Expected.Lines);
        Assert.Equal(1, d.Expected.ConstructionLines);
        Assert.Equal(1, d.Expected.Splines);
        Assert.Equal(new[] { SketchItemKind.Line3, SketchItemKind.Line3, SketchItemKind.CenterLine3, SketchItemKind.Spline3, SketchItemKind.Point3 }, d.Entities.Select(e => e.Kind));
        Assert.Equal(4, d.Relations.Count);
        Assert.Equal(DimensionKind.Linear, d.Dimensions[0].Kind);
        Assert.True(d.Relations[1].Targets.All(t => t.IsPoint(d.KindOf)));
        Assert.True(d.Relations[3].Targets[0].IsPoint(d.KindOf));
    }

    [Fact]
    public void Sketch_create_3d_reports_its_own_field_names()
    {
        var g = Corner();
        g.Lines3![1].End = Q(0, 0, 0);
        Assert.Equal("/lines/1/end", FieldOf(() => SketchDraft.Check(g, "", threeD: true, plainNames: true)));
        Assert.Equal("/add/lines3/1/end", FieldOf(() => SketchDraft.Check(g, "/add", threeD: true)));
    }

    [Fact]
    public void A_3d_point_must_be_a_number_within_reach()
    {
        var g = Corner();
        g.Points3![0].At = Q(0, double.NaN, 0);
        Assert.Equal("/add/points3/0/at", FieldOf(() => SketchDraft.Check(g, "/add", threeD: true)));
        g.Points3![0].At = Q(0, 0, 200_000);
        Assert.Equal("/add/points3/0/at", FieldOf(() => SketchDraft.Check(g, "/add", threeD: true)));
    }

    [Fact]
    public void Shapes_and_offsets_must_suit_the_sketchs_kind()
    {
        var flat = new SketchGeometry { Arcs = new List<SketchArc> { new SketchArc { Id = "a", Center = P(0, 0), Start = P(1, 0), End = P(0, 1) } } };
        Assert.Equal("/add/arcs", FieldOf(() => SketchDraft.Check(flat, "/add", threeD: true)));
        Assert.Equal("/add/lines3", FieldOf(() => SketchDraft.Check(Corner(), "/add", threeD: false)));
        var offsets = Corner();
        offsets.Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "x" }, DistanceMm = 1 } };
        Assert.Equal("/add/offsets", FieldOf(() => SketchDraft.Check(offsets, "/add", threeD: true)));
    }

    [Fact]
    public void Relations_and_dimensions_must_hold_in_the_sketchs_space()
    {
        var g = Corner();
        g.Relations!.Add(new SketchRelationItem { Type = SketchRelationType.Horizontal, Entities = new List<string> { "x" } });
        Assert.Equal("/relations/4/type", FieldOf(() => SketchDraft.Check(g, "", threeD: true, plainNames: true)));

        var flat = new SketchGeometry
        {
            Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(0, 0), End = P(1, 0) } },
            Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.AlongX, Entities = new List<string> { "l" } } },
        };
        Assert.Equal("/relations/0/type", FieldOf(() => SketchDraft.Check(flat, "")));

        var radius = Corner();
        radius.Dimensions!.Add(new SketchDimensionItem { Entities = new List<string> { "x" }, Value = 5, Kind = DimensionKind.Horizontal });
        Assert.Equal("/dimensions/2/kind", FieldOf(() => SketchDraft.Check(radius, "", threeD: true, plainNames: true)));
    }

    [Fact]
    public void On_plane_takes_an_entity_then_a_plane_or_face_reference()
    {
        var g = Corner();
        g.Relations![3].Entities = new List<string> { "p", "x" };
        Assert.Equal("/relations/3/entities/1", FieldOf(() => SketchDraft.Check(g, "", threeD: true)));
        g.Relations![3].Entities = new List<string> { "r1.face.AQ", "r1.plane.AQ" };
        Assert.Equal("/relations/3/entities/0", FieldOf(() => SketchDraft.Check(g, "", threeD: true)));
        g.Relations![3].Entities = new List<string> { "x", "r1.face.AQ" };
        Assert.Single(SketchDraft.Check(g, "", threeD: true).Relations, r => r.Type == SketchRelationType.OnPlane);
        var plane = Corner();
        plane.Relations![0].Entities = new List<string> { "r1.plane.AQ" };
        Assert.Equal("/relations/0/entities/0", FieldOf(() => SketchDraft.Check(plane, "", threeD: true)));
    }

    static SketchGeometry Converted() => new SketchGeometry
    {
        Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "outline", Corner1 = P(0, 0), Corner2 = P(40, 20) } },
        Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { "r1.face.AQ", "r1.edge.AQ", "r1.sketch_entity.AQ" } } },
        Offsets = new List<SketchOffset>
        {
            new SketchOffset { Id = "o", Entities = new List<string> { "outline", "c" }, DistanceMm = 5 },
            new SketchOffset { Id = "o2", Entities = new List<string> { "o", "r1.edge.AQ" }, DistanceMm = 1, Reverse = true },
        },
        Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.Parallel, Entities = new List<string> { "c.2", "o.12" } } },
        Dimensions = new List<SketchDimensionItem> { new SketchDimensionItem { Entities = new List<string> { "o2.1", "outline.bottom" }, Value = 6 } },
    };

    [Fact]
    public void Converts_and_offsets_come_after_the_shapes_with_their_sources()
    {
        var d = SketchDraft.Check(Converted(), "");
        Assert.Equal(new[] { "outline", "c", "o", "o2" }, d.Entities.Select(e => e.Id));
        var c = d.Entities[1];
        Assert.Equal(SketchItemKind.Convert, c.Kind);
        Assert.True(c.Sources.All(s => s.IsReference));
        var o = d.Entities[2];
        Assert.Equal(new[] { "outline", "c" }, o.Sources.Select(s => s.Id));
        Assert.Equal("/offsets/0/entities/1", o.Sources[1].Field);
        Assert.Equal("12", d.Relations[0].Targets[1].Part);
        Assert.Equal(4, d.Expected.Lines);
    }

    [Fact]
    public void A_convert_takes_references_to_edges_faces_and_sketch_entities_only()
    {
        var g = Converted();
        g.Converts![0].Entities = new List<string> { "outline" };
        Assert.Equal("/converts/0/entities/0", FieldOf(() => SketchDraft.Check(g, "")));
        g.Converts![0].Entities = new List<string> { "r1.plane.AQ" };
        Assert.Equal("/converts/0/entities/0", FieldOf(() => SketchDraft.Check(g, "")));
        g.Converts![0].Entities = new List<string>();
        Assert.Equal("/converts/0/entities", FieldOf(() => SketchDraft.Check(g, "")));
    }

    [Fact]
    public void An_offset_takes_ids_drawn_before_it_and_a_positive_distance()
    {
        var g = Converted();
        g.Offsets![0].Entities = new List<string> { "o2" };
        Assert.Equal("/offsets/0/entities/0", FieldOf(() => SketchDraft.Check(g, "")));
        g = Converted();
        g.Offsets![0].Entities = new List<string> { "o" };
        Assert.Equal("/offsets/0/entities/0", FieldOf(() => SketchDraft.Check(g, "")));
        g = Converted();
        g.Points = new List<SketchPointItem> { new SketchPointItem { Id = "pt", At = P(1, 1) } };
        g.Offsets![0].Entities = new List<string> { "pt" };
        Assert.Equal("/offsets/0/entities/0", FieldOf(() => SketchDraft.Check(g, "")));
        g = Converted();
        g.Offsets![0].DistanceMm = 0;
        Assert.Equal("/offsets/0/distance_mm", FieldOf(() => SketchDraft.Check(g, "")));
    }

    [Theory]
    [InlineData("c.0")]
    [InlineData("c.start")]
    [InlineData("c.1000")]
    public void A_converts_segments_are_named_by_number_from_1(string target)
    {
        var g = Converted();
        g.Relations![0].Entities = new List<string> { target, "o.1" };
        Assert.Equal("/relations/0/entities/0", FieldOf(() => SketchDraft.Check(g, "")));
    }
}
