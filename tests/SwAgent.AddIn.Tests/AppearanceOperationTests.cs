using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// A block part with configurations Default (active) and Long, two bodies, Block and Cube, and Boss-Extrude1 with six
/// faces, the first on Block; and an assembly, stand.SLDASM, with one component, block-1.
/// </summary>
public class AppearanceOperationTests : DocumentTestBase
{
    static readonly double[] Red = { 1, 0, 0, 1, 1, 0.5, 0.4, 0, 0 };
    static readonly double[] Green = { 0, 1, 0, 0.9, 0.8, 0.7, 0.6, 0.1, 0.05 };

    readonly FakeDocument _part;
    readonly FakeEntity _boss;

    public AppearanceOperationTests()
    {
        _part = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        _part.Configurations.Add("Long");
        _part.SolidBodyList.Add(new FakeBody { Name = "Block", VolumeMm3 = 8000 });
        _part.SolidBodyList.Add(new FakeBody { Name = "Cube", VolumeMm3 = 1000 });
        _boss = _part.AddFeatureWithFaces("Boss-Extrude1", 6);
        _part.FaceBody[Face(0)] = "Block";
    }

    string Block => _part.Document.Path!;

    FakeEntity Face(int i) => (FakeEntity)((ISwDocument)_part).FacesOf(_boss)[i];

    string Ref(FakeEntity e) => Services.References.Describe(_part, e).Reference!;

    AppearanceSubject Subject(FakeEntity e, AppearanceTargetKind kind) => new AppearanceSubject(kind, kind == AppearanceTargetKind.Face ? "Boss-Extrude1" : e.Info.Name ?? "", e);

    static AppearanceTarget Target(AppearanceTargetKind kind, string? name = null, string? reference = null) => new AppearanceTarget { Kind = kind, Name = name, Reference = reference };

    (FakeDocument Doc, FakeComponent Component) Stand()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        return (asm, asm.Asm!.AddComponent("block-1", PathOf("block.SLDPRT")));
    }

    AppearanceSubject Find(AppearanceTarget? target, ISwDocument? doc = null) => AppearanceScopes.Find(Services, doc ?? _part, target);

    [Fact]
    public void No_target_or_kind_document_is_the_document_itself()
    {
        Assert.Same(AppearanceSubject.Document, Find(null));
        Assert.Same(AppearanceSubject.Document, Find(Target(AppearanceTargetKind.Document)));
    }

    [Fact]
    public void A_body_is_found_by_its_name_in_any_case_and_an_unknown_one_is_refused_with_those_it_has()
    {
        var s = Find(Target(AppearanceTargetKind.Body, "cube"));
        Assert.Equal((AppearanceTargetKind.Body, "Cube"), (s.Kind, s.Name));
        var e = DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Body, "Sphere")));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/target/name", e.Error.Details!["field"]);
        Assert.Contains("Block, Cube", e.Error.Message);
        Assert.Equal("/target/reference", DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Body, reference: Ref(Face(0))))).Error.Details!["field"]);
    }

    [Fact]
    public void A_feature_is_found_by_its_name_or_its_reference()
    {
        Assert.Same(_boss, Find(Target(AppearanceTargetKind.Feature, "Boss-Extrude1")).Entity);
        var s = Find(Target(AppearanceTargetKind.Feature, "ignored", Ref(_boss)));
        Assert.Equal(("Boss-Extrude1", (object?)_boss), (s.Name, s.Entity));
        Assert.Equal(ErrorCode.InvalidArgument, DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Feature, reference: Ref(Face(0))))).Code);
    }

    [Fact]
    public void A_face_is_found_by_its_reference_only()
    {
        var s = Find(Target(AppearanceTargetKind.Face, reference: Ref(Face(2))));
        Assert.Equal((AppearanceTargetKind.Face, "Boss-Extrude1", (object?)Face(2)), (s.Kind, s.Name, s.Entity));
        var e = DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Face, "Boss-Extrude1")));
        Assert.Equal("/target/reference", e.Error.Details!["field"]);
        Assert.Contains("no name", e.Error.Message);
    }

    [Fact]
    public void A_target_without_name_or_reference_is_refused()
    {
        Assert.Equal("/target", DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Feature))).Error.Details!["field"]);
    }

    [Fact]
    public void A_part_has_no_components_and_an_assembly_offers_only_its_components()
    {
        Assert.Equal("/target/kind", DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Component, "block-1"))).Error.Details!["field"]);
        var (stand, block) = Stand();
        var s = Find(Target(AppearanceTargetKind.Component, "block-1"), stand);
        Assert.Equal(("block-1", (object?)block.Entity), (s.Name, s.Entity));
        var e = DocumentTestBase.Fails(() => Find(Target(AppearanceTargetKind.Feature, "Boss-Extrude1"), stand));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("document.open", e.Error.Message);
    }

    [Fact]
    public void Configurations_are_every_one_or_those_named_and_a_body_has_the_active_one_only()
    {
        Assert.Equal(new[] { "Default", "Long" }, AppearanceScopes.Configurations(_part, AppearanceSubject.Document, null));
        Assert.Equal(new[] { "Long" }, AppearanceScopes.Configurations(_part, AppearanceSubject.Document, new List<string> { "Long" }));
        Assert.Equal("/configurations/0", DocumentTestBase.Fails(() => AppearanceScopes.Configurations(_part, AppearanceSubject.Document, new List<string> { "Short" })).Error.Details!["field"]);
        Assert.Equal("/configurations/1", DocumentTestBase.Fails(() => AppearanceScopes.Configurations(_part, AppearanceSubject.Document, new List<string> { "Long", "Long" })).Error.Details!["field"]);
        Assert.Equal("configurations", DocumentTestBase.Fails(() => AppearanceScopes.Configurations(_part, AppearanceSubject.Document, new List<string>())).Error.Details!["field"]);
        var body = new AppearanceSubject(AppearanceTargetKind.Body, "Cube", null);
        Assert.Equal(new[] { "Default" }, AppearanceScopes.Configurations(_part, body, null));
        Assert.Equal(new[] { "Default" }, AppearanceScopes.Configurations(_part, body, new List<string> { "Default" }));
        var e = DocumentTestBase.Fails(() => AppearanceScopes.Configurations(_part, body, new List<string> { "Long" }));
        Assert.Equal("/configurations", e.Error.Details!["field"]);
        Assert.Contains("configuration.activate", e.Error.Message);
    }

    [Fact]
    public void Every_body_feature_with_faces_and_face_is_a_candidate_in_a_part()
    {
        var all = AppearanceScopes.All(_part);
        Assert.Equal(new[] { "Block", "Cube" }, all.Where(s => s.Kind == AppearanceTargetKind.Body).Select(s => s.Name));
        Assert.Same(_boss, Assert.Single(all, s => s.Kind == AppearanceTargetKind.Feature).Entity);
        Assert.Equal(6, all.Count(s => s.Kind == AppearanceTargetKind.Face));
        Assert.Equal(AppearanceTargetKind.Component, Assert.Single(AppearanceScopes.All(Stand().Doc)).Kind);
    }

    AppearanceListResult List(string? configuration = null, string? document = null) =>
        Run(new AppearanceListOperation(Services), new AppearanceListRequest { Document = document ?? Block, Configuration = configuration });

    [Fact]
    public void A_part_with_no_appearance_lists_only_its_materials_grey()
    {
        var r = List();
        var only = Assert.Single(r.Appearances);
        Assert.Equal((AppearanceTargetKind.Document, "#CCCCCC", 0.0, AppearanceSource.Material), (only.Target.Kind, only.Colour, only.Transparency, only.Source));
        Assert.Equal(("Default", true), (r.Configuration, r.Active));
    }

    [Fact]
    public void Each_target_with_its_own_appearance_is_listed_body_feature_face()
    {
        _part.OwnAppearanceIs(AppearanceSubject.Document, "Default", Red);
        _part.OwnAppearanceIs(new AppearanceSubject(AppearanceTargetKind.Body, "Cube", null), "Default", Green);
        _part.OwnAppearanceIs(Subject(_boss, AppearanceTargetKind.Feature), "Default", Green);
        _part.OwnAppearanceIs(Subject(Face(3), AppearanceTargetKind.Face), "Default", Red);
        var r = List();
        Assert.Equal(new[] { AppearanceTargetKind.Document, AppearanceTargetKind.Body, AppearanceTargetKind.Feature, AppearanceTargetKind.Face }, r.Appearances.Select(a => a.Target.Kind));
        Assert.All(r.Appearances, a => Assert.Equal(AppearanceSource.Own, a.Source));
        Assert.Equal(("#00FF00", 0.1), (r.Appearances[1].Colour, r.Appearances[1].Transparency));
        Assert.Equal("Cube", r.Appearances[1].Target.Name);
        Assert.Equal(("Boss-Extrude1", Ref(_boss)), (r.Appearances[2].Target.Name, r.Appearances[2].Target.Reference));
        var face = r.Appearances[3].Target;
        Assert.Equal(("Boss-Extrude1", (string?)null, Ref(Face(3))), (face.Feature, face.Name, face.Reference));
    }

    [Fact]
    public void Another_configuration_is_read_without_activating_it_and_bodies_are_not_listed_there()
    {
        _part.OwnAppearanceIs(Subject(_boss, AppearanceTargetKind.Feature), "Long", Red);
        _part.OwnAppearanceIs(new AppearanceSubject(AppearanceTargetKind.Body, "Cube", null), "Long", Green);
        var r = List("Long");
        Assert.Equal(("Long", false), (r.Configuration, r.Active));
        Assert.Equal(new[] { AppearanceTargetKind.Document, AppearanceTargetKind.Feature }, r.Appearances.Select(a => a.Target.Kind));
        Assert.Equal("Default", _part.Active);
        Assert.Single(List().Appearances);
    }

    [Fact]
    public void An_unknown_configuration_and_a_drawing_are_refused()
    {
        Assert.Equal("configuration", Fails(() => List("Short")).Error.Details!["field"]);
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        Assert.Equal(ErrorCode.WrongDocumentType, Fails(() => List(document: drawing.Document.Path)).Code);
    }

    [Fact]
    public void An_assembly_lists_its_components_with_their_own()
    {
        var (stand, block) = Stand();
        stand.OwnAppearanceIs(new AppearanceSubject(AppearanceTargetKind.Component, "block-1", block.Entity), "Default", Red);
        var r = List(document: stand.Document.Path);
        Assert.Equal(new[] { AppearanceTargetKind.Document, AppearanceTargetKind.Component }, r.Appearances.Select(a => a.Target.Kind));
        Assert.Equal(("block-1", "#FF0000"), (r.Appearances[1].Target.Name, r.Appearances[1].Colour));
        Assert.NotNull(r.Appearances[1].Target.Reference);
    }
}
