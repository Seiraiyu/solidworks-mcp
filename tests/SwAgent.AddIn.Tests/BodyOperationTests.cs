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

    BodyChangeResult Combine(BodyBoolean op, string? main, params string[] bodies) =>
        Run(new BodyCombineOperation(Services), new BodyCombineRequest { Operation = op, Main = main, Bodies = bodies.ToList() });

    [Fact]
    public void Adding_two_bodies_gives_the_modellers_volume()
    {
        _part.Booleans = new BooleanOutcome(12000, 1);
        var r = Combine(BodyBoolean.Add, null, "A", "B");
        Assert.Equal("combine add A,B", _part.BodyCalls.Single());
        Assert.Equal(12000, Assert.Single(r.Bodies).VolumeMm3);
        Assert.Equal("Combine1", r.Feature.Name);
        Assert.Equal((2, 1), (r.Change.BodiesBefore, r.Change.BodiesAfter));
        Assert.Contains(r.Checks, c => c.Contains("the modeller's"));
    }

    [Fact]
    public void Subtracting_takes_the_bodies_from_main()
    {
        _part.Booleans = new BooleanOutcome(4000, 1);
        var r = Combine(BodyBoolean.Subtract, "A", "B");
        Assert.Equal("combine subtract A,B", _part.BodyCalls.Single());
        Assert.Equal(4000, Assert.Single(r.Bodies).VolumeMm3);
    }

    [Fact]
    public void A_combine_that_differs_from_the_modeller_is_rolled_back()
    {
        _part.Booleans = new BooleanOutcome(4000, 1);
        _part.CombineMakes = new BooleanOutcome(4100, 1);
        var e = Fails(() => Combine(BodyBoolean.Common, null, "A", "B"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal(new[] { "A", "B" }, _part.ListBodies().Select(b => b.Name));
    }

    [Fact]
    public void Without_the_modeller_the_bounds_still_hold()
    {
        _part.Booleans = null;
        _part.CombineMakes = new BooleanOutcome(17000, 1);
        var e = Fails(() => Combine(BodyBoolean.Add, null, "A", "B"));
        Assert.Contains("more than the bodies' sum", e.Message);
        _part.CombineMakes = new BooleanOutcome(12000, 1);
        Assert.Contains(Combine(BodyBoolean.Add, null, "A", "B").Checks, c => c.Contains("bounds only"));
    }

    [Theory]
    [InlineData(BodyBoolean.Add, "A", "B", "main")]
    [InlineData(BodyBoolean.Subtract, null, "B", "main")]
    [InlineData(BodyBoolean.Subtract, "A", "A", "/bodies/0")]
    [InlineData(BodyBoolean.Common, null, "A", "bodies")]
    public void Combines_that_cannot_be_made_are_refused_before_anything_changes(BodyBoolean op, string? main, string body, string field)
    {
        var e = Fails(() => Combine(op, main, body));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, (string)e.Error.Details!["field"]!));
        Assert.Empty(_part.BodyCalls);
    }

    [Fact]
    public void A_combine_SOLIDWORKS_does_not_make_fails_with_nothing_changed()
    {
        _part.Booleans = new BooleanOutcome(12000, 1);
        _part.BodyFeatureRefuses = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Combine(BodyBoolean.Add, null, "A", "B")).Code);
    }

    BodyChangeResult Split(List<string>? bodies, params string[] tools) =>
        Run(new BodySplitOperation(Services), new BodySplitRequest { Tools = tools.ToList(), Bodies = bodies });

    [Fact]
    public void A_split_keeps_every_piece_and_their_volume()
    {
        var r = Split(null, "top");
        Assert.Equal("split by 1", _part.BodyCalls.Single());
        Assert.Equal(4, r.Bodies.Count);
        Assert.Equal(16000, r.Bodies.Sum(b => b.VolumeMm3!.Value), 6);
        Assert.Equal((2, 4), (r.Change.BodiesBefore, r.Change.BodiesAfter));
    }

    [Fact]
    public void A_split_that_loses_volume_is_rolled_back()
    {
        _part.SplitError = -10;
        Assert.Equal(ErrorCode.VerificationFailed, Fails(() => Split(null, "top")).Code);
        Assert.Equal(new[] { "A", "B" }, _part.ListBodies().Select(b => b.Name));
    }

    [Fact]
    public void A_split_that_changes_a_body_not_named_is_rolled_back()
    {
        var e = Fails(() => Split(new List<string> { "A" }, "top"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("changed B", e.Message);
    }

    [Fact]
    public void A_split_needs_a_tool_and_takes_a_surface_body_as_one()
    {
        var none = Fails(() => Split(null));
        Assert.Equal((ErrorCode.InvalidArgument, "tools"), (none.Code, (string)none.Error.Details!["field"]!));
        _part.AddBody("Surface-Plane1", BodyKind.Surface, 0, new Point3(15, 10, 10), null, areaMm2: 400);
        Split(null, "Surface-Plane1");
        Assert.Equal("split by 1", _part.BodyCalls.Single());
    }

    BodyChangeResult Move(BodyMoveCopyRequest request) => Run(new BodyMoveCopyOperation(Services), request);

    [Fact]
    public void A_copy_moved_50_mm_lands_50_mm_along_and_leaves_the_original()
    {
        var r = Move(new BodyMoveCopyRequest { Bodies = new List<string> { "B" }, Copy = true, TranslateMm = new Vector3(50, 0, 0) });
        Assert.Equal("copy B", _part.BodyCalls.Single());
        Assert.Equal((2, 3), (r.Change.BodiesBefore, r.Change.BodiesAfter));
        var copy = Assert.Single(r.Bodies);
        Assert.Equal(70, copy.Centroid.X, 6);
        Assert.Equal(60, copy.Box!.Min.X, 6);
    }

    [Fact]
    public void A_body_turned_a_quarter_about_z_has_its_centre_turned()
    {
        var r = Move(new BodyMoveCopyRequest { Bodies = new List<string> { "A" }, Rotate = new BodyRotation { Axis = BodyAxis.Z, AngleDeg = 90 } });
        var moved = Assert.Single(r.Bodies);
        Assert.Equal((-10.0, 10.0), (System.Math.Round(moved.Centroid.X, 6), System.Math.Round(moved.Centroid.Y, 6)));
        Assert.Equal((2, 2), (r.Change.BodiesBefore, r.Change.BodiesAfter));
    }

    [Fact]
    public void A_move_that_lands_elsewhere_is_rolled_back()
    {
        _part.MoveErrorMm = 0.01;
        Assert.Equal(ErrorCode.VerificationFailed, Fails(() => Move(new BodyMoveCopyRequest { Bodies = new List<string> { "A" }, TranslateMm = new Vector3(0, 0, 30) })).Code);
        Assert.Equal(10, _part.ListBodies().Single(b => b.Name == "A").Centroid.X);
    }

    [Theory]
    [InlineData(true, true, 0, "rotate")]
    [InlineData(false, false, 0, "translate_mm")]
    [InlineData(false, true, 0, "/rotate/angle_deg")]
    [InlineData(false, true, 360, "/rotate/angle_deg")]
    public void A_move_needs_one_transform_that_moves(bool translate, bool rotate, double angle, string field)
    {
        var e = Fails(() => Move(new BodyMoveCopyRequest
        {
            Bodies = new List<string> { "A" },
            TranslateMm = translate ? new Vector3(5, 0, 0) : null,
            Rotate = rotate ? new BodyRotation { Axis = BodyAxis.Z, AngleDeg = translate ? 90 : angle } : null,
        }));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, (string)e.Error.Details!["field"]!));
        Assert.Empty(_part.BodyCalls);
    }

    BodyChangeResult DeleteBodies(bool? keep, params string[] bodies) =>
        Run(new BodyDeleteOperation(Services), new BodyDeleteRequest { Bodies = bodies.ToList(), Keep = keep });

    [Fact]
    public void Deleting_a_body_leaves_the_others()
    {
        var r = DeleteBodies(null, "B");
        Assert.Equal("delete B", _part.BodyCalls.Single());
        Assert.Equal("A", Assert.Single(r.Bodies).Name);
        Assert.Equal((2, 1), (r.Change.BodiesBefore, r.Change.BodiesAfter));
    }

    [Fact]
    public void Keeping_a_body_deletes_the_others()
    {
        Assert.Equal("B", Assert.Single(DeleteBodies(true, "B").Bodies).Name);
        Assert.Equal("keep B", _part.BodyCalls.Single());
    }

    [Fact]
    public void A_delete_that_spares_a_body_is_rolled_back()
    {
        _part.BodyDeleteSpares = "B";
        Assert.Equal(ErrorCode.VerificationFailed, Fails(() => DeleteBodies(null, "B")).Code);
        Assert.Equal(new[] { "A", "B" }, _part.ListBodies().Select(b => b.Name));
    }

    [Fact]
    public void Keeping_every_body_deletes_nothing_and_is_refused()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => DeleteBodies(true, "A", "B")).Code);
        Assert.Empty(_part.BodyCalls);
    }
}
