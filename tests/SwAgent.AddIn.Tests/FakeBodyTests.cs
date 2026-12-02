using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeBodyTests
{
    [Fact]
    public void A_fake_part_lists_its_bodies_and_counts_its_surfaces()
    {
        var doc = FakeDocument.Part("p.SLDPRT");
        doc.AddCube("A", 0);
        doc.AddCube("B", 10);
        doc.AddBody("Surface-Plane1", BodyKind.Surface, 0, new Point3(5, 5, 0), FakeDocument.BoxOf(0, 0, 0, 10, 10, 0), areaMm2: 100);
        Assert.Equal(new[] { "A", "B", "Surface-Plane1" }, doc.ListBodies().Select(b => b.Name));
        Assert.Equal(2, doc.SolidBodyCount());
        Assert.Equal((1, 100.0), doc.SurfaceSummary());
        Assert.Equal(16000, doc.Mass()!.VolumeMm3);
        Assert.Equal(ReferenceKind.Body, doc.KindOf(doc.ListBodies()[0].Body));
        Assert.Equal(6, doc.TopologyOf(doc.ListBodies()[0].Body, TopologyKind.Face).Count);
    }

    [Fact]
    public void A_body_feature_rewrites_the_bodies_and_deleting_it_puts_them_back()
    {
        var doc = FakeDocument.Part("p.SLDPRT");
        doc.MassProperties = new ModelMassResult();
        var a = doc.AddCube("A", 0);
        doc.AddCube("B", 10);
        doc.Booleans = new BooleanOutcome(12000, 1);
        var feature = doc.Combine(BodyBoolean.Add, a.Entity, new List<object> { doc.Shapes[1].Entity });
        Assert.NotNull(feature);
        Assert.Equal(new[] { "Combine1" }, doc.ListBodies().Select(b => b.Name));
        Assert.Equal(12000, doc.Mass()!.VolumeMm3);
        doc.Delete(feature!, children: false, absorbed: false);
        Assert.Equal(new[] { "A", "B" }, doc.ListBodies().Select(b => b.Name));
        Assert.Equal(16000, doc.Mass()!.VolumeMm3);
    }
}
