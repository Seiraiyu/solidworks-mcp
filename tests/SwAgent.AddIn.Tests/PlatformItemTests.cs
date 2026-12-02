using System.Linq;
using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformItemTests
{
    const string Id = "0123456789ABCDEF0123456789ABCDEF";

    readonly FakeSolidWorks _sw = new FakeSolidWorks();
    readonly FakePlatform _fake = new FakePlatform();
    readonly AddInServices _services;

    public PlatformItemTests()
    {
        _services = new AddInServices(_sw, "0.1.0-test") { PlatformAddInPath = () => null, PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly };
    }

    PlatformItemResult Item(PlatformItemRequest request)
    {
        IOperation op = new PlatformItemOperation(_services);
        var result = (PlatformItemResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    FakeDocument OpenPart()
    {
        var part = _sw.Track(FakeDocument.Part("swmcp-part.SLDPRT", @"C:\work\swmcp-part.SLDPRT"));
        part.Document.Platform = new DocumentPlatform { PlmId = Id, ModelType = PlatformModelType.Standard };
        return part;
    }

    [Fact]
    public void An_open_item_without_the_API_gives_what_SOLIDWORKS_knows_and_says_why_the_rest_is_absent()
    {
        OpenPart();
        var item = Item(new PlatformItemRequest { PlmId = Id });
        Assert.True(item.Open);
        Assert.Equal("swmcp-part.SLDPRT", item.Title);
        Assert.Equal(DocumentType.Part, item.Type);
        Assert.Equal(@"C:\work\swmcp-part.SLDPRT", item.Path);
        Assert.Equal(PlatformModelType.Standard, item.ModelType);
        Assert.Null(item.Revision);
        Assert.Contains("not loaded", item.Unavailable);
    }

    [Fact]
    public void With_the_API_it_adds_revision_maturity_bookmarks_drawings_and_the_session_state()
    {
        _sw.Platform = PlatformState.Online;
        _sw.PlatformObject = _fake.Entry;
        _fake.DrawingIds = new[] { "DRW1" };
        OpenPart();
        var item = Item(new PlatformItemRequest { Document = "swmcp-part.SLDPRT" });
        Assert.Equal(Id, item.PlmId);
        Assert.Equal("A.1", item.Revision);
        Assert.Equal("IN_WORK", item.Maturity);
        Assert.Equal("[\"A.1\",\"B.1\"]", item.Revisions);
        Assert.Equal("swmcp-suite", Assert.Single(item.Bookmarks!).Title);
        Assert.Equal(new[] { "DRW1" }, item.Drawings);
        Assert.Equal("knownByServer_unmodifiedSinceDownload", item.SessionStatus);
        Assert.Null(item.Unavailable);
    }

    [Fact]
    public void An_item_not_open_takes_its_path_from_the_work_folder()
    {
        _sw.Platform = PlatformState.Online;
        _sw.PlatformObject = _fake.Entry;
        var item = Item(new PlatformItemRequest { PlmId = Id });
        Assert.False(item.Open);
        Assert.Equal(System.IO.Path.Combine(_fake.Work, Id + ".SLDPRT"), item.Path);
        Assert.Null(item.Title);
    }

    [Fact]
    public void It_needs_exactly_one_of_plm_id_and_document_and_a_platform_document()
    {
        _sw.Track(FakeDocument.Part("local.SLDPRT", @"C:\local\local.SLDPRT"));
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Item(new PlatformItemRequest())).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Item(new PlatformItemRequest { PlmId = Id, Document = "local.SLDPRT" })).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Item(new PlatformItemRequest { PlmId = "abc" })).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() => Item(new PlatformItemRequest { Document = "local.SLDPRT" })).Code);
    }
}
