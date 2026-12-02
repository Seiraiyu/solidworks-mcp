using System;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PackAndGoRulesTests
{
    static DocumentInfo Doc(string title, string? path, bool dirty = false) => new DocumentInfo { Title = title, Path = path, Dirty = dirty };

    static SwAgentException Fails(Action a) => Assert.Throws<SwAgentException>(a);

    [Fact]
    public void The_folder_must_be_a_full_path() =>
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => PackAndGoRules.Folder(@"out\here")).Code);

    [Fact]
    public void A_prefix_with_a_character_a_file_name_cannot_hold_is_refused()
    {
        Assert.Equal("p-", PackAndGoRules.Affix("p-", "prefix"));
        Assert.Equal("", PackAndGoRules.Affix(null, "prefix"));
        Assert.Contains("suffix", Fails(() => PackAndGoRules.Affix("a/b", "suffix")).Message);
    }

    [Fact]
    public void A_document_never_saved_is_refused_and_an_imported_part_counts_whatever_its_path()
    {
        var top = Doc("gears.SLDASM", @"C:\src\gears.SLDASM");
        var never = Fails(() => PackAndGoRules.RefuseUnsaved(top, new[] { Doc("Part1", null) }, _ => false));
        Assert.Contains("Part1", never.Message);
        Assert.Contains("document.save_as", never.Message);
        // 10.B: SOLIDWORKS gave an imported, never-saved part the path of an unrelated file.
        var imported = Fails(() => PackAndGoRules.RefuseUnsaved(top, new[] { Doc("block", @"C:\elsewhere\block.SLDPRT") }, t => t == "block"));
        Assert.Contains("never been saved", imported.Message);
    }

    [Fact]
    public void Unsaved_changes_anywhere_are_refused()
    {
        var e = Fails(() => PackAndGoRules.RefuseUnsaved(Doc("gears.SLDASM", @"C:\src\gears.SLDASM"), new[] { Doc("gear20.SLDPRT", @"C:\src\gear20.SLDPRT", dirty: true) }, _ => false));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("gear20.SLDPRT", e.Message);
        Assert.Contains("unsaved changes", e.Message);
        Assert.Contains("document.save", e.Message);
        // 12.D pass, case 6: an unsaved cut was in the copy.
        Assert.Contains("Pack and Go copies what SOLIDWORKS holds in memory", e.Message);
    }

    [Fact]
    public void Flatten_false_is_refused_with_the_gap_and_true_or_absent_flattens()
    {
        // 12.D passes: SOLIDWORKS 2027 SP0 keeps each copy's full source path when it does not flatten, MinimalFolders too.
        var e = Fails(() => PackAndGoRules.Flatten(false));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("full source path", e.Message);
        Assert.True(PackAndGoRules.Flatten(true));
        Assert.True(PackAndGoRules.Flatten(null));
    }

    [Fact]
    public void A_platform_document_is_refused_toward_platform_export()
    {
        var p = Doc("item.SLDPRT", @"C:\work\item.SLDPRT");
        p.Platform = new DocumentPlatform { PlmId = "0123456789ABCDEF0123456789ABCDEF" };
        var e = Fails(() => PackAndGoRules.RefusePlatform(Doc("gears.SLDASM", @"C:\src\gears.SLDASM"), new[] { p }));
        Assert.Equal(ErrorCode.PlatformDocument, e.Code);
        Assert.Contains("platform.export", e.Message);
    }

    [Fact]
    public void The_documents_own_folder_needs_a_prefix_or_suffix()
    {
        Assert.Contains("overwrite", Fails(() => PackAndGoRules.RefuseSourceFolder(@"C:\src", @"C:\src\gears.SLDASM", "", "")).Message);
        PackAndGoRules.RefuseSourceFolder(@"C:\src", @"C:\src\gears.SLDASM", "p-", "");
        PackAndGoRules.RefuseSourceFolder(@"C:\out", @"C:\src\gears.SLDASM", "", "");
    }

    [Fact]
    public void An_existing_target_is_refused_by_name()
    {
        var e = Fails(() => PackAndGoRules.RefuseExisting(new[] { @"C:\out\a.SLDPRT", @"C:\out\b.SLDPRT" }, p => p.EndsWith("b.SLDPRT")));
        Assert.Contains(@"C:\out\b.SLDPRT", e.Message);
        Assert.DoesNotContain(@"a.SLDPRT", e.Message);
        PackAndGoRules.RefuseExisting(new[] { @"C:\out\a.SLDPRT" }, _ => false);
    }
}
