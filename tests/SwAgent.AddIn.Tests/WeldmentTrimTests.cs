using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentTrimTests : WeldmentTestBase
{
    /// <summary>The frame's bottom line (0, 0) to (400, 0) as one member, and a plane at x 300; the member's name.</summary>
    string Straight(FakeDocument doc, List<string> segments)
    {
        Member(Tube(segments.Take(1)));
        PlaneAt(doc, "cut", 300);
        return doc.ListBodies().Single().Name;
    }

    [Fact]
    public void A_member_trimmed_to_a_plane_ends_on_it()
    {
        var doc = Frame(out var segments);
        string member = Straight(doc, segments);
        var made = Trim(new WeldmentTrimExtendRequest { Members = new List<string> { member }, Boundary = new List<string> { "cut" } });
        Assert.Equal("Trim/Extend1", made.Feature.Name);
        var body = made.Bodies.Single();
        Assert.Equal(534.796 * 300, body.VolumeMm3, 6);
        Assert.Contains($"{member} changed and an edge of it lies on cut, to 1e-6 mm", made.Checks);
        var call = doc.WeldmentTrims.Single();
        Assert.Equal((MemberTrim.EndTrim, 0.0), (call.Spec.Type, call.Spec.GapMm));
    }

    [Fact]
    public void An_end_off_the_boundary_is_rolled_back()
    {
        var doc = Frame(out var segments);
        string member = Straight(doc, segments);
        doc.TrimMissMm = 0.01;
        var e = Fails(() => Trim(new WeldmentTrimExtendRequest { Members = new List<string> { member }, Boundary = new List<string> { "cut" } }));
        Assert.Equal((ErrorCode.VerificationFailed, "end"), (e.Code, Check(e)));
        Assert.Equal(534.796 * 400, doc.ListBodies().Single().VolumeMm3, 6);
    }

    [Fact]
    public void An_end_trim_that_changes_another_body_is_rolled_back()
    {
        var doc = Frame(out var segments);
        Member(Tube(segments.Take(2)));
        PlaneAt(doc, "cut", 300);
        doc.TrimTakesOther = true;
        string first = doc.ListBodies()[0].Name;
        var e = Fails(() => Trim(new WeldmentTrimExtendRequest { Members = new List<string> { first }, Boundary = new List<string> { "cut" } }));
        Assert.Equal((ErrorCode.VerificationFailed, "others"), (e.Code, Check(e)));
    }

    [Fact]
    public void A_gap_leaves_the_end_that_far_from_the_boundary()
    {
        var doc = Frame(out var segments);
        string member = Straight(doc, segments);
        var made = Trim(new WeldmentTrimExtendRequest { Members = new List<string> { member }, Boundary = new List<string> { "cut" }, GapMm = 1 });
        Assert.Equal(534.796 * 299, made.Bodies.Single().VolumeMm3, 6);
        Assert.Contains($"{member} changed and an edge of it lies 1 mm from cut, to 1e-6 mm", made.Checks);
    }

    [Theory]
    [InlineData("none", "members")]
    [InlineData("no_boundary", "boundary")]
    [InlineData("self", "/boundary/0")]
    [InlineData("gap", "gap_mm")]
    public void Wrong_trims_are_refused(string what, string field)
    {
        var doc = Frame(out var segments);
        string member = Straight(doc, segments);
        var request = new WeldmentTrimExtendRequest { Members = new List<string> { member }, Boundary = new List<string> { "cut" } };
        switch (what)
        {
            case "none": request.Members.Clear(); break;
            case "no_boundary": request.Boundary.Clear(); break;
            case "self": request.Boundary[0] = member; break;
            case "gap": request.GapMm = -1; break;
        }
        var e = Fails(() => Trim(request));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        Assert.Empty(doc.WeldmentTrims);
    }
}
