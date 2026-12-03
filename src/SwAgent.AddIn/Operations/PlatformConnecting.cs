using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// #103 (v0.6.0 e2e, 2027 SP0): right after a start from the 3DEXPERIENCE dashboard, SOLIDWORKS reads online
/// (Get3DExperienceState) but answers swFileNotFoundError to every open by PLM id until its connection to the platform
/// completes (it then shows "connected to your 3DEXPERIENCE platform"). No API was found that says when that is, so the
/// rule is by the process's age: a not-found in SOLIDWORKS' first <see cref="Window"/> is platform_unavailable, reason
/// connecting, retryable; later it is the item's own failure. A wrong PLM id in those first minutes reads as connecting
/// too, which the message says.
/// </summary>
public static class PlatformConnecting
{
    /// <summary>How long after SOLIDWORKS starts a not-found is taken for a connection still being made.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    /// <summary>How long SOLIDWORKS has been running when an open by PLM id answered <paramref name="errors"/> with swFileNotFoundError within <see cref="Window"/>; null otherwise.</summary>
    public static TimeSpan? Age(AddInServices services, int errors)
    {
        if (!SolidWorksCodes.LoadErrors(errors).Contains("swFileNotFoundError")) return null;
        if (!(services.SolidWorksStartedUtc() is DateTime started)) return null;
        var age = services.Runtime.UtcNow() - started;
        return age >= TimeSpan.Zero && age < Window ? age : (TimeSpan?)null;
    }

    /// <summary>platform_unavailable, reason connecting: what an open by PLM id answers in SOLIDWORKS' first minutes.</summary>
    public static SwAgentException Error(TimeSpan age, string what) =>
        PlatformApi.Unavailable("connecting",
            $"SOLIDWORKS answered that {what} was not found, but it started only {(long)age.TotalSeconds} s ago and may still be connecting to 3DEXPERIENCE " +
            "(it shows \"connected to your 3DEXPERIENCE platform\" when it is ready); wait for that and try again. If it still is not found, check the PLM id");
}
