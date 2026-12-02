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
