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
