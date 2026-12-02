using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public abstract class SurfaceTestBase : FeatureTestBase
{
    internal FeatureResult ExtrudeSurface(SurfaceExtrudeRequest request) => Run(new SurfaceExtrudeOperation(Services), request);

    internal FeatureResult RevolveSurface(SurfaceRevolveRequest request) => Run(new SurfaceRevolveOperation(Services), request);

    internal FeatureResult SweepSurface(SurfaceSweepRequest request) => Run(new SurfaceSweepOperation(Services), request);

    internal FeatureResult LoftSurface(SurfaceLoftRequest request) => Run(new SurfaceLoftOperation(Services), request);

    internal FeatureResult Planar(SurfacePlanarRequest request) => Run(new SurfacePlanarOperation(Services), request);

    /// <summary>An open line from (x0, y0) to (x1, y1), the next sketch.</summary>
    internal SketchCreateResult Line(double x0, double y0, double x1, double y1, string on = "front") =>
        Sketch(new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(x0, y0), End = P(x1, y1) } } }, on);

    internal static string Field(SwAgentException e) => (string)e.Error.Details!["field"]!;

    internal static string Check(SwAgentException e) => (string)e.Error.Details!["check"]!;
}

public class SurfaceExtrudeTests : SurfaceTestBase
{
    static SurfaceExtrudeRequest Open(double depth = 20) => new SurfaceExtrudeRequest { Sketch = "Sketch2", DepthMm = depth };

    [Fact]
    public void An_open_line_extruded_20_mm_is_600_mm2_bounded_by_the_line()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        var made = ExtrudeSurface(Open());
        Assert.Equal("Surface-Extrude1", made.Feature.Name);
        Assert.Contains("it made 1 surface body (Surface-Extrude1) of 600 mm²", made.Checks);
        Assert.Contains("its area is 600 mm²: the profile's 30 mm × 20 mm = 600 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        Assert.Equal((0, 1), (made.Change.SurfaceBodiesBefore, made.Change.SurfaceBodiesAfter));
        Assert.Equal(600, made.Change.SurfaceAreaAfterMm2, 9);
        var spec = doc.SurfaceExtrudes.Single().Spec;
        Assert.Equal((ExtrudeEnd.Blind, 20.0, false, false), (spec.End, spec.DepthMm, spec.Reverse, spec.CapEnds));
    }

    [Fact]
    public void A_half_circle_extruded_20_mm_is_200_pi_mm2()
    {
        Part();
        Sketch(new SketchGeometry { Arcs = new List<SketchArc> { new SketchArc { Id = "a", Center = P(0, 0), Start = P(10, 0), End = P(-10, 0) } } });
        var made = ExtrudeSurface(Open());
        Assert.Contains(made.Checks, c => c.StartsWith(FormattableString.Invariant($"its area is {200 * Math.PI:0.######} mm²")));
    }

    [Fact]
    public void A_capped_rectangle_is_its_sides_and_two_caps_and_closed()
    {
        var doc = Part();
        var made = ExtrudeSurface(new SurfaceExtrudeRequest { Sketch = "Sketch1", DepthMm = 10, CapEnds = true });
        Assert.Contains("its area is 2800 mm²: the profile's 120 mm × 10 mm + 2 caps of 800 mm² = 2800 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("it is closed: no open edges", made.Checks);
        Assert.DoesNotContain(made.Checks, c => c.Contains("lies on its open edges"));
        Assert.True(doc.SurfaceExtrudes.Single().Spec.CapEnds);
    }

    [Fact]
    public void Mid_plane_both_ways_and_up_to_a_plane_are_measured_as_far_as_they_can_be()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        var mid = ExtrudeSurface(new SurfaceExtrudeRequest { Sketch = "Sketch2", End = ExtrudeEnd.MidPlane, DepthMm = 20 });
        Assert.Contains(mid.Checks, c => c.StartsWith("its area is 600 mm²"));
        Assert.DoesNotContain(mid.Checks, c => c.Contains("open edges"));
        var both = ExtrudeSurface(new SurfaceExtrudeRequest { Sketch = "Sketch2", DepthMm = 20, Direction2 = new SurfaceExtrudeDirection { DepthMm = 5 } });
        Assert.Contains(both.Checks, c => c.StartsWith("its area is 750 mm²: the profile's 30 mm × 25 mm"));
        Assert.DoesNotContain(both.Checks, c => c.Contains("open edges"));
        var upTo = ExtrudeSurface(new SurfaceExtrudeRequest { Sketch = "Sketch2", End = ExtrudeEnd.UpToSurface, UpTo = "top" });
        Assert.DoesNotContain(upTo.Checks, c => c.StartsWith("its area is"));
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", upTo.Checks);
        Assert.NotNull(doc.SurfaceExtrudes.Last().Spec.UpTo);
        Assert.Equal(ExtrudeEnd.Blind, doc.SurfaceExtrudes[1].Spec.Direction2!.End);
    }

    [Fact]
    public void A_surface_of_the_wrong_area_is_rolled_back_and_its_sketch_kept()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        doc.SurfaceAreaError = 1; // 1.7e-3 of 600 mm²: past any tolerance this plan allows (at most 1e-4)
        var e = Fails(() => ExtrudeSurface(Open()));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("surface_area", Check(e));
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
        Assert.DoesNotContain(doc.Tree, f => f.Type == SurfaceFacts.ExtrudeType);
        Assert.NotNull(doc.FeatureByName("Sketch2"));
    }

    [Fact]
    public void A_surface_off_its_profile_without_a_body_of_another_type_or_left_open_is_rolled_back()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        doc.SurfaceEdgeMissMm = 0.001;
        Assert.Equal("boundary", Check(Fails(() => ExtrudeSurface(Open()))));
        doc.SurfaceEdgeMissMm = 0;
        doc.SurfaceMakesNoBody = true;
        Assert.Equal("surface_body", Check(Fails(() => ExtrudeSurface(Open()))));
        doc.SurfaceMakesNoBody = false;
        doc.FeatureTypeOverride = "Extrusion";
        Assert.Equal("feature_type", Check(Fails(() => ExtrudeSurface(Open()))));
        doc.FeatureTypeOverride = null;
        doc.CapsLeftOpen = true;
        Assert.Equal("closed", Check(Fails(() => ExtrudeSurface(new SurfaceExtrudeRequest { Sketch = "Sketch1", DepthMm = 10, CapEnds = true }))));
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
        Assert.DoesNotContain(doc.Tree, f => f.Name.StartsWith("Surface-Extrude", StringComparison.Ordinal));
    }

    [Fact]
    public void A_surface_that_changes_the_solids_is_rolled_back()
    {
        var doc = Part();
        Block();
        Line(0, 0, 30, 0);
        doc.SurfaceSolidVolumeMm3 = 5;
        Assert.Equal("volume_change", Check(Fails(() => ExtrudeSurface(Open()))));
        Assert.Equal(8000, doc.Mass()!.VolumeMm3, 9);
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
    }

    [Fact]
    public void SOLIDWORKS_making_no_surface_is_operation_failed()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        doc.FeatureRefuses = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => ExtrudeSurface(Open())).Code);
    }

    [Fact]
    public void Requests_that_cannot_make_a_surface_extrude_name_their_field()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        string F(SurfaceExtrudeRequest r) => Field(Fails(() => ExtrudeSurface(r)));
        SurfaceExtrudeRequest R(Action<SurfaceExtrudeRequest> set)
        {
            var r = new SurfaceExtrudeRequest { Sketch = "Sketch2" };
            set(r);
            return r;
        }
        Assert.Equal("end", F(R(r => r.End = ExtrudeEnd.ThroughAll)));
        Assert.Equal("end", F(R(r => r.End = ExtrudeEnd.UpToNext)));
        Assert.Equal("depth_mm", F(R(r => { })));
        Assert.Equal("depth_mm", F(R(r => { r.End = ExtrudeEnd.UpToSurface; r.UpTo = "top"; r.DepthMm = 5; })));
        Assert.Equal("up_to", F(R(r => r.End = ExtrudeEnd.UpToSurface)));
        Assert.Equal("up_to", F(R(r => { r.DepthMm = 5; r.UpTo = "top"; })));
        Assert.Equal("reverse", F(R(r => { r.End = ExtrudeEnd.MidPlane; r.DepthMm = 5; r.Reverse = true; })));
        Assert.Equal("direction2", F(R(r => { r.End = ExtrudeEnd.MidPlane; r.DepthMm = 5; r.Direction2 = new SurfaceExtrudeDirection { DepthMm = 5 }; })));
        Assert.Equal("/direction2/end", F(R(r => { r.DepthMm = 5; r.Direction2 = new SurfaceExtrudeDirection { End = ExtrudeEnd.MidPlane }; })));
        Assert.Equal("/direction2/depth_mm", F(R(r => { r.DepthMm = 5; r.Direction2 = new SurfaceExtrudeDirection(); })));
        Assert.Equal("/direction2/up_to", F(R(r => { r.DepthMm = 5; r.Direction2 = new SurfaceExtrudeDirection { End = ExtrudeEnd.UpToVertex }; })));
        Assert.Equal("cap_ends", F(R(r => { r.DepthMm = 5; r.CapEnds = true; })));
        Assert.Empty(doc.SurfaceExtrudes);
    }
}

public class SurfaceRevolveTests : SurfaceTestBase
{
    /// <summary>A 10 mm line 20 mm from a centerline on the y axis (Sketch2 after Part()).</summary>
    internal SketchCreateResult Wall() => Sketch(new SketchGeometry
    {
        Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(20, 0), End = P(20, 10) } },
        CenterLines = new List<SketchCenterLine> { new SketchCenterLine { Id = "axis", Start = P(0, 0), End = P(0, 40) } },
    });

    internal static string Ref(SketchCreateResult sketch, string id) => sketch.Ids.Single(i => i.Id == id).References[0];

    static string Area(double mm2) => FormattableString.Invariant($"its area is {mm2:0.######} mm²: Pappus'");

    [Fact]
    public void A_line_20_mm_from_the_axis_turned_a_full_turn_is_400_pi_mm2()
    {
        var doc = Part();
        var wall = Wall();
        var made = RevolveSurface(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(wall, "axis") });
        Assert.Equal("Surface-Revolve1", made.Feature.Name);
        Assert.Contains(made.Checks, c => c.StartsWith(Area(400 * Math.PI)));
        Assert.DoesNotContain(made.Checks, c => c.Contains("open edges"));
        var spec = doc.SurfaceRevolves.Single().Spec;
        Assert.Equal((360.0, false), (spec.AngleDeg, spec.Reverse));
    }

    [Fact]
    public void A_quarter_turn_is_100_pi_mm2_bounded_by_its_profile()
    {
        Part();
        var wall = Wall();
        var made = RevolveSurface(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(wall, "axis"), AngleDeg = 90, Reverse = true });
        Assert.Contains(made.Checks, c => c.StartsWith(Area(100 * Math.PI)));
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", made.Checks);
    }

    [Fact]
    public void A_drawn_line_used_as_the_axis_is_not_revolved_and_a_reference_axis_is_measured_too()
    {
        var doc = Part();
        var sketch = Sketch(new SketchGeometry
        {
            Lines = new List<SketchLine>
            {
                new SketchLine { Id = "l", Start = P(20, 0), End = P(20, 10) },
                new SketchLine { Id = "a", Start = P(0, 0), End = P(0, 40) },
            },
        });
        Assert.Contains(RevolveSurface(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(sketch, "a") }).Checks, c => c.StartsWith(Area(400 * Math.PI)));
        var axis = doc.AddFeature("Axis1", "RefAxis", ReferenceKind.Axis);
        axis.Info.Geometry = GeometryType.Line;
        axis.Info.Origin = new Point3(0, 0, 0);
        axis.Info.Axis = new Vector3(0, 1, 0);
        Wall();
        Assert.Contains(RevolveSurface(new SurfaceRevolveRequest { Sketch = "Sketch3", Axis = "Axis1", AngleDeg = 180 }).Checks, c => c.StartsWith(Area(200 * Math.PI)));
    }

    [Fact]
    public void A_revolve_of_the_wrong_area_is_rolled_back()
    {
        var doc = Part();
        var wall = Wall();
        doc.SurfaceAreaError = 1;
        Assert.Equal("surface_area", Check(Fails(() => RevolveSurface(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(wall, "axis") }))));
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
        Assert.DoesNotContain(doc.Tree, f => f.Type == SurfaceFacts.RevolveType);
    }

    [Fact]
    public void Requests_that_cannot_make_a_surface_revolve_name_their_field()
    {
        var doc = Part();
        var wall = Wall();
        var lone = Sketch(new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "a", Start = P(0, 0), End = P(0, 40) } } });
        var hole = Hole();
        string F(SurfaceRevolveRequest r) => Field(Fails(() => RevolveSurface(r)));
        Assert.Equal("angle_deg", F(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(wall, "axis"), AngleDeg = 0 }));
        Assert.Equal("angle_deg", F(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(wall, "axis"), AngleDeg = 361 }));
        Assert.Equal("axis", F(new SurfaceRevolveRequest { Sketch = "Sketch2", Axis = Ref(lone, "a") }));
        Assert.Equal("axis", F(new SurfaceRevolveRequest { Sketch = hole.Sketch.Name, Axis = Ref(hole, "hole") }));
        Assert.Equal("sketch", F(new SurfaceRevolveRequest { Sketch = lone.Sketch.Name, Axis = Ref(lone, "a") }));
        Assert.Empty(doc.SurfaceRevolves);
    }
}

public class SurfaceSweepTests : SurfaceTestBase
{
    /// <summary>The profile, a 10 mm line on front (Sketch2), and the path, a line on top from its start 50 mm along +z (Sketch3: on top, y runs along -z).</summary>
    void RungAndRail()
    {
        Line(0, 0, 10, 0);
        Line(0, 0, 0, -50, on: "top");
    }

    [Fact]
    public void A_line_swept_50_mm_along_its_normal_is_500_mm2_bounded_by_the_line()
    {
        var doc = Part();
        RungAndRail();
        var made = SweepSurface(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3" });
        Assert.Equal("Surface-Sweep1", made.Feature.Name);
        Assert.Contains("its area is 500 mm²: the profile's 10 mm × the path's 50 mm along its normal = 500 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", made.Checks);
        Assert.Same(doc.FeatureByName("Sketch3"), doc.SurfaceSweeps.Single().Spec.Path);
    }

    [Fact]
    public void Along_a_slanted_path_or_with_guides_only_the_boundary_is_checked()
    {
        var doc = Part();
        Line(0, 0, 10, 0);
        Line(0, 0, 50, -50, on: "top");
        Line(10, 0, 10, -50, on: "top");
        var slanted = SweepSurface(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3" });
        Assert.DoesNotContain(slanted.Checks, c => c.StartsWith("its area is"));
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", slanted.Checks);
        var guided = SweepSurface(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3", Guides = new List<string> { "Sketch4" } });
        Assert.DoesNotContain(guided.Checks, c => c.StartsWith("its area is"));
        Assert.Single(doc.SurfaceSweeps.Last().Spec.Guides);
    }

    [Fact]
    public void Along_a_closed_path_the_profile_is_not_a_boundary()
    {
        Part();
        Line(0, 0, 10, 0);
        var made = SweepSurface(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch1" });
        Assert.DoesNotContain(made.Checks, c => c.Contains("open edges"));
    }

    [Fact]
    public void A_sweep_of_the_wrong_area_or_off_its_profile_is_rolled_back()
    {
        var doc = Part();
        RungAndRail();
        doc.SurfaceAreaError = 1;
        Assert.Equal("surface_area", Check(Fails(() => SweepSurface(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3" }))));
        doc.SurfaceAreaError = 0;
        doc.SurfaceEdgeMissMm = 0.001;
        Assert.Equal("boundary", Check(Fails(() => SweepSurface(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3" }))));
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
    }

    [Fact]
    public void Requests_that_cannot_make_a_surface_sweep_name_their_field()
    {
        var doc = Part();
        Block();
        RungAndRail();
        string F(SurfaceSweepRequest r) => Field(Fails(() => SweepSurface(r)));
        Assert.Equal("path", F(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch2" }));
        Assert.Equal("path", F(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Boss-Extrude1" }));
        Assert.Equal("/guides/0", F(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3", Guides = new List<string> { "Sketch2" } }));
        Assert.Equal("/guides/1", F(new SurfaceSweepRequest { Profile = "Sketch2", Path = "Sketch3", Guides = new List<string> { "Sketch1", "Sketch1" } }));
        Assert.Empty(doc.SurfaceSweeps);
    }
}

public class SurfaceLoftTests : SurfaceTestBase
{
    /// <summary>Two 30 mm lines, on front (Sketch2) and on top (Sketch3).</summary>
    void Rails()
    {
        Line(0, 0, 30, 0);
        Line(0, 0, 30, 0, on: "top");
    }

    [Fact]
    public void A_loft_between_two_lines_is_bounded_by_both()
    {
        var doc = Part();
        Rails();
        var made = LoftSurface(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2", "Sketch3" } });
        Assert.Equal("Surface-Loft1", made.Feature.Name);
        Assert.Contains("it made 1 surface body (Surface-Loft1) of 300 mm²", made.Checks);
        Assert.Contains("the first and last profiles lie on its open edges, to 1e-6 mm", made.Checks);
        Assert.Equal(2, doc.SurfaceLofts.Single().Profiles.Count);
    }

    [Fact]
    public void Three_profiles_and_a_guide_are_handed_over_in_order()
    {
        var doc = Part();
        Rails();
        Line(0, 0, 30, 0, on: "right");
        Line(0, 0, 0, 30);
        LoftSurface(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2", "Sketch3", "Sketch4" }, Guides = new List<string> { "Sketch5" } });
        var spec = doc.SurfaceLofts.Single();
        Assert.Equal(new[] { "Sketch2", "Sketch3", "Sketch4" }, spec.Profiles.Select(p => ((FakeEntity)p).Info.Name));
        Assert.Equal("Sketch5", ((FakeEntity)spec.Guides.Single()).Info.Name);
    }

    [Fact]
    public void A_loft_off_its_profiles_is_rolled_back()
    {
        var doc = Part();
        Rails();
        doc.SurfaceEdgeMissMm = 0.001;
        Assert.Equal("boundary", Check(Fails(() => LoftSurface(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2", "Sketch3" } }))));
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
        Assert.DoesNotContain(doc.Tree, f => f.Type == SurfaceFacts.LoftType);
    }

    [Fact]
    public void Requests_that_cannot_make_a_surface_loft_name_their_field()
    {
        var doc = Part();
        Rails();
        string F(SurfaceLoftRequest r) => Field(Fails(() => LoftSurface(r)));
        Assert.Equal("profiles", F(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2" } }));
        Assert.Equal("/profiles/1", F(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2", "Sketch2" } }));
        Assert.Equal("/guides/0", F(new SurfaceLoftRequest { Profiles = new List<string> { "Sketch2", "Sketch3" }, Guides = new List<string> { "Sketch3" } }));
        Assert.Empty(doc.SurfaceLofts);
    }
}

public class SurfacePlanarTests : SurfaceTestBase
{
    /// <summary>The first <paramref name="count"/> edges of a 40 × 20 loop at z 10 (a block's top face), as model.find would name them.</summary>
    List<string> TopEdges(FakeDocument doc, int count = 4)
    {
        var corners = new[] { new Point3(0, 0, 10), new Point3(40, 0, 10), new Point3(40, 20, 10), new Point3(0, 20, 10) };
        return Enumerable.Range(0, count).Select(i =>
        {
            var a = corners[i];
            var b = corners[(i + 1) % 4];
            var edge = doc.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Line, LengthMm = SketchCurves.Distance(a, b), Feature = "Boss-Extrude1" });
            doc.Curves[edge] = new List<ModelCurve> { ModelCurve.Line(a, b) };
            return Services.References.Describe(doc, edge).Reference!;
        }).ToList();
    }

    [Fact]
    public void A_rectangle_makes_a_flat_800_mm2_surface_bounded_by_it()
    {
        var doc = Part();
        var made = Planar(new SurfacePlanarRequest { Sketch = "Sketch1" });
        Assert.Equal("Surface-Plane1", made.Feature.Name);
        Assert.Contains("every face it made is a plane", made.Checks);
        Assert.Contains("its area is 800 mm²: the region Sketch1's profile encloses = 800 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("its boundary lies on its open edges, to 1e-6 mm", made.Checks);
        Assert.Empty(doc.SurfacePlanars.Single().Edges);
    }

    [Fact]
    public void Four_edges_of_a_loop_make_its_800_mm2()
    {
        var doc = Part();
        var made = Planar(new SurfacePlanarRequest { Edges = TopEdges(doc) });
        Assert.Contains("its area is 800 mm²: the region its 4 edges bound = 800 mm², to 1e-6 relative", made.Checks);
        Assert.Null(doc.SurfacePlanars.Single().Sketch);
        Assert.Equal(4, doc.SurfacePlanars.Single().Edges.Count);
    }

    [Fact]
    public void A_profile_with_an_arc_is_bounded_but_not_measured()
    {
        Part();
        Sketch(new SketchGeometry
        {
            Arcs = new List<SketchArc> { new SketchArc { Id = "a", Center = P(0, 0), Start = P(10, 0), End = P(-10, 0) } },
            Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = P(-10, 0), End = P(10, 0) } },
        });
        var made = Planar(new SurfacePlanarRequest { Sketch = "Sketch2" });
        Assert.DoesNotContain(made.Checks, c => c.StartsWith("its area is"));
        Assert.Contains("its boundary lies on its open edges, to 1e-6 mm", made.Checks);
    }

    [Fact]
    public void A_planar_surface_that_is_curved_or_of_the_wrong_area_is_rolled_back()
    {
        var doc = Part();
        doc.PlanarFacesCurved = true;
        Assert.Equal("planar", Check(Fails(() => Planar(new SurfacePlanarRequest { Sketch = "Sketch1" }))));
        doc.PlanarFacesCurved = false;
        doc.SurfaceAreaError = 1;
        Assert.Equal("surface_area", Check(Fails(() => Planar(new SurfacePlanarRequest { Sketch = "Sketch1" }))));
        Assert.Equal((0, 0.0), doc.SurfaceSummary());
        Assert.DoesNotContain(doc.Tree, f => f.Type == SurfaceFacts.PlanarType);
    }

    [Fact]
    public void Requests_that_cannot_make_a_planar_surface_name_their_field()
    {
        var doc = Part();
        Line(0, 0, 30, 0);
        var edges = TopEdges(doc);
        string F(SurfacePlanarRequest r) => Field(Fails(() => Planar(r)));
        Assert.Equal("sketch", F(new SurfacePlanarRequest()));
        Assert.Equal("sketch", F(new SurfacePlanarRequest { Sketch = "Sketch1", Edges = edges }));
        Assert.Equal("sketch", F(new SurfacePlanarRequest { Sketch = "Sketch2" }));
        Assert.Equal("edges", F(new SurfacePlanarRequest { Edges = new List<string>() }));
        Assert.Equal("edges", F(new SurfacePlanarRequest { Edges = edges.Take(3).ToList() }));
        Assert.Equal("/edges/1", F(new SurfacePlanarRequest { Edges = new List<string> { edges[0], edges[0] } }));
        Assert.Empty(doc.SurfacePlanars);
    }
}
