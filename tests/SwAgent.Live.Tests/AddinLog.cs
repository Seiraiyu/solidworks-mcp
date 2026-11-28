using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using SwAgent.Client;

namespace SwAgent.Live.Tests;

/// <summary>
/// Report-only reads of the add-in's own log (7.C probes): today's last line, stamped at or after a moment, that holds a
/// text. The add-in writes from a background thread, so the line is waited for (10 tries, 0.5 s apart). Never asserted on.
/// </summary>
static class AddinLog
{
    public static Task<string?> LastLineAsync(string contains, DateTime since) => LastLineAsync(AddinLoader.LogDirectory, contains, since);

    public static async Task<string?> LastLineAsync(string directory, string contains, DateTime since, int attempts = 10)
    {
        string path = Path.Combine(directory, "addin-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
        for (int i = 0; i < attempts; i++)
        {
            if (i > 0) await Task.Delay(500);
            if (!File.Exists(path)) continue;
            string? found = null;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                string? line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    if (line.Contains(contains, StringComparison.Ordinal) && Stamp(line) >= since) found = line;
                }
            }
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>The line's own time (FileLog's yyyy-MM-dd HH:mm:ss.fff), or the earliest time when it has none.</summary>
    static DateTime Stamp(string line) =>
        line.Length >= 23 && DateTime.TryParseExact(line.Substring(0, 23), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.MinValue;
}
