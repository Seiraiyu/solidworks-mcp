using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Two SOLIDWORKS 2027 calls the add-in must never make (plan 11.B Task 10, runs 20261202-093137-211 and
/// 20261202-093501-912): the 3D-sketch toggle used to close a 3D sketch crashed SOLIDWORKS, so it is called once, in
/// SolidWorksSketchEditor.Open3d, and sketches are closed with InsertSketch; and ISketchRelationManager.AddRelation failed
/// with an access violation inside SOLIDWORKS. Read from the add-in's source, since no unit test can run SOLIDWORKS.
/// </summary>
public class SketchCallGuardTests
{
    static string AddInSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SolidWorksMcp.slnx"))) dir = dir.Parent;
        Assert.True(dir != null, "the repository root (SolidWorksMcp.slnx) is above the test's folder");
        return Path.Combine(dir!.FullName, "src", "SwAgent.AddIn");
    }

    static (string File, string Line)[] Calls(string pattern) =>
        Directory.GetFiles(AddInSource(), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadAllLines(f).Select(l => (File: Path.GetFileName(f), Line: l)))
            .Where(x => !x.Line.TrimStart().StartsWith("//", StringComparison.Ordinal) && Regex.IsMatch(x.Line, pattern))
            .ToArray();

    [Fact]
    public void The_3d_sketch_toggle_is_called_once_to_open_a_3d_sketch()
    {
        var calls = Calls(@"\.Insert3DSketch\s*\(");
        var only = Assert.Single(calls);
        Assert.Equal("SolidWorksSketch.cs", only.File);
        Assert.Contains("doc.SketchManager.Insert3DSketch(true)", only.Line);
    }

    [Fact]
    public void Relations_are_never_added_through_the_relation_manager()
    {
        Assert.Empty(Calls(@"\.AddRelation\s*\("));
    }
}
