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

    /// <summary>A 3 mm circle at (15, 10): through all, it cuts both cubes where they overlap.</summary>
    SketchCreateResult Hole3() => Sketch(new SketchGeometry { Circles = new List<SketchCircle> { new SketchCircle { Id = "hole", Center = P(15, 10), RadiusMm = 3 } } });

    [Fact]
    public void A_cut_scoped_to_one_body_leaves_the_other_alone_and_says_so()
    {
        var hole = Hole3();
        var r = Extrude(new FeatureExtrudeRequest { Sketch = hole.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll, Bodies = new List<string> { "A" } });
        Assert.Equal("Cut-Extrude1", _part.Scopes[0].Feature);
        Assert.Equal(new List<string> { "A" }, _part.Scopes[0].Bodies);
        Assert.Contains(r.Checks, c => c.Contains("outside the scope (B)"));
    }

    [Fact]
    public void A_scope_SOLIDWORKS_ignores_is_rolled_back()
    {
        var hole = Hole3();
        _part.OnScope = () => _part.Shapes[1].VolumeMm3 -= 565.487;
        var e = Fails(() => Extrude(new FeatureExtrudeRequest { Sketch = hole.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll, Bodies = new List<string> { "A" } }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("B, which is outside", e.Message);
        Assert.DoesNotContain(_part.Tree, f => f.Name == "Cut-Extrude1");
    }

    [Fact]
    public void A_scope_SOLIDWORKS_refuses_is_rolled_back()
    {
        var hole = Hole3();
        _part.ScopeRefused = true;
        var e = Fails(() => Extrude(new FeatureExtrudeRequest { Sketch = hole.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll, Bodies = new List<string> { "A" } }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.DoesNotContain(_part.Tree, f => f.Name == "Cut-Extrude1");
    }

    [Fact]
    public void A_scope_is_refused_for_a_boss_that_does_not_merge_and_for_a_surface()
    {
        _part.AddBody("Surface-Plane1", BodyKind.Surface, 0, new Point3(5, 5, 0), null, areaMm2: 100);
        var e = Fails(() => Extrude(new FeatureExtrudeRequest { Sketch = "Sketch1", DepthMm = 5, Merge = false, Bodies = new List<string> { "A" } }));
        Assert.Equal(("bodies", ErrorCode.InvalidArgument), ((string)e.Error.Details!["field"]!, e.Code));
        var surface = Fails(() => Extrude(new FeatureExtrudeRequest { Sketch = "Sketch1", DepthMm = 5, Bodies = new List<string> { "Surface-Plane1" } }));
        Assert.Contains("surface body", surface.Message);
        Assert.Empty(_part.Scopes);
    }

    [Fact]
    public void A_revolve_takes_a_scope_too()
    {
        var tube = Tube();
        Revolve(new FeatureRevolveRequest { Sketch = tube.Sketch.Name, Axis = tube.Ids.Single(i => i.Id == "axis").References[0], Bodies = new List<string> { "B" } });
        Assert.Equal(new List<string> { "B" }, _part.Scopes.Single().Bodies);
    }
}
