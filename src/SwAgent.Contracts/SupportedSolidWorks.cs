using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts.Serialization;

namespace SwAgent.Contracts;

/// <summary>
/// The SOLIDWORKS versions this release supports, by major version (35 is 2027), and the one it was last measured on.
/// Supported means every live suite passed on it (design 1000). The add-in's interop must be one of these majors.
/// </summary>
public static class SupportedSolidWorks
{
    /// <summary>The supported majors: ISldWorks.RevisionNumber's and sldworks.exe's first number.</summary>
    public static readonly IReadOnlyList<int> Majors = new[] { 35 };

    /// <summary>The version every "measured on" message names; changed when the live suites are run on a newer one.</summary>
    public const string MeasuredOn = "SOLIDWORKS 2027 SP0";

    public static bool IsSupported(int major) => Majors.Contains(major);

    /// <summary>"SOLIDWORKS 2027" for 35: SOLIDWORKS' major is its year less 1992.</summary>
    public static string NameOf(int major) => "SOLIDWORKS " + (major + 1992);

    /// <summary>The supported versions by name, comma separated.</summary>
    public static string Supported => string.Join(", ", Majors.Select(NameOf));

    /// <summary>The last solidworks-mcp release for a version no longer supported; null for any other.</summary>
    public static string? ReleaseFor(int major) => major == 34 ? "solidworks-mcp 0.4.0" : null;

    /// <summary>Why this SOLIDWORKS is refused, and what to do.</summary>
    public static string Refusal(int major, string found)
    {
        string text = $"solidworks-mcp supports {Supported}; this SOLIDWORKS is {NameOf(major)} ({found})";
        string? release = ReleaseFor(major);
        if (release != null) return $"{text}; for {NameOf(major)} use {release}";
        if (major > Majors.Max()) return $"{text}; a later release adds it once its live suites pass on it";
        return text;
    }

    /// <summary>sw_unsupported_version for this SOLIDWORKS.</summary>
    public static SwAgentError UnsupportedError(int major, string found, int? processId) =>
        new SwAgentError(ErrorCode.SwUnsupportedVersion, Refusal(major, found), new JsonObject
        {
            ["process_id"] = processId == null ? null : (object)(long)processId.Value,
            ["found"] = found,
            ["supported"] = Majors.Select(m => (object?)(long)m).ToList(),
            ["use_release"] = ReleaseFor(major),
        });
}