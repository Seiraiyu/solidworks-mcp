using System;
using System.Collections.Generic;
using System.Linq;

namespace SwAgent.AddIn.Core;

/// <summary>The typed calls 8.A's probe and 8.B's operations use. Enum results come back as the add-in's own names.</summary>
public sealed partial class PlatformApi
{
    static readonly string[] NoStrings = new string[0];

    /// <summary>notConnected, connecting, connected or disconnecting.</summary>
    public string? ConnectionStatus() => Call("IEnoSwConnection2", "GetConnectionStatus", new object?[0])?.ToString();

    public string? Tenant()
    {
        var args = new object?[] { null };
        return Call("IEnoSwApi", "GetTenant", args) is true ? args[0] as string : null;
    }

    public string? PlatformUrl() => Call("IEnoSwApi", "GetPlatformUrl", new object?[0]) as string;

    public string? WorkFolder() => Call("IEnoSwApi", "GetWorkFolder", new object?[0]) as string;

    public string? PhidForFile(string path) => Call("IEnoSwApi", "GetPhidForFile", new object?[] { path }) as string;

    /// <summary>EnoSwApiItf's FileStatus name, for example UnmodifiedSinceDownload.</summary>
    public string? FileStatus(string path) => Call("IEnoSwApi", "GetFileStatus", new object?[] { path })?.ToString();

    public string? IsFileInWorkFolder(string phid) => Call("IEnoSwApi", "IsFileInWorkFolder", new object?[] { phid }) as string;

    public string? Revision(string phid) => Call("IEnoSwApi3", "GetRevision", new object?[] { phid }) as string;

    public string? MaturityState(string phid) => Call("IEnoSwApi3", "GetMaturityState", new object?[] { phid }) as string;

    public string? Revisions(string phid) => Call("IEnoSwRevisions", "GetRevisions", new object?[] { phid }) as string;

    public string? Bookmarks(string phid, bool withParent) => Call("IEnoSwRelations4", "GetBookmarks", new object?[] { phid, withParent }) as string;

    public IReadOnlyList<string> Drawings(IReadOnlyList<string> phids) =>
        Call("IEnoSwRelations5", "GetDrawings", new object?[] { phids.ToArray() }) as string[] ?? NoStrings;

    public string? RecentBookmarks() => Call("IEnoSwRecentBookmarks", "Get", new object?[0]) as string;

    /// <summary>EnoSwMySessionStatus's name, for example knownByServer_unmodifiedSinceDownload.</summary>
    public string? SessionStatus(string path, string configuration) =>
        Call("IEnoSwMySession", "GetSessionStatus", new object?[] { path, configuration })?.ToString();

    public string? Export(string phid, string folder) => Call("IEnoSwOpen3", "Export", new object?[] { phid, folder }) as string;

    public int CheckBeforeDownload(string bookmarkId, BookmarkMaturity maturity, Func<int, int, bool> step) =>
        (int)Call("IEnoSwBookmarkDownload3", "CheckBeforeDownload",
            new object?[] { bookmarkId, Enum("eBookmarkContentType", 0), Enum("eBookmarkContentMaturity", (int)maturity), Progress(step) })!;

    public BookmarkDownloadOutcome DownloadBookmark(string bookmarkId, BookmarkMaturity maturity, string folder, Func<int, int, bool> step)
    {
        Call("IEnoSwBookmarkDownload", "set_TargetFolder", new object?[] { folder });
        int code = (int)Call("IEnoSwBookmarkDownload", "Download",
            new object?[] { bookmarkId, Enum("eBookmarkContentType", 0), Enum("eBookmarkContentMaturity", (int)maturity), Progress(step) })!;
        return new BookmarkDownloadOutcome(code, Strings("get_LocallyModifiedFiles"), Strings("get_DuplicateBookmarks"), Strings("get_WrongBookmarks"));
    }

    IReadOnlyList<string> Strings(string getter) => Call("IEnoSwBookmarkDownload", getter, new object?[0]) as string[] ?? NoStrings;

    object Enum(string name, int value) =>
        System.Enum.ToObject(EnumType(name) ?? throw Unavailable("api_changed", $"{ApiVersion} has no enum {name}", name), value);

    /// <summary>An IEnoSwProgress calling <paramref name="step"/>; an exception from it is logged and answers false (stop).</summary>
    object Progress(Func<int, int, bool> step) =>
        PlatformProgress.Create(Interface(PlatformMembers.ProgressInterface), (actual, total) =>
        {
            try
            {
                return step(actual, total);
            }
            catch (Exception e)
            {
                _log.Error($"platform: the progress callback failed at step {actual} of {total}; asking the add-in to stop", e);
                return false;
            }
        });
}
