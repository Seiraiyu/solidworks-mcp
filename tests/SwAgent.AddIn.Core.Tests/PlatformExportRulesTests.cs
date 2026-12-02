using System;
using System.Collections.Generic;
using System.IO;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PlatformExportRulesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "swmcp-rules-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    static ErrorCode Code(Action a) => Assert.Throws<SwAgentException>(a).Code;

    [Fact]
    public void A_PLM_id_is_32_hexadecimal_characters()
    {
        Assert.Equal("0123456789abcdef0123456789ABCDEF", PlatformExportRules.PlmId("0123456789abcdef0123456789ABCDEF", "plm_id"));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.PlmId("0123", "plm_id")));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.PlmId(null, "plm_id")));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.PlmId("G123456789ABCDEF0123456789ABCDEF", "plm_id")));
    }

    [Fact]
    public void The_target_is_a_full_path_to_a_missing_or_empty_folder()
    {
        Assert.Equal(_dir, PlatformExportRules.Target(_dir));
        Directory.CreateDirectory(_dir);
        Assert.Equal(_dir, PlatformExportRules.Target(_dir + Path.DirectorySeparatorChar));
        File.WriteAllText(Path.Combine(_dir, "x.txt"), "x");
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.Target(_dir)));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.Target(Path.Combine(_dir, "x.txt"))));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.Target(@"relative\folder")));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.Target("")));
    }

    [Fact]
    public void Subfolders_are_named_for_the_title_without_its_extension_and_never_twice()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Equal("swmcp-part", PlatformExportRules.Subfolder("swmcp-part.SLDPRT", used));
        Assert.Equal("swmcp-part-2", PlatformExportRules.Subfolder("SWMCP-PART.sldprt", used));
        Assert.Equal("a_b", PlatformExportRules.Subfolder("a:b", used));
        Assert.Equal("item", PlatformExportRules.Subfolder("", used));
    }

    [Fact]
    public void References_outside_a_folder_are_listed()
    {
        string root = Path.Combine(_dir, "asm");
        var outside = PlatformExportRules.Outside(root, new[] { Path.Combine(root, "a.SLDPRT"), @"C:\elsewhere\b.SLDPRT", Path.Combine(_dir, "asm-other", "c.SLDPRT") });
        Assert.Equal(new[] { @"C:\elsewhere\b.SLDPRT", Path.Combine(_dir, "asm-other", "c.SLDPRT") }, outside);
        Assert.Empty(PlatformExportRules.Outside(root, new[] { Path.Combine(root, "sub", "a.SLDPRT") }));
    }

    [Fact]
    public void A_bookmark_id_is_a_short_token()
    {
        Assert.Equal("ABC-12.3_x:y", PlatformExportRules.BookmarkId("ABC-12.3_x:y"));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.BookmarkId("")));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.BookmarkId(@"..\x")));
        Assert.Equal(ErrorCode.InvalidArgument, Code(() => PlatformExportRules.BookmarkId(new string('a', 129))));
    }

    [Fact]
    public void Bookmark_text_is_read_as_a_list_when_it_is_one()
    {
        var list = PlatformBookmarkText.Parse("[{\"id\":\"BK1\",\"title\":\"swmcp-suites\",\"parent\":\"root\"},{\"physicalid\":\"BK2\",\"name\":\"other\"}]")!;
        Assert.Equal(new[] { "BK1", "BK2" }, list.ConvertAll(b => b.Id));
        Assert.Equal("swmcp-suites", list[0].Title);
        Assert.Equal("root", list[0].Parent);
        Assert.Equal("other", list[1].Title);
        Assert.Empty(PlatformBookmarkText.Parse("")!);
        Assert.Null(PlatformBookmarkText.Parse("BK1;BK2"));
        Assert.Null(PlatformBookmarkText.Parse("[{\"title\":\"no id\"}]"));
    }
}
