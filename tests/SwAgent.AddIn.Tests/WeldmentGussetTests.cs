using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentGussetTests : WeldmentTestBase
{
    static WeldmentGussetRequest Plate(List<string> faces) => new WeldmentGussetRequest
    {
        Faces = faces, ThicknessMm = 5, Profile = new GussetProfile { D1Mm = 50, D2Mm = 50 },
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
        Assert.Equal((GussetLocation.Middle, 50.0, 5.0), (call.Spec.Location, call.Spec.D1Mm, call.Spec.ThicknessMm));
    }

    [Fact]
    public void A_gusset_between_faces_at_60_degrees_is_smaller()
    {
        var doc = Frame(out _);
        var faces = new List<string> { FlatFace(doc, new Vector3(0, 1, 0)), FlatFace(doc, new Vector3(Math.Sqrt(3) / 2, -0.5, 0)) };
        var made = Gusset(Plate(faces));
        Assert.Equal(6250 * Math.Sin(Math.PI / 3), made.Bodies.Single().VolumeMm3, 6);
        Assert.Contains(made.Checks, c => c.StartsWith("Gusset1 is ") && c.Contains("a triangle of 50 and 50 mm at 60°"));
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
    [InlineData("leg", "/profile/d2_mm")]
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
            case "leg": request.Profile.D2Mm = 0; break;
            case "thin": request.ThicknessMm = 0; break;
        }
        var e = Fails(() => Gusset(request));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        Assert.Empty(doc.GussetCalls);
    }
}
