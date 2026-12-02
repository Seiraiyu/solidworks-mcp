using System;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Plan 12.E's drawing. The block's front view at 1:1 centred at (100, 150), drawing (70, 130)..(130, 170), shows a 45°
/// chamfer's front edge from (50, 40, 20) to (60, 30, 20) (drawn from (120, 170) to (130, 160)) and the hole's front circle.
/// The bar (200 x 20 x 20) is seen from the front at 1:2, centred at (250, 60) and drawing (200, 55)..(300, 65).
/// </summary>
public abstract class ViewExtrasTestBase : DrawingTestBase
{
    internal readonly FakeView Front;
    internal readonly FakeEntity Chamfer;
    internal readonly FakeEntity Hole;
    internal readonly FakeDocument BarPart;
    internal readonly FakeView BarView;

    protected ViewExtrasTestBase()
    {
        Front = Drw.AddView("Sheet1", Block, "front", new SheetPoint(100, 150));
        Chamfer = Block.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Line, Origin = new Point3(55, 35, 20), Axis = new Vector3(1, -1, 0), LengthMm = 10 * Math.Sqrt(2) });
        Hole = Block.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Circle, Origin = new Point3(20, 20, 20), Axis = new Vector3(0, 0, 1), RadiusMm = 5, LengthMm = 10 * Math.PI });
        Front.Visible.Add(new VisibleEntity(Chamfer, false, false));
        Front.Visible.Add(new VisibleEntity(Hole, false, false));
        BarPart = FakeDocument.Part("bar.SLDPRT", PathOf("bar.SLDPRT"));
        System.IO.File.WriteAllText(BarPart.Document.Path!, "part");
        BarPart.ExactBox = new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(200, 20, 20) };
        BarView = Drw.AddView("Sheet1", BarPart, "front", new SheetPoint(250, 60), new ScaleRatio(1, 2));
    }

    /// <summary>An entity of the block as <paramref name="view"/> (the front by default) shows it, by its reference.</summary>
    internal ViewEntity On(FakeEntity entity, string? view = null) =>
        new ViewEntity { View = view ?? Front.Facts.Name, Reference = Services.References.Describe(Block, entity).Reference };
}
