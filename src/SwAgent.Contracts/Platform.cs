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
    public bool Construct { get; set; }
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
