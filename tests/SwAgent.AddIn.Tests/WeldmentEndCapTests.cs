using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentEndCapTests : WeldmentTestBase
{
    [Fact]
    public void Two_caps_are_each_their_outline_times_their_thickness()
    {
        var doc = Frame(out var segments);
        Member(Tube(segments.Take(1)));
        var made = Cap(new WeldmentEndCapRequest { Faces = new List<string> { EndFace(doc, 0), EndFace(doc, 400) }, ThicknessMm = 5 });
        Assert.Equal("End cap1", made.Feature.Name);
        Assert.Equal(2, made.Bodies.Count);
        Assert.All(made.Bodies, b => Assert.Equal(8000, b.VolumeMm3, 6));
        Assert.Contains("End cap1[1] is 8000 mm³: its face's outline, 1600 mm², × 5 mm, to 1e-6 relative", made.Checks);
        Assert.Contains("the part's other 1 solid body keeps its volume and centre", made.Checks);
        var call = doc.EndCaps.Single();
        Assert.Equal((5.0, 0.0), (call.Spec.ThicknessMm, call.Spec.InsetMm));
    }

    [Fact]
    public void An_inset_cap_is_its_outline_offset_inward()
    {
        var doc = Frame(out _);
        var made = Cap(new WeldmentEndCapRequest { Faces = new List<string> { EndFace(doc, 0) }, ThicknessMm = 5, InsetMm = 2 });
        Assert.Equal(6480, made.Bodies.Single().VolumeMm3, 6);
        Assert.Contains("End cap1[1] is 6480 mm³: its face's outline inset 2 mm, 1296 mm², × 5 mm, to 1e-6 relative", made.Checks);
    }

    /// <summary>SOLIDWORKS 2027 caps a tube's rounded end square (Task 13: ISO 40 x 40 x 4, 8000 mm³ for 5 mm).</summary>
    [Fact]
    public void A_rounded_end_is_capped_square()
    {
        var doc = Frame(out _);
        string face = EndFace(doc, 0);
        var entity = (FakeEntity)Entity(doc, face, ReferenceKind.Face);
        double r = 4, h = 20;
        Point3 Q(double y, double z) => new Point3(0, y, z);
        var axis = new Vector3(1, 0, 0);
        doc.Curves[entity] = new List<ModelCurve>
        {
            ModelCurve.Line(Q(-h + r, -h), Q(h - r, -h)), ModelCurve.Arc(Q(h - r, -h + r), axis, Q(h - r, -h), Q(h, -h + r)),
            ModelCurve.Line(Q(h, -h + r), Q(h, h - r)), ModelCurve.Arc(Q(h - r, h - r), axis, Q(h, h - r), Q(h - r, h)),
            ModelCurve.Line(Q(h - r, h), Q(-h + r, h)), ModelCurve.Arc(Q(-h + r, h - r), axis, Q(-h + r, h), Q(-h, h - r)),
            ModelCurve.Line(Q(-h, h - r), Q(-h, -h + r)), ModelCurve.Arc(Q(-h + r, -h + r), axis, Q(-h, -h + r), Q(-h + r, -h)),
        };
        var made = Cap(new WeldmentEndCapRequest { Faces = new List<string> { face }, ThicknessMm = 5 });
        Assert.Equal(8000, made.Bodies.Single().VolumeMm3, 6);
        Assert.Contains("End cap1[1] is 8000 mm³: its face's outline, 1600 mm², × 5 mm, to 1e-6 relative", made.Checks);
    }

    [Fact]
    public void A_cap_of_the_wrong_volume_is_rolled_back()
    {
        var doc = Frame(out _);
        doc.WeldmentVolumeError = 1;
        var e = Fails(() => Cap(new WeldmentEndCapRequest { Faces = new List<string> { EndFace(doc, 0) }, ThicknessMm = 5 }));
        Assert.Equal((ErrorCode.VerificationFailed, "cap_volume"), (e.Code, Check(e)));
        Assert.Empty(doc.ListBodies());
    }

    [Fact]
    public void A_thickness_that_did_not_take_is_rolled_back()
    {
        var doc = Frame(out _);
        doc.ReadBackError = 0.01;
        var e = Fails(() => Cap(new WeldmentEndCapRequest { Faces = new List<string> { EndFace(doc, 0) }, ThicknessMm = 5 }));
        Assert.Equal((ErrorCode.VerificationFailed, "definition"), (e.Code, Check(e)));
    }

    [Theory]
    [InlineData("none", "faces")]
    [InlineData("curved", "/faces/0")]
    [InlineData("thin", "thickness_mm")]
    [InlineData("inset", "inset_mm")]
    public void Wrong_caps_are_refused(string what, string field)
    {
        var doc = Frame(out _);
        var request = new WeldmentEndCapRequest { Faces = new List<string> { EndFace(doc, 0, geometry: what == "curved" ? GeometryType.Cylinder : GeometryType.Plane) }, ThicknessMm = 5 };
        switch (what)
        {
            case "none": request.Faces.Clear(); break;
            case "thin": request.ThicknessMm = 0; break;
            case "inset": request.InsetMm = -1; break;
        }
        var e = Fails(() => Cap(request));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        Assert.Empty(doc.EndCaps);
    }
}
