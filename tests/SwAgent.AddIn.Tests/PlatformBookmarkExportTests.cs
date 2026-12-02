using System;
using System.IO;
using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformBookmarkExportTests : IDisposable
{
    readonly FakeSolidWorks _sw = new FakeSolidWorks { Platform = PlatformState.Online };
    readonly FakePlatform _fake = new FakePlatform();
    readonly string _target = Path.Combine(Path.GetTempPath(), "swmcp-bookmark-" + Guid.NewGuid().ToString("N"));

    sealed class PastDeadline : IOperationContext
    {
        public string Method => "platform.bookmark_export";
        public DateTime DeadlineUtc => DateTime.UtcNow.AddSeconds(-1);
        public ILog Log => NullLog.Instance;
    }

    public void Dispose()
    {
        if (Directory.Exists(_target)) Directory.Delete(_target, recursive: true);
    }

    PlatformBookmarkExportResult Export(PlatformBookmarkExportRequest request, IOperationContext? context = null)
    {
        var services = new AddInServices(_sw, "0.1.0-test") { PlatformAddInPath = () => null, PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly };
        IOperation op = new PlatformBookmarkExportOperation(services);
        var result = (PlatformBookmarkExportResult)op.Run(request, context ?? new TestContext());
        op.Verify(request, result, context ?? new TestContext());
        return result;
    }

    [Fact]
    public void Without_the_API_whole_bookmark_download_is_unavailable_and_points_to_platform_export()
    {
        var e = Assert.Throws<SwAgentException>(() => Export(new PlatformBookmarkExportRequest { BookmarkId = "BK1", Target = _target }));
        Assert.Equal(ErrorCode.PlatformUnavailable, e.Code);
        Assert.Contains("whole-bookmark download is not available", e.Message);
        Assert.Contains("platform.export", e.Message);
        Assert.False(Directory.Exists(_target));
    }

    [Fact]
    public void A_bookmark_downloads_with_progress_and_lists_its_files()
    {
        _sw.PlatformObject = _fake.Entry;
        var result = Export(new PlatformBookmarkExportRequest { BookmarkId = "BK1", Target = _target, Maturity = PlatformMaturity.ReleasedOnly });
        Assert.True(result.Complete);
        Assert.Equal(3, result.Steps);
        Assert.Equal(Path.Combine(_target, "swmcp-part.SLDPRT"), Assert.Single(result.Files).Path);
        Assert.Contains(_fake.Calls, c => c == "Download(BK1,EnoSwBCMaturity_ReleasedOnly)");
        Assert.Null(result.Resume);
    }

    [Fact]
    public void A_passed_deadline_stops_it_at_the_next_step_with_a_resume_hint()
    {
        _sw.PlatformObject = _fake.Entry;
        var result = Export(new PlatformBookmarkExportRequest { BookmarkId = "BK1", Target = _target }, new PastDeadline());
        Assert.False(result.Complete);
        Assert.Equal(1, result.Steps);
        Assert.Contains("new empty target", result.Resume);
    }

    [Fact]
    public void Bad_ids_and_non_empty_targets_are_refused()
    {
        _sw.PlatformObject = _fake.Entry;
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformBookmarkExportRequest { BookmarkId = "..", Target = _target })).Code);
        Directory.CreateDirectory(_target);
        File.WriteAllText(Path.Combine(_target, "x"), "x");
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Export(new PlatformBookmarkExportRequest { BookmarkId = "BK1", Target = _target })).Code);
    }
}
