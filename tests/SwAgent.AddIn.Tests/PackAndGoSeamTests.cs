using System;
using System.IO;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.D: the Pack and Go seam's fake, as document.pack_and_go and platform.export use it.</summary>
public class PackAndGoSeamTests : IDisposable
{
    readonly string _out = Path.Combine(Path.GetTempPath(), "swmcp-seam-" + Guid.NewGuid().ToString("N"));
    readonly FakeDocument _asm = new FakeDocument("gears.SLDASM", @"C:\src\gears.SLDASM", DocumentType.Assembly);

    public PackAndGoSeamTests()
    {
        _asm.Uses.Add(@"C:\src\parts\gear20.SLDPRT");
        _asm.Uses.Add(@"C:\toolbox\bolt.SLDPRT");
    }

    public void Dispose()
    {
        if (Directory.Exists(_out)) Directory.Delete(_out, recursive: true);
    }

    [Fact]
    public void Names_come_first_and_write_nothing()
    {
        var names = _asm.PackAndGoNames(new PackAndGoSpec { Folder = _out });
        Assert.Equal(new[] { "gears.SLDASM", "gear20.SLDPRT", "bolt.SLDPRT" }, names.Select(n => Path.GetFileName(n.Target)));
        Assert.All(names, n => Assert.Equal(_out, Path.GetDirectoryName(n.Target)));
        Assert.False(Directory.Exists(_out));
        Assert.Empty(_asm.PackedTo);
    }

    [Fact]
    public void Prefix_and_suffix_rename_every_copy()
    {
        var outcome = _asm.PackAndGo(new PackAndGoSpec { Folder = _out, Prefix = "p-", Suffix = "-c" });
        Assert.Equal(new[] { "p-gears-c.SLDASM", "p-gear20-c.SLDPRT", "p-bolt-c.SLDPRT" }, outcome.Files.Select(f => Path.GetFileName(f.SavedTo)));
        Assert.All(outcome.Files, f => Assert.True(File.Exists(f.SavedTo)));
    }

    [Fact]
    public void Flatten_off_keeps_each_full_source_path_without_the_drive()
    {
        // 12.D passes, run 20261202-142415-109: SOLIDWORKS 2027 SP0, not the folders below the top document's.
        var names = _asm.PackAndGoNames(new PackAndGoSpec { Folder = _out, Flatten = false });
        Assert.Equal(Path.Combine(_out, "src", "parts", "gear20.SLDPRT"), names[1].Target);
        Assert.Equal(Path.Combine(_out, "toolbox", "bolt.SLDPRT"), names[2].Target);
    }

    [Fact]
    public void A_kept_file_has_no_target_and_is_not_written()
    {
        _asm.PackKeeps.Add("bolt.SLDPRT");
        var outcome = _asm.PackAndGo(new PackAndGoSpec { Folder = _out });
        Assert.Equal("", outcome.Files.Single(f => f.Source.EndsWith("bolt.SLDPRT")).SavedTo);
        Assert.Equal(2, Directory.GetFiles(_out).Length);
    }
}
