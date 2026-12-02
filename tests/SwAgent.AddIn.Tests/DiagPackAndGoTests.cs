using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class DiagPackAndGoTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "swmcp-diagpack-" + Guid.NewGuid().ToString("N"));
    readonly FakeSolidWorks _sw = new FakeSolidWorks();
    readonly FakeDocument _asm;

    public DiagPackAndGoTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        string asm = Path.Combine(_root, "src", "gears.SLDASM"), gear = Path.Combine(_root, "src", "gear20.SLDPRT");
        File.WriteAllText(asm, "asm");
        File.WriteAllText(gear, "gear");
        _asm = _sw.Track(new FakeDocument("gears.SLDASM", asm, DocumentType.Assembly));
        _asm.Uses.Add(gear);
        _sw.Track(FakeDocument.Part("gear20.SLDPRT", gear));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    DiagPackAndGoResult Pack(DiagPackAndGoRequest request, bool on = true)
    {
        var services = new AddInServices(_sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 1, NullLog.Instance, diagnosticsEnabled: on));
        IOperation op = new DiagPackAndGoOperation(services);
        var result = (DiagPackAndGoResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    string Out => Path.Combine(_root, "out");

    [Fact]
    public void It_reports_names_files_dirty_flags_and_originals()
    {
        _asm.Packed = () => _asm.Document.Dirty = true;
        var r = Pack(new DiagPackAndGoRequest { Document = "gears.SLDASM", Folder = Out });
        Assert.Equal(2, r.Names.Count);
        Assert.True(r.NamesMatch);
        Assert.Empty(r.DirtyAfterNames);
        Assert.Contains(r.DirtyAfterSave, d => d.EndsWith("clean->dirty"));
        Assert.All(r.Files, f => Assert.Equal("succeed", f.Status));
        Assert.All(r.Files, f => Assert.True(f.Bytes > 0));
        Assert.Equal(2, r.Originals.Count);
    }

    [Fact]
    public void A_source_held_open_for_writing_is_still_compared()
    {
        // SOLIDWORKS 2027 holds an open document's file so that File.ReadAllBytes is refused (12.D's first diagnostic run).
        using var held = new FileStream(_asm.Document.Path!, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        var r = Pack(new DiagPackAndGoRequest { Document = "gears.SLDASM", Folder = Out });
        Assert.Equal(false, r.Files.Single(f => f.Source.EndsWith("gears.SLDASM")).SameBytes);
    }

    [Fact]
    public void A_source_that_cannot_be_read_leaves_same_bytes_unknown()
    {
        using var held = new FileStream(_asm.Document.Path!, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var r = Pack(new DiagPackAndGoRequest { Document = "gears.SLDASM", Folder = Out });
        Assert.Null(r.Files.Single(f => f.Source.EndsWith("gears.SLDASM")).SameBytes);
        Assert.Equal("succeed", r.Files.Single(f => f.Source.EndsWith("gears.SLDASM")).Status);
    }

    [Fact]
    public void A_folder_with_files_is_refused_and_nothing_packed()
    {
        Directory.CreateDirectory(Out);
        File.WriteAllText(Path.Combine(Out, "x.txt"), "x");
        var e = Assert.Throws<SwAgentException>(() => Pack(new DiagPackAndGoRequest { Document = "gears.SLDASM", Folder = Out }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Empty(_asm.PackedTo);
    }

    [Fact]
    public void It_is_refused_unless_diagnostics_are_on() =>
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Pack(new DiagPackAndGoRequest { Document = "gears.SLDASM", Folder = Out }, on: false)).Code);
}
