using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeSurfaceEditTests : FeatureTestBase
{
    [Fact]
    public void A_fake_knit_replaces_its_bodies_with_one_and_goes_with_its_feature()
    {
        var doc = Part();
        var walls = doc.AddSurface("walls", 1600, FakeDocument.Square(0, 0, 20).Concat(FakeDocument.Square(0, 0, 20, 20)).ToArray());
        var floor = doc.AddSurface("floor", 400, FakeDocument.Square(0, 0, 20));
        Assert.Equal(8, doc.OpenEdges(walls.Entity).Count);
        var knit = (FakeEntity)doc.SurfaceKnit(new object[] { walls.Entity, floor.Entity }, new SurfaceKnitSpec())!;
        var body = Assert.Single(doc.ListBodies());
        Assert.Equal((knit.Info.Name, BodyKind.Surface, 2000.0), (body.Name, body.Kind, body.AreaMm2));
        doc.Delete(knit, children: false, absorbed: false);
        Assert.Equal(new[] { "floor", "walls" }, doc.ListBodies().Select(b => b.Name).OrderBy(n => n));
    }

    [Fact]
    public void A_fake_thicken_turns_a_surface_into_a_solid_of_area_times_thickness()
    {
        var doc = Part();
        var pad = doc.AddSurface("pad", 1600, FakeDocument.Square(60, 60, 40));
        doc.SurfaceThicken(pad.Entity, new SurfaceThickenSpec { ThicknessMm = 2 });
        var solid = Assert.Single(doc.ListBodies());
        Assert.Equal((BodyKind.Solid, 3200.0), (solid.Kind, solid.VolumeMm3));
        Assert.Equal(1, doc.SolidBodyCount());
        Assert.Equal(3200, doc.Mass()!.VolumeMm3, 9);
    }

    [Fact]
    public void An_unmerged_fake_fill_is_bounded_by_its_edges_and_a_merged_one_closes_them()
    {
        var doc = Part();
        var tube = doc.AddSurface("tube", 1600, FakeDocument.Square(0, 0, 20).Concat(FakeDocument.Square(0, 0, 20, 20)).ToArray());
        var top = doc.OpenEdges(tube.Entity).Skip(4).ToList();
        var fill = (FakeEntity)doc.SurfaceFill(top, new SurfaceFillSpec())!;
        var made = doc.ListBodies().Single(b => b.Name == fill.Info.Name);
        Assert.Equal(400, made.AreaMm2, 9);
        Assert.Equal(80, SurfaceAreas.Length(doc.OpenEdges(made.Body).SelectMany(e => doc.CurvesOf(e))), 9);
        doc.Delete(fill, children: false, absorbed: false);
        doc.SurfaceFill(top, new SurfaceFillSpec { Merge = true });
        Assert.Equal(4, doc.OpenEdges(tube.Entity).Count);
    }
}
