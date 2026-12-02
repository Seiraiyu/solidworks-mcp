using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentGussetTests : WeldmentTestBase
{
    static WeldmentGussetRequest Plate(List<string> faces, GussetShape shape = GussetShape.Triangular, double? d3 = null, double? chamfer = null) => new WeldmentGussetRequest
    {
        Faces = faces, ThicknessMm = 5, Profile = new GussetProfile { Shape = shape, D1Mm = 50, D2Mm = 50, D3Mm = d3, ChamferMm = chamfer },
    };

    [Fact]
    public void A_triangular_gusset_is_half_its_legs_times_its_thickness()
    {
        var doc = Frame(out _);
        var made = Gusset(Plate(Corner(doc)));
        Assert.Equal("Gusset1", made.Feature.Name);
        Assert.Equal(6250, made.Bodies.Single().VolumeMm3, 6);
        Assert.Contains("Gusset1 is 6250 mm³: a triangle of 50 and 50 mm at 90°, 1250 mm², × 5 mm, to 1e-6 relative", made.Checks);
        var call = doc.GussetCalls.Single();
        Assert.Equal((GussetShape.Triangular, GussetLocation.Middle, 50.0, 5.0), (call.Spec.Shape, call.Spec.Location, call.Spec.D1Mm, call.Spec.ThicknessMm));
    }

    [Fact]
    public void A_chamfer_takes_its_corner_off()
    {
        var doc = Frame(out _);
        Assert.Equal(6000, Gusset(Plate(Corner(doc), chamfer: 10)).Bodies.Single().VolumeMm3, 6);
    }

    [Fact]
    public void A_polygonal_gusset_between_square_faces_is_its_quadrilateral()
    {
        var doc = Frame(out _);
        var made = Gusset(Plate(Corner(doc), GussetShape.Polygonal, d3: 10));
        Assert.Equal(7500, made.Bodies.Single().VolumeMm3, 6);
        Assert.Equal(10, doc.GussetCalls.Single().Spec.D3Mm);
    }

    [Fact]
    public void A_polygonal_gusset_between_faces_at_60_degrees_is_reported()
    {
        var doc = Frame(out _);
        var faces = new List<string> { FlatFace(doc, new Vector3(0, 1, 0)), FlatFace(doc, new Vector3(Math.Sqrt(3) / 2, -0.5, 0)) };
        var made = Gusset(Plate(faces, GussetShape.Polygonal, d3: 10));
        Assert.Contains(made.Checks, c => c.StartsWith("Gusset1 is ") && c.EndsWith("not predicted: a polygonal gusset between faces at 60°"));
    }

    [Fact]
    public void A_gusset_of_the_wrong_volume_is_rolled_back()
    {
        var doc = Frame(out _);
        doc.WeldmentVolumeError = 1;
        var e = Fails(() => Gusset(Plate(Corner(doc))));
        Assert.Equal((ErrorCode.VerificationFailed, "gusset_volume"), (e.Code, Check(e)));
        Assert.Empty(doc.ListBodies());
    }

    [Theory]
    [InlineData("one", "faces")]
    [InlineData("parallel", "/faces/1")]
    [InlineData("curved", "/faces/0")]
    [InlineData("d3_on_triangle", "/profile/d3_mm")]
    [InlineData("no_d3", "/profile/d3_mm")]
    [InlineData("d3_too_tall", "/profile/d3_mm")]
    [InlineData("chamfer", "/profile/chamfer_mm")]
    [InlineData("thin", "thickness_mm")]
    public void Wrong_gussets_are_refused(string what, string field)
    {
        var doc = Frame(out _);
        var request = Plate(Corner(doc));
        switch (what)
        {
            case "one": request.Faces.RemoveAt(1); break;
            case "parallel": request.Faces[1] = FlatFace(doc, new Vector3(0, -1, 0)); break;
            case "curved": request.Faces[0] = FlatFace(doc, new Vector3(0, 1, 0), GeometryType.Cylinder); break;
            case "d3_on_triangle": request.Profile.D3Mm = 10; break;
            case "no_d3": request.Profile.Shape = GussetShape.Polygonal; break;
            case "d3_too_tall": request.Profile.Shape = GussetShape.Polygonal; request.Profile.D3Mm = 50; break;
            case "chamfer": request.Profile.ChamferMm = 50; break;
            case "thin": request.ThicknessMm = 0; break;
        }
        var e = Fails(() => Gusset(request));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        Assert.Empty(doc.GussetCalls);
    }
}
