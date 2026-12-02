using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class DocumentPackAndGoTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "swmcp-pack-" + Guid.NewGuid().ToString("N"));
    readonly FakeSolidWorks _sw = new FakeSolidWorks();
    readonly AddInServices _services;
    readonly FakeDocument _asm;
    readonly FakeDocument _gear20;

    string Src(string name) => Path.Combine(_root, "src", name);

    string Out => Path.Combine(_root, "out");

    string OutOf(string name) => Path.Combine(Out, name);

    public DocumentPackAndGoTests()
    {
        _services = new AddInServices(_sw, "0.1.0-test");
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        foreach (var n in new[] { "gears.SLDASM", "gear20.SLDPRT", "gear40.SLDPRT" }) File.WriteAllText(Src(n), n);
        _asm = _sw.Track(new FakeDocument("gears.SLDASM", Src("gears.SLDASM"), DocumentType.Assembly));
        _asm.Uses.Add(Src("gear20.SLDPRT"));
        _asm.Uses.Add(Src("gear40.SLDPRT"));
        _gear20 = _sw.Track(FakeDocument.Part("gear20.SLDPRT", Src("gear20.SLDPRT")));
        _sw.Track(FakeDocument.Part("gear40.SLDPRT", Src("gear40.SLDPRT")));
        // 8.B: a copy stores its source's paths.
        _sw.Stored[OutOf("gears.SLDASM")] = new System.Collections.Generic.List<string> { Src("gear20.SLDPRT"), Src("gear40.SLDPRT") };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    DocumentPackAndGoResult Pack(DocumentPackAndGoRequest request)
    {
        IOperation op = new DocumentPackAndGoOperation(_services);
        var result = (DocumentPackAndGoResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    SwAgentException Fails(DocumentPackAndGoRequest request) => Assert.Throws<SwAgentException>(() => Pack(request));

    DocumentPackAndGoRequest Request(string? prefix = null) => new DocumentPackAndGoRequest { Document = "gears.SLDASM", Folder = Out, Prefix = prefix };

    [Fact]
    public void A_saved_assembly_is_copied_flat_and_every_reference_is_found_beside_it()
    {
        var r = Pack(Request());
        Assert.Equal(3, r.Copies.Count);
        Assert.All(r.Copies, c => Assert.Equal(Out, Path.GetDirectoryName(c.Copy)));
        Assert.Equal(new[] { OutOf("gear20.SLDPRT"), OutOf("gear40.SLDPRT") }, r.References.Select(x => x.FoundAt));
        Assert.Empty(r.KeptOutside);
        Assert.Empty(r.MarkedDirty);
        Assert.False(_asm.PackSpecs.Single().IncludeToolbox);
        Assert.Equal("gears.SLDASM", File.ReadAllText(Src("gears.SLDASM")));
    }

    [Fact]
    public void A_prefix_renames_every_copy()
    {
        _sw.Stored[OutOf("p-gears.SLDASM")] = new System.Collections.Generic.List<string> { Src("p-gear20.SLDPRT"), Src("p-gear40.SLDPRT") };
        var r = Pack(Request(prefix: "p-"));
        Assert.All(r.Copies, c => Assert.StartsWith("p-", Path.GetFileName(c.Copy)));
    }

    [Fact]
    public void A_renamed_copy_that_stores_the_old_names_fails_and_its_files_are_deleted()
    {
        _sw.Stored[OutOf("p-gears.SLDASM")] = new System.Collections.Generic.List<string> { Src("gear20.SLDPRT") };
        var e = Fails(Request(prefix: "p-"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("references_outside", e.Error.Details!["check"]?.ToString());
        Assert.Contains("were deleted", e.Message);
        Assert.False(Directory.Exists(Out));
    }

    [Fact]
    public void Unsaved_changes_are_refused_before_SOLIDWORKS_is_asked()
    {
        _gear20.Document.Dirty = true;
        var e = Fails(Request());
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("gear20.SLDPRT", e.Message);
        Assert.Equal(0, _asm.PackNamesAsked);
        Assert.Empty(_asm.PackedTo);
    }

    FakeDocument TrackDrawing(bool dirty)
    {
        File.WriteAllText(Src("gears.SLDDRW"), "gears.SLDDRW");
        var drawing = _sw.Track(new FakeDocument("gears.SLDDRW", Src("gears.SLDDRW"), DocumentType.Drawing));
        drawing.Document.Dirty = dirty;
        _asm.PackDrawings.Add(Src("gears.SLDDRW"));
        return drawing;
    }

    [Fact]
    public void A_drawing_found_by_include_drawings_with_unsaved_changes_is_refused_before_anything_is_written()
    {
        // PR #85 review: the assembly does not use its drawing, so the drawing is only among Pack and Go's names.
        TrackDrawing(dirty: true);
        var e = Fails(new DocumentPackAndGoRequest { Document = "gears.SLDASM", Folder = Out, IncludeDrawings = true });
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("gears.SLDDRW", e.Message);
        Assert.Contains("unsaved changes", e.Message);
        Assert.Empty(_asm.PackedTo);
        Assert.False(Directory.Exists(Out));
    }

    [Fact]
    public void A_saved_drawing_found_by_include_drawings_is_copied()
    {
        TrackDrawing(dirty: false);
        var r = Pack(new DocumentPackAndGoRequest { Document = "gears.SLDASM", Folder = Out, IncludeDrawings = true });
        Assert.Contains(r.Copies, c => c.Copy == OutOf("gears.SLDDRW"));
    }

    [Fact]
    public void An_unsaved_drawing_is_not_refused_when_drawings_are_not_packed()
    {
        TrackDrawing(dirty: true);
        var r = Pack(Request());
        Assert.DoesNotContain(r.Copies, c => c.Copy == OutOf("gears.SLDDRW"));
    }

    [Fact]
    public void An_imported_part_is_refused_whatever_its_path()
    {
        _services.Runtime.ImportedParts.Add("gear20.SLDPRT");
        Assert.Contains("never been saved", Fails(Request()).Message);
        Assert.Empty(_asm.PackedTo);
    }

    [Fact]
    public void A_platform_document_is_refused()
    {
        _asm.Document.Platform = new DocumentPlatform { PlmId = "0123456789ABCDEF0123456789ABCDEF" };
        Assert.Equal(ErrorCode.PlatformDocument, Fails(Request()).Code);
    }

    [Fact]
    public void An_existing_target_is_refused_and_left_alone()
    {
        Directory.CreateDirectory(Out);
        File.WriteAllText(OutOf("gear40.SLDPRT"), "mine");
        var e = Fails(Request());
        Assert.Contains("gear40.SLDPRT", e.Message);
        Assert.Empty(_asm.PackedTo);
        Assert.Equal("mine", File.ReadAllText(OutOf("gear40.SLDPRT")));
    }

    [Fact]
    public void The_documents_own_folder_needs_a_prefix_or_suffix() =>
        Assert.Contains("overwrite", Fails(new DocumentPackAndGoRequest { Document = "gears.SLDASM", Folder = Path.Combine(_root, "src") }).Message);

    [Fact]
    public void A_file_pack_and_go_could_not_copy_fails_and_what_was_written_is_deleted()
    {
        _asm.PackStatus["gear40.SLDPRT"] = 4;
        var e = Fails(Request());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("gear40.SLDPRT (save_error)", e.Message);
        Assert.False(Directory.Exists(Out));
    }

    [Fact]
    public void A_copy_gone_from_disk_fails()
    {
        _asm.Packed = () => File.Delete(OutOf("gear20.SLDPRT"));
        var e = Fails(Request());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("copies_missing", e.Error.Details!["check"]?.ToString());
    }

    [Fact]
    public void An_original_changed_by_packing_fails()
    {
        _asm.Packed = () => File.AppendAllText(Src("gear20.SLDPRT"), "!");
        Assert.Equal("originals_changed", Fails(Request()).Error.Details!["check"]?.ToString());
    }

    [Fact]
    public void An_assembly_marked_dirty_by_packing_is_listed_and_not_saved()
    {
        _asm.Packed = () => _asm.Document.Dirty = true;
        var r = Pack(Request());
        Assert.Contains("gears", Assert.Single(r.MarkedDirty));
        Assert.True(_asm.Document.Dirty);
    }

    [Fact]
    public void An_assembly_and_its_drawing_marked_dirty_are_both_listed()
    {
        // 12.D pass, case 3: packing with include_drawings dirtied the assembly and its drawing.
        var drawing = _sw.Track(new FakeDocument("gears.SLDDRW", Src("gears.SLDDRW"), DocumentType.Drawing));
        _asm.Packed = () => { _asm.Document.Dirty = true; drawing.Document.Dirty = true; };
        var r = Pack(new DocumentPackAndGoRequest { Document = "gears.SLDASM", Folder = Out, IncludeDrawings = true });
        Assert.Equal(2, r.MarkedDirty.Count);
        Assert.Contains(r.MarkedDirty, m => m.Contains("gears.SLDDRW") || m.EndsWith("SLDDRW"));
    }

    [Fact]
    public void Names_that_leave_out_the_document_itself_fail_before_anything_is_written()
    {
        // 12.D live run 20261202-143026-874: SOLIDWORKS listed no documents for a saved assembly, and the call wrote nothing
        // yet reported success.
        _asm.PackNamesOverride = new System.Collections.Generic.List<PackAndGoName>();
        var e = Fails(Request());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("did not list gears.SLDASM", e.Message);
        Assert.Empty(_asm.PackedTo);
        Assert.False(Directory.Exists(Out));
    }

    [Fact]
    public void Flatten_false_is_refused_before_SOLIDWORKS_is_asked()
    {
        var e = Fails(new DocumentPackAndGoRequest { Document = "gears.SLDASM", Folder = Out, Flatten = false });
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("full source path", e.Message);
        Assert.Equal(0, _asm.PackNamesAsked);
        Assert.Empty(_asm.PackedTo);
    }

    [Fact]
    public void A_toolbox_part_is_kept_outside()
    {
        string bolt = Path.Combine(_root, "toolbox", "bolt.SLDPRT");
        _asm.Uses.Add(bolt);
        _asm.PackKeeps.Add("bolt.SLDPRT");
        _sw.Stored[OutOf("gears.SLDASM")].Add(bolt);
        var r = Pack(Request());
        Assert.Equal(bolt, Assert.Single(r.KeptOutside));
        Assert.Contains(r.References, x => x.KeptOutside && x.FoundAt == bolt);
    }
}
