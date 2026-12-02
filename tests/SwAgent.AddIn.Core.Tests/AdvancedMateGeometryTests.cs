using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class AdvancedMateGeometryTests
{
    static EntityInfo Face(double x, double y, double z, double nx, double ny, double nz) =>
        new EntityInfo { Kind = ReferenceKind.Face, Geometry = GeometryType.Plane, Origin = new Point3(x, y, z), Normal = new Vector3(nx, ny, nz) };

    static EntityInfo Vertex(double x, double y, double z) => new EntityInfo { Kind = ReferenceKind.Vertex, Geometry = GeometryType.Point, Origin = new Point3(x, y, z) };

    static EntityInfo Cylinder(double x, double y, double z, double r) =>
        new EntityInfo { Kind = ReferenceKind.Face, Geometry = GeometryType.Cylinder, Origin = new Point3(x, y, z), Axis = new Vector3(0, 0, 1), RadiusMm = r };

    static readonly EntityInfo Right = new EntityInfo { Kind = ReferenceKind.Plane, Geometry = GeometryType.Plane, Origin = new Point3(0, 0, 0), Normal = new Vector3(1, 0, 0) };

    [Fact]
    public void Two_faces_at_minus_and_plus_25_are_symmetric_about_the_right_plane()
    {
        var m = AdvancedMateGeometry.Symmetric(Face(-25, 5, 0, -1, 0, 0), Face(25, 9, 0, 1, 0, 0), Right).ToList();
        Assert.Null(MateGeometry.Failing(m));
        Assert.Equal(new[] { "plane_offsets_mm", "mirror_angle_deg" }, m.Select(x => x.Condition));
    }

    [Fact]
    public void Faces_at_minus_25_and_plus_26_are_not()
    {
        var failing = MateGeometry.Failing(AdvancedMateGeometry.Symmetric(Face(-25, 0, 0, -1, 0, 0), Face(26, 0, 0, 1, 0, 0), Right));
        Assert.Equal("plane_offsets_mm", failing!.Condition);
        Assert.Equal(1, failing.Measured, 9);
    }

    [Fact]
    public void Two_vertices_reflect_into_each_other()
    {
        Assert.Null(MateGeometry.Failing(AdvancedMateGeometry.Symmetric(Vertex(-3, 4, 5), Vertex(3, 4, 5), Right)));
        Assert.Equal(2, AdvancedMateGeometry.Symmetric(Vertex(-3, 4, 5), Vertex(3, 6, 5), Right).Single().Measured, 9);
    }

    [Fact]
    public void A_refusal_names_mixed_kinds_and_a_plane_that_is_not_planar()
    {
        Assert.NotNull(AdvancedMateGeometry.SymmetricRefusal(Vertex(0, 0, 0), Face(0, 0, 0, 1, 0, 0), Right));
        Assert.NotNull(AdvancedMateGeometry.SymmetricRefusal(Vertex(0, 0, 0), Vertex(1, 0, 0), Vertex(2, 0, 0)));
        Assert.Null(AdvancedMateGeometry.SymmetricRefusal(Vertex(0, 0, 0), Vertex(1, 0, 0), Right));
    }

    // Width faces at x = 10 and x = 40; a 10 mm tab.
    static readonly EntityInfo[] Gap = { Face(10, 0, 0, 1, 0, 0), Face(40, 0, 0, -1, 0, 0) };

    [Fact]
    public void A_centred_tab_has_its_mid_plane_at_25()
    {
        var tab = new[] { Face(20, 0, 0, -1, 0, 0), Face(30, 0, 0, 1, 0, 0) };
        Assert.Equal(0, AdvancedMateGeometry.Width(Gap, tab, WidthOption.Centred, null, null).Single().Measured, 9);
        Assert.Equal(1, AdvancedMateGeometry.Width(Gap, new[] { Face(21, 0, 0, -1, 0, 0), Face(31, 0, 0, 1, 0, 0) }, WidthOption.Centred, null, null).Single().Measured, 9);
    }

    [Fact]
    public void A_distance_is_from_the_first_width_face_to_the_nearer_tab_face()
    {
        var tab = new[] { Face(14, 0, 0, -1, 0, 0), Face(24, 0, 0, 1, 0, 0) };
        var m = AdvancedMateGeometry.Width(Gap, tab, WidthOption.Distance, 4, null).Single();
        Assert.Equal((4.0, 4.0), (m.Expected, m.Measured));
    }

    [Fact]
    public void A_percent_is_of_the_free_travel()
    {
        // Travel 30 - 10 = 20 mm; 25% is 5 mm from the first width face.
        var tab = new[] { Face(15, 0, 0, -1, 0, 0), Face(25, 0, 0, 1, 0, 0) };
        var m = AdvancedMateGeometry.Width(Gap, tab, WidthOption.Percent, null, 25).Single();
        Assert.Equal(5, m.Expected, 9);
        Assert.Equal(5, m.Measured, 9);
    }

    [Fact]
    public void A_cylindrical_tab_is_centred_by_its_axis()
    {
        var pin = new[] { new EntityInfo { Kind = ReferenceKind.Face, Geometry = GeometryType.Cylinder, Origin = new Point3(25, 0, 0), Axis = new Vector3(0, 1, 0), RadiusMm = 5 } };
        Assert.Equal(0, AdvancedMateGeometry.Width(Gap, pin, WidthOption.Centred, null, null).Single().Measured, 9);
    }

    [Fact]
    public void Width_refuses_faces_that_are_not_parallel()
    {
        Assert.NotNull(AdvancedMateGeometry.WidthRefusal(new[] { Face(10, 0, 0, 1, 0, 0), Face(40, 0, 0, 0, 1, 0) }, new[] { Cylinder(25, 0, 0, 5) }));
        Assert.Null(AdvancedMateGeometry.WidthRefusal(Gap, new[] { Face(20, 0, 0, -1, 0, 0), Face(30, 0, 0, 1, 0, 0) }));
    }

    [Fact]
    public void Profiles_centred_and_touching_measure_zero_and_an_offset_reads_along_the_normal()
    {
        var a = Face(10, 160, 10, 0, 0, 1);
        Assert.Null(MateGeometry.Failing(AdvancedMateGeometry.ProfileCenter(a, Face(10, 160, 10, 0, 0, -1), 0)));
        var off = AdvancedMateGeometry.ProfileCenter(a, Face(12, 160, 13, 0, 0, -1), 3).ToList();
        Assert.Equal(2, off.Single(m => m.Condition == "centre_offset_mm").Measured, 9);
        Assert.Equal(3, off.Single(m => m.Condition == "profile_offset_mm").Measured, 9);
    }
}
