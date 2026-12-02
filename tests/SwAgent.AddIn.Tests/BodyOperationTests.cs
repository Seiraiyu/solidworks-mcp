using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// A part with two 20 mm cubes that overlap by 10 mm, A (x 0 to 20, centre (10, 10, 10)) and B (x 10 to 30, centre (20,
/// 10, 10)): 8000 mm³ each, 12000 mm³ added, 4000 mm³ subtracted or in common.
/// </summary>
public class BodyOperationTests : FeatureTestBase
{
    readonly FakeDocument _part;

    public BodyOperationTests()
    {
        _part = Part();
        _part.AddCube("A", 0);
        _part.AddCube("B", 10);
    }

    BodyListResult List(BodyKind? kind = null) => Run(new BodyListOperation(Services), new BodyListRequest { Kind = kind });

    [Fact]
    public void Bodies_are_listed_with_references_volumes_and_centres()
    {
        _part.AddBody("Surface-Plane1", BodyKind.Surface, 0, new Point3(5, 5, 0), FakeDocument.BoxOf(0, 0, 0, 10, 10, 0), areaMm2: 100, hidden: true);
        var r = List();
        Assert.Equal(new[] { "A", "B", "Surface-Plane1" }, r.Bodies.Select(b => b.Name));
        Assert.All(r.Bodies, b => Assert.StartsWith("r1.body.", b.Reference));
        Assert.Equal(8000, r.Bodies[0].VolumeMm3);
        Assert.Equal(20, r.Bodies[1].Centroid.X);
        Assert.True(r.Bodies[2].Hidden);
        Assert.Null(r.Bodies[2].VolumeMm3);
        Assert.Equal(new[] { "Surface-Plane1" }, List(BodyKind.Surface).Bodies.Select(b => b.Name));
    }

    [Fact]
    public void An_assembly_has_no_bodies_to_list()
    {
        Sw.Track(new FakeDocument("a.SLDASM", PathOf("a.SLDASM"), DocumentType.Assembly));
        var e = Fails(() => Run(new BodyListOperation(Services), new BodyListRequest { Document = "a.SLDASM" }));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
    }

    [Fact]
    public void Model_find_searches_one_body()
    {
        string b = List().Bodies[1].Reference!;
        var r = Run(new ModelFindOperation(Services), new ModelFindRequest { Kind = TopologyKind.Face, Body = b });
        Assert.Equal(6, r.Entities.Count);
        Assert.All(r.Entities, f => Assert.Equal("B", f.Feature));
        var byName = Run(new ModelFindOperation(Services), new ModelFindRequest { Kind = TopologyKind.Face, Body = "A" });
        Assert.All(byName.Entities, f => Assert.Equal("A", f.Feature));
    }
}
