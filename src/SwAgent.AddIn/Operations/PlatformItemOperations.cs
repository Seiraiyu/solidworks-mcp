using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>Open documents by their place on the platform.</summary>
static class PlatformDocuments
{
    /// <summary>The open document (hidden ones included) whose PLM id is <paramref name="plmId"/>, or null.</summary>
    public static ISwDocument? Find(ISolidWorksApplication sw, string plmId) =>
        sw.Documents().FirstOrDefault(d => string.Equals(d.Info().Platform?.PlmId, plmId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The platform document <paramref name="document"/> names, and its PLM id; invalid_argument for a local document.</summary>
    public static (ISwDocument Document, string PlmId) Named(ISolidWorksApplication sw, string document, string field)
    {
        var doc = DocumentLocator.Find(sw, document, field);
        var info = doc.Info();
        if (info.Platform == null)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{info.Title} is a local document with no place on the 3DEXPERIENCE platform; the platform operations take platform documents",
                new JsonObject { ["field"] = field, ["document"] = document });
        }
        return (doc, info.Platform.PlmId);
    }
}

/// <summary>
/// platform.item (design 1124, plan 8.B): what SOLIDWORKS knows of an item (when open) and what the PLM add-in's API
/// says (when it binds). A read that fails is left out and named in unavailable; nothing is opened or written.
/// </summary>
public sealed class PlatformItemOperation : Operation<PlatformItemRequest, PlatformItemResult>
{
    readonly AddInServices _services;

    public PlatformItemOperation(AddInServices services)
    {
        _services = services;
    }

    protected override PlatformItemResult Run(PlatformItemRequest request, IOperationContext context)
    {
        if ((request.PlmId == null) == (request.Document == null))
            throw new SwAgentException(ErrorCode.InvalidArgument, "give plm_id or document, one of them", new JsonObject { ["field"] = "plm_id" });
        ISwDocument? open;
        string plmId;
        if (request.Document != null)
        {
            (open, plmId) = PlatformDocuments.Named(_services.SolidWorks, request.Document, "document");
        }
        else
        {
            plmId = PlatformExportRules.PlmId(request.PlmId, "plm_id");
            open = PlatformDocuments.Find(_services.SolidWorks, plmId);
        }
        var result = new PlatformItemResult { PlmId = plmId, Open = open != null };
        if (open != null)
        {
            var info = open.Info();
            result.Title = info.Title;
            result.Type = info.Type;
            result.Path = info.Path;
            result.Dirty = info.Dirty;
            result.ModelType = info.Platform?.ModelType;
        }
        PlatformApi api;
        try
        {
            api = _services.Platform();
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.PlatformUnavailable)
        {
            result.Unavailable = e.Message;
            return result;
        }
        string? Read(Func<string?> read, string what)
        {
            try
            {
                return read();
            }
            catch (SwAgentException e)
            {
                context.Log.Warn($"platform.item: could not read {what}: {e.Message}");
                result.Unavailable ??= $"{what}: {e.Message}";
                return null;
            }
        }
        result.Revision = Read(() => api.Revision(plmId), "the revision");
        result.Maturity = Read(() => api.MaturityState(plmId), "the maturity");
        result.Revisions = Read(() => api.Revisions(plmId), "the revisions");
        string? bookmarks = Read(() => api.Bookmarks(plmId, withParent: true), "the bookmarks");
        if (bookmarks != null) result.Bookmarks = PlatformBookmarkText.Parse(bookmarks) ?? new System.Collections.Generic.List<PlatformBookmark>();
        var drawings = Read(() => string.Join("\n", api.Drawings(new[] { plmId })), "the drawings");
        if (drawings != null) result.Drawings = drawings.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        result.Path ??= Read(() => api.IsFileInWorkFolder(plmId), "the work-folder file") is string p && p.Length > 0 ? p : null;
        if (result.Path != null) result.SessionStatus = Read(() => api.SessionStatus(result.Path, ""), "the session state");
        return result;
    }

    /// <summary>The item is still open, or still not open, as reported.</summary>
    protected override void Verify(PlatformItemRequest request, PlatformItemResult result, IOperationContext context)
    {
        bool open = PlatformDocuments.Find(_services.SolidWorks, result.PlmId) != null;
        if (open != result.Open)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the item {(open ? "opened" : "closed")} while it was read; ask again");
    }
}

/// <summary>
/// platform.bookmarks (design 1124, plan 8.B): the recent bookmarks, or an item's, from the PLM add-in's API.
/// platform_unavailable when it cannot be bound, as on R2027x until a route binds (plan 8.B, Task 6). Reads only.
/// </summary>
public sealed class PlatformBookmarksOperation : Operation<PlatformBookmarksRequest, PlatformBookmarksResult>
{
    readonly AddInServices _services;

    public PlatformBookmarksOperation(AddInServices services)
    {
        _services = services;
    }

    protected override PlatformBookmarksResult Run(PlatformBookmarksRequest request, IOperationContext context)
    {
        string? plmId = request.PlmId == null ? null : PlatformExportRules.PlmId(request.PlmId, "plm_id");
        var api = _services.Platform();
        string? text = plmId == null ? api.RecentBookmarks() : api.Bookmarks(plmId, withParent: true);
        var list = PlatformBookmarkText.Parse(text);
        return list == null
            ? new PlatformBookmarksResult { Raw = text }
            : new PlatformBookmarksResult { Bookmarks = list };
    }

    /// <summary>Every bookmark listed has an id.</summary>
    protected override void Verify(PlatformBookmarksRequest request, PlatformBookmarksResult result, IOperationContext context)
    {
        if (result.Bookmarks.Any(b => b.Id.Length == 0))
            throw new SwAgentException(ErrorCode.VerificationFailed, "a bookmark was listed without an id");
    }
}
