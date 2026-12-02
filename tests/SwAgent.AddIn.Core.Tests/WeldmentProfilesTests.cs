using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public sealed class WeldmentProfilesTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "swmcp-profiles-" + Guid.NewGuid().ToString("N"));

    public WeldmentProfilesTests()
    {
        Library(Path.Combine(_root, "lib"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    string Lib => Path.Combine(_root, "lib");

    static void Library(string folder)
    {
        Directory.CreateDirectory(Path.Combine(folder, "iso"));
        File.WriteAllText(Path.Combine(folder, "iso", "square tube.sldlfp"), "");
        Directory.CreateDirectory(Path.Combine(folder, "ansi"));
        File.WriteAllText(Path.Combine(folder, "ansi", "c channel.sldlfp"), "");
        Directory.CreateDirectory(Path.Combine(folder, "din", "pipe"));
        File.WriteAllText(Path.Combine(folder, "din", "pipe", "21.3 x 2.3.sldlfp"), "");
        Directory.CreateDirectory(Path.Combine(folder, "weldment_profiles_data"));
        File.WriteAllText(Path.Combine(folder, WeldmentProfiles.DataFile),
            "{\"total_configurations\": 2, \"weldment_profile_data\": {\"ISO\": {\"square tube\": ["
            + "{\"size\": \"20 x 20 x 2\", \"sketch_area\": 0.000133699, \"bbox_width\": 0.02, \"bbox_height\": 0.02, \"bbox_diagonal\": 0.028},"
            + "{\"size\": \"40 x 40 x 4\", \"sketch_area\": 0.000534796, \"bbox_width\": 0.04, \"bbox_height\": 0.04, \"bbox_diagonal\": 0.057}]}}}");
    }

    static IReadOnlyList<string> Configurations(string path) =>
        path.EndsWith("c channel.sldlfp", StringComparison.OrdinalIgnoreCase) ? new[] { "C3 x 4.1", "C4 x 5.4" } : Array.Empty<string>();

    [Fact]
    public void The_preference_folders_are_read_and_their_standards_and_types_listed()
    {
        var c = WeldmentProfiles.Read(new[] { Lib }, null);
        Assert.Equal(new[] { Lib }, c.Folders);
        Assert.Empty(c.Missing);
        Assert.Null(c.Fallback);
        Assert.Equal(new[] { "ansi", "din", "iso" }, c.Standards);
        Assert.Equal(new[] { "ansi/c channel", "din/pipe", "iso/square tube" }, c.Types.Select(t => $"{t.Standard}/{t.Type}"));
    }

    [Fact]
    public void Sizes_come_from_the_data_file_in_mm_then_configurations_then_files()
    {
        var c = WeldmentProfiles.Read(new[] { Lib }, null);
        var tube = WeldmentProfiles.Sizes(c, c.Types.Single(t => t.Type == "square tube"), Configurations);
        Assert.Equal(new[] { "20 x 20 x 2", "40 x 40 x 4" }, tube.Select(s => s.Size));
        Assert.Equal(534.796, tube[1].AreaMm2!.Value, 9);
        Assert.Equal((40.0, 40.0), (tube[1].WidthMm!.Value, tube[1].HeightMm!.Value));
        Assert.Equal("40 x 40 x 4", tube[1].Configuration);
        var channel = WeldmentProfiles.Sizes(c, c.Types.Single(t => t.Type == "c channel"), Configurations);
        Assert.Equal(new[] { "C3 x 4.1", "C4 x 5.4" }, channel.Select(s => s.Size));
        Assert.Null(channel[0].AreaMm2);
        var pipe = WeldmentProfiles.Sizes(c, c.Types.Single(t => t.Type == "pipe"), Configurations).Single();
        Assert.Equal(("21.3 x 2.3", ""), (pipe.Size, pipe.Configuration));
        Assert.EndsWith(Path.Combine("din", "pipe", "21.3 x 2.3.sldlfp"), pipe.Path);
    }

    [Fact]
    public void A_missing_preference_folder_is_listed_and_the_version_folder_read_instead()
    {
        string gone = Path.Combine(_root, "SOLIDWORKS 2026", "weldment profiles");
        var c = WeldmentProfiles.Read(new[] { gone }, Lib);
        Assert.Equal(new[] { gone }, c.Missing);
        Assert.Equal(Lib, c.Fallback);
        Assert.Equal(new[] { Lib }, c.Folders);
        Assert.Contains(c.Types, t => t.Type == "square tube");
    }

    [Fact]
    public void One_existing_preference_folder_is_enough_and_the_version_folder_is_not_read()
    {
        string other = Path.Combine(_root, "own");
        Directory.CreateDirectory(Path.Combine(other, "mine"));
        File.WriteAllText(Path.Combine(other, "mine", "flat bar.sldlfp"), "");
        var c = WeldmentProfiles.Read(new[] { Path.Combine(_root, "gone"), other }, Lib);
        Assert.Null(c.Fallback);
        Assert.Single(c.Missing);
        Assert.Equal(new[] { "mine/flat bar" }, c.Types.Select(t => $"{t.Standard}/{t.Type}"));
    }

    [Fact]
    public void A_size_is_found_in_any_case_and_a_wrong_one_names_the_nearest()
    {
        var c = WeldmentProfiles.Read(new[] { Lib }, null);
        var found = WeldmentProfiles.Find(c, "ISO", "Square Tube", "40 X 40 X 4", Configurations);
        Assert.Equal(("iso", "square tube", "40 x 40 x 4"), (found.Standard, found.Type, found.Size));
        Assert.EndsWith(Path.Combine("iso", "square tube.sldlfp"), found.Path);
        var size = Assert.Throws<SwAgentException>(() => WeldmentProfiles.Find(c, "iso", "square tube", "40 x 40 x 5", Configurations));
        Assert.Equal(ErrorCode.InvalidArgument, size.Code);
        Assert.Equal("size", (string)size.Error.Details!["field"]!);
        Assert.Contains("40 x 40 x 4", size.Message);
        var type = Assert.Throws<SwAgentException>(() => WeldmentProfiles.Find(c, "iso", "square tubes", "40 x 40 x 4", Configurations));
        Assert.Equal("type", (string)type.Error.Details!["field"]!);
        Assert.Contains("square tube", type.Message);
        var standard = Assert.Throws<SwAgentException>(() => WeldmentProfiles.Find(c, "isa", "square tube", "40 x 40 x 4", Configurations));
        Assert.Equal("standard", (string)standard.Error.Details!["field"]!);
        Assert.Contains("iso", standard.Message);
    }

    [Theory]
    [InlineData("35.0.0", "2027")]
    [InlineData("34.4.0", "2026")]
    public void The_version_folder_follows_the_revision(string revision, string year) =>
        Assert.Equal(Path.Combine(@"C:\ProgramData", "SOLIDWORKS", "SOLIDWORKS " + year, "weldment profiles"), WeldmentProfiles.VersionFolder(revision, @"C:\ProgramData"));

    [Fact]
    public void A_revision_it_cannot_read_has_no_version_folder() => Assert.Null(WeldmentProfiles.VersionFolder("x", @"C:\ProgramData"));
}
