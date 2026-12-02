using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>document.save_as of an imported assembly whose parts were never saved (design 1125, Import).</summary>
public class SaveAsNeverSavedTests : DocumentTestBase
{
    FakeDocument ImportedPair()
    {
        Sw.ImportWith = _ => new OpenOutcome(Imports.Assembly("pair", components: 2), 0, 0);
        return (FakeDocument)Sw.Import(PathOf("pair.step")).Document!;
    }

    DocumentSaveResult SaveAs(string document, string path) =>
        Run(new DocumentSaveAsOperation(Services), new DocumentSaveAsRequest { Document = document, Path = path });

    [Fact]
    public void The_assembly_is_refused_naming_its_never_saved_parts()
    {
        var asm = ImportedPair();
        var e = Fails(() => SaveAs("pair", PathOf("pair.SLDASM")));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("document", e.Error.Details!["field"]);
        Assert.Contains("pair_part1, pair_part2", e.Message);
        Assert.Empty(asm.Saves);
        Assert.False(File.Exists(PathOf("pair.SLDASM")));
    }

    [Fact]
    public void Once_its_parts_are_saved_the_assembly_saves()
    {
        ImportedPair();
        SaveAs("pair_part1", PathOf("pair_part1.SLDPRT"));
        SaveAs("pair_part2", PathOf("pair_part2.SLDPRT"));
        var result = SaveAs("pair", PathOf("pair.SLDASM"));
        Assert.Equal(PathOf("pair.SLDASM"), result.Path);
        Assert.True(File.Exists(PathOf("pair.SLDASM")));
    }
}
