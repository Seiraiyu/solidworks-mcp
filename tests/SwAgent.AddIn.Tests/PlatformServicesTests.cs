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
}
