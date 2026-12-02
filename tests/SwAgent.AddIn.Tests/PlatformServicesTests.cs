using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformServicesTests
{
    [Fact]
    public void The_bridge_is_bound_once_and_its_version_kept_for_addin_state()
    {
        var sw = new FakeSolidWorks { PlatformObject = new FakePlatform().Entry };
        var services = new AddInServices(sw, "0.1.0-test") { PlatformAddInPath = () => null };
        var first = services.Platform();
        Assert.Same(first, services.Platform());
        Assert.Equal("EnoSwApiItf " + typeof(IEnoSwApi).Assembly.GetName().Version, services.Runtime.PlatformApiVersion);
    }

    [Fact]
    public void A_failed_bind_is_tried_again_next_time()
    {
        var sw = new FakeSolidWorks();
        var services = new AddInServices(sw, "0.1.0-test") { PlatformAddInPath = () => null };
        Assert.Equal(ErrorCode.PlatformUnavailable, Assert.Throws<SwAgentException>(() => services.Platform()).Code);
        Assert.Null(services.Runtime.PlatformApiVersion);
        sw.PlatformObject = new FakePlatform().Entry;
        Assert.NotNull(services.Platform());
    }

    [Fact]
    public void A_change_of_platform_state_binds_again()
    {
        var sw = new FakeSolidWorks { PlatformObject = new FakePlatform().Entry, Platform = PlatformState.Online };
        var services = new AddInServices(sw, "0.1.0-test") { PlatformAddInPath = () => null, PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly };
        var first = services.Platform();
        Assert.Same(first, services.Platform());
        sw.Platform = PlatformState.None;
        sw.PlatformObject = null;
        Assert.Equal(ErrorCode.PlatformUnavailable, Assert.Throws<SwAgentException>(() => services.Platform()).Code);
        Assert.Null(services.Runtime.PlatformApiVersion);
        sw.Platform = PlatformState.Online;
        sw.PlatformObject = new FakePlatform().Entry;
        Assert.NotSame(first, services.Platform());
    }

    [Fact]
    public void A_broken_bridge_is_bound_again()
    {
        var fake = new FakePlatform();
        var sw = new FakeSolidWorks { PlatformObject = fake.Entry, Platform = PlatformState.Online };
        var services = new AddInServices(sw, "0.1.0-test") { PlatformAddInPath = () => null, PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly };
        var first = services.Platform();
        fake.ThrowNext = new System.Runtime.InteropServices.InvalidComObjectException("gone");
        Assert.Throws<SwAgentException>(() => first.ConnectionStatus());
        var second = services.Platform();
        Assert.NotSame(first, second);
        Assert.Equal("connected", second.ConnectionStatus());
    }

    [Fact]
    public void Only_the_measured_routes_are_used_to_bind()
    {
        var fake = new FakePlatform();
        var tried = new System.Collections.Generic.List<string>();
        var sw = new FakeSolidWorks { Platform = PlatformState.Online };
        var services = new AddInServices(sw, "0.1.0-test")
        {
            PlatformAddInPath = () => null,
            PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly,
            PlatformRoutes = construct => new[]
            {
                new SwAgent.AddIn.Core.PlatformEntryRoute(SwAgent.AddIn.Core.PlatformEntryRoutes.AddInClsid, () => { tried.Add("clsid"); return null; }),
                new SwAgent.AddIn.Core.PlatformEntryRoute("unmeasured", () => { tried.Add("unmeasured"); return fake.Entry; }),
            },
        };
        Assert.Equal(ErrorCode.PlatformUnavailable, Assert.Throws<SwAgentException>(() => services.Platform()).Code);
        Assert.Equal(new[] { "clsid" }, tried);
    }
}
