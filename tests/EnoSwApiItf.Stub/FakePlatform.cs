using System;
using System.Collections.Generic;
using System.IO;

namespace EnoSwApiItf.Fakes;

/// <summary>The add-in object a test hands the bridge: only IEnoSwInterface, handing out its FakePlatform.</summary>
public sealed class FakePlatformEntry : IEnoSwInterface
{
    readonly FakePlatform _platform;

    public FakePlatformEntry(FakePlatform platform)
    {
        _platform = platform;
    }

    public object? GetManager(string capability)
    {
        _platform.Asked.Add(capability);
        return _platform.Missing.Contains(capability) ? null : _platform;
    }
}

/// <summary>
/// A PLM Services add-in for tests: the manager <see cref="Entry"/>'s GetManager hands out for every capability not in
/// <see cref="Missing"/>, answering every interface the bridge uses with the values set here.
/// </summary>
public sealed class FakePlatform : IEnoSwConnection2, IEnoSwApi3, IEnoSwRevisions, IEnoSwRelations4,
    IEnoSwRelations5, IEnoSwRecentBookmarks, IEnoSwMySession, IEnoSwOpen3, IEnoSwBookmarkDownload, IEnoSwBookmarkDownload3,
    IEnoSwAuthoring
{
    public FakePlatform()
    {
        Entry = new FakePlatformEntry(this);
    }

    /// <summary>What SOLIDWORKS' GetAddInObject would give: the object to bind the bridge over.</summary>
    public IEnoSwInterface Entry { get; }

    /// <summary>Capabilities GetManager answers null for.</summary>
    public HashSet<string> Missing { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The capabilities GetManager was asked for, in order.</summary>
    public List<string> Asked { get; } = new List<string>();

    /// <summary>Every member called, with its arguments.</summary>
    public List<string> Calls { get; } = new List<string>();

    /// <summary>Thrown by the next member called (not GetManager), then cleared.</summary>
    public Exception? ThrowNext { get; set; }

    public EnoSwConnectionStatus Connection { get; set; } = EnoSwConnectionStatus.connected;
    public string? Tenant { get; set; } = "tenant-1";
    public string Url { get; set; } = "https://platform.example/3dspace";
    public string Work { get; set; } = @"C:\work";
    public string RevisionOf { get; set; } = "A.1";
    public string Maturity { get; set; } = "IN_WORK";
    public string RevisionsJson { get; set; } = "[\"A.1\",\"B.1\"]";
    public string BookmarksJson { get; set; } = "[{\"id\":\"BK1\",\"title\":\"swmcp-suite\"}]";
    public string RecentJson { get; set; } = "[{\"id\":\"BK1\",\"title\":\"swmcp-suite\"}]";
    public string[] DrawingIds { get; set; } = new string[0];

    /// <summary>The files Export and Download write into the folder they are given.</summary>
    public List<string> Files { get; } = new List<string> { "swmcp-part.SLDPRT" };

    public int DownloadSteps { get; set; } = 3;
    public int DownloadCode { get; set; }
    public int CancelledCode { get; set; } = 2;

    /// <summary>Each progress step Download reported, and what the progress object answered.</summary>
    public List<(int Actual, int Total, bool Answer)> Steps { get; } = new List<(int, int, bool)>();

    void Called(string what)
    {
        Calls.Add(what);
        var e = ThrowNext;
        if (e == null) return;
        ThrowNext = null;
        throw e;
    }

    void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var name in Files) File.WriteAllText(Path.Combine(folder, name), "fake");
    }

    public EnoSwConnectionStatus GetConnectionStatus() { Called("GetConnectionStatus"); return Connection; }

    public bool GetTenant(out string tenantName) { Called("GetTenant"); tenantName = Tenant ?? ""; return Tenant != null; }

    public string GetPlatformUrl() { Called("GetPlatformUrl"); return Url; }

    public string GetWorkFolder() { Called("GetWorkFolder"); return Work; }

    public string GetPhidForFile(string path) { Called($"GetPhidForFile({path})"); return "PHID-OF-" + Path.GetFileName(path); }

    public FileStatus GetFileStatus(string path) { Called($"GetFileStatus({path})"); return FileStatus.UnmodifiedSinceDownload; }

    public string IsFileInWorkFolder(string phid) { Called($"IsFileInWorkFolder({phid})"); return Path.Combine(Work, phid + ".SLDPRT"); }

    public string GetRevision(string phid) { Called($"GetRevision({phid})"); return RevisionOf; }

    public string GetMaturityState(string phid) { Called($"GetMaturityState({phid})"); return Maturity; }

    public string GetRevisions(string phid) { Called($"GetRevisions({phid})"); return RevisionsJson; }

    public string GetBookmarks(string physicadId, bool withParent) { Called($"GetBookmarks({physicadId},{withParent})"); return BookmarksJson; }

    public string[] GetDrawings(string[] physicalids) { Called($"GetDrawings({string.Join(",", physicalids)})"); return DrawingIds; }

    public string Get() { Called("Get"); return RecentJson; }

    public EnoSwMySessionStatus GetSessionStatus(string fileFullPath, string configurationName)
    {
        Called($"GetSessionStatus({fileFullPath},{configurationName})");
        return EnoSwMySessionStatus.knownByServer_unmodifiedSinceDownload;
    }

    public string Export(string phid, string targetDirectory)
    {
        Called($"Export({phid},{targetDirectory})");
        Write(targetDirectory);
        return Path.Combine(targetDirectory, Files[0]);
    }

    public string TargetFolder { get; set; } = "";

    public string[] DuplicateBookmarks => new string[0];

    public string[] WrongBookmarks => new string[0];

    public string[] LocallyModifiedFiles { get; set; } = new string[0];

    public bool IsUpToDate(string bookmarkId) { Called($"IsUpToDate({bookmarkId})"); return false; }

    public int Download(string bookmarkId, eBookmarkContentType bct, eBookmarkContentMaturity bcm, IEnoSwProgress progress)
    {
        Called($"Download({bookmarkId},{bcm})");
        for (int i = 1; i <= DownloadSteps; i++)
        {
            bool go = progress.Step(i, DownloadSteps);
            Steps.Add((i, DownloadSteps, go));
            if (!go) return CancelledCode;
        }
        Write(TargetFolder);
        return DownloadCode;
    }

    public int CheckBeforeDownload(string bookmarkId, eBookmarkContentType bct, eBookmarkContentMaturity bcm, IEnoSwProgress progress)
    {
        Called($"CheckBeforeDownload({bookmarkId},{bcm})");
        return progress.Step(1, 1) ? 0 : CancelledCode;
    }

    public string AddToBookmark(string bookmarkId, string[] phids) { Called("AddToBookmark"); return ""; }

    public string[] Delete(string[] phids) { Called("Delete"); return phids; }
}
