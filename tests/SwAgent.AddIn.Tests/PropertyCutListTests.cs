using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PropertyCutListTests : WeldmentTestBase
{
    /// <summary>A part with two cubes in two cut-list items (a weldment's or a sheet-metal part's).</summary>
    FakeDocument Items()
    {
        var doc = Part();
        doc.AddCutListItem("Cut-List-Item1", doc.AddCube("A", 0));
        doc.AddCutListItem("Cut-List-Item2", doc.AddCube("B", 100));
        return doc;
    }

    PropertyChangeResult Set(PropertySetRequest r) => Run(new PropertySetOperation(Services), r);

    static List<CustomPropertyValue> PartNo(string value) => new List<CustomPropertyValue> { new CustomPropertyValue { Name = "PartNo", Value = value } };

    [Fact]
    public void A_property_is_written_on_one_item_and_reads_back()
    {
        var doc = Items();
        var r = Set(new PropertySetRequest { CutListItem = "Cut-List-Item1", Properties = PartNo("FR-001") });
        Assert.Equal("Cut-List-Item1", r.Scope.CutListItem);
        Assert.Null(r.Scope.Configuration);
        Assert.Equal("FR-001", r.Scope.Properties.Single().Resolved);
        Assert.Equal("PartNo [Cut-List-Item1]", r.Change.Changed.Single().Name);
        Assert.Contains("write [Cut-List-Item1]/PartNo", doc.CustomCalls);
        Assert.Empty(doc.CustomProperties(""));
        Assert.Empty(doc.CutListItemProperties("Cut-List-Item2"));
    }

    [Fact]
    public void An_item_is_named_by_its_reference_too()
    {
        var doc = Items();
        string reference = Services.References.Describe(doc, doc.CutList(false)[1].Feature).Reference!;
        var r = Set(new PropertySetRequest { CutListItem = reference, Properties = PartNo("FR-002") });
        Assert.Equal("Cut-List-Item2", r.Scope.CutListItem);
    }

    [Fact]
    public void An_item_is_listed_and_its_property_deleted()
    {
        var doc = Items();
        doc.WriteCutListItemProperty("Cut-List-Item1", "PartNo", CustomPropertyType.Text, "FR-001");
        var list = Run(new PropertyListOperation(Services), new PropertyListRequest { CutListItem = "Cut-List-Item1" });
        Assert.Equal(("Cut-List-Item1", "PartNo"), (list.Scopes.Single().CutListItem, list.Scopes.Single().Properties.Single().Name));
        var deleted = Run(new PropertyDeleteOperation(Services), new PropertyDeleteRequest { CutListItem = "Cut-List-Item1", Names = new List<string> { "partno" } });
        Assert.Empty(deleted.Scope.Properties);
        Assert.Empty(doc.CutListItemProperties("Cut-List-Item1"));
    }

    [Fact]
    public void A_write_that_does_not_read_back_is_rolled_back()
    {
        var doc = Items();
        doc.WriteCutListItemProperty("Cut-List-Item1", "PartNo", CustomPropertyType.Text, "OLD");
        doc.CustomIgnored = true;
        var e = Fails(() => Set(new PropertySetRequest { CutListItem = "Cut-List-Item1", Properties = PartNo("NEW") }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        doc.CustomIgnored = false;
        Assert.Equal("OLD", doc.CutListItemProperties("Cut-List-Item1").Single().Value);
    }

    [Theory]
    [InlineData("both", "cut_list_item")]
    [InlineData("unknown", "cut_list_item")]
    [InlineData("none", "cut_list_item")]
    public void Wrong_items_are_refused(string what, string field)
    {
        var doc = what == "none" ? Part() : Items();
        var r = new PropertySetRequest { CutListItem = what == "unknown" ? "Cut-List-Item9" : "Cut-List-Item1", Properties = PartNo("X") };
        if (what == "both") r.Configuration = "Default";
        var e = Fails(() => Set(r));
        Assert.Equal((ErrorCode.InvalidArgument, field), (e.Code, Field(e)));
        if (what == "unknown") Assert.Contains("Cut-List-Item1, Cut-List-Item2", e.Message);
        Assert.Empty(doc.CustomCalls);
    }

    [Fact]
    public void A_list_of_every_configuration_and_an_item_is_refused()
    {
        Items();
        var e = Fails(() => Run(new PropertyListOperation(Services), new PropertyListRequest { CutListItem = "Cut-List-Item1", AllConfigurations = true }));
        Assert.Equal((ErrorCode.InvalidArgument, "all_configurations"), (e.Code, Field(e)));
    }
}
