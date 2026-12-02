using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FileReferencesOperationTests : DocumentTestBase
{
    FileReferencesResult References(FileReferencesRequest request) => Run(new FileReferencesOperation(Services), request);

    string OnDisk(string name, params string[] stores)
    {
        string path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, name);
        Sw.Disk[path] = stores.ToList();
        return path;
    }

    [Fact]
    public void A_closed_assembly_lists_its_components_and_theirs_by_level_without_opening_anything()
    {
        string plate = OnDisk("plate.SLDPRT");
        string sub = OnDisk("sub.SLDASM", plate);
        string top = OnDisk("top.SLDASM", sub);
        var result = References(new FileReferencesRequest { Path = top });
        Assert.False(result.Open);
        Assert.Equal(top, result.Path);
        Assert.Equal(new[] { (sub, 1, top), (plate, 2, sub) }, result.References.Select(r => (r.Stored, r.Level, r.UsedBy)).ToArray());
        Assert.All(result.References, r => Assert.Equal(FileReferenceKind.Component, r.Kind));
        Assert.All(result.References, r => Assert.Equal(FileReferenceState.Found, r.State));
        Assert.All(result.References, r => Assert.False(r.Loaded));
        Assert.Equal(2, result.Found);
        Assert.NotNull(result.ExternalNote);
        Assert.Empty(Sw.Docs);
        Assert.Contains(Sw.DirectReads, r => r == (top, false));
        Assert.Contains(Sw.DirectReads, r => r == (top, true));
    }

    [Fact]
    public void Nested_false_lists_level_one_only()
    {
        string plate = OnDisk("plate.SLDPRT");
        string sub = OnDisk("sub.SLDASM", plate);
        string top = OnDisk("top.SLDASM", sub);
        var result = References(new FileReferencesRequest { Path = top, Nested = false });
        Assert.Equal(new[] { sub }, result.References.Select(r => r.Stored).ToArray());
        Assert.False(result.Nested);
    }

    [Fact]
    public void A_part_moved_away_is_missing_and_one_beside_the_assembly_is_substituted()
    {
        string asm = OnDisk("asm.SLDASM", PathOf(@"parts\p.SLDPRT"), PathOf(@"parts\q.SLDPRT"));
        File.WriteAllText(PathOf("q.SLDPRT"), "q");
        var result = References(new FileReferencesRequest { Path = asm });
        var p = result.References.Single(r => r.Stored.EndsWith("p.SLDPRT"));
        Assert.Equal(FileReferenceState.Missing, p.State);
        Assert.Null(p.Resolved);
        var q = result.References.Single(r => r.Stored.EndsWith("q.SLDPRT"));
        Assert.Equal(FileReferenceState.Substituted, q.State);
        Assert.Equal(PathOf("q.SLDPRT"), q.Resolved);
        Assert.Equal((0, 1, 1), (result.Found, result.Substituted, result.Missing));
    }

    [Fact]
    public void An_open_document_is_read_in_memory_only_so_a_substitution_reads_as_found()
    {
        // 10.C diagnostic pass on SOLIDWORKS 2027 SP0: once the assembly is open, GetDocumentDependencies2 on its own
        // file answers what the open document loaded (moved\p), not what the file stores (moved\parts\p).
        string beside = PathOf("p.SLDPRT");
        File.WriteAllText(beside, "p");
        string asm = OnDisk("asm.SLDASM", PathOf(@"parts\p.SLDPRT"));
        var doc = Sw.Track(FakeDocument.NewAssembly("asm", asm));
        doc.MemoryReferences.Add(beside);
        doc.Asm!.AddComponent("p-1", beside);
        var result = References(new FileReferencesRequest { Document = "asm" });
        var p = Assert.Single(result.References);
        Assert.Equal((beside, FileReferenceState.Found), (p.Stored, p.State));
    }

    [Fact]
    public void A_cycle_is_listed_once()
    {
        string a = OnDisk("a.SLDPRT", PathOf("b.SLDPRT"));
        OnDisk("b.SLDPRT", a);
        var result = References(new FileReferencesRequest { Path = a });
        Assert.Equal(new[] { PathOf("b.SLDPRT"), a }, result.References.Select(r => r.Stored).ToArray());
        Assert.All(result.References, r => Assert.Equal(FileReferenceKind.External, r.Kind));
    }

    [Fact]
    public void An_open_assembly_is_read_in_memory_not_from_its_file_and_checked_against_its_components()
    {
        string plate = OnDisk("plate.SLDPRT");
        string asm = OnDisk("asm.SLDASM", plate);
        var doc = Sw.Track(FakeDocument.NewAssembly("asm", asm));
        doc.MemoryReferences.Add(plate);
        doc.Asm!.AddComponent("plate-1", plate);
        doc.Asm.AddComponent("plate-2", plate);
        var part = Sw.Track(FakeDocument.Part("plate", plate));
        part.Document.Dirty = true;
        var result = References(new FileReferencesRequest { Document = "asm" });
        Assert.True(result.Open);
        Assert.Equal("asm", result.Document!.Title);
        var r = Assert.Single(result.References);
        Assert.Equal((FileReferenceKind.Component, FileReferenceState.Found, true, true), (r.Kind, r.State, r.Loaded, r.Dirty));
        Assert.Contains(result.Checks, c => c.Contains("on disk"));
        Assert.DoesNotContain(Sw.DirectReads, x => x.Item1 == asm);
    }

    [Fact]
    public void A_path_that_is_open_is_read_as_the_open_document()
    {
        string plate = OnDisk("plate.SLDPRT");
        string asm = OnDisk("asm.SLDASM", plate);
        var doc = Sw.Track(FakeDocument.NewAssembly("asm", asm));
        doc.MemoryReferences.Add(plate);
        doc.Asm!.AddComponent("plate-1", plate);
        var result = References(new FileReferencesRequest { Path = asm });
        Assert.True(result.Open);
    }

    [Fact]
    public void A_component_assembly_components_names_but_not_listed_is_verification_failed()
    {
        string plate = OnDisk("plate.SLDPRT");
        string other = OnDisk("other.SLDPRT");
        string asm = OnDisk("asm.SLDASM", plate);
        var doc = Sw.Track(FakeDocument.NewAssembly("asm", asm));
        doc.MemoryReferences.Add(plate);
        doc.Asm!.AddComponent("plate-1", plate);
        doc.Asm.AddComponent("other-1", other);
        var e = Fails(() => References(new FileReferencesRequest { Document = "asm" }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("components", e.Error.Details!["check"]);
        Assert.Equal(other, e.Error.Details["file"]);
    }

    [Fact]
    public void A_never_saved_part_is_unsaved_by_title_whatever_path_SOLIDWORKS_gives_it()
    {
        string foreign = OnDisk(@"elsewhere\block.SLDPRT");
        var doc = Sw.Track(FakeDocument.NewAssembly("pair"));
        var part = Sw.Track(FakeDocument.Part("block", foreign));
        part.Document.Dirty = true;
        doc.MemoryReferences.Add(foreign);
        doc.Asm!.AddComponent("block-1", foreign).Model = part;
        Services.Runtime.ImportedParts.Add("block");
        var result = References(new FileReferencesRequest { Document = "pair" });
        var r = Assert.Single(result.References);
        Assert.Equal((FileReferenceState.Unsaved, "block", (string?)null), (r.State, r.Stored, r.Resolved));
        Assert.Equal(1, result.Unsaved);
        Assert.Null(result.Path);
    }

    [Fact]
    public void An_open_derived_part_gives_its_base_part_as_external_with_feature_status_and_configuration()
    {
        string plate = OnDisk("plate.SLDPRT");
        string derived = OnDisk("derived.SLDPRT", plate);
        var doc = Sw.Track(FakeDocument.Part("derived", derived));
        doc.MemoryReferences.Add(plate);
        doc.Externals.Add(new ExternalFileReference(plate, "plate-1", 3, "Default"));
        var result = References(new FileReferencesRequest { Document = "derived" });
        var r = Assert.Single(result.References);
        Assert.Equal((FileReferenceKind.External, "plate-1", "in_context", "Default"), (r.Kind, r.Feature, r.Status, r.Configuration));
        Assert.Null(result.ExternalNote);
    }

    [Fact]
    public void An_external_reference_the_dependencies_leave_out_is_still_listed()
    {
        string plate = OnDisk("plate.SLDPRT");
        var doc = Sw.Track(FakeDocument.Part("mirror", OnDisk("mirror.SLDPRT")));
        doc.Externals.Add(new ExternalFileReference(plate, "Mirror1", 1, null));
        var r = Assert.Single(References(new FileReferencesRequest { Document = "mirror" }).References);
        Assert.Equal((plate, FileReferenceState.Found, "locked"), (r.Stored, r.State, r.Status));
    }

    [Fact]
    public void An_open_drawing_lists_its_model_and_is_checked_against_drawing_read()
    {
        string plate = OnDisk("plate.SLDPRT");
        string drw = OnDisk("plate.SLDDRW", plate);
        var doc = Sw.Track(FakeDocument.NewDrawing("plate - Sheet1", drw));
        doc.MemoryReferences.Add(plate);
        doc.Uses.Add(plate);
        var result = References(new FileReferencesRequest { Document = drw });
        Assert.Equal(FileReferenceKind.DrawingModel, Assert.Single(result.References).Kind);
        Assert.Contains(result.Checks, c => c.Contains("drawing.read"));
        doc.Uses.Add(OnDisk("other.SLDPRT"));
        var e = Fails(() => References(new FileReferencesRequest { Document = drw }));
        Assert.Equal("drawing_models", e.Error.Details!["check"]);
    }

    [Fact]
    public void Document_and_path_together_or_a_file_that_is_not_there_are_refused()
    {
        var e = Fails(() => References(new FileReferencesRequest { Document = "a", Path = PathOf("a.SLDPRT") }));
        Assert.Equal((ErrorCode.InvalidArgument, "/path"), (e.Code, e.Error.Details!["field"]));
        e = Fails(() => References(new FileReferencesRequest { Path = PathOf("gone.SLDASM") }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        e = Fails(() => References(new FileReferencesRequest { Path = OnDisk("block.STEP") }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
    }
}
