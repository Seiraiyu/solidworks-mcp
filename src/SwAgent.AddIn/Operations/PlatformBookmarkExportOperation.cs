using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// platform.bookmark_export (design 1124, plan 8.B): IEnoSwBookmarkDownload into an empty folder, with progress, stopped at
/// the request's deadline. platform_unavailable, pointing to platform.export, when the PLM add-in's API cannot be bound
/// (R2027x until a route binds; plan 8.B, Task 6).
/// </summary>
public sealed class PlatformBookmarkExportOperation : Operation<PlatformBookmarkExportRequest, PlatformBookmarkExportResult>
{
    const string Unavailable = "whole-bookmark download is not available";

    readonly AddInServices _services;

    public PlatformBookmarkExportOperation(AddInServices services)
    {
        _services = services;
    }

    protected override PlatformBookmarkExportResult Run(PlatformBookmarkExportRequest request, IOperationContext context)
    {
        string bookmark = PlatformExportRules.BookmarkId(request.BookmarkId);
        string target = PlatformExportRules.Target(request.Target);
        PlatformApi api;
        try
        {
            api = _services.Platform();
            if (api.MissingFor("IEnoSwBookmarkDownload") is string missing)
                throw PlatformApi.Unavailable("capability_missing", missing, "IEnoSwBookmarkDownload");
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.PlatformUnavailable)
        {
            object? given = null;
            string reason = e.Error.Details?.TryGetValue("reason", out given) == true && given is string r ? r : "unavailable";
            throw PlatformApi.Unavailable(reason, $"{Unavailable}: {e.Message}. Export the bookmark's items one by one with platform.export instead", "IEnoSwBookmarkDownload");
        }
        Directory.CreateDirectory(target);
        var progress = new ProgressReporter(_services.Runtime.Events, context, _services.Runtime.UtcNow);
        var o = api.DownloadBookmark(bookmark, Maturity(request.Maturity ?? PlatformMaturity.Any), target, progress.Step);
        var files = Directory.GetFiles(target, "*", SearchOption.AllDirectories);
        bool complete = !progress.Cancelled && o.Code == 0;
        return new PlatformBookmarkExportResult
        {
            Target = target,
            Files = files.Select(f => new PlatformExportFile
            {
                Path = f,
                Type = TypeOf(f),
                PlmId = _services.SolidWorks.FilePlmId(f),
                Item = bookmark,
                Bytes = new FileInfo(f).Length,
            }).ToList(),
            Complete = complete,
            Code = o.Code,
            Steps = progress.Steps,
            LocallyModified = o.LocallyModified.ToList(),
            Duplicate = o.Duplicate.ToList(),
            Wrong = o.Wrong.ToList(),
            Outside = files.Where(f => TypeOf(f) is DocumentType t && t != DocumentType.Part)
                .SelectMany(f => PlatformExportRules.Outside(target, _services.SolidWorks.ResolvedReferences(f)).Select(r => $"{Path.GetFileName(f)} -> {r}"))
                .ToList(),
            Resume = complete ? null : "call platform.bookmark_export again with the same bookmark_id and a new empty target; a download is never merged into a folder",
        };
    }

    static BookmarkMaturity Maturity(PlatformMaturity m) => m switch
    {
        PlatformMaturity.ReleasedOnly => BookmarkMaturity.ReleasedOnly,
        PlatformMaturity.FrozenOrReleased => BookmarkMaturity.FrozenOrReleased,
        _ => BookmarkMaturity.Any,
    };

    static DocumentType? TypeOf(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".SLDPRT" => DocumentType.Part,
        ".SLDASM" => DocumentType.Assembly,
        ".SLDDRW" => DocumentType.Drawing,
        _ => null,
    };

    /// <summary>A finished download's files are all on disk and its references stay inside target.</summary>
    protected override void Verify(PlatformBookmarkExportRequest request, PlatformBookmarkExportResult result, IOperationContext context)
    {
        var missing = result.Files.Where(f => !File.Exists(f.Path)).Select(f => (object?)f.Path).ToList();
        if (missing.Count > 0)
            throw new SwAgentException(ErrorCode.VerificationFailed, "files the download listed are not on disk", new JsonObject { ["check"] = "files", ["missing"] = missing });
        if (result.Complete && result.Outside.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                "the downloaded files still refer to files outside target, so they would not open without the platform",
                new JsonObject { ["check"] = "references", ["outside"] = result.Outside.Select(s => (object?)s).ToList() });
        }
    }
}
