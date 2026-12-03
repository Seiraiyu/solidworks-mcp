using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformExportTests : IDisposable
{
    const string PartId = "0123456789ABCDEF0123456789ABCDEF";
    const string AsmId = "FEDCBA9876543210FEDCBA9876543210";

    readonly FakeSolidWorks _sw = new FakeSolidWorks { Platform = PlatformState.Online };
    readonly AddInServices _services;
    readonly string _target = Path.Combine(Path.GetTempPath(), "swmcp-export-" + Guid.NewGuid().ToString("N"));

    sealed class NearDeadline : IOperationContext
    {
        public string Method => "platform.export";
        public DateTime DeadlineUtc => DateTime.UtcNow;
        public ILog Log => NullLog.Instance;
    }

    sealed class LinesLog : ILog
    {
        public System.Collections.Generic.List<string> Lines { get; } = new System.Collections.Generic.List<string>();
        public bool IsDebugEnabled => false;
        public void Debug(string message) { }
        public void Info(string message) => Lines.Add("INFO " + message);
        public void Warn(string message) => Lines.Add("WARN " + message);
        public void Error(string message, Exception? exception = null) => Lines.Add("ERROR " + message);
    }

    sealed class Recorded : IOperationContext
    {
        public Recorded(DateTime deadlineUtc)
        {
            DeadlineUtc = deadlineUtc;
        }

        public string Method => "platform.export";
        public DateTime DeadlineUtc { get; }
        public LinesLog Lines { get; } = new LinesLog();
        public ILog Log => Lines;
    }

    public PlatformExportTests()
    {
        _services = new AddInServices(_sw, "0.1.0-test") { PlatformAddInPath = () => null };
        var part = FakeDocument.Part("swmcp-part.SLDPRT", @"C:\work\swmcp-part.SLDPRT");
        part.Document.Platform = new DocumentPlatform { PlmId = PartId, ModelType = PlatformModelType.Standard };
        _sw.PlatformItems[PartId] = part;
        var asm = new FakeDocument("swmcp-assembly.SLDASM", @"C:\work\swmcp-assembly.SLDASM", DocumentType.Assembly);
        asm.Document.Platform = new DocumentPlatform { PlmId = AsmId, ModelType = PlatformModelType.Standard };
        asm.Uses.Add(@"C:\work\swmcp-part.SLDPRT");
        _sw.PlatformItems[AsmId] = asm;
        _sw.FilePlmIds["swmcp-part.SLDPRT"] = PartId;
    }

    public void Dispose()
    {
        if (Directory.Exists(_target)) Directory.Delete(_target, recursive: true);
    }

    PlatformExportResult Export(PlatformExportRequest request, IOperationContext? context = null)
    {
        request.Target = request.Target.Length == 0 ? _target : request.Target;
        IOperation op = new PlatformExportOperation(_services);
        var result = (PlatformExportResult)op.Run(request, context ?? new TestContext());
        op.Verify(request, result, context ?? new TestContext());
        return result;
    }

    [Fact]
    public void An_item_not_open_is_opened_read_only_packed_into_its_own_folder_and_closed()
    {
        var result = Export(new PlatformExportRequest { PlmIds = { PartId } });
        Assert.True(result.Complete);
        var item = Assert.Single(result.Items);
        Assert.Equal(PlatformExportStatus.Exported, item.Outcome);
        Assert.Equal(Path.Combine(_target, "swmcp-part"), item.Folder);
        Assert.Equal(new[] { (PartId, true) }, _sw.OpenedByPlmId.ToArray());
        Assert.Contains("swmcp-part.SLDPRT", _sw.ClosedTitles);
        var file = Assert.Single(result.Files);
        Assert.Equal(Path.Combine(_target, "swmcp-part", "swmcp-part.SLDPRT"), file.Path);
        Assert.Equal(DocumentType.Part, file.Type);
        Assert.Equal(PartId, file.PlmId);
        Assert.True(file.Bytes > 0);
        Assert.Empty(_sw.Docs);
    }

    [Fact]
    public void An_assembly_comes_with_the_parts_it_uses()
    {
        var result = Export(new PlatformExportRequest { PlmIds = { AsmId, PartId } });
        Assert.All(result.Items, i => Assert.Equal(PlatformExportStatus.Exported, i.Outcome));
        Assert.Equal(new[] { "swmcp-assembly", "swmcp-part" }, result.Items.Select(i => Path.GetFileName(i.Folder)));
        Assert.True(File.Exists(Path.Combine(_target, "swmcp-assembly", "swmcp-part.SLDPRT")));
        Assert.Equal(3, result.Files.Count);
    }

    [Fact]
    public void An_item_open_in_SOLIDWORKS_or_using_an_open_document_is_skipped_and_left_as_it_was()
    {
        var part = _sw.Track(_sw.PlatformItems[PartId]);
        var result = Export(new PlatformExportRequest { PlmIds = { AsmId, PartId } });
        Assert.All(result.Items, i => Assert.Equal(PlatformExportStatus.Skipped, i.Outcome));
        Assert.Contains("uses swmcp-part.SLDPRT, which is open in SOLIDWORKS", result.Items[0].Reason);
        Assert.Contains("swmcp-part.SLDPRT is open in SOLIDWORKS", result.Items[1].Reason);
        Assert.All(result.Items, i => Assert.Contains("close it and export again", i.Reason));
        Assert.Empty(_sw.PlatformItems[AsmId].PackedTo);
        Assert.Empty(part.PackedTo);
        Assert.Equal(new[] { (AsmId, true) }, _sw.OpenedByPlmId.ToArray());
        Assert.Equal(new[] { "swmcp-assembly.SLDASM" }, _sw.ClosedTitles);
        Assert.Same(part, Assert.Single(_sw.Docs));
        Assert.False(part.Document.Dirty);
    }

    [Fact]
    public void What_Pack_and_Go_marks_changed_is_closed_with_its_changes_discarded()
    {
        var asm = _sw.PlatformItems[AsmId];
        asm.Packed = () => asm.Document.Dirty = true;
        var item = Assert.Single(Export(new PlatformExportRequest { PlmIds = { AsmId } }).Items);
        Assert.Equal(PlatformExportStatus.Exported, item.Outcome);
        Assert.Contains("swmcp-assembly.SLDASM", _sw.ClosedTitles);
        Assert.Empty(_sw.Docs);
    }

    [Fact]
    public void A_COM_error_fails_that_item_and_keeps_the_others()
    {
        _sw.PlatformItems[AsmId].Packed = () => throw new System.Runtime.InteropServices.COMException("Pack and Go broke", unchecked((int)0x80004005));
        var result = Export(new PlatformExportRequest { PlmIds = { AsmId, PartId } });
        var asm = result.Items.Single(i => i.PlmId == AsmId);
        Assert.Equal(PlatformExportStatus.Failed, asm.Outcome);
        Assert.Contains("0x80004005", asm.Reason);
        Assert.Equal(PlatformExportStatus.Exported, result.Items.Single(i => i.PlmId == PartId).Outcome);
        Assert.Contains("swmcp-assembly.SLDASM", _sw.ClosedTitles);
        Assert.Empty(_sw.Docs);
    }

    [Fact]
    public void A_document_open_before_that_changes_fails_verification()
    {
        var other = _sw.Track(FakeDocument.Part("user.SLDPRT", @"C:\local\user.SLDPRT"));
        _sw.PlatformItems[PartId].Packed = () => other.Document.Dirty = true;
        Assert.Equal(ErrorCode.VerificationFailed, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { PartId } })).Code);
    }

    [Fact]
    public void A_file_Pack_and_Go_could_not_copy_fails_the_item_and_the_item_is_still_closed()
    {
        _sw.PlatformItems[AsmId].PackStatus["swmcp-part.SLDPRT"] = 4;
        var item = Assert.Single(Export(new PlatformExportRequest { PlmIds = { AsmId } }).Items);
        Assert.Equal(PlatformExportStatus.Failed, item.Outcome);
        Assert.Contains("swmcp-part.SLDPRT (save_error)", item.Reason);
        Assert.Contains("swmcp-assembly.SLDASM", _sw.ClosedTitles);
    }

    [Fact]
    public void A_reference_SOLIDWORKS_resolves_outside_the_items_folder_fails_it_and_stored_paths_do_not()
    {
        string copy = Path.Combine(_target, "swmcp-assembly", "swmcp-assembly.SLDASM");
        _sw.Stored[copy] = new System.Collections.Generic.List<string> { @"C:\work\swmcp-part.SLDPRT" };
        _sw.Resolved[copy] = new System.Collections.Generic.List<string> { Path.Combine(_target, "swmcp-assembly", "swmcp-part.SLDPRT") };
        Assert.Equal(PlatformExportStatus.Exported, Assert.Single(Export(new PlatformExportRequest { PlmIds = { AsmId } }).Items).Outcome);

        Directory.Delete(_target, recursive: true);
        _sw.Resolved[copy] = new System.Collections.Generic.List<string> { @"C:\work\swmcp-part.SLDPRT" };
        var item = Assert.Single(Export(new PlatformExportRequest { PlmIds = { AsmId } }).Items);
        Assert.Equal(PlatformExportStatus.Failed, item.Outcome);
        Assert.Contains(@"C:\work\swmcp-part.SLDPRT", item.Reason);
    }

    [Fact]
    public void Items_left_when_the_deadline_nears_are_not_started()
    {
        var result = Export(new PlatformExportRequest { PlmIds = { PartId } }, new NearDeadline());
        Assert.False(result.Complete);
        Assert.Equal(PlatformExportStatus.NotStarted, Assert.Single(result.Items).Outcome);
        Assert.Empty(_sw.OpenedByPlmId);
    }

    [Fact]
    public void Every_SOLIDWORKS_step_of_an_item_is_logged_before_it_starts_and_when_it_returns()
    {
        // #101: platform.export blocked for 4 minutes with no log line after it started, so nothing said which step.
        var context = new Recorded(DateTime.UtcNow.AddMinutes(10));
        Export(new PlatformExportRequest { PlmIds = { AsmId } }, context);
        var lines = context.Lines.Lines;
        string[] steps = { "opening it by its PLM id", "reading the documents swmcp-assembly.SLDASM uses", "packing swmcp-assembly.SLDASM with Pack and Go", "closing it", "checking the copy's references" };
        int last = -1;
        foreach (var step in steps)
        {
            int before = lines.FindIndex(l => l.StartsWith($"INFO platform.export: {AsmId}: {step}") && !l.Contains(" done in "));
            int after = lines.FindIndex(l => l.StartsWith($"INFO platform.export: {AsmId}: {step}") && l.Contains(" done in "));
            Assert.True(before > last, $"'{step}' not logged before it started, in order: {string.Join(" | ", lines)}");
            Assert.True(after > before, $"'{step}' not logged when it returned: {string.Join(" | ", lines)}");
            last = after;
        }
    }

    [Fact]
    public void A_deadline_that_nears_inside_an_item_stops_it_before_its_next_step_and_the_next_item_is_not_started()
    {
        // #101: the deadline was checked only between items, so an item that ran long went on step after step.
        var now = DateTime.UtcNow;
        var services = new AddInServices(_sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 0, NullLog.Instance, () => now)) { PlatformAddInPath = () => null };
        var deadline = now.AddMinutes(2);
        _sw.PlatformItems[AsmId].Packed = () => now = deadline.AddSeconds(-5);
        var request = new PlatformExportRequest { PlmIds = { AsmId, PartId }, Target = _target };
        var context = new Recorded(deadline);
        IOperation op = new PlatformExportOperation(services);
        var result = (PlatformExportResult)op.Run(request, context);
        op.Verify(request, result, context);
        Assert.False(result.Complete);
        var asm = result.Items[0];
        Assert.Equal(PlatformExportStatus.Failed, asm.Outcome);
        Assert.Contains("deadline was near before checking the copy's references", asm.Reason);
        Assert.Contains("swmcp-assembly.SLDASM", _sw.ClosedTitles);
        Assert.Equal(PlatformExportStatus.NotStarted, result.Items[1].Outcome);
        Assert.Equal(new[] { (AsmId, true) }, _sw.OpenedByPlmId.ToArray());
        Assert.Contains(context.Lines.Lines, l => l.StartsWith("WARN platform.export: " + AsmId + ": stopped before checking the copy's references"));
        Assert.Empty(_sw.Docs);
    }

    [Fact]
    public void Items_not_found_in_SOLIDWORKS_first_minutes_are_platform_unavailable_connecting()
    {
        // #103: the e2e's fresh-start run had both items answer swFileNotFoundError while SOLIDWORKS was still connecting.
        _services.SolidWorksStartedUtc = () => DateTime.UtcNow.AddSeconds(-20);
        _sw.PlatformItems.Clear();
        var e = Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { AsmId, PartId } }));
        Assert.Equal(ErrorCode.PlatformUnavailable, e.Code);
        Assert.Equal("connecting", e.Error.Details!["reason"]);
        Assert.Contains("may still be connecting to 3DEXPERIENCE", e.Message);
    }

    [Fact]
    public void An_item_not_found_later_in_the_session_fails_that_item_only()
    {
        _services.SolidWorksStartedUtc = () => DateTime.UtcNow.AddMinutes(-10);
        _sw.PlatformItems.Remove(AsmId);
        var result = Export(new PlatformExportRequest { PlmIds = { AsmId, PartId } });
        Assert.Equal(PlatformExportStatus.Failed, result.Items[0].Outcome);
        Assert.Contains("swFileNotFoundError", result.Items[0].Reason);
        Assert.Equal(PlatformExportStatus.Exported, result.Items[1].Outcome);
    }

    [Fact]
    public void One_instance_retried_after_connecting_exports_once_SOLIDWORKS_finds_the_items()
    {
        // 6.A review: the registry keeps one operation instance for the add-in's life, so a retry after 'connecting'
        // must not inherit the first call's count.
        _services.SolidWorksStartedUtc = () => DateTime.UtcNow.AddSeconds(-20);
        var items = _sw.PlatformItems.ToDictionary(p => p.Key, p => p.Value);
        _sw.PlatformItems.Clear();
        IOperation op = new PlatformExportOperation(_services);
        var first = new PlatformExportRequest { PlmIds = { PartId }, Target = _target };
        Assert.Equal(ErrorCode.PlatformUnavailable, Assert.Throws<SwAgentException>(() => op.Run(first, new TestContext())).Code);
        foreach (var p in items) _sw.PlatformItems[p.Key] = p.Value;
        var again = new PlatformExportRequest { PlmIds = { PartId }, Target = _target };
        var result = (PlatformExportResult)op.Run(again, new TestContext());
        op.Verify(again, result, new TestContext());
        Assert.True(result.Complete);
        Assert.Equal(PlatformExportStatus.Exported, Assert.Single(result.Items).Outcome);
    }

    [Fact]
    public void One_instance_after_a_deadline_stop_reports_the_next_export_complete()
    {
        var now = DateTime.UtcNow;
        var services = new AddInServices(_sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 0, NullLog.Instance, () => now)) { PlatformAddInPath = () => null };
        IOperation op = new PlatformExportOperation(services);
        var deadline = now.AddMinutes(2);
        _sw.PlatformItems[AsmId].Packed = () => now = deadline.AddSeconds(-5);
        var stopped = new PlatformExportRequest { PlmIds = { AsmId }, Target = _target };
        var first = (PlatformExportResult)op.Run(stopped, new Recorded(deadline));
        Assert.False(first.Complete);
        _sw.PlatformItems[AsmId].Packed = null;
        now = DateTime.UtcNow;
        var normal = new PlatformExportRequest { PlmIds = { PartId }, Target = Path.Combine(_target, "second") };
        var second = (PlatformExportResult)op.Run(normal, new Recorded(now.AddMinutes(10)));
        op.Verify(normal, second, new TestContext());
        Assert.True(second.Complete);
        Assert.Equal(PlatformExportStatus.Exported, Assert.Single(second.Items).Outcome);
    }

    [Fact]
    public void Bad_requests_are_refused_before_anything_opens()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest())).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { "abc" } })).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { PartId, PartId } })).Code);
        Directory.CreateDirectory(_target);
        File.WriteAllText(Path.Combine(_target, "x.txt"), "x");
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { PartId } })).Code);
        Assert.Empty(_sw.OpenedByPlmId);
    }

    [Theory]
    [InlineData(PlatformState.Offline)]
    [InlineData(PlatformState.None)]
    public void Without_a_platform_session_items_by_PLM_id_are_unavailable(PlatformState state)
    {
        _sw.Platform = state;
        var e = Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { PartId } }));
        Assert.Equal(ErrorCode.PlatformUnavailable, e.Code);
        Assert.Empty(_sw.OpenedByPlmId);
    }
}
