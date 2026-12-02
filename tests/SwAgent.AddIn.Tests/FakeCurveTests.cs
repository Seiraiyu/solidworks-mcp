using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeCurveTests : FeatureTestBase
{
    [Fact]
    public void A_fake_helix_is_one_edge_along_its_shape_and_goes_with_its_feature()
    {
        var doc = Part();
        Sketch(new SketchGeometry { Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = P(0, 0), RadiusMm = 10 } } });
        var sketch = doc.FeatureByName("Sketch2")!;
        var helix = (FakeEntity)doc.Helix(sketch, new HelixSpec { Mode = HelixMode.PitchAndRevolutions, PitchMm = 5, Revolutions = 4, HeightMm = 20 })!;
        Assert.Equal("Helix/Spiral1", helix.Info.Name);
        Assert.Contains(doc.Tree, f => f.Name == "Helix/Spiral1" && f.Type == CurveFacts.HelixType);
        var edge = Assert.Single(doc.CurveEdges(helix));
        var curve = doc.CurvesOf(edge).Single();
        Assert.True(SketchCurves.Distance(new Point3(10, 0, 0), curve.Start) < 1e-9);
        Assert.True(SketchCurves.Distance(new Point3(10, 0, 20), curve.End) < 1e-9);
        doc.Delete(helix, children: false, absorbed: false);
        Assert.DoesNotContain(edge, doc.Entities);
        Assert.Empty(doc.CurveEdges(helix));
    }

    [Fact]
    public void A_fake_split_line_halves_each_face_and_puts_them_back_when_deleted()
    {
        var doc = Part();
        Block();
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, AreaMm2 = 800 });
        Sketch(new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(20, -5), End = P(20, 25) } } });
        int faces = doc.Topology(TopologyKind.Face).Count;
        var split = (FakeEntity)doc.SplitLine(doc.FeatureByName("Sketch2")!, new List<object> { face }, false, false)!;
        Assert.Equal(faces + 1, doc.Topology(TopologyKind.Face).Count);
        Assert.Equal(400, face.Info.AreaMm2);
        doc.Delete(split, children: false, absorbed: false);
        Assert.Equal(faces, doc.Topology(TopologyKind.Face).Count);
        Assert.Equal(800, face.Info.AreaMm2);
    }

    [Fact]
    public void A_fake_cosmetic_thread_reads_back_what_it_was_given()
    {
        var doc = Part();
        Block();
        var edge = doc.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Circle });
        doc.ThreadSites[edge] = new ThreadSite(6.8, hole: true);
        Assert.Equal(6.8, doc.ThreadSiteOf(edge)!.DiameterMm);
        var thread = doc.CosmeticThread(new CosmeticThreadSpec { Edge = edge, Hole = true, Standard = HoleStandard.Iso, Size = "M8x1.25", DiameterMm = 8, End = ThreadEnd.Blind, DepthMm = 8 })!;
        var facts = doc.ReadCosmeticThread(thread)!;
        Assert.Equal((HoleStandard.Iso, "M8x1.25", ThreadEnd.Blind, 8.0), (facts.Standard!.Value, facts.Size, facts.End, facts.DepthMm));
    }
}
