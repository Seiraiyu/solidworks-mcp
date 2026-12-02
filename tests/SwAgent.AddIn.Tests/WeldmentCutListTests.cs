using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class WeldmentCutListTests : WeldmentTestBase
{
    WeldmentCutListResult CutList(WeldmentCutListRequest request) => Run(new WeldmentCutListOperation(Services), request);

    [Fact]
    public void A_frames_cut_list_is_two_items_of_two_with_their_properties()
    {
        var doc = Frame(out var segments);
        Member(Tube(segments, CornerTreatment.EndMiter));
        doc.WriteCutListItemProperty("Cut-List-Item1", "LENGTH", CustomPropertyType.Text, "400");
        var r = CutList(new WeldmentCutListRequest());
        Assert.Equal("Part1", r.Document.Title);
        Assert.Equal(new[] { "Cut-List-Item1", "Cut-List-Item2" }, r.Items.Select(i => i.Name));
        Assert.Equal(new[] { 2, 2 }, r.Items.Select(i => i.Quantity));
        Assert.Equal(new[] { "Structural Member1[1]", "Structural Member1[3]" }, r.Items[0].Bodies);
        Assert.All(r.Items, i => Assert.StartsWith("r1.feature.", i.Reference));
        Assert.Equal(("LENGTH", "400"), (r.Items[0].Properties.Single().Name, r.Items[0].Properties.Single().Resolved));
    }

    [Fact]
    public void A_part_with_no_cut_list_has_no_items()
    {
        Part();
        Assert.Empty(CutList(new WeldmentCutListRequest { Update = false }).Items);
    }

    [Fact]
    public void An_assembly_is_refused()
    {
        Sw.Track(new FakeDocument("Asm1", PathOf("asm1.SLDASM"), DocumentType.Assembly));
        var e = Fails(() => CutList(new WeldmentCutListRequest { Document = "Asm1" }));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
    }
}
