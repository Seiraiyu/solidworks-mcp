using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformGuardTests : DocumentTestBase
{
    static DocumentPlatform OnPlatform() => new DocumentPlatform { PlmId = "0123456789ABCDEF0123456789ABCDEF", ModelType = PlatformModelType.ThreeDExperience };

    FakeDocument PlatformPart(string name)
    {
        var doc = Sw.Track(FakeDocument.Part(name, PathOf(name)));
        doc.Document.Platform = OnPlatform();
        doc.Document.Dirty = true;
        return doc;
    }

    [Fact]
    public void Save_refuses_a_platform_document_and_writes_nothing()
    {
        var doc = PlatformPart("bracket.SLDPRT");
        var e = Fails(() => Run(new DocumentSaveOperation(Services), new DocumentSaveRequest { Document = "bracket.SLDPRT" }));
        Assert.Equal(ErrorCode.PlatformDocument, e.Code);
        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", e.Error.Details!["plm_id"]);
        Assert.Equal("platform.export", e.Error.Details["use"]);
        Assert.Contains("never writes to the platform", e.Message);
        Assert.Empty(doc.Saves);
    }

    [Fact]
    public void Saving_an_assembly_that_would_save_a_platform_part_first_saves_nothing()
    {
        var asm = Sw.Track(new FakeDocument("stand.SLDASM", PathOf("stand.SLDASM"), DocumentType.Assembly));
        var part = PlatformPart("bracket.SLDPRT");
        part.Document.Visible = false;
        asm.Uses.Add(part.Document.Path!);
        asm.Document.Dirty = true;
        var e = Fails(() => Run(new DocumentSaveOperation(Services), new DocumentSaveRequest { Document = "stand.SLDASM" }));
        Assert.Equal(ErrorCode.PlatformDocument, e.Code);
        Assert.Contains("stand.SLDASM", e.Message);
        Assert.Empty(part.Saves);
        Assert.Empty(asm.Saves);
    }

    [Fact]
    public void Save_as_refuses_a_platform_document()
    {
        var doc = PlatformPart("bracket.SLDPRT");
        var e = Fails(() => Run(new DocumentSaveAsOperation(Services), new DocumentSaveAsRequest { Document = "bracket.SLDPRT", Path = PathOf("copy.SLDPRT") }));
        Assert.Equal(ErrorCode.PlatformDocument, e.Code);
        Assert.Empty(doc.Saves);
    }

    [Fact]
    public void A_local_document_still_saves()
    {
        var doc = Sw.Track(FakeDocument.Part("plate.SLDPRT", PathOf("plate.SLDPRT")));
        doc.Document.Dirty = true;
        Run(new DocumentSaveOperation(Services), new DocumentSaveRequest { Document = "plate.SLDPRT" });
        Assert.Single(doc.Saves);
    }

    [Fact]
    public void A_dirty_platform_part_an_assembly_uses_is_found_and_a_clean_one_is_not()
    {
        var sw = new FakeSolidWorks();
        var part = sw.Track(FakeDocument.Part("plm-part.SLDPRT", @"C:\work\plm-part.SLDPRT"));
        part.Document.Platform = OnPlatform();
        var asm = sw.Track(new FakeDocument("local.SLDASM", @"C:\local\local.SLDASM", DocumentType.Assembly));
        asm.Uses.Add(@"C:\work\plm-part.SLDPRT");

        Assert.Null(PlatformGuard.DirtyPlatformUsed(sw, asm));
        part.Document.Dirty = true;
        Assert.Equal("plm-part.SLDPRT", PlatformGuard.DirtyPlatformUsed(sw, asm)!.Title);
        Assert.Null(PlatformGuard.DirtyPlatformUsed(sw, part));
    }
}
