using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PlatformStubTests
{
    [Fact]
    public void The_stand_in_is_named_as_the_add_ins_API_and_its_fake_answers_every_interface()
    {
        Assert.Equal("EnoSwApiItf", typeof(IEnoSwApi).Assembly.GetName().Name);
        var fake = new FakePlatform();
        Assert.IsAssignableFrom<IEnoSwInterface>(fake.Entry);
        Assert.IsNotAssignableFrom<IEnoSwApi>(fake.Entry);
        Assert.IsAssignableFrom<IEnoSwOpen3>(fake);
        Assert.IsAssignableFrom<IEnoSwBookmarkDownload3>(fake);
        Assert.Same(fake, fake.Entry.GetManager("IEnoSwApi"));
    }
}
