using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentMemberTests : WeldmentTestBase
{
    [Fact]
    public void A_mitred_frame_is_four_members_of_area_times_length_in_the_cut_list()
    {
        var doc = Frame(out var segments);
        var made = Member(Tube(segments, CornerTreatment.EndMiter));
        Assert.Equal("Structural Member1", made.Feature.Name);
        Assert.Equal(4, made.Bodies.Count);
        Assert.Equal(segments, made.Bodies.Select(b => b.Segment));
        Assert.Equal(534.796 * 400, made.Bodies[0].VolumeMm3, 6);
        Assert.Equal("400 mm", made.Bodies[0].Length);
        Assert.All(made.Bodies, b => Assert.StartsWith("r1.body.", b.Reference));
        Assert.Equal(new[] { "Cut-List-Item1", "Cut-List-Item2", "Cut-List-Item1", "Cut-List-Item2" }, made.Bodies.Select(b => b.CutListItem));
        Assert.Contains("Structural Member1[1] is 213918.4 mm³: 534.796 mm² × 400 mm, to 1e-4 relative", made.Checks);
        Assert.Contains("every member is in the cut list: Cut-List-Item1 (2), Cut-List-Item2 (2)", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the definition reads back"));
        Assert.Equal(new[] { "Weldment", "Structural Member1" }, made.Change.Created.Select(c => c.Name));
        Assert.Equal((0, 4), (made.Change.BodiesBefore, made.Change.BodiesAfter));
        var spec = doc.StructuralMembers.Single();
        Assert.EndsWith(System.IO.Path.Combine("iso", "square tube.sldlfp"), spec.ProfilePath);
        Assert.Equal(("40 x 40 x 4", CornerTreatment.EndMiter), (spec.Configuration, spec.Corner));
        Assert.Equal(4, spec.Groups.Single().Count);
    }

    [Fact]
    public void A_mitred_members_volume_lies_between_its_shortest_and_longest_edges()
    {
        var doc = Frame(out var segments);
        doc.MemberMiterMm = 20;
        var made = Member(Tube(segments, CornerTreatment.EndMiter));
        Assert.Equal("360 to 440 mm", made.Bodies[0].Length);
    }

    [Fact]
    public void A_round_profile_is_checked_against_its_segment_and_corner()
    {
        var doc = Frame(out var segments);
        doc.MemberRound = true;
        var made = Member(Tube(segments.Take(1)));
        Assert.Equal("400 mm", made.Bodies.Single().Length);
        Assert.Contains("Structural Member1[1] is 213918.4 mm³: 534.796 mm² × 400 mm, its centroid on its segment, to 1e-4 relative", made.Checks);
    }

    [Fact]
    public void A_part_that_is_a_weldment_already_gets_no_second_weldment_feature()
    {
        var doc = Frame(out var segments);
        doc.Weldment = true;
        var made = Member(Tube(segments.Take(2)));
        Assert.Equal(new[] { "Structural Member1" }, made.Change.Created.Select(c => c.Name));
    }

    [Fact]
    public void A_member_of_the_wrong_volume_is_rolled_back_with_the_weldment_feature()
    {
        var doc = Frame(out var segments);
        doc.MemberVolumeError = 100;
        var e = Fails(() => Member(Tube(segments)));
        Assert.Equal((ErrorCode.VerificationFailed, "member_volume"), (e.Code, Check(e)));
        Assert.Empty(doc.ListBodies());
        Assert.False(doc.IsWeldment());
        Assert.DoesNotContain(doc.Features(), f => f.Name == "Weldment" || f.Name.StartsWith("Structural"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_member_not_made_on_a_new_part_is_not_made_and_leaves_no_weldment(bool returnsWeldment)
    {
        var doc = Frame(out var segments);
        if (returnsWeldment) doc.MemberReturnsWeldment = true;
        else doc.MemberNotMade = true;
        var e = Fails(() => Member(Tube(segments)));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.StartsWith("SOLIDWORKS made no structural member", e.Message);
        Assert.False(doc.IsWeldment());
        Assert.DoesNotContain(doc.Features(), f => f.Name == "Weldment" || f.Name.StartsWith("Structural"));
        Assert.Empty(doc.ListBodies());
    }

    [Fact]
    public void More_than_one_group_is_refused_and_nothing_is_made()
    {
        var doc = Frame(out var segments);
        var request = Tube(segments.Take(2));
        request.Groups.Add(new StructuralMemberGroup { Segments = new List<string> { segments[2] } });
        var e = Fails(() => Member(request));
        Assert.Equal((ErrorCode.InvalidArgument, "groups"), (e.Code, Field(e)));
        Assert.Contains("one group", e.Message);
        Assert.Empty(doc.StructuralMembers);
        Assert.False(doc.IsWeldment());
    }

    [Fact]
    public void A_member_missing_for_a_segment_is_rolled_back()
    {
        var doc = Frame(out var segments);
        doc.MemberSkipsOne = true;
        var e = Fails(() => Member(Tube(segments)));
        Assert.Equal((ErrorCode.VerificationFailed, "members"), (e.Code, Check(e)));
    }

    [Fact]
    public void A_member_built_away_from_its_segment_is_rolled_back()
    {
        var doc = Frame(out var segments);
        doc.MemberShiftMm = 500;
        var e = Fails(() => Member(Tube(segments.Take(1))));
        Assert.Equal((ErrorCode.VerificationFailed, "segment"), (e.Code, Check(e)));
    }

    [Fact]
    public void A_member_not_in_the_cut_list_is_rolled_back()
    {
        var doc = Frame(out var segments);
        doc.CutListMissesMembers = true;
        var e = Fails(() => Member(Tube(segments)));
        Assert.Equal((ErrorCode.VerificationFailed, "cut_list"), (e.Code, Check(e)));
    }

    [Fact]
    public void A_rotation_that_did_not_take_is_rolled_back()
    {
        var doc = Frame(out var segments);
        doc.ReadBackError = 0.5;
        var request = Tube(segments);
        request.RotationDeg = 90;
        var e = Fails(() => Member(request));
        Assert.Equal((ErrorCode.VerificationFailed, "definition"), (e.Code, Check(e)));
    }

    [Fact]
    public void A_size_the_library_lacks_is_refused_with_the_nearest_and_nothing_is_made()
    {
        var doc = Frame(out var segments);
        var request = Tube(segments);
        request.Size = "40 x 40 x 5";
        var e = Fails(() => Member(request));
        Assert.Equal((ErrorCode.InvalidArgument, "size"), (e.Code, Field(e)));
        Assert.Contains("40 x 40 x 4", e.Message);
        Assert.Empty(doc.StructuralMembers);
    }

    [Theory]
    [InlineData("rotation", "rotation_deg")]
    [InlineData("twice", "/groups/0/segments/1")]
    [InlineData("empty", "groups")]
    [InlineData("arc", "/groups/0/segments/0")]
    public void Wrong_members_are_refused(string what, string field)
    {
        var doc = Frame(out var segments);
        var request = Tube(segments.Take(1));
        switch (what)
        {
            case "rotation": request.RotationDeg = 360; break;
            case "twice": request.Groups[0].Segments.Add(segments[0]); break;
            case "empty": request.Groups.Clear(); break;
            case "arc":
                var arc = Sketch(new SketchGeometry { Arcs = new List<SketchArc> { new SketchArc { Id = "r", Center = P(0, 0), Start = P(10, 0), End = P(0, 10) } } });
                request.Groups[0].Segments[0] = arc.Ids.Single().References.Single();
                break;
        }
        var e = Fails(() => Member(request));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        Assert.Empty(doc.StructuralMembers);
    }
}
