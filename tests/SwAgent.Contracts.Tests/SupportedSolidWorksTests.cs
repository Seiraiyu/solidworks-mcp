using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class SupportedSolidWorksTests
{
    [Fact]
    public void Only_2027_is_supported()
    {
        Assert.Equal(new[] { 35 }, SupportedSolidWorks.Majors);
        Assert.True(SupportedSolidWorks.IsSupported(35));
        Assert.False(SupportedSolidWorks.IsSupported(34));
        Assert.False(SupportedSolidWorks.IsSupported(36));
        Assert.Equal("SOLIDWORKS 2027", SupportedSolidWorks.Supported);
        Assert.Equal("SOLIDWORKS 2027 SP0", SupportedSolidWorks.MeasuredOn);
    }

    [Theory]
    [InlineData(34, "SOLIDWORKS 2026")]
    [InlineData(35, "SOLIDWORKS 2027")]
    [InlineData(36, "SOLIDWORKS 2028")]
    public void A_major_is_named_by_its_year(int major, string name) => Assert.Equal(name, SupportedSolidWorks.NameOf(major));

    [Fact]
    public void A_dropped_version_is_pointed_at_its_last_release()
    {
        string text = SupportedSolidWorks.Refusal(34, "34.4.0.78");
        Assert.Contains("solidworks-mcp supports SOLIDWORKS 2027", text);
        Assert.Contains("SOLIDWORKS 2026 (34.4.0.78)", text);
        Assert.Contains("use solidworks-mcp 0.4.0", text);
        Assert.Equal("solidworks-mcp 0.4.0", SupportedSolidWorks.ReleaseFor(34));
    }

    [Fact]
    public void A_later_version_waits_for_its_live_suites()
    {
        string text = SupportedSolidWorks.Refusal(36, "36.0.0.100");
        Assert.Contains("SOLIDWORKS 2028 (36.0.0.100)", text);
        Assert.Contains("once its live suites pass", text);
        Assert.Null(SupportedSolidWorks.ReleaseFor(36));
    }

    [Fact]
    public void The_unsupported_error_carries_what_was_found_and_what_is_supported()
    {
        var e = SupportedSolidWorks.UnsupportedError(34, "34.4.0.78", 4242);
        Assert.Equal(ErrorCode.SwUnsupportedVersion, e.Code);
        Assert.Equal(SupportedSolidWorks.Refusal(34, "34.4.0.78"), e.Message);
        Assert.Equal("34.4.0.78", e.Details!["found"]);
        Assert.Equal(4242L, e.Details["process_id"]);
        Assert.Equal("solidworks-mcp 0.4.0", e.Details["use_release"]);
        Assert.Equal(new object?[] { 35L }, ((System.Collections.Generic.List<object?>)e.Details["supported"]!).ToArray());
    }
}