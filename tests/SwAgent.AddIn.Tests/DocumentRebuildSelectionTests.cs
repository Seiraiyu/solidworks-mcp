using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class DocumentRebuildSelectionTests : DocumentTestBase
{
    [Fact]
    public void A_rebuild_that_clears_the_selection_puts_it_back()
    {
        var doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane });
        doc.SelectMarked(face, 0);
        doc.OnRebuild = () => doc.ClearSelection();
        var result = Run(new DocumentRebuildOperation(Services), new DocumentRebuildRequest { Document = "Part1" });
        Assert.Same(face, Assert.Single(doc.Selected).Entity);
        Assert.Null(result.SelectionLost);
    }
}
