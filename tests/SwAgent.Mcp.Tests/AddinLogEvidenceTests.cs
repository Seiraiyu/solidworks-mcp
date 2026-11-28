using System;
using System.IO;
using SwAgent.Client;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class AddinLogEvidenceTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "swagent-evidence-" + Guid.NewGuid().ToString("N"));
    static readonly DateTime Now = new DateTime(2026, 11, 28, 0, 10, 0);

    public AddinLogEvidenceTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    void Log(DateTime day, params string[] lines) => File.AppendAllLines(Path.Combine(_dir, $"addin-{day:yyyyMMdd}.log"), lines);

    [Fact]
    public void No_log_means_not_activated()
    {
        var e = AddinLogEvidence.Read(_dir, 4242, Now);
        Assert.False(e.Activated);
        Assert.Null(e.Refusal);
    }

    [Fact]
    public void The_loaders_first_line_for_that_process_means_activated()
    {
        Log(Now.AddDays(-1), "2026-11-27 23:59:59.000 INFO  [1] loader: ConnectToSW (process 4242, sldworks 35.0.0.5115, loader 0.5.0)");
        Log(Now, "2026-11-28 00:00:01.000 INFO  [1] loader: ConnectToSW (process 42, sldworks 35.0.0.5115, loader 0.5.0)");
        Assert.True(AddinLogEvidence.Read(_dir, 4242, Now).Activated);
        Assert.False(AddinLogEvidence.Read(_dir, 424, Now).Activated);
    }

    [Fact]
    public void A_refusal_line_is_read_back()
    {
        Log(Now,
            "2026-11-28 00:00:01.000 INFO  [1] loader: ConnectToSW (process 4242, sldworks 34.4.0.78, loader 0.5.0)",
            "2026-11-28 00:00:01.001 ERROR [1] loader: refused (process 4242): solidworks-mcp supports SOLIDWORKS 2027; this SOLIDWORKS is SOLIDWORKS 2026 (34.4.0.78); for SOLIDWORKS 2026 use solidworks-mcp 0.4.0");
        var e = AddinLogEvidence.Read(_dir, 4242, Now);
        Assert.True(e.Activated);
        Assert.StartsWith("solidworks-mcp supports SOLIDWORKS 2027", e.Refusal);
    }
}
