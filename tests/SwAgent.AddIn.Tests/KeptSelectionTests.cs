using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class SelectionMarkTests : DocumentTestBase
{
    [Fact]
    public void A_selected_object_carries_its_mark_and_a_plain_one_has_none()
    {
        Assert.Equal(0, new SelectedObject(2, null).Mark);
        Assert.Equal(4, new SelectedObject(2, null, 4).Mark);
    }

    [Fact]
    public void SelectMarked_adds_to_the_selection_with_the_mark()
    {
        var doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane });
        var plane = doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "Front Plane" });
        Assert.True(doc.SelectMarked(face, 0));
        Assert.True(doc.SelectMarked(plane, 2));
        Assert.Equal(new[] { 0, 2 }, doc.Selected.Select(s => s.Mark));
        Assert.Same(plane, doc.Selected[1].Entity);
    }
}
