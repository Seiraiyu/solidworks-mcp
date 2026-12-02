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
    public void An_open_item_is_packed_where_it_is_and_left_open_and_one_with_unsaved_changes_is_skipped()
    {
        var part = _sw.Track(_sw.PlatformItems[PartId]);
        var asm = _sw.Track(_sw.PlatformItems[AsmId]);
        part.Document.Dirty = true;
        var result = Export(new PlatformExportRequest { Documents = { "swmcp-assembly.SLDASM" }, PlmIds = { PartId } });
        Assert.All(result.Items, i => Assert.Equal(PlatformExportStatus.Skipped, i.Outcome));
        Assert.Contains("unsaved changes", result.Items[0].Reason);
        Assert.Empty(asm.PackedTo);
        part.Document.Dirty = false;
        Directory.Delete(_target, recursive: true);
        var again = Export(new PlatformExportRequest { Documents = { "swmcp-assembly.SLDASM" } });
        Assert.Equal(PlatformExportStatus.Exported, again.Items[0].Outcome);
        Assert.Empty(_sw.OpenedByPlmId);
        Assert.Empty(_sw.ClosedTitles);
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
    public void A_reference_outside_the_items_folder_fails_it()
    {
        _sw.Stored[Path.Combine(_target, "swmcp-assembly", "swmcp-assembly.SLDASM")] = new System.Collections.Generic.List<string> { @"C:\work\swmcp-part.SLDPRT" };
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
    public void Bad_requests_are_refused_before_anything_opens()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest())).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { "abc" } })).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { PlmIds = { PartId, PartId } })).Code);
        _sw.Track(FakeDocument.Part("local.SLDPRT", @"C:\local\local.SLDPRT"));
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformExportRequest { Documents = { "local.SLDPRT" } })).Code);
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
