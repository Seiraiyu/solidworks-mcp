using System.Collections.Generic;
using System.Linq;
using Xunit;
using static SwAgent.AddIn.Core.Tests.DxfFileTests;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>DxfFile as sketch.import_dxf reads it (design 1125, DXF into a sketch): counts by kind, curve extents, INSERTs expanded.</summary>
public class DxfProfileTests
{
    static object[] Circle(double cx, double cy, double r) => new object[] { 0, "CIRCLE", 8, "0", 10, cx, 20, cy, 30, 0.0, 40, r };

    static object[] Arc(double cx, double cy, double r, double from, double to) =>
        new object[] { 0, "ARC", 8, "0", 10, cx, 20, cy, 30, 0.0, 40, r, 50, from, 51, to };

    static object[] Spline(params double[] xy)
    {
        var pairs = new List<object> { 0, "SPLINE", 8, "0", 70, 8, 71, 3 };
        for (int i = 0; i < xy.Length; i += 2) pairs.AddRange(new object[] { 10, xy[i], 20, xy[i + 1], 30, 0.0 });
        return pairs.ToArray();
    }

    /// <summary>A closed LWPOLYLINE: (x, y, bulge) per vertex.</summary>
    static object[] Polyline(params double[] xyb)
    {
        var pairs = new List<object> { 0, "LWPOLYLINE", 8, "0", 90, xyb.Length / 3, 70, 1 };
        for (int i = 0; i < xyb.Length; i += 3)
        {
            pairs.AddRange(new object[] { 10, xyb[i], 20, xyb[i + 1] });
            if (xyb[i + 2] != 0) pairs.AddRange(new object[] { 42, xyb[i + 2] });
        }
        return pairs.ToArray();
    }

    static object[] Insert(string block, double x, double y, double sx = 1, double sy = 1, double rotation = 0) =>
        new object[] { 0, "INSERT", 8, "0", 2, block, 10, x, 20, y, 30, 0.0, 41, sx, 42, sy, 43, 1.0, 50, rotation };

    /// <summary>A DXF with $INSUNITS, a BLOCKS section of (name, base x, base y, entities) and these entities.</summary>
    static string WithBlocks(int units, (string Name, double X, double Y, object[][] Entities)[] blocks, params object[][] entities)
    {
        var pairs = new List<object> { 0, "SECTION", 2, "HEADER", 9, "$INSUNITS", 70, units, 0, "ENDSEC", 0, "SECTION", 2, "BLOCKS" };
        foreach (var b in blocks)
        {
            pairs.AddRange(new object[] { 0, "BLOCK", 8, "0", 2, b.Name, 70, 0, 10, b.X, 20, b.Y, 30, 0.0, 3, b.Name });
            foreach (var e in b.Entities) pairs.AddRange(e);
            pairs.AddRange(new object[] { 0, "ENDBLK", 8, "0" });
        }
        pairs.AddRange(new object[] { 0, "ENDSEC", 0, "SECTION", 2, "ENTITIES" });
        foreach (var e in entities) pairs.AddRange(e);
        pairs.AddRange(new object[] { 0, "ENDSEC", 0, "EOF" });
        return Dxf(pairs.ToArray());
    }

    static void Box(DxfBox? box, double minX, double minY, double maxX, double maxY)
    {
        Assert.NotNull(box);
        Assert.Equal(minX, box!.Value.MinX, 9);
        Assert.Equal(minY, box.Value.MinY, 9);
        Assert.Equal(maxX, box.Value.MaxX, 9);
        Assert.Equal(maxY, box.Value.MaxY, 9);
    }

    [Fact]
    public void Lines_arcs_circles_splines_and_ellipses_are_counted_by_kind()
    {
        var entities = Rectangle(100, 60).Concat(new[]
        {
            Circle(20, 30, 5),
            Arc(80, 30, 10, 270, 90),
            Spline(0, 0, 50, 120, 100, 0),
            new object[] { 0, "ELLIPSE", 8, "0", 10, 50.0, 20, 30.0, 30, 0.0, 11, 10.0, 21, 0.0, 31, 0.0, 40, 0.5 },
            new object[] { 0, "TEXT", 8, "0", 10, 1.0, 20, 1.0, 1, "PLATE" },
        }).ToArray();
        var dxf = DxfFile.Parse(Drawing(new object[] { 9, "$INSUNITS", 70, 4 }, entities));
        Assert.Equal(4, dxf.Lines);
        Assert.Equal(1, dxf.Arcs);
        Assert.Equal(1, dxf.Circles);
        Assert.Equal(1, dxf.Splines);
        Assert.Equal(1, dxf.Ellipses);
        Assert.Equal(1, dxf.Skipped["TEXT"]);
        Assert.Equal(1.0, dxf.MmPerUnit);
        // The spline's control points reach y = 120; the curve extents leave it out.
        Box(dxf.EntityExtents, 0, 0, 100, 120);
        Box(dxf.CurveExtents, 0, 0, 100, 60);
    }

    [Fact]
    public void A_closed_polyline_counts_its_segments_and_its_bulges_as_arcs()
    {
        // A 100 x 60 slot-ended plate: straight bottom and top, half circles (bulge 1) at each end.
        var dxf = DxfFile.Parse(Drawing(new object[0], Polyline(30, 0, 0, 70, 0, 1, 70, 60, 0, 30, 60, 1)));
        Assert.Equal(2, dxf.Lines);
        Assert.Equal(2, dxf.Arcs);
        Box(dxf.CurveExtents, 0, 0, 100, 60);
    }

    [Fact]
    public void A_repeated_vertex_is_not_a_segment()
    {
        var dxf = DxfFile.Parse(Drawing(new object[0], Polyline(0, 0, 0, 10, 0, 0, 10, 0, 0, 10, 10, 0)));
        Assert.Equal(3, dxf.Lines);
    }

    [Theory]
    [InlineData(1, 25.4)]
    [InlineData(2, 304.8)]
    [InlineData(5, 10.0)]
    [InlineData(6, 1000.0)]
    public void Millimetres_per_unit_follow_INSUNITS(int units, double mm)
    {
        Assert.Equal(mm, DxfFile.Parse(Drawing(new object[] { 9, "$INSUNITS", 70, units }, Line(0, 0, 1, 0))).MmPerUnit);
    }

    [Fact]
    public void A_unitless_DXF_has_no_millimetres_per_unit()
    {
        Assert.Null(DxfFile.Parse(Drawing(new object[] { 9, "$INSUNITS", 70, 0 }, Line(0, 0, 1, 0))).MmPerUnit);
        Assert.Null(DxfFile.Parse(Drawing(new object[0], Line(0, 0, 1, 0))).MmPerUnit);
    }

    static readonly (string, double, double, object[][])[] Square = { ("SQ", 0, 0, Rectangle(10, 10)) };

    [Fact]
    public void Without_expansion_an_INSERT_is_skipped_as_before()
    {
        var dxf = DxfFile.Parse(WithBlocks(4, Square, Insert("SQ", 50, 50)));
        Assert.Equal(1, dxf.Skipped["INSERT"]);
        Assert.Equal(0, dxf.Lines);
        Assert.Null(dxf.EntityExtents);
    }

    [Fact]
    public void An_INSERT_places_its_block_at_the_insertion_point()
    {
        var dxf = DxfFile.Parse(WithBlocks(4, Square, Insert("SQ", 50, 20), Insert("SQ", -30, 0)), expandInserts: true);
        Assert.Equal(8, dxf.Lines);
        Assert.False(dxf.Skipped.ContainsKey("INSERT"));
        Box(dxf.CurveExtents, -30, 0, 60, 30);
    }

    [Fact]
    public void The_block_base_point_rotation_and_scale_are_applied()
    {
        var blocks = new[] { ("SQ", 10.0, 10.0, Rectangle(10, 10).Concat(new[] { Circle(5, 5, 2) }).ToArray()) };
        var dxf = DxfFile.Parse(WithBlocks(4, blocks, Insert("SQ", 100, 0, sx: 2, sy: 2, rotation: 90)), expandInserts: true);
        // The square (0..10) relative to the base (10, 10) is -10..0, doubled -20..0, turned 90° to x 0..20, y -20..0.
        Box(dxf.CurveExtents, 100, -20, 120, 0);
        Assert.Equal(1, dxf.Circles);
    }

    [Fact]
    public void A_mirrored_INSERT_keeps_its_arcs_where_they_were_drawn()
    {
        var blocks = new[] { ("HALF", 0.0, 0.0, new[] { Arc(0, 0, 10, 0, 90) }) };
        var dxf = DxfFile.Parse(WithBlocks(4, blocks, Insert("HALF", 0, 0, sx: -1)), expandInserts: true);
        // The quarter arc from (10, 0) to (0, 10), mirrored in y, runs from (0, 10) to (-10, 0).
        Box(dxf.CurveExtents, -10, 0, 0, 10);
        Assert.Equal(1, dxf.Arcs);
    }

    [Fact]
    public void Nested_INSERTs_compose_their_placements()
    {
        var blocks = new[]
        {
            ("SQ", 0.0, 0.0, Rectangle(10, 10)),
            ("PAIR", 0.0, 0.0, new[] { Insert("SQ", 0, 0), Insert("SQ", 20, 0) }),
        };
        var dxf = DxfFile.Parse(WithBlocks(4, blocks, Insert("PAIR", 100, 100)), expandInserts: true);
        Assert.Equal(8, dxf.Lines);
        Box(dxf.CurveExtents, 100, 100, 130, 110);
    }

    [Fact]
    public void Round_curves_under_an_unequal_scale_and_unknown_blocks_are_skipped()
    {
        var blocks = new[] { ("HOLE", 0.0, 0.0, new[] { Circle(0, 0, 5), Line(0, 0, 10, 0) }) };
        var dxf = DxfFile.Parse(WithBlocks(4, blocks, Insert("HOLE", 0, 0, sx: 2, sy: 1), Insert("NONE", 0, 0)), expandInserts: true);
        Assert.Equal(0, dxf.Circles);
        Assert.Equal(1, dxf.Lines);
        Assert.Equal(1, dxf.Skipped["CIRCLE in an INSERT scaled unequally in x and y"]);
        Assert.Equal(1, dxf.Skipped["INSERT of a block not in the file"]);
        Box(dxf.CurveExtents, 0, 0, 20, 0);
    }

    [Fact]
    public void A_POLYLINE_in_a_block_is_measured_as_its_vertices()
    {
        var polyline = new object[]
        {
            0, "POLYLINE", 8, "0", 66, 1, 70, 1, 0, "VERTEX", 8, "0", 10, 0.0, 20, 0.0, 0, "VERTEX", 8, "0", 10, 10.0, 20, 0.0,
            0, "VERTEX", 8, "0", 10, 10.0, 20, 5.0, 0, "SEQEND", 8, "0",
        };
        var blocks = new[] { ("TRI", 0.0, 0.0, new[] { polyline }) };
        var dxf = DxfFile.Parse(WithBlocks(4, blocks, Insert("TRI", 5, 5)), expandInserts: true);
        Assert.Equal(3, dxf.Lines);
        Box(dxf.CurveExtents, 5, 5, 15, 10);
    }
}
