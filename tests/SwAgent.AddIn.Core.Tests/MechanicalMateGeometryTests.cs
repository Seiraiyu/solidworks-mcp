using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class MechanicalMateGeometryTests
{
    static EntityInfo Cyl(double x, double y, Vector3 axis) => new EntityInfo { Kind = ReferenceKind.Face, Geometry = GeometryType.Cylinder, Origin = new Point3(x, y, 0), Axis = axis, RadiusMm = 5 };
    static EntityInfo Flat(Vector3 normal) => new EntityInfo { Kind = ReferenceKind.Face, Geometry = GeometryType.Plane, Origin = new Point3(0, 0, 0), Normal = normal, AreaMm2 = 100 };
    static EntityInfo Line(Vector3 along) => new EntityInfo { Kind = ReferenceKind.Edge, Geometry = GeometryType.Line, Origin = new Point3(0, 0, 0), Axis = along, LengthMm = 10 };
    static readonly Vector3 Z = new Vector3(0, 0, 1), X = new Vector3(1, 0, 0);

    [Fact]
    public void Gears_turn_on_cylinders_and_axes_not_flat_faces()
    {
        Assert.Null(MechanicalMateGeometry.TurningRefusal("gear", Cyl(0, 0, Z), Line(Z)));
        Assert.Contains("gear", MechanicalMateGeometry.TurningRefusal("gear", Cyl(0, 0, Z), Flat(Z)));
    }

    [Fact]
    public void A_rack_is_a_straight_edge_and_a_pinion_turns()
    {
        Assert.Null(MechanicalMateGeometry.RackPinionRefusal(Line(X), Cyl(0, 0, Z)));
        Assert.Contains("rack", MechanicalMateGeometry.RackPinionRefusal(Flat(Z), Cyl(0, 0, Z)));
        Assert.Contains("pinion", MechanicalMateGeometry.RackPinionRefusal(Line(X), Flat(Z)));
    }

    [Fact]
    public void A_cam_is_faces_and_a_follower_a_vertex_face_or_cylinder()
    {
        Assert.Null(MechanicalMateGeometry.CamRefusal(new[] { Cyl(0, 0, Z) }, Flat(new Vector3(0, -1, 0))));
        Assert.Contains("follower", MechanicalMateGeometry.CamRefusal(new[] { Cyl(0, 0, Z) }, Line(X)));
        Assert.Contains("cam_faces", MechanicalMateGeometry.CamRefusal(new[] { Line(X) }, Flat(Z)));
    }

    [Fact]
    public void A_pin_is_square_to_a_slot_end_and_to_a_slot_wall()
    {
        Assert.Equal(0, MechanicalMateGeometry.SlotSquare(Cyl(0, 0, Z), Cyl(5, 0, new Vector3(0, 0, -1))).Measured, 9);
        var wall = MechanicalMateGeometry.SlotSquare(Flat(new Vector3(0, 1, 0)), Cyl(0, 0, Z));
        Assert.Equal((90.0, 90.0), (wall.Expected, wall.Measured));
        Assert.Equal("axis_to_slot_deg", MateGeometry.Failing(new[] { MechanicalMateGeometry.SlotSquare(Cyl(0, 0, Z), Cyl(0, 0, X)) })!.Condition);
    }
}
