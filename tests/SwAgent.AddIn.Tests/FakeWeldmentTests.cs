using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeWeldmentTests : WeldmentTestBase
{
    StructuralMemberSpec Spec(FakeDocument doc, IEnumerable<string> segments)
    {
        var spec = new StructuralMemberSpec { ProfilePath = "square tube.sldlfp", Configuration = "40 x 40 x 4" };
        spec.Groups.Add(segments.Select(s => Entity(doc, s, ReferenceKind.SketchEntity)).ToList());
        return spec;
    }

    [Fact]
    public void A_member_is_a_body_per_segment_of_area_times_length_and_makes_the_part_a_weldment()
    {
        var doc = Frame(out var segments);
        var member = (FakeEntity)doc.StructuralMember(Spec(doc, segments))!;
        Assert.True(doc.IsWeldment());
        Assert.Equal(new[] { "Weldment", "Structural Member1" }, doc.Features().Select(f => f.Name).Where(n => n == "Weldment" || n.StartsWith("Structural")));
        var bodies = doc.ListBodies();
        Assert.Equal(4, bodies.Count);
        Assert.Equal(534.796 * 400, bodies[0].VolumeMm3, 6);
        Assert.Equal(new[] { "Cut-List-Item1", "Cut-List-Item2" }, doc.CutList(true).Select(i => i.Name));
        Assert.Equal(2, doc.CutList(true)[0].Bodies.Count);
        var edges = doc.TopologyOf(bodies[0].Body, TopologyKind.Edge).SelectMany(doc.CurvesOf).ToList();
        Assert.Equal((400.0, 400.0), MemberLength.AlongEdges(new Vector3(1, 0, 0), edges)!.Value);
        Assert.Equal("40 x 40 x 4", doc.ReadWeldment(member)!.Texts["configuration"]);
        doc.Delete(member, children: false, absorbed: false);
        Assert.Empty(doc.ListBodies());
        doc.Delete(doc.FeatureByName("Weldment")!, children: false, absorbed: false);
        Assert.False(doc.IsWeldment());
    }

    [Fact]
    public void A_trim_to_a_plane_ends_the_member_on_it()
    {
        var doc = Frame(out var segments);
        doc.StructuralMember(Spec(doc, segments.Take(1)));
        var body = doc.ListBodies().Single();
        var plane = doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "cut", Geometry = GeometryType.Plane, Origin = new Point3(300, 0, 0), Normal = new Vector3(1, 0, 0) });
        doc.WeldmentTrim(new List<object> { body.Body }, new List<object> { plane }, new WeldmentTrimSpec { Type = MemberTrim.EndTrim });
        var trimmed = doc.ListBodies().Single();
        Assert.Equal(534.796 * 300, trimmed.VolumeMm3, 6);
        var end = doc.TopologyOf(trimmed.Body, TopologyKind.Edge).SelectMany(doc.CurvesOf).Single(c => c.Start.X == 300 && c.End.X == 300);
        Assert.Equal(300, end.Start.X, 9);
    }

    [Fact]
    public void An_end_cap_is_its_faces_outline_times_its_thickness()
    {
        var doc = Frame(out _);
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, Normal = new Vector3(1, 0, 0) });
        doc.Curves[face] = FakeDocument.Square(0, -20, 40).ToList();
        doc.EndCap(new List<object> { face }, new EndCapSpec { ThicknessMm = 5 });
        Assert.Equal(8000, doc.ListBodies().Single().VolumeMm3, 6);
    }

    [Fact]
    public void Cut_list_properties_are_written_and_deleted_per_item()
    {
        var doc = Frame(out var segments);
        doc.StructuralMember(Spec(doc, segments));
        Assert.Null(doc.WriteCutListItemProperty("Cut-List-Item1", "PartNo", CustomPropertyType.Text, "FR-001"));
        Assert.Equal("FR-001", doc.CutListItemProperties("Cut-List-Item1").Single(p => p.Name == "PartNo").Resolved);
        Assert.DoesNotContain(doc.CutListItemProperties("Cut-List-Item2"), p => p.Name == "PartNo");
        Assert.Null(doc.DeleteCutListItemProperty("Cut-List-Item1", "PartNo"));
        Assert.Equal("swCustomInfoDeleteResult_NotPresent", doc.DeleteCutListItemProperty("Cut-List-Item1", "PartNo"));
    }

    [Fact]
    public void The_application_reads_the_profile_preference_and_library_configurations()
    {
        string lib = Library();
        Assert.Equal(new[] { lib }, Sw.WeldmentProfileFolders());
        Assert.Equal(new[] { "1 sch 40" }, Sw.LibraryConfigurations(System.IO.Path.Combine(lib, "ansi", "pipe.sldlfp")));
        Assert.Empty(Sw.LibraryConfigurations("nothing.sldlfp"));
    }
}
