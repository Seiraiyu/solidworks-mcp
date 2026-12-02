using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FileWhereUsedOperationTests : DocumentTestBase
{
    sealed class ClockContext : IOperationContext
    {
        public ClockContext(DateTime deadlineUtc) => DeadlineUtc = deadlineUtc;
        public string Method => "file.where_used";
        public DateTime DeadlineUtc { get; }
        public ILog Log => NullLog.Instance;
    }

    FileWhereUsedResult WhereUsed(FileWhereUsedRequest request) => Run(new FileWhereUsedOperation(Services), request);

    string OnDisk(string name, params string[] stores)
    {
        string path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, name);
        Sw.Disk[path] = stores.ToList();
        return path;
    }

    [Fact]
    public void Direct_users_and_one_through_a_subassembly_are_found_in_the_files_folder()
    {
        string plate = OnDisk("plate.SLDPRT");
        string sub = OnDisk("sub.SLDASM", plate);
        string top = OnDisk("top.SLDASM", sub);
        string drw = OnDisk("plate.SLDDRW", plate);
        string derived = OnDisk("derived.SLDPRT", plate);
        OnDisk("other.SLDPRT");
        var result = WhereUsed(new FileWhereUsedRequest { Path = plate });
        Assert.Equal(new[] { Folder }, result.Folders.ToArray());
        Assert.Equal(new[] { (derived, WhereUsedVia.Direct), (drw, WhereUsedVia.Direct), (sub, WhereUsedVia.Direct), (top, WhereUsedVia.Through) },
            result.Users.Select(u => (u.File, u.Via)).ToArray());
        Assert.Equal(new[] { top, sub, plate }, result.Users.Last().Chain.ToArray());
        Assert.All(result.Users, u => Assert.Equal(WhereUsedMatch.StoredPath, u.Match));
        Assert.True(result.Complete);
        Assert.Null(result.StoppedBy);
        Assert.Equal((5, 0, 0), (result.FilesRead, result.FilesNotReached, result.OpenRead));
        Assert.DoesNotContain(Sw.DirectReads, r => r.Path == plate);
        Assert.All(Sw.DirectReads, r => Assert.False(r.Search));
        Assert.Contains(result.Checks, c => c.Contains("read again"));
        Assert.Empty(Sw.Docs);
    }

    [Fact]
    public void A_file_storing_another_path_of_the_same_name_is_a_same_name_user()
    {
        string p = OnDisk("p.SLDPRT");
        string asm = OnDisk("asm.SLDASM", PathOf(@"parts\p.SLDPRT"));
        var user = Assert.Single(WhereUsed(new FileWhereUsedRequest { Path = p }).Users);
        Assert.Equal((asm, WhereUsedMatch.SameName, PathOf(@"parts\p.SLDPRT")), (user.File, user.Match, user.Stored));
    }

    [Fact]
    public void An_open_document_is_read_in_memory_so_its_unsaved_component_counts()
    {
        string plate = OnDisk("plate.SLDPRT");
        string asm = OnDisk("asm.SLDASM");
        var doc = Sw.Track(FakeDocument.NewAssembly("asm", asm));
        doc.MemoryReferences.Add(plate);
        var result = WhereUsed(new FileWhereUsedRequest { Path = plate });
        var user = Assert.Single(result.Users);
        Assert.True(user.Open);
        Assert.Equal((1, 0), (result.OpenRead, result.FilesRead));
        Assert.DoesNotContain(Sw.DirectReads, r => r.Path == asm);
    }

    [Fact]
    public void Folders_and_their_subfolders_when_recursive()
    {
        string plate = OnDisk("plate.SLDPRT");
        string deep = OnDisk(@"deep\asm.SLDASM", plate);
        Assert.Empty(WhereUsed(new FileWhereUsedRequest { Path = plate }).Users);
        Assert.Equal(deep, WhereUsed(new FileWhereUsedRequest { Path = plate, Recursive = true }).Users.Single().File);
        Assert.Equal(deep, WhereUsed(new FileWhereUsedRequest { Path = plate, Folders = new() { PathOf("deep") } }).Users.Single().File);
    }

    [Fact]
    public void Max_files_stops_the_scan_with_what_it_found()
    {
        string plate = OnDisk("plate.SLDPRT");
        for (int i = 0; i < 10; i++) OnDisk($"asm{i}.SLDASM", plate);
        var result = WhereUsed(new FileWhereUsedRequest { Path = plate, MaxFiles = 4 });
        Assert.False(result.Complete);
        Assert.Equal("max_files", result.StoppedBy);
        Assert.Equal((4, 6), (result.FilesRead, result.FilesNotReached));
        Assert.Equal(4, result.Users.Count);
    }

    [Fact]
    public void The_scan_stops_at_80_percent_of_the_deadline_instead_of_timing_out()
    {
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var services = new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 0, NullLog.Instance, () => now));
        string plate = OnDisk("plate.SLDPRT");
        for (int i = 0; i < 10; i++) OnDisk($"asm{i}.SLDASM", plate);
        Sw.OnDirectRead = _ => now = now.AddSeconds(30);
        IOperation op = new FileWhereUsedOperation(services);
        var result = (FileWhereUsedResult)op.Run(new FileWhereUsedRequest { Path = plate }, new ClockContext(now.AddSeconds(120)));
        Assert.Equal("deadline", result.StoppedBy);
        Assert.Equal((4, 6), (result.FilesRead, result.FilesNotReached));
        Assert.True(result.ElapsedMs >= 96_000);
        Assert.True(result.MsPerFile > 0);
        Assert.Contains(result.Checks, c => c.Contains("0 of the 4 user(s)") && c.Contains("4 not read again"));
    }

    /// <summary>A clock that moves 1 s on every read; deadline 120 s after the start.</summary>
    (FileWhereUsedResult Result, DateTime End, DateTime Deadline) WhereUsedAgainstTheClock(int users)
    {
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var deadline = now.AddSeconds(120);
        var services = new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 0, NullLog.Instance, () => now));
        string plate = OnDisk("plate.SLDPRT");
        for (int i = 0; i < users; i++) OnDisk($"asm{i:D3}.SLDASM", plate);
        Sw.OnDirectRead = _ => now = now.AddSeconds(1);
        IOperation op = new FileWhereUsedOperation(services);
        var result = (FileWhereUsedResult)op.Run(new FileWhereUsedRequest { Path = plate, MaxFiles = MostFilesForTest }, new ClockContext(deadline));
        return (result, now, deadline);
    }

    const int MostFilesForTest = 1000;

    [Fact]
    public void Reading_the_users_again_shares_the_deadline_so_scan_and_check_together_end_before_it()
    {
        var (result, end, deadline) = WhereUsedAgainstTheClock(200);
        Assert.True(end < deadline, $"ended {(end - deadline).TotalSeconds} s past the deadline");
        Assert.Equal(96, result.FilesRead);
        Assert.Equal(96, result.Users.Count);
        Assert.False(result.Complete);
        Assert.Equal("deadline", result.StoppedBy);
        Assert.Contains(result.Checks, c => c.Contains("18 of the 96 user(s)") && c.Contains("78 not read again"));
    }

    [Fact]
    public void A_scan_that_read_everything_but_could_not_read_every_user_again_is_not_complete()
    {
        var (result, end, deadline) = WhereUsedAgainstTheClock(70);
        Assert.True(end < deadline);
        Assert.Equal((70, 0), (result.FilesRead, result.FilesNotReached));
        Assert.False(result.Complete);
        Assert.Equal("deadline", result.StoppedBy);
        Assert.Contains(result.Checks, c => c.Contains("44 of the 70 user(s)") && c.Contains("26 not read again"));
    }

    [Fact]
    public void A_scan_with_time_to_read_every_user_again_is_complete()
    {
        var (result, end, deadline) = WhereUsedAgainstTheClock(40);
        Assert.True(end < deadline);
        Assert.True(result.Complete);
        Assert.Null(result.StoppedBy);
        Assert.Contains(result.Checks, c => c.Contains("each of the 40 user(s)"));
    }

    [Fact]
    public void A_damaged_file_is_unreadable_and_the_scan_goes_on_but_a_part_that_uses_nothing_is_read()
    {
        string plate = OnDisk("plate.SLDPRT");
        string broken = OnDisk("broken.SLDASM");
        Sw.Damaged.Add(broken);
        OnDisk("asm.SLDASM", plate);
        OnDisk("plain.SLDPRT");
        var result = WhereUsed(new FileWhereUsedRequest { Path = plate });
        var bad = Assert.Single(result.Unreadable);
        Assert.Equal(broken, bad.File);
        Assert.Contains("reads nothing", bad.Reason);
        Assert.Equal(2, result.FilesRead);
        Assert.Single(result.Users);
        Assert.True(result.Complete);
    }

    [Fact]
    public void A_file_locked_by_another_program_is_unreadable()
    {
        string plate = OnDisk("plate.SLDPRT");
        string locked = OnDisk("locked.SLDASM", plate);
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = WhereUsed(new FileWhereUsedRequest { Path = plate });
            Assert.Contains("locked", Assert.Single(result.Unreadable).Reason);
            Assert.DoesNotContain(Sw.DirectReads, r => r.Path == locked);
        }
    }

    [Fact]
    public void A_user_that_no_longer_names_the_file_when_read_again_is_verification_failed()
    {
        string plate = OnDisk("plate.SLDPRT");
        string asm = OnDisk("asm.SLDASM", plate);
        int reads = 0;
        Sw.OnDirectRead = p =>
        {
            if (p == asm && ++reads == 2) Sw.Disk[asm] = new();
        };
        var e = Fails(() => WhereUsed(new FileWhereUsedRequest { Path = plate }));
        Assert.Equal((ErrorCode.VerificationFailed, "user_names_file", asm), (e.Code, e.Error.Details!["check"], e.Error.Details["file"]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10001)]
    public void Max_files_out_of_range_is_refused(int max)
    {
        var e = Fails(() => WhereUsed(new FileWhereUsedRequest { Path = OnDisk("plate.SLDPRT"), MaxFiles = max }));
        Assert.Equal((ErrorCode.InvalidArgument, "/max_files"), (e.Code, e.Error.Details!["field"]));
    }

    [Fact]
    public void A_folder_that_is_not_there_is_refused_by_its_pointer()
    {
        string plate = OnDisk("plate.SLDPRT");
        var e = Fails(() => WhereUsed(new FileWhereUsedRequest { Path = plate, Folders = new() { Folder, PathOf("nowhere") } }));
        Assert.Equal("/folders/1", e.Error.Details!["field"]);
        e = Fails(() => WhereUsed(new FileWhereUsedRequest { Path = plate, Folders = new() { "relative" } }));
        Assert.Equal("/folders/0", e.Error.Details!["field"]);
    }
}
