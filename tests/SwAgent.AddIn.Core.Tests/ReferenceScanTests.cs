using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ReferenceScanTests
{
    static Func<string, bool> On(params string[] files) => p => files.Any(f => FilePaths.Same(f, p));

    [Fact]
    public void A_reference_at_its_stored_path_is_found()
    {
        var pairs = ReferenceStates.Pair(new[] { @"C:\w\block.SLDPRT" }, new[] { @"c:\W\BLOCK.SLDPRT" }, On(@"C:\w\block.SLDPRT"));
        var p = Assert.Single(pairs);
        Assert.Equal(FileReferenceState.Found, p.State);
        Assert.Equal(@"C:\w\block.SLDPRT", p.Stored);
        Assert.Equal(@"c:\W\BLOCK.SLDPRT", p.Resolved);
    }

    [Fact]
    public void Another_file_of_the_same_name_is_substituted()
    {
        var pairs = ReferenceStates.Pair(new[] { @"C:\w\parts\p.SLDPRT" }, new[] { @"C:\w\p.SLDPRT" }, On(@"C:\w\p.SLDPRT"));
        Assert.Equal(FileReferenceState.Substituted, pairs.Single().State);
        Assert.Equal(@"C:\w\p.SLDPRT", pairs.Single().Resolved);
    }

    [Fact]
    public void A_file_nowhere_is_missing_with_no_resolved_path()
    {
        var pairs = ReferenceStates.Pair(new[] { @"C:\w\parts\p.SLDPRT" }, new[] { @"C:\w\parts\p.SLDPRT" }, On());
        Assert.Equal(FileReferenceState.Missing, pairs.Single().State);
        Assert.Null(pairs.Single().Resolved);
        Assert.Equal(FileReferenceState.Missing, ReferenceStates.Pair(new[] { @"C:\w\q.SLDPRT" }, new string[0], On()).Single().State);
    }

    [Fact]
    public void A_stored_file_on_disk_that_search_did_not_name_is_found_there()
    {
        var pairs = ReferenceStates.Pair(new[] { @"C:\w\q.SLDPRT" }, new string[0], On(@"C:\w\q.SLDPRT"));
        Assert.Equal(FileReferenceState.Found, pairs.Single().State);
        Assert.Equal(@"C:\w\q.SLDPRT", pairs.Single().Resolved);
    }

    [Fact]
    public void Pairs_go_by_position_then_by_name_and_extra_resolved_paths_come_last()
    {
        var stored = new[] { @"C:\a\x.SLDPRT", @"C:\a\y.SLDPRT" };
        var resolved = new[] { @"C:\b\y.SLDPRT", @"C:\a\x.SLDPRT", @"C:\a\new.SLDPRT" };
        var pairs = ReferenceStates.Pair(stored, resolved, On(resolved));
        Assert.Equal(new[] { @"C:\a\x.SLDPRT", @"C:\a\y.SLDPRT", @"C:\a\new.SLDPRT" }, pairs.Select(p => p.Stored).ToArray());
        Assert.Equal(new[] { FileReferenceState.Found, FileReferenceState.Substituted, FileReferenceState.Found }, pairs.Select(p => p.State).ToArray());
        Assert.Equal(@"C:\b\y.SLDPRT", pairs[1].Resolved);
    }

    [Fact]
    public void The_scan_stops_at_max_files_or_at_80_percent_of_the_deadline()
    {
        var start = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var now = start;
        var budget = new ScanBudget(start, start.AddSeconds(100), 3, () => now);
        Assert.Equal(start.AddSeconds(80), budget.StopAtUtc);
        Assert.Null(budget.StopReason(2));
        Assert.Equal("max_files", budget.StopReason(3));
        now = start.AddSeconds(79.9);
        Assert.Null(budget.StopReason(0));
        now = start.AddSeconds(80);
        Assert.Equal("deadline", budget.StopReason(0));
    }

    [Fact]
    public void Reading_the_users_again_stops_at_95_percent_of_the_deadline()
    {
        var start = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var now = start;
        var budget = new ScanBudget(start, start.AddSeconds(100), 3, () => now);
        Assert.Equal(start.AddSeconds(95), budget.CheckStopAtUtc);
        now = start.AddSeconds(94.9);
        Assert.False(budget.CheckMustStop());
        now = start.AddSeconds(95);
        Assert.True(budget.CheckMustStop());
    }

    [Fact]
    public void Folders_give_assemblies_then_drawings_then_parts_each_once_without_lock_files()
    {
        string root = Path.Combine(Path.GetTempPath(), "swagent-tests", "folder-scan-" + Guid.NewGuid().ToString("N"));
        string sub = Path.Combine(root, "sub");
        Directory.CreateDirectory(sub);
        foreach (string name in new[] { "b.SLDPRT", "a.sldprt", "z.SLDASM", "d.SLDDRW", "~$z.SLDASM", "notes.txt", "a.STEP" }) File.WriteAllText(Path.Combine(root, name), "");
        File.WriteAllText(Path.Combine(sub, "c.SLDASM"), "");
        try
        {
            var flat = FolderScan.Files(new[] { root, root + "\\" }, recursive: false);
            Assert.Equal(new[] { "z.SLDASM", "d.SLDDRW", "a.sldprt", "b.SLDPRT" }, flat.Select(Path.GetFileName).ToArray());
            var deep = FolderScan.Files(new[] { root }, recursive: true);
            Assert.Equal(new[] { "c.SLDASM", "z.SLDASM", "d.SLDDRW", "a.sldprt", "b.SLDPRT" }, deep.Select(Path.GetFileName).ToArray());
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData(0, "broken")]
    [InlineData(1, "locked")]
    [InlineData(3, "in_context")]
    [InlineData(4, "out_of_context")]
    [InlineData(5, "dangling")]
    [InlineData(9, "status_9")]
    public void External_statuses_have_wire_names(int status, string name)
    {
        Assert.Equal(name, ExternalStatus.Name(status));
    }
}
