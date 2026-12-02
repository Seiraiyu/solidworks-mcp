using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public abstract class SurfaceEditTestBase : SurfaceTestBase
{
    internal FeatureResult Offset(SurfaceOffsetRequest request) => Run(new SurfaceOffsetOperation(Services), request);

    internal static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    internal FeatureResult Thicken(SurfaceThickenRequest request) => Run(new SurfaceThickenOperation(Services), request);

    internal FeatureResult Fill(SurfaceFillRequest request) => Run(new SurfaceFillOperation(Services), request);

    internal FeatureResult Trim(SurfaceTrimRequest request) => Run(new SurfaceTrimOperation(Services), request);

    internal FeatureResult Knit(SurfaceKnitRequest request) => Run(new SurfaceKnitOperation(Services), request);

    /// <summary>A 20 mm cube's walls (1600 mm², open top and bottom), floor and lid (400 mm² each), three surface bodies.</summary>
    internal static void Cube(FakeDocument doc)
    {
        doc.AddSurface("walls", 1600, FakeDocument.Square(200, 0, 20).Concat(FakeDocument.Square(200, 0, 20, 20)).ToArray());
        doc.AddSurface("floor", 400, FakeDocument.Square(200, 0, 20));
        doc.AddSurface("lid", 400, FakeDocument.Square(200, 0, 20, 20));
    }
}

public class SurfaceOffsetTests : SurfaceEditTestBase
{
    [Fact]
    public void A_planar_face_offset_5_mm_keeps_its_area_and_its_boundary_is_5_mm_off()
    {
        var doc = Part();
        var made = Offset(new SurfaceOffsetRequest { Faces = new List<string> { Face(doc) }, DistanceMm = 5 });
        Assert.Equal("Surface-Offset1", made.Feature.Name);
        Assert.Contains("it made 1 surface body (Surface-Offset1) of 800 mm²", made.Checks);
        Assert.Contains("its area is 800 mm²: the planar face's area, offset = 800 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("its boundary lies 5 mm from the faces it offset, to 1e-6 mm", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        var call = doc.SurfaceOffsets.Single();
        Assert.Equal((1, 5.0, false), (call.Faces.Count, call.DistanceMm, call.Reverse));
    }

    [Fact]
    public void A_copy_keeps_its_faces_area()
    {
        var doc = Part();
        var made = Offset(new SurfaceOffsetRequest { Faces = new List<string> { Face(doc), Face(doc) }, DistanceMm = 0 });
        Assert.Contains("its area is 1600 mm²: its 2 faces' area, copied = 1600 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("its boundary lies 0 mm from the faces it offset, to 1e-6 mm", made.Checks);
    }

    [Fact]
    public void A_curved_face_is_checked_by_its_distance_alone()
    {
        var doc = Part();
        string face = Services.References.Describe(doc, doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Cylinder, AreaMm2 = 500, RadiusMm = 10, Feature = "Boss-Extrude1" })).Reference!;
        var made = Offset(new SurfaceOffsetRequest { Faces = new List<string> { face }, DistanceMm = 2, Reverse = true });
        Assert.DoesNotContain(made.Checks, c => c.StartsWith("its area is"));
        Assert.Contains("its boundary lies 2 mm from the faces it offset, to 1e-6 mm", made.Checks);
        Assert.True(doc.SurfaceOffsets.Single().Reverse);
    }

    [Fact]
    public void A_boundary_off_the_distance_is_rolled_back()
    {
        var doc = Part();
        doc.SurfaceEdgeMissMm = 0.01;
        var e = Assert.Throws<SwAgentException>(() => Offset(new SurfaceOffsetRequest { Faces = new List<string> { Face(doc) }, DistanceMm = 5 }));
        Assert.Equal((ErrorCode.VerificationFailed, "offset_distance"), (e.Code, Check(e)));
        Assert.Empty(doc.ListBodies());
    }

    [Theory]
    [InlineData(-1.0, false, "distance_mm")]
    [InlineData(0.0, true, "reverse")]
    public void Wrong_offsets_are_refused(double distance, bool reverse, string field)
    {
        var doc = Part();
        var e = Assert.Throws<SwAgentException>(() => Offset(new SurfaceOffsetRequest { Faces = new List<string> { Face(doc) }, DistanceMm = distance, Reverse = reverse }));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        Assert.Empty(doc.SurfaceOffsets);
    }
}

public class SurfaceKnitTests : SurfaceEditTestBase
{
    static SurfaceKnitRequest Of(params string[] bodies) => new SurfaceKnitRequest { Bodies = bodies.ToList() };

    [Fact]
    public void Two_bodies_knit_into_one_of_their_area()
    {
        var doc = Part();
        Cube(doc);
        var made = Knit(Of("walls", "floor"));
        Assert.Equal("Surface-Knit1", made.Feature.Name);
        Assert.Contains("it knitted 2 bodies into one (Surface-Knit1)", made.Checks);
        Assert.Contains("its area is 2000 mm²: the area of the bodies it knitted = 2000 mm², to 1e-6 relative", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        Assert.Equal((3, 2), (made.Change.SurfaceBodiesBefore, made.Change.SurfaceBodiesAfter));
        var spec = doc.SurfaceKnits.Single().Spec;
        Assert.Equal((false, (double?)null), (spec.FormSolid, spec.GapToleranceMm));
    }

    [Fact]
    public void A_closed_set_knits_into_a_solid()
    {
        var doc = Part();
        Cube(doc);
        var request = Of("walls", "floor", "lid");
        request.FormSolid = true;
        request.GapToleranceMm = 0.01;
        var made = Knit(request);
        Assert.Contains("it knitted 3 bodies into a solid (Surface-Knit1) of 8000 mm³", made.Checks);
        Assert.Contains("its area is 2400 mm²: the area of the bodies it knitted = 2400 mm², to 1e-6 relative", made.Checks);
        Assert.Contains("the part's solid volume grew by exactly its volume: 0 -> 8000 mm³", made.Checks);
        Assert.Equal((0, 1, 0), (made.Change.BodiesBefore, made.Change.BodiesAfter, made.Change.SurfaceBodiesAfter));
        var spec = doc.SurfaceKnits.Single().Spec;
        Assert.Equal((true, (double?)0.01), (spec.FormSolid, spec.GapToleranceMm));
    }

    [Fact]
    public void A_knit_asked_for_a_solid_that_stays_open_names_its_open_edges_and_is_rolled_back()
    {
        var doc = Part();
        Cube(doc);
        doc.KnitStaysOpen = true;
        var request = Of("walls", "floor");
        request.FormSolid = true;
        var e = Assert.Throws<SwAgentException>(() => Knit(request));
        Assert.Equal((ErrorCode.VerificationFailed, "form_solid"), (e.Code, Check(e)));
        Assert.Contains("did not close into a solid: 1 surface body is left, with 1 open edge (20 mm)", e.Message);
        Assert.Equal(new[] { "floor", "lid", "walls" }, doc.ListBodies().Select(b => b.Name).OrderBy(n => n));
    }

    [Fact]
    public void A_knit_that_leaves_two_bodies_or_loses_area_is_rolled_back()
    {
        var doc = Part();
        Cube(doc);
        doc.KnitLeavesApart = true;
        Assert.Equal("one_body", Check(Assert.Throws<SwAgentException>(() => Knit(Of("walls", "floor")))));
        doc.KnitLeavesApart = false;
        doc.SurfaceAreaError = 1;
        Assert.Equal("surface_area", Check(Assert.Throws<SwAgentException>(() => Knit(Of("walls", "floor")))));
        Assert.Equal(3, doc.ListBodies().Count);
    }

    [Fact]
    public void Wrong_knits_are_refused()
    {
        var doc = Part();
        Cube(doc);
        doc.AddBody("block", BodyKind.Solid, 8000, Q(10, 10, 10), null);
        Assert.Equal("bodies", Field(Assert.Throws<SwAgentException>(() => Knit(Of("walls")))));
        Assert.Equal("/bodies/1", Field(Assert.Throws<SwAgentException>(() => Knit(Of("walls", "block")))));
        var wide = Of("walls", "floor");
        wide.GapToleranceMm = 2;
        Assert.Equal("gap_tolerance_mm", Field(Assert.Throws<SwAgentException>(() => Knit(wide))));
        Assert.Empty(doc.SurfaceKnits);
    }
}

public class SurfaceTrimTests : SurfaceEditTestBase
{
    static SurfaceTrimRequest ByRight(params Point3[] keep) => new SurfaceTrimRequest { Bodies = new List<string> { "pad" }, Tool = "right", Keep = keep.ToList() };

    [Fact]
    public void A_trim_keeps_less_area_and_the_piece_asked()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 140, 40));
        var made = Trim(ByRight(Q(85, 160, 0)));
        Assert.Equal("Surface-Trim1", made.Feature.Name);
        Assert.Contains("it cut the surfaces' area from 1600 to 1200 mm²", made.Checks);
        Assert.Contains("each of the 1 keep points lies on a surface it kept, to 1e-6 mm", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        var call = doc.SurfaceTrims.Single();
        Assert.Equal(ReferenceKind.Plane, doc.Describe(call.Tool).Kind);
        Assert.Equal(85, call.Keep.Single().X);
    }

    [Fact]
    public void A_surface_body_cuts_as_a_tool()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 140, 40));
        var blade = doc.AddSurface("blade", 400);
        Trim(new SurfaceTrimRequest { Bodies = new List<string> { "pad" }, Tool = "blade", Keep = new List<Point3> { Q(85, 160, 0) } });
        Assert.Same(blade.Entity, doc.SurfaceTrims.Single().Tool);
    }

    [Fact]
    public void A_trim_that_cuts_nothing_or_keeps_another_piece_is_rolled_back()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 140, 40));
        doc.TrimKeeps = 1;
        Assert.Equal("trimmed", Check(Assert.Throws<SwAgentException>(() => Trim(ByRight(Q(85, 160, 0))))));
        doc.TrimKeeps = 0.75;
        doc.TrimKeepMissMm = 15;
        Assert.Equal("kept", Check(Assert.Throws<SwAgentException>(() => Trim(ByRight(Q(85, 160, 0))))));
        var pad = doc.ListBodies().Single();
        Assert.Equal(("pad", 1600.0), (pad.Name, pad.AreaMm2));
    }

    [Fact]
    public void Wrong_trims_are_refused()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 140, 40));
        doc.AddBody("far", BodyKind.Surface, 0, Q(0, 0, 0), null, areaMm2: 100);
        Assert.Equal("keep", Field(Assert.Throws<SwAgentException>(() => Trim(ByRight()))));
        Assert.Equal("/keep/0", Field(Assert.Throws<SwAgentException>(() => Trim(new SurfaceTrimRequest { Bodies = new List<string> { "far" }, Tool = "right", Keep = new List<Point3> { Q(85, 160, 0) } }))));
        Assert.Equal("tool", Field(Assert.Throws<SwAgentException>(() => Trim(new SurfaceTrimRequest { Bodies = new List<string> { "pad" }, Tool = "pad", Keep = new List<Point3> { Q(85, 160, 0) } }))));
        Assert.Empty(doc.SurfaceTrims);
    }
}

public class SurfaceFillTests : SurfaceEditTestBase
{
    /// <summary>A 40 × 20 tube 10 mm tall, open at both ends (1200 mm²); its top edges' references.</summary>
    List<string> Tube(FakeDocument doc)
    {
        var tube = doc.AddSurface("tube", 1200, FakeDocument.Rectangle(140, 60, 40, 20).Concat(FakeDocument.Rectangle(140, 60, 40, 20, 10)).ToArray());
        return doc.OpenEdges(tube.Entity).Skip(4).Select(e => Services.References.Describe(doc, e).Reference!).ToList();
    }

    [Fact]
    public void A_fill_is_a_new_surface_bounded_by_exactly_its_edges()
    {
        var doc = Part();
        var made = Fill(new SurfaceFillRequest { Edges = Tube(doc) });
        Assert.Equal("Surface-Fill1", made.Feature.Name);
        Assert.Contains("it made 1 surface body (Surface-Fill1) of 800 mm²", made.Checks);
        Assert.Contains("the boundary lies on its open edges, to 1e-6 mm", made.Checks);
        Assert.Contains("its open edges are the boundary's 120 mm, no more", made.Checks);
        Assert.Contains(made.Checks, c => c.StartsWith("the volume stayed"));
        var spec = doc.SurfaceFills.Single().Spec;
        Assert.Equal((FillContinuity.Contact, false), (spec.Continuity, spec.Merge));
    }

    [Fact]
    public void A_merged_fill_closes_the_boundary_off()
    {
        var doc = Part();
        var made = Fill(new SurfaceFillRequest { Edges = Tube(doc), Merge = true, Continuity = FillContinuity.Tangent });
        Assert.Contains("merged, it closed the boundary off: the surfaces' open edges went from 240 to 120 mm", made.Checks);
        Assert.Equal(FillContinuity.Tangent, doc.SurfaceFills.Single().Spec.Continuity);
    }

    [Fact]
    public void A_fill_off_its_boundary_or_a_merge_that_leaves_it_open_is_rolled_back()
    {
        var doc = Part();
        var edges = Tube(doc);
        doc.SurfaceEdgeMissMm = 0.01;
        Assert.Equal("boundary", Check(Assert.Throws<SwAgentException>(() => Fill(new SurfaceFillRequest { Edges = edges }))));
        doc.SurfaceEdgeMissMm = 0;
        doc.FillLeavesOpen = true;
        Assert.Equal("merged", Check(Assert.Throws<SwAgentException>(() => Fill(new SurfaceFillRequest { Edges = edges, Merge = true }))));
        var tube = doc.ListBodies().Single();
        Assert.Equal(8, doc.OpenEdges(tube.Body).Count);
    }

    [Fact]
    public void Edges_that_do_not_close_a_loop_are_refused()
    {
        var doc = Part();
        var edges = Tube(doc);
        var e = Assert.Throws<SwAgentException>(() => Fill(new SurfaceFillRequest { Edges = edges.Take(3).ToList() }));
        Assert.Equal((ErrorCode.InvalidArgument, "edges"), (e.Code, Field(e)));
        Assert.Empty(doc.SurfaceFills);
    }
}

public class SurfaceThickenTests : SurfaceEditTestBase
{
    [Fact]
    public void A_planar_surface_thickened_2_mm_is_its_area_times_the_thickness()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 60, 40));
        var made = Thicken(new SurfaceThickenRequest { Body = "pad", ThicknessMm = 2 });
        Assert.Equal("Thicken1", made.Feature.Name);
        Assert.Contains("it grew a new solid (Thicken1) by 3200 mm³", made.Checks);
        Assert.Contains("its volume is 3200 mm³: pad's 1600 mm² × 2 mm = 3200 mm³, to 1e-6 relative", made.Checks);
        Assert.Equal((0, 1), (made.Change.BodiesBefore, made.Change.BodiesAfter));
        var spec = doc.SurfaceThickens.Single().Spec;
        Assert.Equal((2.0, ThickenSide.One, false), (spec.ThicknessMm, spec.Side, spec.FromEnclosed));
    }

    [Fact]
    public void A_cylindrical_surface_is_held_to_Steiners_bound()
    {
        var doc = Part();
        var half = doc.AddSurface("half", 200 * Math.PI);
        half.Faces.ForEach(f => { f.Info.Geometry = GeometryType.Cylinder; f.Info.RadiusMm = 10; });
        doc.ThickenVolumeError = 40 * Math.PI;
        var made = Thicken(new SurfaceThickenRequest { Body = "half", ThicknessMm = 2, Side = ThickenSide.Other });
        Assert.Contains(made.Checks, c => c.StartsWith("its volume is 1382.300768 mm³, within half's 628.318531 mm² × 2 mm × (1 ± 2 / (2 × 10 mm))"));
        Assert.Equal(ThickenSide.Other, doc.SurfaceThickens.Single().Spec.Side);
    }

    [Fact]
    public void Another_surface_is_measured_not_predicted()
    {
        var doc = Part();
        var dome = doc.AddSurface("dome", 300);
        dome.Faces.ForEach(f => f.Info.Geometry = GeometryType.Sphere);
        var made = Thicken(new SurfaceThickenRequest { Body = "dome", ThicknessMm = 1 });
        Assert.Contains("its volume is not predicted: dome's faces are not all planes and cylinders", made.Checks);
    }

    [Fact]
    public void A_volume_off_the_prediction_is_rolled_back()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 60, 40));
        doc.ThickenVolumeError = 1;
        var e = Assert.Throws<SwAgentException>(() => Thicken(new SurfaceThickenRequest { Body = "pad", ThicknessMm = 2 }));
        Assert.Equal((ErrorCode.VerificationFailed, "volume"), (e.Code, Check(e)));
        Assert.Equal(BodyKind.Surface, doc.ListBodies().Single().Kind);
    }

    [Fact]
    public void A_closed_surface_fills_the_volume_it_encloses()
    {
        var doc = Part();
        doc.AddSurface("box", 2400);
        var made = Thicken(new SurfaceThickenRequest { Body = "box", FormSolidFromEnclosed = true });
        Assert.Contains("it grew a new solid (Thicken1) by 8000 mm³", made.Checks);
        Assert.Contains("its area is 2400 mm²: the area of box, which it encloses = 2400 mm², to 1e-6 relative", made.Checks);
        Assert.True(doc.SurfaceThickens.Single().Spec.FromEnclosed);
    }

    [Fact]
    public void Wrong_thickens_are_refused()
    {
        var doc = Part();
        doc.AddSurface("pad", 1600, FakeDocument.Square(60, 60, 40));
        doc.AddBody("block", BodyKind.Solid, 8000, Q(10, 10, 10), null);
        Assert.Equal("body", Field(Assert.Throws<SwAgentException>(() => Thicken(new SurfaceThickenRequest { Body = "block", ThicknessMm = 2 }))));
        Assert.Equal("thickness_mm", Field(Assert.Throws<SwAgentException>(() => Thicken(new SurfaceThickenRequest { Body = "pad" }))));
        Assert.Equal("body", Field(Assert.Throws<SwAgentException>(() => Thicken(new SurfaceThickenRequest { Body = "pad", FormSolidFromEnclosed = true }))));
        Assert.Equal("thickness_mm", Field(Assert.Throws<SwAgentException>(() => Thicken(new SurfaceThickenRequest { Body = "pad", ThicknessMm = 2, FormSolidFromEnclosed = true }))));
        Assert.Empty(doc.SurfaceThickens);
    }
}
