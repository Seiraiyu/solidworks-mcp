using System;
using System.Globalization;
using System.IO;

namespace SwAgent.Client;

/// <summary>What the add-in's log says about one SOLIDWORKS process: whether the loader ran in it, and any refusal.</summary>
public sealed class AddinActivation
{
    public bool Activated { get; set; }

    /// <summary>The loader's refusal text (SupportedSolidWorks.Refusal) when it refused this SOLIDWORKS; null otherwise.</summary>
    public string? Refusal { get; set; }
}

/// <summary>
/// Reads the add-in's daily logs (addin-yyyyMMdd.log, today's and yesterday's) for the loader's lines about a process
/// (design 1000, issue #39): no first line means SOLIDWORKS never activated the add-in.
/// </summary>
public static class AddinLogEvidence
{
    public const string ActivatedMarker = "loader: ConnectToSW (process ";
    public const string RefusedMarker = "loader: refused (process ";

    public static AddinActivation Read(string directory, int processId, DateTime nowLocal)
    {
        string activated = ActivatedMarker + processId.ToString(CultureInfo.InvariantCulture) + ",";
        string refused = RefusedMarker + processId.ToString(CultureInfo.InvariantCulture) + "): ";
        var result = new AddinActivation();
        foreach (var day in new[] { nowLocal.Date.AddDays(-1), nowLocal.Date })
        {
            string path = Path.Combine(directory, "addin-" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
            if (!File.Exists(path)) continue;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Contains(activated, StringComparison.Ordinal)) result.Activated = true;
                    int at = line.IndexOf(refused, StringComparison.Ordinal);
                    if (at >= 0) result.Refusal = line.Substring(at + refused.Length).Trim();
                }
            }
            catch (IOException)
            {
                // A log being rotated: what was read stands.
            }
            catch (UnauthorizedAccessException)
            {
                // A log swmcp may not read: what was read stands.
            }
        }
        return result;
    }
}
