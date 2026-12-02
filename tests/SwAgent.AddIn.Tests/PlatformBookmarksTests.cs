using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformBookmarksTests
{
    readonly FakeSolidWorks _sw = new FakeSolidWorks { Platform = PlatformState.Online };
    readonly FakePlatform _fake = new FakePlatform();

    PlatformBookmarksResult Bookmarks(PlatformBookmarksRequest request)
    {
        var services = new AddInServices(_sw, "0.1.0-test") { PlatformAddInPath = () => null, PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly };
        IOperation op = new PlatformBookmarksOperation(services);
        var result = (PlatformBookmarksResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    [Fact]
    public void Without_the_API_it_is_unavailable_and_says_why()
    {
        var e = Assert.Throws<SwAgentException>(() => Bookmarks(new PlatformBookmarksRequest()));
        Assert.Equal(ErrorCode.PlatformUnavailable, e.Code);
        Assert.Contains("not loaded", e.Message);
    }

    [Fact]
    public void The_recent_bookmarks_and_an_items_bookmarks_are_listed()
    {
        _sw.PlatformObject = _fake.Entry;
        Assert.Equal("BK1", Assert.Single(Bookmarks(new PlatformBookmarksRequest()).Bookmarks).Id);
        _fake.BookmarksJson = "[{\"id\":\"BK2\",\"title\":\"swmcp-suites\",\"parent\":\"top\"}]";
        var mine = Bookmarks(new PlatformBookmarksRequest { PlmId = "0123456789ABCDEF0123456789ABCDEF" });
        Assert.Equal("top", Assert.Single(mine.Bookmarks).Parent);
        Assert.Contains(_fake.Calls, c => c == "GetBookmarks(0123456789ABCDEF0123456789ABCDEF,True)");
    }

    [Fact]
    public void Text_that_is_not_a_list_is_passed_on_raw()
    {
        _sw.PlatformObject = _fake.Entry;
        _fake.RecentJson = "BK1;swmcp-suites";
        var result = Bookmarks(new PlatformBookmarksRequest());
        Assert.Empty(result.Bookmarks);
        Assert.Equal("BK1;swmcp-suites", result.Raw);
    }
}
