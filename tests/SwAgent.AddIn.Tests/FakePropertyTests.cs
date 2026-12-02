using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakePropertyTests
{
    [Fact]
    public void Scopes_are_separate_and_links_resolve_in_the_scope_then_the_file()
    {
        ISwDocument doc = FakeDocument.Part("block.SLDPRT");
        var fake = (FakeDocument)doc;
        fake.MassProperties = new ModelMassResult { MassG = 63.2 };
        Assert.Null(doc.WriteCustomProperty("", "PartNo", CustomPropertyType.Text, "BLK-001"));
        Assert.Null(doc.WriteCustomProperty("Long", "Title", CustomPropertyType.Text, "$PRP:\"PartNo\" long"));
        Assert.Null(doc.WriteCustomProperty("", "Weight", CustomPropertyType.Text, "\"SW-Mass@block.SLDPRT\""));
        Assert.Equal(new[] { "PartNo", "Weight" }, doc.CustomProperties("").Select(p => p.Name));
        Assert.Equal("BLK-001 long", doc.CustomProperties("Long").Single().Resolved);
        Assert.Equal("63.20", doc.CustomProperties("").Single(p => p.Name == "Weight").Resolved);
        Assert.True(fake.Document.Dirty);
    }

    [Fact]
    public void Deleting_a_name_it_does_not_have_says_so()
    {
        ISwDocument doc = FakeDocument.Part("block.SLDPRT");
        Assert.Equal("swCustomInfoDeleteResult_NotPresent", doc.DeleteCustomProperty("", "PartNo"));
    }
}
