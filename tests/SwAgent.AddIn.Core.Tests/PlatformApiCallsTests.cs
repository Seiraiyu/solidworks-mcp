using System;
using System.Collections.Generic;
using System.IO;
using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PlatformApiCallsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "swmcp-platform-" + Guid.NewGuid().ToString("N"));
    readonly MemoryLog _log = new MemoryLog();

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    PlatformApi Bound(FakePlatform fake) => PlatformApi.Bind(() => fake.Entry, () => typeof(IEnoSwApi).Assembly, _log);

    [Fact]
    public void Reads_give_what_the_add_in_answers()
    {
        var fake = new FakePlatform { Tenant = "acme" };
        var api = Bound(fake);
        Assert.Equal("connected", api.ConnectionStatus());
        Assert.Equal("acme", api.Tenant());
        Assert.Equal(fake.Url, api.PlatformUrl());
        Assert.Equal(fake.Work, api.WorkFolder());
        Assert.Equal("A.1", api.Revision("P1"));
        Assert.Equal("IN_WORK", api.MaturityState("P1"));
        Assert.Equal(fake.RevisionsJson, api.Revisions("P1"));
        Assert.Equal(fake.BookmarksJson, api.Bookmarks("P1", withParent: true));
        Assert.Contains("GetBookmarks(P1,True)", fake.Calls);
        Assert.Equal(fake.RecentJson, api.RecentBookmarks());
        Assert.Equal("knownByServer_unmodifiedSinceDownload", api.SessionStatus(@"C:\work\p.SLDPRT", ""));
        Assert.Equal("UnmodifiedSinceDownload", api.FileStatus(@"C:\work\p.SLDPRT"));
        Assert.Equal("PHID-OF-p.SLDPRT", api.PhidForFile(@"C:\work\p.SLDPRT"));
        Assert.Equal(Path.Combine(fake.Work, "P1.SLDPRT"), api.IsFileInWorkFolder("P1"));
        Assert.Empty(api.Drawings(new[] { "P1" }));
    }

    [Fact]
    public void No_tenant_reads_as_null()
    {
        Assert.Null(Bound(new FakePlatform { Tenant = null }).Tenant());
    }

    [Fact]
    public void Export_hands_the_folder_to_the_add_in()
    {
        var fake = new FakePlatform();
        string path = Bound(fake).Export("P1", _dir)!;
        Assert.Equal(Path.Combine(_dir, "swmcp-part.SLDPRT"), path);
        Assert.True(File.Exists(path));
        Assert.Contains($"Export(P1,{_dir})", fake.Calls);
    }

    [Fact]
    public void A_bookmark_download_reports_progress_and_its_outcome()
    {
        var fake = new FakePlatform();
        var seen = new List<(int, int)>();
        var outcome = Bound(fake).DownloadBookmark("BK1", BookmarkMaturity.Any, _dir, (a, t) => { seen.Add((a, t)); return true; });
        Assert.Equal(0, outcome.Code);
        Assert.Equal(new[] { (1, 3), (2, 3), (3, 3) }, seen.ToArray());
        Assert.Equal(_dir, fake.TargetFolder);
        Assert.Contains("Download(BK1,EnoSwBCMaturity_Any)", fake.Calls);
        Assert.True(File.Exists(Path.Combine(_dir, "swmcp-part.SLDPRT")));
        Assert.Empty(outcome.LocallyModified);
        Assert.Empty(outcome.Duplicate);
        Assert.Empty(outcome.Wrong);
    }

    [Fact]
    public void Answering_false_cancels_the_download()
    {
        var fake = new FakePlatform();
        var outcome = Bound(fake).DownloadBookmark("BK1", BookmarkMaturity.Any, _dir, (a, t) => false);
        Assert.Equal(2, outcome.Code);
        Assert.Equal(new[] { (1, 3, false) }, fake.Steps.ToArray());
        Assert.False(File.Exists(Path.Combine(_dir, "swmcp-part.SLDPRT")));
    }

    [Fact]
    public void A_progress_callback_that_throws_cancels_instead_of_reaching_the_add_in()
    {
        var outcome = Bound(new FakePlatform()).DownloadBookmark("BK1", BookmarkMaturity.Any, _dir, (a, t) => throw new InvalidOperationException("bad step"));
        Assert.Equal(2, outcome.Code);
        Assert.True(_log.Contains("the progress callback failed"));
    }

    [Fact]
    public void CheckBeforeDownload_passes_the_maturity()
    {
        var fake = new FakePlatform();
        Assert.Equal(0, Bound(fake).CheckBeforeDownload("BK1", BookmarkMaturity.ReleasedOnly, (a, t) => true));
        Assert.Contains("CheckBeforeDownload(BK1,EnoSwBCMaturity_ReleasedOnly)", fake.Calls);
    }

    [Fact]
    public void The_progress_object_is_the_add_ins_own_interface_and_its_type_is_built_once()
    {
        var one = PlatformProgress.Create(typeof(IEnoSwProgress), (a, t) => true);
        var two = PlatformProgress.Create(typeof(IEnoSwProgress), (a, t) => false);
        Assert.IsAssignableFrom<IEnoSwProgress>(one);
        Assert.Same(one.GetType(), two.GetType());
        Assert.True(((IEnoSwProgress)one).Step(1, 2));
        Assert.False(((IEnoSwProgress)two).Step(1, 2));
    }

    [Fact]
    public void A_call_that_finds_the_add_ins_objects_gone_marks_the_bridge_broken()
    {
        var fake = new FakePlatform();
        var api = PlatformApi.Bind(() => fake.Entry, () => typeof(IEnoSwApi).Assembly, NullLog.Instance);
        Assert.Equal("connected", api.ConnectionStatus());
        Assert.False(api.Broken);
        fake.ThrowNext = new System.Runtime.InteropServices.COMException("other failure", unchecked((int)0x80004005));
        Assert.Throws<SwAgentException>(() => api.ConnectionStatus());
        Assert.False(api.Broken);
        fake.ThrowNext = new System.Runtime.InteropServices.InvalidComObjectException("gone");
        Assert.Equal(ErrorCode.ApiError, Assert.Throws<SwAgentException>(() => api.ConnectionStatus()).Code);
        Assert.True(api.Broken);
    }

    [Theory]
    [InlineData(unchecked((int)0x80010108))]
    [InlineData(unchecked((int)0x80010007))]
    [InlineData(unchecked((int)0x80010012))]
    [InlineData(unchecked((int)0x800401FD))]
    public void Disconnected_COM_objects_mark_it_broken(int hresult)
    {
        var fake = new FakePlatform();
        var api = PlatformApi.Bind(() => fake.Entry, () => typeof(IEnoSwApi).Assembly, NullLog.Instance);
        fake.ThrowNext = new System.Runtime.InteropServices.COMException("disconnected", hresult);
        Assert.Throws<SwAgentException>(() => api.ConnectionStatus());
        Assert.True(api.Broken);
    }
}
