using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeSurfaceTests : FeatureTestBase
{
    [Fact]
    public void A_fake_surface_extrude_is_a_surface_body_of_its_area_bounded_by_its_profile_and_goes_with_its_feature()
    {
        var doc = Part();
        Sketch(new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(0, 0), End = P(30, 0) } } });
        var feature = (FakeEntity)doc.SurfaceExtrude(doc.FeatureByName("Sketch2")!, new SurfaceExtrudeSpec { End = ExtrudeEnd.Blind, DepthMm = 20 })!;
        Assert.Equal("Surface-Extrude1", feature.Info.Name);
        Assert.Contains(doc.Tree, f => f.Name == "Surface-Extrude1" && f.Type == SurfaceFacts.ExtrudeType);
        var body = doc.ListBodies().Single(b => b.Kind == BodyKind.Surface);
        Assert.Equal(("Surface-Extrude1", 600.0), (body.Name, body.AreaMm2));
        Assert.Equal((1, 600.0), doc.SurfaceSummary());
        var edge = Assert.Single(doc.OpenEdges(body.Body));
        Assert.Equal(30, doc.CurvesOf(edge).Single().LengthMm, 9);
        Assert.Equal(0.0, doc.DistanceMm(edge, new Point3(10, 0, 0)));
        doc.Delete(feature, children: false, absorbed: false);
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
        Assert.DoesNotContain(edge, doc.Entities);
        Assert.Empty(doc.OpenEdges(body.Body));
    }

    [Fact]
    public void A_capped_fake_extrude_has_no_open_edges_and_a_planar_one_flat_faces()
    {
        var doc = Part();
        var capped = (FakeEntity)doc.SurfaceExtrude(doc.FeatureByName("Sketch1")!, new SurfaceExtrudeSpec { End = ExtrudeEnd.Blind, DepthMm = 10, CapEnds = true })!;
        var body = doc.ListBodies().Single(b => b.Name == capped.Info.Name);
        Assert.Equal(120 * 10 + 2 * 800, body.AreaMm2, 9);
        Assert.Empty(doc.OpenEdges(body.Body));
        var planar = doc.SurfacePlanar(doc.FeatureByName("Sketch1")!, new List<object>())!;
        Assert.Equal(800, doc.ListBodies().Single(b => b.Name == "Surface-Plane1").AreaMm2, 9);
        Assert.All(doc.FacesOf(planar), f => Assert.Equal(GeometryType.Plane, ((FakeEntity)f).Info.Geometry));
    }
}
