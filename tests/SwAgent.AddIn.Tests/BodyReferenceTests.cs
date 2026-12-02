using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>A part with two 20 mm cubes, A (x 0 to 20) and B (x 10 to 30), and a planar surface body.</summary>
public class BodyReferenceTests : DocumentTestBase
{
    readonly FakeDocument _part;

    public BodyReferenceTests()
    {
        _part = Sw.Track(FakeDocument.Part("p.SLDPRT", PathOf("p.SLDPRT")));
        _part.AddCube("A", 0);
        _part.AddCube("B", 10);
        _part.AddBody("Surface-Plane1", BodyKind.Surface, 0, new Point3(5, 5, 0), FakeDocument.BoxOf(0, 0, 0, 10, 10, 0), areaMm2: 100);
    }

    string Ref(string name) => Services.References.IssueBody(_part, _part.ListBodies().Single(b => b.Name == name).Body, name);

    [Fact]
    public void A_body_reference_resolves_to_its_body_and_says_it_is_one()
    {
        string a = Ref("A");
        Assert.StartsWith("r1.body.", a);
        Assert.Equal("A", Services.References.ResolveBody(_part, a, "body").Name);
        var (entity, kind) = Services.References.Resolve(_part, a, "body", ReferenceKind.Body);
        Assert.Equal(ReferenceKind.Body, kind);
        Assert.Same(_part.Shapes[0].Entity, entity);
    }

    [Fact]
    public void A_body_is_named_by_its_name_and_a_kind_that_does_not_fit_is_refused()
    {
        Assert.Equal("B", Services.References.ResolveBody(_part, "B", "body", BodyKind.Solid).Name);
        var e = Fails(() => Services.References.ResolveBody(_part, "Surface-Plane1", "/bodies/0", BodyKind.Solid));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("surface body", e.Message);
        var unknown = Fails(() => Services.References.ResolveBody(_part, "C", "/bodies/0"));
        Assert.Equal(ErrorCode.InvalidArgument, unknown.Code);
        Assert.Contains("A, B, Surface-Plane1", unknown.Message);
    }

    [Fact]
    public void A_body_with_no_persistent_id_is_named_in_its_reference_and_unresolved_once_renamed()
    {
        _part.Shapes[1].Entity.Id = null;
        string b = Ref("B");
        Assert.Equal("B", Services.References.ResolveBody(_part, b, "body").Name);
        _part.Shapes[1].Name = "Fillet1";
        var e = Fails(() => Services.References.ResolveBody(_part, b, "body"));
        Assert.Equal(ErrorCode.ReferenceUnresolved, e.Code);
        Assert.Contains("no body is named B", e.Message);
    }

    [Fact]
    public void A_deleted_body_is_unresolved_and_a_face_reference_is_not_a_body()
    {
        string a = Ref("A");
        _part.Shapes[0].Entity.State = PersistState.Deleted;
        Assert.Equal(ErrorCode.ReferenceUnresolved, Fails(() => Services.References.ResolveBody(_part, a, "body")).Code);
        string face = Services.References.Describe(_part, _part.Shapes[1].Faces[0]).Reference!;
        var e = Fails(() => Services.References.ResolveBody(_part, face, "body"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("needs a body", e.Message);
    }

    [Fact]
    public void A_body_as_results_report_it_carries_its_reference_and_no_volume_for_a_surface()
    {
        var info = SwAgent.AddIn.Operations.BodyFactsInfo.Of(Services.References, _part, _part.ListBodies().Single(b => b.Kind == BodyKind.Surface));
        Assert.Null(info.VolumeMm3);
        Assert.Equal(100, info.AreaMm2);
        Assert.StartsWith("r1.body.", info.Reference);
    }
}
