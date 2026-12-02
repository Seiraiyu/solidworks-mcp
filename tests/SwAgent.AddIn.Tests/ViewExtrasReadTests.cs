using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.E, Task 2: a view reads auxiliary, broken and cropped as SOLIDWORKS holds it.</summary>
public class ViewExtrasReadTests : DrawingTestBase
{
    [Fact]
    public void A_broken_or_cropped_view_reads_so_and_copies_so()
    {
        var front = Drw.AddView("Sheet1", Block, "front", new SheetPoint(100, 150));
        front.Facts.Broken = true;
        var facts = Drw.ReadView(front.Facts.Name)!;
        Assert.True(facts.Broken);
        Assert.False(facts.Cropped);
        var info = DrawingReader.View(Services.References, Doc, Drw, facts);
        Assert.True(info.Broken);
        Assert.False(info.Cropped);
        front.Facts.Cropped = true;
        Assert.True(Drw.ReadView(front.Facts.Name)!.Copy().Cropped);
    }

    [Fact]
    public void Auxiliary_is_a_view_type_on_the_wire() => Assert.Equal("auxiliary", WireNames.ForEnum(ViewType.Auxiliary));
}
