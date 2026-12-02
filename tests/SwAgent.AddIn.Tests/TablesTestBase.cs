using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Plan 12.F's drawing. An 80 x 60 x 10 plate (plate.SLDPRT) seen from the front at 1:1 centred at (90, 120), so its
/// origin is drawn at (50, 90): its front face z 10, the corner vertex (0, 0, 10), and four Ø6 holes at (20, 15),
/// (60, 15), (20, 45) and (60, 45), each with its circle on the front face and on the back face z 0.
/// </summary>
public abstract class TablesTestBase : DrawingTestBase
{
    internal readonly FakeDocument Plate;
    internal readonly FakeView PlateFront;
    internal readonly FakeEntity Corner;
    internal readonly FakeEntity FrontFace;
    internal readonly FakeEntity[] Holes;
    internal readonly FakeEntity BackCircle;

    protected TablesTestBase()
    {
        Plate = FakeDocument.Part("plate.SLDPRT", PathOf("plate.SLDPRT"));
        System.IO.File.WriteAllText(Plate.Document.Path!, "part");
        Plate.ExactBox = new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(80, 60, 10) };
        PlateFront = Drw.AddView("Sheet1", Plate, "front", new SheetPoint(90, 120));
        Corner = Plate.Add(ReferenceKind.Vertex, new EntityInfo { Geometry = GeometryType.Point, Origin = new Point3(0, 0, 10) });
        FrontFace = Plate.Add(ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, Origin = new Point3(40, 30, 10), Normal = new Vector3(0, 0, 1), Box = new Box3 { Min = new Point3(0, 0, 10), Max = new Point3(80, 60, 10) } });
        var centres = new[] { (20.0, 15.0), (60.0, 15.0), (20.0, 45.0), (60.0, 45.0) };
        Holes = new FakeEntity[4];
        for (int i = 0; i < 4; i++)
        {
            Holes[i] = Plate.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Circle, Origin = new Point3(centres[i].Item1, centres[i].Item2, 10), Axis = new Vector3(0, 0, 1), RadiusMm = 3, LengthMm = 6 * System.Math.PI });
            PlateFront.Visible.Add(new VisibleEntity(Holes[i], false, false));
        }
        BackCircle = Plate.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Circle, Origin = new Point3(20, 15, 0), Axis = new Vector3(0, 0, 1), RadiusMm = 3, LengthMm = 6 * System.Math.PI });
        PlateFront.Visible.Add(new VisibleEntity(BackCircle, false, false));
        PlateFront.Visible.Add(new VisibleEntity(Corner, true, false));
        PlateFront.Faces.Add(FrontFace);
    }

    /// <summary>An entity of the plate as its front view shows it, by its reference.</summary>
    internal ViewEntity OnPlate(FakeEntity entity) =>
        new ViewEntity { View = PlateFront.Facts.Name, Reference = Services.References.Describe(Plate, entity).Reference };
}
