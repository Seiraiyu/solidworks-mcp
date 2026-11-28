using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace SwAgent.Live.Tests;

public class AddinLogTests
{
    static string Line(DateTime t, string text) => t.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " INFO  [1] " + text;

    [Fact]
    public async Task The_last_line_since_a_moment_that_holds_the_text_is_found_and_older_ones_are_not()
    {
        string dir = Path.Combine(Path.GetTempPath(), "addinlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var now = DateTime.Now;
            File.WriteAllLines(Path.Combine(dir, "addin-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log"), new[]
            {
                Line(now.AddMinutes(-5), "component.circular_pattern: old; seeds read back from GetParents: p-1"),
                Line(now.AddSeconds(1), "component.circular_pattern: new; seeds read back from SeedComponentArray: p-1"),
                Line(now.AddSeconds(2), "something else"),
            });
            Assert.Contains("SeedComponentArray", await AddinLog.LastLineAsync(dir, "seeds read back from", now));
            Assert.Null(await AddinLog.LastLineAsync(dir, "seeds read back from", now.AddMinutes(1), attempts: 1));
            Assert.Null(await AddinLog.LastLineAsync(dir, "no such text", now, attempts: 1));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
