using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeMaterialTests
{
    const string Install = @"C:\db\solidworks materials.sldmat";

    static FakeDocument Block()
    {
        var fake = FakeDocument.Part("block.SLDPRT");
        fake.Configurations.Add("Long");
        fake.SolidBodyList.Add(new FakeBody { Name = "Block", VolumeMm3 = 8000 });
        fake.SolidBodyList.Add(new FakeBody { Name = "Cube", VolumeMm3 = 1000 });
        fake.Densities["AISI 1020"] = 7900;
        fake.Densities["Copper"] = 8900;
        return fake;
    }

    [Fact]
    public void A_configurations_material_and_a_bodys_own_weigh_the_active_configuration()
    {
        var fake = Block();
        ISwDocument doc = fake;
        doc.SetMaterial("Default", Install, "AISI 1020");
        Assert.Equal(("AISI 1020", "solidworks materials"), (doc.MaterialOf("Default")!.Name, doc.MaterialOf("Default")!.Database));
        Assert.Null(doc.MaterialOf("Long"));
        Assert.Equal(71.1, doc.Mass()!.MassG, 6);
        Assert.Null(doc.SetBodyMaterial("Default", "Cube", Install, "Copper"));
        Assert.Equal(72.1, doc.Mass()!.MassG, 6);
        Assert.Equal(new[] { "", "Copper" }, doc.BodyMaterials("Default").Select(b => b.Material));
        Assert.Equal(new[] { 8000.0, 1000.0 }, doc.BodyMaterials("Long").Select(b => b.VolumeMm3));
        Assert.Equal(2, doc.SolidBodyCount());
        Assert.True(fake.Document.Dirty);
    }

    [Fact]
    public void An_empty_name_removes_and_an_unknown_body_says_so()
    {
        ISwDocument doc = Block();
        doc.SetMaterial("Default", Install, "AISI 1020");
        doc.SetMaterial("Default", "", "");
        Assert.Null(doc.MaterialOf("Default"));
        Assert.Equal("no_such_body", doc.SetBodyMaterial("Default", "Sphere", Install, "Copper"));
    }
}
