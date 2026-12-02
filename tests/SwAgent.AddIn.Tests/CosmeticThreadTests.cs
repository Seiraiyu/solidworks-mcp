using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class CosmeticThreadTests : FeatureTestBase
{
    FeatureResult Thread(FeatureCosmeticThreadRequest request) => Run(new FeatureCosmeticThreadOperation(Services), request);

    /// <summary>A circular edge of a hole or shaft of this diameter, as model.find would name it.</summary>
    string Edge(FakeDocument doc, double diameter, bool hole)
    {
        var edge = doc.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Circle, RadiusMm = diameter / 2, Feature = "Boss-Extrude1" });
        doc.ThreadSites[edge] = new ThreadSite(diameter, hole);
        return Services.References.Describe(doc, edge).Reference!;
    }

    [Fact]
    public void An_M8_thread_goes_on_its_tap_drill_and_reads_back_as_asked()
    {
        var doc = Part();
        Block();
        var made = Thread(new FeatureCosmeticThreadRequest { Edge = Edge(doc, 6.8, hole: true), Size = "M8x1.25", DepthMm = 8 });
        Assert.Equal("Cosmetic Thread1", made.Feature.Name);
        Assert.Contains("it reads back as iso M8x1.25, blind 8 mm", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        var spec = doc.CosmeticThreads.Single();
        Assert.Equal((true, HoleStandard.Iso, "M8x1.25", 8.0, ThreadEnd.Blind, 8.0), (spec.Hole, spec.Standard!.Value, spec.Size, spec.DiameterMm, spec.End, spec.DepthMm));
    }

    [Fact]
    public void A_shafts_coarse_thread_takes_its_minor_diameter_from_the_size()
    {
        var doc = Part();
        Block();
        Thread(new FeatureCosmeticThreadRequest { Edge = Edge(doc, 8, hole: false), Standard = HoleStandard.AnsiMetric, Size = "M8", End = ThreadEnd.Through });
        var spec = doc.CosmeticThreads.Single();
        Assert.Equal((false, HoleStandard.AnsiMetric, "M8x1.25", 6.466, ThreadEnd.Through, 0.0), (spec.Hole, spec.Standard!.Value, spec.Size, spec.DiameterMm, spec.End, spec.DepthMm));
    }

    [Fact]
    public void A_thread_without_a_size_is_given_by_its_other_diameter()
    {
        var doc = Part();
        Block();
        var made = Thread(new FeatureCosmeticThreadRequest { Edge = Edge(doc, 7.5, hole: true), MajorDiameterMm = 9, End = ThreadEnd.UpToNext });
        Assert.Contains("it reads back with no standard, major diameter 9 mm, up_to_next", made.Checks);
        var spec = doc.CosmeticThreads.Single();
        Assert.Null(spec.Standard);
        Assert.Null(spec.Size);
        Assert.Equal(9.0, spec.DiameterMm);
    }

    [Fact]
    public void A_cylinder_the_size_does_not_fit_is_refused_naming_what_fits()
    {
        var doc = Part();
        Block();
        var hole = Fails(() => Thread(new FeatureCosmeticThreadRequest { Edge = Edge(doc, 10, hole: true), Size = "M8x1.25", DepthMm = 8 }));
        Assert.Equal((ErrorCode.InvalidArgument, "size"), (hole.Code, (string)hole.Error.Details!["field"]!));
        Assert.Contains("M8x1.25 goes on a 6.8 mm hole (its tap drill), and this edge is on a 10 mm hole; no metric size fits it; the nearest is M12x1.75 (tap drill 10.2 mm)", hole.Message);
        var shaft = Fails(() => Thread(new FeatureCosmeticThreadRequest { Edge = Edge(doc, 8, hole: false), Size = "M10", DepthMm = 8 }));
        Assert.Contains("it fits M8x1.25, M8x1", shaft.Message);
        Assert.Empty(doc.CosmeticThreads);
    }

    [Fact]
    public void A_thread_reading_back_otherwise_or_changing_the_volume_is_rolled_back()
    {
        var doc = Part();
        Block();
        string edge = Edge(doc, 6.8, hole: true);
        doc.ThreadReadsBack = new CosmeticThreadFacts(HoleStandard.Iso, "M8x1", ThreadEnd.Blind, 8, 8);
        var e = Fails(() => Thread(new FeatureCosmeticThreadRequest { Edge = edge, Size = "M8x1.25", DepthMm = 8 }));
        Assert.Equal("thread_readback", e.Error.Details!["check"]);
        Assert.Contains("size M8x1, not M8x1.25", e.Message);
        doc.ThreadReadsBack = null;
        doc.CurveVolumeMm3 = -1;
        Assert.Equal("volume_change", Fails(() => Thread(new FeatureCosmeticThreadRequest { Edge = edge, Size = "M8x1.25", DepthMm = 8 })).Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Type == CurveFacts.CosmeticThreadType);
        Assert.Equal(8000, doc.MassProperties!.VolumeMm3, 6);
    }

    [Fact]
    public void Requests_that_cannot_make_a_thread_name_their_field()
    {
        var doc = Part();
        Block();
        string hole = Edge(doc, 6.8, hole: true), shaft = Edge(doc, 8, hole: false);
        string plain = Services.References.Describe(doc, doc.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Line, LengthMm = 10 })).Reference!;
        string Field(FeatureCosmeticThreadRequest r) => (string)Fails(() => Thread(r)).Error.Details!["field"]!;
        Assert.Equal("edge", Field(new FeatureCosmeticThreadRequest { Edge = plain, Size = "M8x1.25", DepthMm = 8 }));
        Assert.Equal("depth_mm", Field(new FeatureCosmeticThreadRequest { Edge = hole, Size = "M8x1.25" }));
        Assert.Equal("depth_mm", Field(new FeatureCosmeticThreadRequest { Edge = hole, Size = "M8x1.25", End = ThreadEnd.Through, DepthMm = 8 }));
        Assert.Equal("standard", Field(new FeatureCosmeticThreadRequest { Edge = hole, Standard = HoleStandard.Iso, DepthMm = 8 }));
        Assert.Equal("minor_diameter_mm", Field(new FeatureCosmeticThreadRequest { Edge = hole, MinorDiameterMm = 6, DepthMm = 8 }));
        Assert.Equal("major_diameter_mm", Field(new FeatureCosmeticThreadRequest { Edge = hole, MajorDiameterMm = 6.8, DepthMm = 8 }));
        Assert.Equal("major_diameter_mm", Field(new FeatureCosmeticThreadRequest { Edge = shaft, MajorDiameterMm = 9, DepthMm = 8 }));
        Assert.Equal("minor_diameter_mm", Field(new FeatureCosmeticThreadRequest { Edge = shaft, MinorDiameterMm = 8, DepthMm = 8 }));
        Assert.Equal("major_diameter_mm", Field(new FeatureCosmeticThreadRequest { Edge = hole, Size = "M8x1.25", MajorDiameterMm = 8, DepthMm = 8 }));
        var unknown = Fails(() => Thread(new FeatureCosmeticThreadRequest { Edge = hole, Size = "M7", DepthMm = 8 }));
        Assert.Equal("size", unknown.Error.Details!["field"]);
        Assert.Contains("the nearest are M6x1, M8x1.25, M8x1", unknown.Message);
        Assert.Empty(doc.CosmeticThreads);
    }
}
