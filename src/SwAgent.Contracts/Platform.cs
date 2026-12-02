using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("Where a document lives on the 3DEXPERIENCE platform.")]
public sealed class DocumentPlatform
{
    [Required]
    [Description("Its PLM id (physical id) on the platform.")]
    public string PlmId { get; set; } = "";

    [Description("What SOLIDWORKS says it is: standard, part_supply, three_d_experience, xcad, or unknown.")]
    public PlatformModelType ModelType { get; set; }
}

/// <summary>SOLIDWORKS' sw3DExperienceModelType_e, and unknown for anything else.</summary>
public enum PlatformModelType
{
    Standard,
    PartSupply,
    ThreeDExperience,
    Xcad,
    Unknown,
}

/// <summary>SOLIDWORKS' sw3DExperienceState_e: whether it has a 3DEXPERIENCE session.</summary>
public enum PlatformState
{
    None,
    Online,
    Offline,
}

/// <summary>The PLM Services add-in's connection to the platform (EnoSwApiItf's EnoSwConnectionStatus).</summary>
public enum PlatformConnection
{
    NotConnected,
    Connecting,
    Connected,
    Disconnecting,
}

[Operation("platform.status", typeof(PlatformStatusResult), ReadOnly = true)]
[Description("Whether SOLIDWORKS is signed in to the 3DEXPERIENCE platform, its tenant and work folder, and which of the platform calls swmcp uses are available now. swmcp reads and exports from the platform; it never saves, uploads or deletes anything there.")]
public sealed class PlatformStatusRequest
{
}

[Description("The 3DEXPERIENCE platform as SOLIDWORKS sees it.")]
public sealed class PlatformStatusResult
{
    [Description("none (no 3DEXPERIENCE session), online or offline: ISldWorks.Get3DExperienceState.")]
    public PlatformState State { get; set; }

    [Description("The PLM Services add-in's connection: not_connected, connecting, connected or disconnecting; absent when it could not be read.")]
    public PlatformConnection? Connection { get; set; }

    [Description("The tenant SOLIDWORKS is signed in to; absent when it could not be read.")]
    public string? Tenant { get; set; }

    [Description("The platform's address; absent when it could not be read.")]
    public string? PlatformUrl { get; set; }

    [Description("The local folder SOLIDWORKS keeps platform documents in; absent when it could not be read.")]
    public string? WorkFolder { get; set; }

    [Description("The PLM Services add-in's file version; absent when it is not registered.")]
    public string? AddinVersion { get; set; }

    [Description("The add-in API swmcp binds to (EnoSwApiItf and its version); absent when it could not be bound.")]
    public string? Api { get; set; }

    [Required]
    [Description("Each part of the add-in's API swmcp uses, and whether it can be called now.")]
    public List<PlatformCapability> Capabilities { get; set; } = new List<PlatformCapability>();

    [Description("Why the add-in's API cannot be used at all; absent when it can.")]
    public string? Unavailable { get; set; }
}

[Description("One interface of the PLM Services add-in's API that swmcp uses.")]
public sealed class PlatformCapability
{
    [Required]
    [Description("The interface, for example IEnoSwOpen3.")]
    public string Name { get; set; } = "";

    [Description("True when every member swmcp uses on it can be called now.")]
    public bool Available { get; set; }

    [Description("Why it cannot be called; absent when it can.")]
    public string? Missing { get; set; }
}

[Operation("diag.platform_probe", typeof(DiagPlatformProbeResult), Internal = true)]
[Description("Measures the 3DEXPERIENCE PLM Services add-in's API on fixture items, one step at a time (design 1124, Measuring the bridge). Opens the fixture part read-only and writes only under the given new folder. Diagnostics only.")]
public sealed class DiagPlatformProbeRequest
{
    [Required]
    [Description("The fixture part's PLM id.")]
    public string PartPlmId { get; set; } = "";

    [Description("The fixture assembly's PLM id; its export is measured when given.")]
    public string? AssemblyPlmId { get; set; }

    [Description("The fixture bookmark's id; its download is measured when given.")]
    public string? BookmarkId { get; set; }

    [Required]
    [Description("A folder that does not exist yet, under the live scratch directory, for what the probe writes.")]
    public string Target { get; set; } = "";
}

[Description("What the probe measured.")]
public sealed class DiagPlatformProbeResult
{
    [Required]
    [Description("Each step in the order it ran.")]
    public List<PlatformProbeStep> Steps { get; set; } = new List<PlatformProbeStep>();

    [Description("The fixture part, opened read-only by its PLM id; absent when it did not open.")]
    public DocumentInfo? Opened { get; set; }
}

[Description("One measurement.")]
public sealed class PlatformProbeStep
{
    [Required]
    [Description("What was measured.")]
    public string Name { get; set; } = "";

    [Description("True when it ran without an error.")]
    public bool Ok { get; set; }

    [Description("What it gave, as text (cut at 4000 characters).")]
    public string? Value { get; set; }

    [Description("The error, starting with its code or exception type.")]
    public string? Error { get; set; }

    [Description("How long it took.")]
    public long Ms { get; set; }
}

[Operation("diag.platform_routes", typeof(DiagPlatformRoutesResult), Internal = true)]
[Description("Tries each route to the 3DEXPERIENCE PLM Services add-in's API inside SOLIDWORKS (plan 8.B) and records what each gives: the object, a bind, every capability and the connection. Reads only. Diagnostics only.")]
public sealed class DiagPlatformRoutesRequest
{
    [Description("Also construct TaskPaneInfra.EnoSwInterfaceImpl, as Dassault's Batch Save to 3DEXPERIENCE add-in does. False by default.")]
    public bool? Construct { get; set; }
}

[Description("What each route gave.")]
public sealed class DiagPlatformRoutesResult
{
    [Required]
    [Description("Each step in the order it ran.")]
    public List<PlatformProbeStep> Steps { get; set; } = new List<PlatformProbeStep>();

    [Description("The first route over which every capability could be called; absent when none.")]
    public string? Bound { get; set; }
}

[Operation("platform.item", typeof(PlatformItemResult), ReadOnly = true)]
[Description("What swmcp can read about one 3DEXPERIENCE item, by its PLM id or an open platform document: its title, type and local file when it is open (or in the work folder), and its revision, maturity, revisions, bookmarks and drawings when the PLM Services add-in's API can be used (platform.status says whether it can). Reads only.")]
public sealed class PlatformItemRequest
{
    [Description("The item's PLM id: 32 hexadecimal characters. Give this or document.")]
    public string? PlmId { get; set; }

    [Description("An open document that lives on the platform, by path or title. Give this or plm_id.")]
    public string? Document { get; set; }
}

[Description("One 3DEXPERIENCE item.")]
public sealed class PlatformItemResult
{
    [Required]
    [Description("Its PLM id.")]
    public string PlmId { get; set; } = "";

    [Description("True when it is open in SOLIDWORKS now.")]
    public bool Open { get; set; }

    [Description("Its title; absent when it is not open and the add-in's API cannot say.")]
    public string? Title { get; set; }

    [Description("part, assembly or drawing; absent when unknown.")]
    public DocumentType? Type { get; set; }

    [Description("Its local file (SOLIDWORKS' platform folder); absent when unknown.")]
    public string? Path { get; set; }

    [Description("True when it is open with unsaved changes; absent when it is not open.")]
    public bool? Dirty { get; set; }

    [Description("What SOLIDWORKS says it is, when open.")]
    public PlatformModelType? ModelType { get; set; }

    [Description("Its revision, as the add-in gives it.")]
    public string? Revision { get; set; }

    [Description("Its maturity state, as the add-in gives it (for example IN_WORK, RELEASED).")]
    public string? Maturity { get; set; }

    [Description("All its revisions, as the add-in gives them (its text, unparsed).")]
    public string? Revisions { get; set; }

    [Description("The bookmarks it is in, with their parents.")]
    public List<PlatformBookmark>? Bookmarks { get; set; }

    [Description("The PLM ids of its drawings.")]
    public List<string>? Drawings { get; set; }

    [Description("The add-in's state for its local file, for example knownByServer_unmodifiedSinceDownload.")]
    public string? SessionStatus { get; set; }

    [Description("Why revision, maturity, revisions, bookmarks or drawings are absent; absent when all could be read.")]
    public string? Unavailable { get; set; }
}

[Description("A 3DEXPERIENCE bookmark.")]
public sealed class PlatformBookmark
{
    [Required]
    [Description("Its id, as platform.bookmark_export takes it.")]
    public string Id { get; set; } = "";

    [Description("Its title.")]
    public string? Title { get; set; }

    [Description("Its parent bookmark, as the add-in gives it.")]
    public string? Parent { get; set; }
}

[Operation("platform.bookmarks", typeof(PlatformBookmarksResult), ReadOnly = true)]
[Description("The user's recent 3DEXPERIENCE bookmarks, or the bookmarks one item is in (plm_id). Needs the PLM Services add-in's API: platform_unavailable says why when it cannot be used. There is no full bookmark tree or search. Reads only.")]
public sealed class PlatformBookmarksRequest
{
    [Description("An item's PLM id, for the bookmarks it is in; absent for the recent bookmarks.")]
    public string? PlmId { get; set; }
}

[Description("Bookmarks.")]
public sealed class PlatformBookmarksResult
{
    [Required]
    [Description("The bookmarks, when the add-in's text could be read as a list.")]
    public List<PlatformBookmark> Bookmarks { get; set; } = new List<PlatformBookmark>();

    [Description("The add-in's text, when it could not be read as a list of bookmarks.")]
    public string? Raw { get; set; }
}

[Operation("platform.export", typeof(PlatformExportResult))]
[Description("Exports 3DEXPERIENCE items to a local folder as native SOLIDWORKS files, each with every document it uses: the backup of platform data. Each item is opened read-only by its PLM id (unless it is open already), copied with SOLIDWORKS' Pack and Go into its own subfolder of target, and closed again, so the open documents are the same afterwards. An item open with unsaved changes is skipped. Nothing is written to the platform. target must not exist or be empty. Items left when the deadline nears are not_started: export them in another call.")]
public sealed class PlatformExportRequest
{
    [Description("PLM ids of the items to export: 32 hexadecimal characters each.")]
    public List<string> PlmIds { get; set; } = new List<string>();

    [Description("Open platform documents to export, by path or title.")]
    public List<string> Documents { get; set; } = new List<string>();

    [Required]
    [Description("A full path to a folder that does not exist or is empty.")]
    public string Target { get; set; } = "";

    [Description("Also copy drawings found beside the models. True by default.")]
    public bool? IncludeDrawings { get; set; }
}

[Description("What an export wrote and what happened to each item.")]
public sealed class PlatformExportResult
{
    [Required]
    [Description("The folder written to.")]
    public string Target { get; set; } = "";

    [Required]
    [Description("Each item's outcome, in the order asked.")]
    public List<PlatformItemOutcome> Items { get; set; } = new List<PlatformItemOutcome>();

    [Required]
    [Description("Every file written.")]
    public List<PlatformExportFile> Files { get; set; } = new List<PlatformExportFile>();

    [Description("True when every item was tried; false when the deadline left some not_started.")]
    public bool Complete { get; set; }
}

/// <summary>What happened to one item of an export.</summary>
public enum PlatformExportStatus
{
    Exported,
    Skipped,
    Failed,
    NotStarted,
}

[Description("One item of an export.")]
public sealed class PlatformItemOutcome
{
    [Required]
    [Description("The item as asked: a PLM id or a document.")]
    public string Item { get; set; } = "";

    [Description("Its PLM id.")]
    public string? PlmId { get; set; }

    [Description("Its title.")]
    public string? Title { get; set; }

    [Description("exported, skipped, failed or not_started.")]
    public PlatformExportStatus Outcome { get; set; }

    [Description("The subfolder of target it was written to.")]
    public string? Folder { get; set; }

    [Description("Why it was skipped, failed or not started.")]
    public string? Reason { get; set; }
}

[Description("One file an export wrote.")]
public sealed class PlatformExportFile
{
    [Required]
    [Description("Its full path.")]
    public string Path { get; set; } = "";

    [Description("part, assembly or drawing; absent for other files.")]
    public DocumentType? Type { get; set; }

    [Description("The PLM id SOLIDWORKS reads from the file; absent for none.")]
    public string? PlmId { get; set; }

    [Required]
    [Description("The item it was exported for.")]
    public string Item { get; set; } = "";

    [Description("Its size in bytes.")]
    public long Bytes { get; set; }
}

/// <summary>Which revisions a bookmark export takes (EnoSwApiItf's eBookmarkContentMaturity).</summary>
public enum PlatformMaturity
{
    Any,
    FrozenOrReleased,
    ReleasedOnly,
}

[Operation("platform.bookmark_export", typeof(PlatformBookmarkExportResult))]
[Description("Downloads a whole 3DEXPERIENCE bookmark to a local folder as native SOLIDWORKS files, through the PLM Services add-in's API, with operation.progress events. Runs to the request's deadline (at most one hour) and then stops cleanly, returning what it wrote with complete false and a resume hint. target must not exist or be empty. When the add-in's API cannot be used (platform.status says), it answers platform_unavailable: export the bookmark's items with platform.export instead. Nothing is written to the platform.")]
public sealed class PlatformBookmarkExportRequest
{
    [Required]
    [Description("The bookmark's id, from platform.bookmarks or platform.item.")]
    public string BookmarkId { get; set; } = "";

    [Description("any (the default), frozen_or_released or released_only.")]
    public PlatformMaturity? Maturity { get; set; }

    [Required]
    [Description("A full path to a folder that does not exist or is empty.")]
    public string Target { get; set; } = "";
}

[Description("What a bookmark export wrote.")]
public sealed class PlatformBookmarkExportResult
{
    [Required]
    [Description("The folder written to.")]
    public string Target { get; set; } = "";

    [Required]
    [Description("Every file written.")]
    public List<PlatformExportFile> Files { get; set; } = new List<PlatformExportFile>();

    [Description("True when the download finished; false when the deadline stopped it or the add-in reported a failure.")]
    public bool Complete { get; set; }

    [Description("The add-in's return code (0 when it finished).")]
    public int Code { get; set; }

    [Description("How many progress steps the add-in reported.")]
    public int Steps { get; set; }

    [Required]
    [Description("Files the add-in did not download because they are modified locally.")]
    public List<string> LocallyModified { get; set; } = new List<string>();

    [Required]
    [Description("Bookmarks the add-in reported as duplicates.")]
    public List<string> Duplicate { get; set; } = new List<string>();

    [Required]
    [Description("Bookmarks the add-in reported as wrong.")]
    public List<string> Wrong { get; set; } = new List<string>();

    [Required]
    [Description("References of the downloaded assemblies and drawings that point outside target.")]
    public List<string> Outside { get; set; } = new List<string>();

    [Description("How to finish an incomplete export; absent when complete.")]
    public string? Resume { get; set; }
}
