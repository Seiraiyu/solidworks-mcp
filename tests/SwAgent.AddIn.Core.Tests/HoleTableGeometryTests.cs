using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>
/// Plan 12.F, Task 2. An 80 x 60 x 10 plate seen from the front at 1:1, its origin drawn at (50, 90): four Ø6 holes at
/// (20, 15), (60, 15), (20, 45) and (60, 45) on the front face z 10, measured from the corner (0, 0, 10).
/// </summary>
public class HoleTableGeometryTests
{
    static readonly ViewTransform Front = new ViewTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 50, 90, 0, 1);
    static readonly Point3 Corner = new Point3(0, 0, 10);
    static readonly Point3[] Centres = { new Point3(20, 15, 10), new Point3(60, 15, 10), new Point3(20, 45, 10), new Point3(60, 45, 10) };

    static List<ExpectedHole> Expected() => Centres.Select((c, i) => HoleTableGeometry.Expected(Front, Corner, c, 3, "hole " + i)).ToList();

    static HoleCells Row(string tag, string x, string y, string size) =>
        new HoleCells(tag, TableCells.Read(x, 0, 2), TableCells.Read(y, 0, 2), TableCells.Diameter(size, 0));

    static List<HoleCells> Rows() => new List<HoleCells>
    {
        Row("A1", "20.00", "15.00", "Ø6 THRU"), Row("A2", "60.00", "15.00", "Ø6 THRU"),
        Row("A3", "20.00", "45.00", "Ø6 THRU"), Row("A4", "60.00", "45.00", "Ø6 THRU"),
    };

    [Fact]
    public void A_hole_is_where_the_view_puts_it_from_the_origin()
    {
        var e = HoleTableGeometry.Expected(Front, Corner, new Point3(60, 45, 0), 3, "h");
        Assert.Equal(60, e.XMm, 9);
        Assert.Equal(45, e.YMm, 9);
        Assert.Equal(6, e.DiameterMm, 9);
        var flipped = HoleTableGeometry.Expected(Front, Corner, new Point3(60, 45, 0), 3, "h", -1, 1);
        Assert.Equal(-60, flipped.XMm, 9);
    }

    [Fact]
    public void A_hole_seen_end_on_is_square_to_the_view()
    {
        Assert.True(HoleTableGeometry.EndOn(Front, new Vector3(0, 0, 1)));
        Assert.True(HoleTableGeometry.EndOn(Front, new Vector3(0, 0, -1)));
        Assert.False(HoleTableGeometry.EndOn(Front, new Vector3(0, 0.01, 1)));
        Assert.False(HoleTableGeometry.EndOn(Front, new Vector3(1, 0, 0)));
    }

    [Fact]
    public void The_holes_of_a_face_are_the_circles_in_its_plane_and_box()
    {
        var circles = new List<(Point3, Vector3)>
        {
            (new Point3(20, 15, 10), new Vector3(0, 0, 1)),
            (new Point3(20, 15, 0), new Vector3(0, 0, 1)),
            (new Point3(60, 45, 10), new Vector3(0, 0, -1)),
            (new Point3(90, 45, 10), new Vector3(0, 0, 1)),
            (new Point3(40, 30, 10), new Vector3(1, 0, 0)),
        };
        var box = new Box3 { Min = new Point3(0, 0, 10), Max = new Point3(80, 60, 10) };
        Assert.Equal(new[] { 0, 2 }, HoleTableGeometry.OnFace(new Point3(40, 30, 10), new Vector3(0, 0, 1), box, circles));
    }

    [Fact]
    public void Rows_matching_every_hole_once_pass_in_any_order()
    {
        var rows = Rows();
        rows.Reverse();
        var (pairs, mismatch) = HoleTableGeometry.Match(Expected(), rows);
        Assert.Null(mismatch);
        Assert.Equal(4, pairs.Count);
        Assert.Contains((0, 3), pairs);
    }

    [Fact]
    public void Each_way_a_table_can_be_wrong_is_said()
    {
        var short1 = Rows().Take(3).ToList();
        Assert.Contains("3 rows for 4 holes", HoleTableGeometry.Match(Expected(), short1).Mismatch);
        var twice = Rows();
        twice[3] = Row("A1", "60.00", "45.00", "Ø6 THRU");
        Assert.Contains("A1 is the tag of 2 rows", HoleTableGeometry.Match(Expected(), twice).Mismatch);
        var off = Rows();
        off[1] = Row("A2", "60.02", "15.00", "Ø6 THRU");
        Assert.Contains("A2 at (60.02, 15) is no hole asked", HoleTableGeometry.Match(Expected(), off).Mismatch);
        var size = Rows();
        size[2] = Row("A3", "20.00", "45.00", "Ø8 THRU");
        Assert.Contains("A3: size 8 mm (±0.5) for a hole of Ø6", HoleTableGeometry.Match(Expected(), size).Mismatch);
        var blank = Rows();
        blank[0] = Row("A1", "", "15.00", "Ø6 THRU");
        Assert.Contains("A1 has no X", HoleTableGeometry.Match(Expected(), blank).Mismatch);
    }
}
