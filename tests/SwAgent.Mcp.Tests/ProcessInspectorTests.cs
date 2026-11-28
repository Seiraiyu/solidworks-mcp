using System;
using System.Diagnostics;
using SwAgent.Client;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class ProcessInspectorTests
{
    [Fact]
    public void A_process_that_is_not_SOLIDWORKS_has_no_version_to_check()
    {
        using var self = Process.GetCurrentProcess();
        Assert.Null(SystemProcessInspector.Instance.ImageVersion(self.Id));
        Assert.Null(SystemProcessInspector.Instance.ImageVersion(int.MaxValue - 7));
    }

    [Fact]
    public void Its_own_token_is_read()
    {
        var self = SystemProcessInspector.Instance.Self();
        Assert.NotNull(self);
        Assert.True(self!.Integrity >= ProcessToken.Low, $"integrity {self.Integrity}");
        using var me = Process.GetCurrentProcess();
        Assert.Equal(self.Elevated, SystemProcessInspector.Instance.Token(me.Id)!.Elevated);
        Assert.Equal(self.Integrity, SystemProcessInspector.Instance.Token(me.Id)!.Integrity);
    }

    [Theory]
    [InlineData(0x0000, "untrusted")]
    [InlineData(0x1000, "low")]
    [InlineData(0x2000, "medium")]
    [InlineData(0x2100, "medium")]
    [InlineData(0x3000, "high")]
    [InlineData(0x4000, "system")]
    public void Integrity_levels_have_names(int rid, string name) => Assert.Equal(name, new ProcessToken(false, rid).IntegrityName);

    [Fact]
    public void Tokens_differ_by_elevation_or_level()
    {
        Assert.False(new ProcessToken(false, 0x2000).DiffersFrom(new ProcessToken(false, 0x2000)));
        Assert.True(new ProcessToken(true, 0x3000).DiffersFrom(new ProcessToken(false, 0x2000)));
        Assert.True(new ProcessToken(false, 0x2000).DiffersFrom(new ProcessToken(false, 0x1000)));
    }
}
