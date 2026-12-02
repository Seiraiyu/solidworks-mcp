using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentProfilesOperationTests : WeldmentTestBase
{
    WeldmentProfilesResult Profiles(WeldmentProfilesRequest request) => Run(new WeldmentProfilesOperation(Services), request);

    [Fact]
    public void Without_a_standard_it_lists_the_standards_and_their_types()
    {
        string lib = Library();
        var r = Profiles(new WeldmentProfilesRequest());
        Assert.Equal(new[] { lib }, r.Folders);
        Assert.Empty(r.Missing);
        Assert.Null(r.Fallback);
        Assert.Equal(new[] { "ansi", "iso" }, r.Standards);
        Assert.Equal(new[] { "ansi/pipe", "iso/square tube" }, r.Types.Select(t => $"{t.Standard}/{t.Type}"));
        Assert.All(r.Types, t => Assert.Null(t.Sizes));
    }

    [Fact]
    public void A_standard_lists_its_types_sizes_with_their_areas()
    {
        Library();
        var r = Profiles(new WeldmentProfilesRequest { Standard = "ISO" });
        var tube = r.Types.Single();
        Assert.Equal(new[] { "20 x 20 x 2", "40 x 40 x 4" }, tube.Sizes!.Select(s => s.Size));
        Assert.Equal(534.796, tube.Sizes![1].AreaMm2!.Value, 9);
        Assert.Equal(40, tube.Sizes![1].WidthMm!.Value, 9);
    }

    [Fact]
    public void A_type_with_no_data_has_its_configurations_as_sizes()
    {
        Library();
        var pipe = Profiles(new WeldmentProfilesRequest { Standard = "ansi", Type = "Pipe" }).Types.Single();
        Assert.Equal("1 sch 40", pipe.Sizes!.Single().Size);
        Assert.Null(pipe.Sizes![0].AreaMm2);
    }

    [Fact]
    public void With_no_preference_folder_the_running_versions_folder_is_read_and_said()
    {
        Library();
        string gone = PathOf("SOLIDWORKS 2026 profiles");
        Sw.WeldmentProfileFolderList.Clear();
        Sw.WeldmentProfileFolderList.Add(gone);
        Sw.RevisionNumber = "35.0.0";
        Services.ProgramData = PathOf("programdata");
        string own = Path.Combine(Services.ProgramData, "SOLIDWORKS", "SOLIDWORKS 2027", "weldment profiles");
        Directory.CreateDirectory(Path.Combine(own, "din"));
        File.WriteAllText(Path.Combine(own, "din", "pipe.sldlfp"), "");
        var r = Profiles(new WeldmentProfilesRequest());
        Assert.Equal(new[] { gone }, r.Missing);
        Assert.Equal(own, r.Fallback);
        Assert.Equal(new[] { "din" }, r.Standards);
        Assert.Equal(new[] { gone }, Sw.WeldmentProfileFolderList);
    }

    [Fact]
    public void A_standard_the_folders_do_not_hold_names_the_nearest()
    {
        Library();
        var e = Fails(() => Profiles(new WeldmentProfilesRequest { Standard = "isa" }));
        Assert.Equal((ErrorCode.InvalidArgument, "standard"), (e.Code, Field(e)));
        Assert.Contains("iso", e.Message);
    }

    [Fact]
    public void A_type_needs_its_standard()
    {
        Library();
        var e = Fails(() => Profiles(new WeldmentProfilesRequest { Type = "pipe" }));
        Assert.Equal((ErrorCode.InvalidArgument, "type"), (e.Code, Field(e)));
    }
}

public class WeldmentPreferenceGuardTests
{
    /// <summary>Q1551: the profile preference is read, never written.</summary>
    [Fact]
    public void The_weldment_profile_preference_is_never_written()
    {
        var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SolidWorksMcp.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var lines = Directory.GetFiles(Path.Combine(dir!.FullName, "src"), "*.cs", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).ToList();
        Assert.DoesNotContain(lines, l => l.Contains("SetSearchFolders("));
        Assert.DoesNotContain(lines, l => l.Contains("SetUserPreferenceStringValue(") && l.Contains("WeldmentProfiles"));
    }
}
