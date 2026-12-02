using System.Linq;
using EnoSwApiItf.Fakes;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformStatusTests
{
    readonly FakeSolidWorks _sw = new FakeSolidWorks();
    readonly FakePlatform _fake = new FakePlatform();
    readonly AddInServices _services;

    public PlatformStatusTests()
    {
        _services = new AddInServices(_sw, "0.1.0-test") { PlatformAddInPath = () => null };
    }

    PlatformStatusResult Status()
    {
        IOperation op = new PlatformStatusOperation(_services);
        var request = new PlatformStatusRequest();
        var result = (PlatformStatusResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    void Online()
    {
        _sw.Platform = PlatformState.Online;
        _sw.PlatformObject = _fake.Entry;
    }

    [Fact]
    public void Without_a_platform_session_it_says_why_and_offers_nothing()
    {
        var status = Status();
        Assert.Equal(PlatformState.None, status.State);
        Assert.Contains("not loaded", status.Unavailable);
        Assert.Equal(PlatformMembers.Interfaces, status.Capabilities.Select(c => c.Name).ToList());
        Assert.All(status.Capabilities, c => Assert.False(c.Available));
        Assert.Null(status.Connection);
        Assert.Null(status.Tenant);
    }

    [Fact]
    public void Online_it_reports_the_connection_tenant_work_folder_and_every_capability()
    {
        Online();
        var status = Status();
        Assert.Equal(PlatformState.Online, status.State);
        Assert.Equal(PlatformConnection.Connected, status.Connection);
        Assert.Equal("tenant-1", status.Tenant);
        Assert.Equal(_fake.Url, status.PlatformUrl);
        Assert.Equal(_fake.Work, status.WorkFolder);
        Assert.StartsWith("EnoSwApiItf ", status.Api);
        Assert.Null(status.Unavailable);
        Assert.All(status.Capabilities, c => Assert.True(c.Available, c.Name + ": " + c.Missing));
    }

    [Fact]
    public void A_capability_the_add_in_does_not_offer_is_named()
    {
        Online();
        _fake.Missing.Add("IEnoSwOpen3");
        _fake.Missing.Add("IEnoSwOpen");
        var status = Status();
        Assert.False(status.Capabilities.Single(c => c.Name == "IEnoSwOpen3").Available);
        Assert.Contains("IEnoSwOpen3", status.Capabilities.Single(c => c.Name == "IEnoSwOpen3").Missing);
        Assert.True(status.Capabilities.Single(c => c.Name == "IEnoSwApi").Available);
    }

    [Fact]
    public void A_read_that_fails_is_left_out_not_fatal()
    {
        Online();
        _fake.ThrowNext = new System.Runtime.InteropServices.COMException("no");
        var status = Status();
        Assert.Null(status.Connection);
        Assert.Equal("tenant-1", status.Tenant);
    }

    [Theory]
    [InlineData("notConnected", PlatformConnection.NotConnected)]
    [InlineData("connecting", PlatformConnection.Connecting)]
    [InlineData("connected", PlatformConnection.Connected)]
    [InlineData("disconnecting", PlatformConnection.Disconnecting)]
    public void Maps_the_add_ins_connection_names(string name, PlatformConnection expected)
    {
        Assert.Equal(expected, PlatformStatusOperation.ConnectionOf(name));
        Assert.Null(PlatformStatusOperation.ConnectionOf("other"));
    }
}
