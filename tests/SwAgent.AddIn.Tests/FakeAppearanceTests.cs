using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeAppearanceTests
{
    static readonly double[] Red = { 1, 0, 0, 1, 1, 0.5, 0.4, 0, 0 };
    static readonly double[] Green = { 0, 1, 0, 1, 1, 0.5, 0.4, 0, 0 };

    [Fact]
    public void A_face_shows_its_own_then_its_features_then_its_bodys_then_the_parts()
    {
        var fake = FakeDocument.Part("block.SLDPRT");
        fake.Configurations.Add("Long");
        ISwDocument doc = fake;
        var boss = fake.AddFeatureWithFaces("Boss-Extrude1", 6);
        var faceEntity = (FakeEntity)doc.FacesOf(boss)[0];
        fake.FaceBody[faceEntity] = "Block";
        var face = new AppearanceSubject(AppearanceTargetKind.Face, "Boss-Extrude1", faceEntity);
        var feature = new AppearanceSubject(AppearanceTargetKind.Feature, "Boss-Extrude1", boss);
        var body = new AppearanceSubject(AppearanceTargetKind.Body, "Block", null);
        Assert.Equal("#CCCCCC", Colour.Format(doc.ShownAppearance(face, "Default")));
        doc.SetAppearance(body, new[] { "Default" }, Green);
        Assert.Equal("#00FF00", Colour.Format(doc.ShownAppearance(face, "Default")));
        doc.SetAppearance(feature, new[] { "Default", "Long" }, Red);
        Assert.Equal("#FF0000", Colour.Format(doc.ShownAppearance(face, "Default")));
        Assert.Null(doc.OwnAppearance(face, "Default"));
        Assert.Equal(Red, doc.OwnAppearance(feature, "Long"));
        Assert.True(doc.ClearAppearance(feature, new[] { "Default" }));
        Assert.Equal("#00FF00", Colour.Format(doc.ShownAppearance(face, "Default")));
        Assert.Equal(Red, doc.OwnAppearance(feature, "Long"));
        Assert.True(fake.Document.Dirty);
        Assert.Equal($"set {FakeDocument.KeyOf(boss)} Default,Long=#FF0000/0", fake.AppearanceCalls[1]);
    }

    [Fact]
    public void A_component_shows_its_files_grey_until_it_has_its_own()
    {
        var asm = FakeDocument.NewAssembly("stand.SLDASM");
        var c = asm.Asm!.AddComponent("block-1", @"C:\x\block.SLDPRT");
        ISwDocument doc = asm;
        var subject = new AppearanceSubject(AppearanceTargetKind.Component, "block-1", c.Entity);
        Assert.Equal("#CCCCCC", Colour.Format(doc.ShownAppearance(subject, "Default")));
        doc.SetAppearance(subject, new[] { "Default" }, Red);
        Assert.Equal(Red, doc.OwnAppearance(subject, "Default"));
        Assert.Equal("#CCCCCC", Colour.Format(doc.ShownAppearance(AppearanceSubject.Document, "Default")));
    }
}
