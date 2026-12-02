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

public class KeptSelectionTests : DocumentTestBase
{
    readonly FakeDocument _doc;
    readonly FakeEntity _face, _plane;

    public KeptSelectionTests()
    {
        _doc = Sw.Track(FakeDocument.Part("Part1", PathOf("part1.SLDPRT")));
        _face = _doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, Origin = new Point3(0, 0, 10), Normal = new Vector3(0, 0, 1) });
        _plane = _doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "Front Plane", Geometry = GeometryType.Plane, Normal = new Vector3(0, 0, 1) });
    }

    [Fact]
    public void Two_items_come_back_in_order_with_their_marks_after_the_selection_was_cleared()
    {
        _doc.SelectMarked(_face, 0);
        _doc.SelectMarked(_plane, 2);
        var kept = KeptSelection.Take(_doc, Services.References);
        _doc.ClearSelection();
        var lost = kept.Restore(_doc, Services.References);
        Assert.Empty(lost);
        Assert.Equal(new object?[] { _face, _plane }, _doc.Selected.Select(s => s.Entity));
        Assert.Equal(new[] { 0, 2 }, _doc.Selected.Select(s => s.Mark));
    }

    [Fact]
    public void An_entity_the_change_deleted_is_lost_and_named_and_the_rest_comes_back()
    {
        _doc.SelectMarked(_face, 0);
        _doc.SelectMarked(_plane, 0);
        var kept = KeptSelection.Take(_doc, Services.References);
        _doc.ClearSelection();
        _face.State = PersistState.Deleted;
        var lost = kept.Restore(_doc, Services.References);
        Assert.Contains("r1.face.", Assert.Single(lost));
        Assert.Same(_plane, Assert.Single(_doc.Selected).Entity);
    }

    [Fact]
    public void Nothing_selected_before_leaves_nothing_selected_after()
    {
        var kept = KeptSelection.Take(_doc, Services.References);
        _doc.SelectMarked(_face, 1);
        Assert.Empty(kept.Restore(_doc, Services.References));
        Assert.Empty(_doc.Selected);
    }

    [Fact]
    public void A_failed_change_carries_what_was_lost_in_its_details()
    {
        _doc.SelectMarked(_face, 0);
        var kept = KeptSelection.Take(_doc, Services.References);
        _face.State = PersistState.Deleted;
        var e = kept.RestoreAfter(_doc, Services.References, new SwAgentException(ErrorCode.OperationFailed, "no"));
        Assert.Single((System.Collections.Generic.List<object?>)e.Error.Details!["selection_lost"]!);
        Assert.Null(KeptSelection.Reported(new System.Collections.Generic.List<string>()));
    }
}