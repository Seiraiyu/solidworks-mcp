using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class CurveHelixTests : FeatureTestBase
{
    internal FeatureResult Helix(CurveHelixRequest request) => Run(new CurveHelixOperation(Services), request);

    /// <summary>A circle at the origin on front, the next sketch (Sketch2 after Part()).</summary>
    internal void Circle(double radius = 10) =>
        Sketch(new SketchGeometry { Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = P(0, 0), RadiusMm = radius } } });

    [Fact]
    public void A_helix_by_pitch_and_revolutions_is_checked_by_its_ends_and_length()
    {
        var doc = Part();
        Circle();
        var made = Helix(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 });
        Assert.Equal("Helix/Spiral1", made.Feature.Name);
        double expected = 4 * Math.Sqrt(Math.Pow(20 * Math.PI, 2) + 25);
        Assert.Contains(made.Checks, c => c == FormattableString.Invariant($"it is {expected:0.######} mm long: revolutions × √((2πr)² + pitch²) = {expected:0.######} mm"));
        Assert.Contains(made.Checks, c => c.StartsWith("it runs from (10, 0, 0) to (10, "));
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        var spec = doc.Helices.Single();
        Assert.Equal((HelixMode.PitchAndRevolutions, 5.0, 4.0, 20.0, 0.0), (spec.Mode, spec.PitchMm, spec.Revolutions, spec.HeightMm, spec.StartAngleDeg));
    }

    [Theory]
    [InlineData(HelixMode.HeightAndRevolutions, null, 4.0, 20.0)]
    [InlineData(HelixMode.HeightAndPitch, 5.0, null, 20.0)]
    public void Each_mode_works_out_its_third_number(HelixMode mode, double? pitch, double? turns, double? height)
    {
        var doc = Part();
        Circle();
        Helix(new CurveHelixRequest { Sketch = "Sketch2", Mode = mode, PitchMm = pitch, Revolutions = turns, HeightMm = height });
        var spec = doc.Helices.Single();
        Assert.Equal((5.0, 4.0, 20.0), (spec.PitchMm, spec.Revolutions, spec.HeightMm));
    }

    [Fact]
    public void A_spiral_moves_out_in_the_sketchs_plane_and_is_checked_by_its_ends()
    {
        var doc = Part();
        Circle();
        var made = Helix(new CurveHelixRequest { Sketch = "Sketch2", Mode = HelixMode.Spiral, PitchMm = 2, Revolutions = 3, Clockwise = true });
        Assert.Contains(made.Checks, c => c.StartsWith("it runs from (10, 0, 0) to (16, "));
        Assert.DoesNotContain(made.Checks, c => c.Contains("mm long"));
        Assert.Equal((0.0, true), (doc.Helices.Single().HeightMm, doc.Helices.Single().Clockwise));
    }

    [Fact]
    public void A_tapered_helix_is_checked_by_its_ends()
    {
        var doc = Part();
        Circle();
        var made = Helix(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 10, Revolutions = 1, TaperDeg = 45, TaperOutward = true });
        Assert.Contains(made.Checks, c => c.StartsWith("it runs from (10, 0, 0) to (20, "));
        Assert.Equal((45.0, true), (doc.Helices.Single().TaperDeg, doc.Helices.Single().TaperOutward));
    }

    [Fact]
    public void A_helix_of_the_wrong_length_is_rolled_back_and_its_sketch_kept()
    {
        var doc = Part();
        Circle();
        doc.HelixLengthError = 0.01;
        var e = Fails(() => Helix(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("curve_length", e.Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Name == "Helix/Spiral1");
        Assert.NotNull(doc.FeatureByName("Sketch2"));
    }

    [Fact]
    public void A_helix_ending_elsewhere_or_changing_the_volume_is_rolled_back()
    {
        var doc = Part();
        Circle();
        doc.CurveEndError = 0.001;
        Assert.Equal("curve_ends", Fails(() => Helix(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 })).Error.Details!["check"]);
        doc.CurveEndError = 0;
        doc.CurveVolumeMm3 = 5;
        Assert.Equal("volume_change", Fails(() => Helix(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 })).Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Type == CurveFacts.HelixType);
    }

    [Fact]
    public void SOLIDWORKS_making_no_helix_is_operation_failed()
    {
        var doc = Part();
        Circle();
        doc.FeatureRefuses = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Helix(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 })).Code);
    }

    [Fact]
    public void Requests_that_cannot_make_a_helix_name_their_field()
    {
        var doc = Part();
        Sketch(new SketchGeometry { Circles = new List<SketchCircle> { new SketchCircle { Id = "a", Center = P(0, 0), RadiusMm = 5 }, new SketchCircle { Id = "b", Center = P(30, 0), RadiusMm = 5 } } });
        Circle();
        string Field(CurveHelixRequest r) => (string)Fails(() => Helix(r)).Error.Details!["field"]!;
        Assert.Equal("sketch", Field(new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 }));
        Assert.Equal("sketch", Field(new CurveHelixRequest { Sketch = "Sketch1", PitchMm = 5, Revolutions = 4 }));
        Assert.Equal("revolutions", Field(new CurveHelixRequest { Sketch = "Sketch3", PitchMm = 5 }));
        Assert.Equal("revolutions", Field(new CurveHelixRequest { Sketch = "Sketch3", PitchMm = 5, Revolutions = 1001 }));
        Assert.Equal("height_mm", Field(new CurveHelixRequest { Sketch = "Sketch3", PitchMm = 5, Revolutions = 4, HeightMm = 20 }));
        Assert.Equal("pitch_mm", Field(new CurveHelixRequest { Sketch = "Sketch3", Mode = HelixMode.HeightAndRevolutions, PitchMm = 5, Revolutions = 4, HeightMm = 20 }));
        Assert.Equal("start_angle_deg", Field(new CurveHelixRequest { Sketch = "Sketch3", PitchMm = 5, Revolutions = 4, StartAngleDeg = 360 }));
        Assert.Equal("taper_deg", Field(new CurveHelixRequest { Sketch = "Sketch3", Mode = HelixMode.Spiral, PitchMm = 2, Revolutions = 3, TaperDeg = 10 }));
        Assert.Equal("reverse", Field(new CurveHelixRequest { Sketch = "Sketch3", Mode = HelixMode.Spiral, PitchMm = 2, Revolutions = 3, Reverse = false }));
        Assert.Equal("taper_outward", Field(new CurveHelixRequest { Sketch = "Sketch3", PitchMm = 5, Revolutions = 4, TaperOutward = true }));
        // 10 mm of rise narrowing at 60° takes the 10 mm radius to nothing.
        Assert.Equal("taper_deg", Field(new CurveHelixRequest { Sketch = "Sketch3", PitchMm = 10, Revolutions = 1, TaperDeg = 60 }));
        Assert.Empty(doc.Helices);
    }
}

public class CurveThroughPointsTests : FeatureTestBase
{
    internal FeatureResult Through(CurveThroughPointsRequest request) => Run(new CurveThroughPointsOperation(Services), request);

    internal static List<Point3> Five() => new List<Point3>
    {
        new Point3(0, 0, 30), new Point3(10, 5, 35), new Point3(20, 0, 40), new Point3(30, -5, 35), new Point3(40, 0, 30),
    };

    [Fact]
    public void A_curve_through_five_points_passes_through_each_and_ends_at_the_last()
    {
        var doc = Part();
        var made = Through(new CurveThroughPointsRequest { Points = Five() });
        Assert.Equal("Curve1", made.Feature.Name);
        Assert.Contains("all 5 points lie on it, to 1e-6 mm", made.Checks);
        Assert.Contains("it runs from (0, 0, 30) to (40, 0, 30), to 1e-6 mm", made.Checks);
        Assert.Equal(5, doc.DistanceAsked.Count);
        Assert.False(doc.PointCurves.Single().Closed);
    }

    [Fact]
    public void A_closed_curve_meets_itself()
    {
        var doc = Part();
        var made = Through(new CurveThroughPointsRequest { Points = Five().Take(4).ToList(), Closed = true });
        Assert.Contains("its ends meet: it is closed", made.Checks);
        Assert.True(doc.PointCurves.Single().Closed);
    }

    [Fact]
    public void A_curve_missing_a_point_or_ending_elsewhere_is_rolled_back()
    {
        var doc = Part();
        doc.CurveMissMm = 0.001;
        var e = Fails(() => Through(new CurveThroughPointsRequest { Points = Five() }));
        Assert.Equal(("point_on_curve", "/points/0"), ((string)e.Error.Details!["check"]!, (string)e.Error.Details["field"]!));
        doc.CurveMissMm = 0;
        doc.CurveEndError = 0.01;
        Assert.Equal("curve_ends", Fails(() => Through(new CurveThroughPointsRequest { Points = Five() })).Error.Details!["check"]);
        Assert.Equal("closed", Fails(() => Through(new CurveThroughPointsRequest { Points = Five(), Closed = true })).Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Type == CurveFacts.ThroughPointsType);
    }

    [Fact]
    public void Requests_that_cannot_make_a_curve_name_their_field()
    {
        var doc = Part();
        string Field(List<Point3> points, bool? closed = null) => (string)Fails(() => Through(new CurveThroughPointsRequest { Points = points, Closed = closed })).Error.Details!["field"]!;
        Assert.Equal("points", Field(new List<Point3> { new Point3(0, 0, 0) }));
        Assert.Equal("points", Field(Five().Take(2).ToList(), closed: true));
        Assert.Equal("/points/2", Field(new List<Point3> { new Point3(0, 0, 0), new Point3(1, 0, 0), new Point3(0, 0, 0) }));
        Assert.Equal("/points/1", Field(new List<Point3> { new Point3(0, 0, 0), new Point3(1e6, 0, 0) }));
        Assert.Empty(doc.PointCurves);
    }
}

public class CurveProjectedTests : FeatureTestBase
{
    internal FeatureResult Project(CurveProjectedRequest request) => Run(new CurveProjectedOperation(Services), request);

    internal void Line(double x1, double y1, double x2, double y2, string on = "front") =>
        Sketch(new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(x1, y1), End = P(x2, y2) } } }, on);

    /// <summary>The block's top face, every point asked about on it (DistanceMm 0).</summary>
    internal string Top(FakeDocument doc, double distance = 0) =>
        Services.References.Describe(doc, doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, AreaMm2 = 800, Normal = new Vector3(0, 0, 1), DistanceMm = distance, Feature = "Boss-Extrude1" })).Reference!;

    [Fact]
    public void A_sketch_projected_onto_a_face_lies_on_it()
    {
        var doc = Part();
        Block();
        var top = Top(doc);
        Line(5, 5, 35, 15);
        var made = Project(new CurveProjectedRequest { Sketch = "Sketch2", OntoFaces = new List<string> { top } });
        Assert.Equal("Curve1", made.Feature.Name);
        Assert.Contains(made.Checks, c => c.StartsWith("17 points along its 31.623 mm lie on the faces"));
        var (_, faces, onto, reverse) = doc.Projections.Single();
        Assert.Equal((1, false), (faces.Count, reverse));
        Assert.Null(onto);
    }

    [Fact]
    public void A_curve_off_the_face_is_rolled_back()
    {
        var doc = Part();
        Block();
        var top = Top(doc, distance: 0.001);
        Line(5, 5, 35, 15);
        var e = Fails(() => Project(new CurveProjectedRequest { Sketch = "Sketch2", OntoFaces = new List<string> { top } }));
        Assert.Equal("on_faces", e.Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Type == CurveFacts.ProjectedType);
    }

    [Fact]
    public void A_sketch_projected_onto_a_sketch_lies_over_both()
    {
        var doc = Part();
        // On front, y = 10 from x 0 to 30; on top (its y along -z), z = 2x/3. They meet along (x, 10, 2x/3).
        Line(0, 10, 30, 10);
        Line(0, 0, 30, -20, on: "top");
        doc.ProjectionCurves = new List<SwAgent.AddIn.Core.ModelCurve> { SwAgent.AddIn.Core.ModelCurve.Line(new Point3(0, 10, 0), new Point3(30, 10, 20)) };
        var made = Project(new CurveProjectedRequest { Sketch = "Sketch2", OntoSketch = "Sketch3" });
        Assert.Contains("it lies over Sketch2 seen along its normal, to 1e-6 mm", made.Checks);
        Assert.Contains("it lies over Sketch3 seen along its normal, to 1e-6 mm", made.Checks);
        Assert.Empty(doc.Projections.Single().Faces);
    }

    [Fact]
    public void A_curve_not_over_the_second_sketch_is_rolled_back()
    {
        var doc = Part();
        Line(0, 10, 30, 10);
        Line(0, 0, 30, -20, on: "top");
        doc.ProjectionCurves = new List<SwAgent.AddIn.Core.ModelCurve> { SwAgent.AddIn.Core.ModelCurve.Line(new Point3(0, 10, 0.5), new Point3(30, 10, 20.5)) };
        var e = Fails(() => Project(new CurveProjectedRequest { Sketch = "Sketch2", OntoSketch = "Sketch3" }));
        Assert.Equal("over_sketch", e.Error.Details!["check"]);
        Assert.Contains("Sketch3", e.Message);
    }

    [Fact]
    public void Requests_that_cannot_project_name_their_field()
    {
        var doc = Part();
        Block();
        var top = Top(doc);
        Line(5, 5, 35, 15);
        Line(0, 0, 10, 10);
        string Field(CurveProjectedRequest r) => (string)Fails(() => Project(r)).Error.Details!["field"]!;
        Assert.Equal("onto_faces", Field(new CurveProjectedRequest { Sketch = "Sketch2" }));
        Assert.Equal("onto_faces", Field(new CurveProjectedRequest { Sketch = "Sketch2", OntoFaces = new List<string> { top }, OntoSketch = "Sketch3" }));
        Assert.Equal("onto_faces", Field(new CurveProjectedRequest { Sketch = "Sketch2", OntoFaces = new List<string>() }));
        Assert.Equal("reverse", Field(new CurveProjectedRequest { Sketch = "Sketch2", OntoSketch = "Sketch3", Reverse = true }));
        Assert.Equal("onto_sketch", Field(new CurveProjectedRequest { Sketch = "Sketch2", OntoSketch = "Sketch2" }));
        // Sketch2 and Sketch3 are both on front: parallel planes never meet.
        Assert.Equal("onto_sketch", Field(new CurveProjectedRequest { Sketch = "Sketch2", OntoSketch = "Sketch3" }));
        Assert.Empty(doc.Projections);
    }
}

public class CurveCompositeTests : FeatureTestBase
{
    internal FeatureResult Composite(params string[] entities) => Run(new CurveCompositeOperation(Services), new CurveCompositeRequest { Entities = entities.ToList() });

    /// <summary>Lines a (0,0)-(30,0) and b (30,0)-(30,20) on front, and c (31,0)-(40,0) apart from them: their references.</summary>
    internal (string A, string B, string C) Lines()
    {
        var made = Sketch(new SketchGeometry
        {
            Lines = new List<SketchLine>
            {
                new SketchLine { Id = "a", Start = P(0, 0), End = P(30, 0) },
                new SketchLine { Id = "b", Start = P(30, 0), End = P(30, 20) },
                new SketchLine { Id = "c", Start = P(31, 0), End = P(40, 0) },
            },
        });
        string R(string id) => made.Ids.Single(i => i.Id == id).References.Single();
        return (R("a"), R("b"), R("c"));
    }

    [Fact]
    public void Two_lines_meeting_are_one_chain_as_long_as_both()
    {
        var doc = Part();
        var (a, b, _) = Lines();
        var made = Composite(a, b);
        Assert.Equal("CompCurve1", made.Feature.Name);
        Assert.Contains("it is one chain 50 mm long, as long as its 2 entities together", made.Checks);
        Assert.Equal(2, doc.Composites.Single().Count);
    }

    [Fact]
    public void A_curve_joins_in_by_its_name()
    {
        var doc = Part();
        var (a, b, _) = Lines();
        Run(new CurveThroughPointsOperation(Services), new CurveThroughPointsRequest { Points = new List<Point3> { new Point3(30, 20, 0), new Point3(30, 20, 5), new Point3(30, 20, 10) } });
        var made = Composite(a, b, "Curve1");
        Assert.Contains("it is one chain 60 mm long, as long as its 3 entities together", made.Checks);
    }

    [Fact]
    public void Entities_that_do_not_meet_are_refused_before_anything_is_made()
    {
        var doc = Part();
        var (a, _, c) = Lines();
        var e = Fails(() => Composite(a, c));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("entities", e.Error.Details!["field"]);
        Assert.Contains("1 mm from the nearest loose end", e.Message);
        Assert.Empty(doc.Composites);
    }

    [Fact]
    public void A_composite_that_comes_apart_is_rolled_back()
    {
        var doc = Part();
        var (a, b, _) = Lines();
        doc.CompositeGapMm = 0.5;
        Assert.Equal("curve_chain", Fails(() => Composite(a, b)).Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Type == CurveFacts.CompositeType);
    }

    [Fact]
    public void Requests_that_cannot_join_name_their_field()
    {
        var doc = Part();
        var (a, b, _) = Lines();
        Block();
        string Field(params string[] entities) => (string)Fails(() => Composite(entities)).Error.Details!["field"]!;
        Assert.Equal("entities", Field());
        Assert.Equal("/entities/1", Field(a, a));
        Assert.Equal("/entities/1", Field(a, "Boss-Extrude1"));
        Assert.Empty(doc.Composites);
    }
}

public class CurveSplitLineTests : FeatureTestBase
{
    internal FeatureResult Split(CurveSplitLineRequest request) => Run(new CurveSplitLineOperation(Services), request);

    /// <summary>The block's top face and a line across it at x 20 on front (Sketch2).</summary>
    internal FakeEntity Setup(FakeDocument doc, out string top)
    {
        Block();
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, AreaMm2 = 800, Normal = new Vector3(0, 0, 1), Feature = "Boss-Extrude1" });
        top = Services.References.Describe(doc, face).Reference!;
        Sketch(new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(20, -5), End = P(20, 25) } } });
        return face;
    }

    [Fact]
    public void A_split_line_adds_a_face_keeps_the_area_and_lays_an_edge_over_the_sketch()
    {
        var doc = Part();
        var face = Setup(doc, out var top);
        var made = Split(new CurveSplitLineRequest { Sketch = "Sketch2", Faces = new List<string> { top } });
        Assert.Equal("Split Line1", made.Feature.Name);
        Assert.Contains(made.Checks, c => c.StartsWith("the part has ") && c.Contains("1 more, with the same") && c.EndsWith("1 new edges lie over Sketch2"));
        Assert.Equal((false, false), (doc.SplitLines.Single().Both, doc.SplitLines.Single().Reverse));
        Assert.Equal(400, face.Info.AreaMm2);
    }

    [Fact]
    public void A_split_line_that_loses_area_or_makes_no_edge_is_rolled_back()
    {
        var doc = Part();
        var face = Setup(doc, out var top);
        doc.SplitAreaError = 1;
        Assert.Equal("face_area", Fails(() => Split(new CurveSplitLineRequest { Sketch = "Sketch2", Faces = new List<string> { top } })).Error.Details!["check"]);
        Assert.Equal(800, face.Info.AreaMm2);
        doc.SplitAreaError = 0;
        doc.SplitMakesNoEdges = true;
        Assert.Equal("split_edges", Fails(() => Split(new CurveSplitLineRequest { Sketch = "Sketch2", Faces = new List<string> { top } })).Error.Details!["check"]);
        Assert.DoesNotContain(doc.Tree, f => f.Type == CurveFacts.SplitLineType);
    }

    [Fact]
    public void Requests_that_cannot_split_name_their_field()
    {
        var doc = Part();
        Setup(doc, out var top);
        Run(new SketchCreate3dOperation(Services), new SketchCreate3dRequest { Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "l", Start = new Point3(0, 0, 0), End = new Point3(0, 0, 30) } } });
        string Field(CurveSplitLineRequest r) => (string)Fails(() => Split(r)).Error.Details!["field"]!;
        Assert.Equal("reverse", Field(new CurveSplitLineRequest { Sketch = "Sketch2", Faces = new List<string> { top }, BothDirections = true, Reverse = true }));
        Assert.Equal("faces", Field(new CurveSplitLineRequest { Sketch = "Sketch2", Faces = new List<string>() }));
        Assert.Equal("sketch", Field(new CurveSplitLineRequest { Sketch = "3DSketch1", Faces = new List<string> { top } }));
        Assert.Empty(doc.SplitLines);
    }
}

public class CurveSweepTests : FeatureTestBase
{
    FeatureResult Sweep(FeatureSweepRequest request) => Run(new FeatureSweepOperation(Services), request);

    /// <summary>Part()'s 40 x 20 rectangle (Sketch1, 800 mm²), a 10 mm circle (Sketch2) and a helix on it, pitch 5, 4 turns.</summary>
    double Spring(FakeDocument doc)
    {
        Sketch(new SketchGeometry { Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = P(0, 0), RadiusMm = 10 } } });
        Run(new CurveHelixOperation(Services), new CurveHelixRequest { Sketch = "Sketch2", PitchMm = 5, Revolutions = 4 });
        return 4 * Math.Sqrt(Math.Pow(20 * Math.PI, 2) + 25);
    }

    [Fact]
    public void A_helix_is_a_sweeps_path()
    {
        var doc = Part();
        double length = Spring(doc);
        var made = Sweep(new FeatureSweepRequest { Profile = "Sketch1", Path = "Helix/Spiral1" });
        Assert.Equal(800 * length, made.Change.VolumeAfterMm3, 6);
        Assert.Equal("Helix/Spiral1", ((FakeEntity)doc.Sweeps.Single().Spec.Path).Info.Name);
    }

    [Fact]
    public void Curves_are_sweep_and_loft_guides()
    {
        var doc = Part();
        Run(new CurveThroughPointsOperation(Services), new CurveThroughPointsRequest { Points = new List<Point3> { new Point3(0, 0, 0), new Point3(0, 5, 30) } });
        Run(new SketchCreate3dOperation(Services), new SketchCreate3dRequest { Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "p", Start = new Point3(0, 0, 0), End = new Point3(0, 0, 30) } } });
        Sweep(new FeatureSweepRequest { Profile = "Sketch1", Path = "3DSketch1", Guides = new List<string> { "Curve1" } });
        Assert.Equal("Curve1", ((FakeEntity)doc.Sweeps.Single().Spec.Guides.Single()).Info.Name);
        Sketch(new SketchGeometry { Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = P(0, 0), Corner2 = P(20, 10) } } }, on: "top");
        Run(new FeatureLoftOperation(Services), new FeatureLoftRequest { Profiles = new List<string> { "Sketch1", "Sketch2" }, Guides = new List<string> { "Curve1" }, Merge = false });
        Assert.Equal("Curve1", ((FakeEntity)doc.Lofts.Single().Guides.Single()).Info.Name);
    }

    [Fact]
    public void A_feature_that_is_not_a_curve_is_no_path_or_guide()
    {
        var doc = Part();
        Block();
        Sketch(new SketchGeometry { Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = P(0, 0), Corner2 = P(5, 5) } } });
        Run(new SketchCreate3dOperation(Services), new SketchCreate3dRequest { Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "p", Start = new Point3(0, 0, 10), End = new Point3(0, 0, 40) } } });
        var path = Fails(() => Sweep(new FeatureSweepRequest { Profile = "Sketch2", Path = "Boss-Extrude1" }));
        Assert.Equal("path", path.Error.Details!["field"]);
        Assert.Contains("not a curve", path.Message);
        var guide = Fails(() => Sweep(new FeatureSweepRequest { Profile = "Sketch2", Path = "3DSketch1", Guides = new List<string> { "Boss-Extrude1" } }));
        Assert.Equal("/guides/0", guide.Error.Details!["field"]);
    }
}
