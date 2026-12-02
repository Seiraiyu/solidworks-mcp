using System.IO;
using System.Linq;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>The fakes behind file.references and file.where_used answer as SOLIDWORKS does (design 1125).</summary>
public class ReferenceSeamTests : DocumentTestBase
{
    [Fact]
    public void A_file_on_disk_gives_what_it_stores_and_where_SOLIDWORKS_finds_it()
    {
        string asm = PathOf("asm.SLDASM");
        string stored = PathOf(@"parts\p.SLDPRT");
        File.WriteAllText(asm, "");
        File.WriteAllText(PathOf("p.SLDPRT"), "");
        Sw.Disk[asm] = new() { stored };
        Assert.Equal(new[] { stored }, Sw.DirectReferences(asm, search: false)!.ToArray());
        Assert.Equal(new[] { PathOf("p.SLDPRT") }, Sw.DirectReferences(asm, search: true)!.ToArray());
        Assert.Equal(new[] { (asm, false), (asm, true) }, Sw.DirectReads.ToArray());
    }

    [Fact]
    public void A_file_that_uses_nothing_or_is_damaged_answers_null_and_only_the_damaged_one_has_no_versions()
    {
        string part = PathOf("plain.SLDPRT");
        string broken = PathOf("broken.SLDPRT");
        File.WriteAllText(part, "");
        File.WriteAllText(broken, "");
        Sw.Damaged.Add(broken);
        Assert.Null(Sw.DirectReferences(part, false));
        Assert.Null(Sw.DirectReferences(broken, false));
        Assert.NotEmpty(Sw.VersionHistory(part));
        Assert.Empty(Sw.VersionHistory(broken));
    }

    [Fact]
    public void An_open_document_names_its_references_in_memory_and_where_it_loaded_them()
    {
        var doc = FakeDocument.NewAssembly("asm", PathOf("asm.SLDASM"));
        doc.MemoryReferences.Add(PathOf(@"parts\p.SLDPRT"));
        Assert.Equal(doc.MemoryReferences, doc.DirectReferences(true));
        doc.MemoryResolved = new() { PathOf("p.SLDPRT") };
        Assert.Equal(new[] { PathOf("p.SLDPRT") }, doc.DirectReferences(true).ToArray());
        Assert.Equal(new[] { PathOf(@"parts\p.SLDPRT") }, doc.DirectReferences(false).ToArray());
        doc.Externals.Add(new ExternalFileReference(PathOf("plate.SLDPRT"), "plate-1", 3, null));
        Assert.Equal("plate-1", doc.ExternalReferences().Single().Feature);
    }
}
