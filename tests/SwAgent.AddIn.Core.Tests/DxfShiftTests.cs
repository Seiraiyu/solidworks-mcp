using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class DxfShiftTests
{
    static string Dxf(params string[] entities) =>
        "0\r\nSECTION\r\n2\r\nHEADER\r\n9\r\n$EXTMIN\r\n10\r\n0\r\n20\r\n0\r\n0\r\nENDSEC\r\n" +
        "0\r\nSECTION\r\n2\r\nBLOCKS\r\n0\r\nBLOCK\r\n2\r\nB\r\n10\r\n0\r\n20\r\n0\r\n0\r\nLINE\r\n8\r\n0\r\n10\r\n0\r\n20\r\n0\r\n11\r\n1\r\n21\r\n1\r\n0\r\nENDBLK\r\n0\r\nENDSEC\r\n" +
        "0\r\nSECTION\r\n2\r\nENTITIES\r\n" + string.Concat(entities) + "0\r\nENDSEC\r\n0\r\nEOF\r\n";

    const string Line = "0\r\nLINE\r\n8\r\n0\r\n10\r\n1\r\n20\r\n2\r\n30\r\n0\r\n11\r\n3\r\n21\r\n4\r\n31\r\n0\r\n";
    const string Circle = "0\r\nCIRCLE\r\n8\r\n0\r\n10\r\n20\r\n20\r\n30\r\n30\r\n0\r\n40\r\n5\r\n";
    const string Ellipse = "0\r\nELLIPSE\r\n8\r\n0\r\n10\r\n0\r\n20\r\n0\r\n11\r\n10\r\n21\r\n0\r\n40\r\n0.5\r\n";
    const string Polyline = "0\r\nLWPOLYLINE\r\n8\r\n0\r\n90\r\n2\r\n10\r\n0\r\n20\r\n0\r\n10\r\n7\r\n20\r\n8\r\n";
    const string Insert = "0\r\nINSERT\r\n8\r\n0\r\n2\r\nB\r\n10\r\n50\r\n20\r\n60\r\n";
    const string Spline = "0\r\nSPLINE\r\n8\r\n0\r\n10\r\n1\r\n20\r\n1\r\n11\r\n2\r\n21\r\n2\r\n12\r\n1\r\n22\r\n0\r\n";

    static DxfFile Read(string text) => DxfFile.Parse(text);

    [Fact]
    public void Points_and_ends_move_by_the_offset()
    {
        var moved = Read(DxfShift.Translate(Dxf(Line, Circle), 5, -2));
        var original = Read(Dxf(Line, Circle));
        Assert.Equal(original.EntityExtents!.Value.MinX + 5, moved.EntityExtents!.Value.MinX, 9);
        Assert.Equal(original.EntityExtents.Value.MinY - 2, moved.EntityExtents.Value.MinY, 9);
        Assert.Equal(original.EntityExtents.Value.MaxX + 5, moved.EntityExtents.Value.MaxX, 9);
        Assert.Equal(original.EntityExtents.Value.MaxY - 2, moved.EntityExtents.Value.MaxY, 9);
    }

    [Fact]
    public void Polyline_vertices_and_inserts_move_and_block_definitions_do_not()
    {
        string text = DxfShift.Translate(Dxf(Polyline, Insert), 1, 1);
        Assert.Contains("10\r\n8\r\n20\r\n9\r\n", text);
        Assert.Contains("2\r\nB\r\n10\r\n51\r\n20\r\n61\r\n", text);
        Assert.Contains("0\r\nLINE\r\n8\r\n0\r\n10\r\n0\r\n20\r\n0\r\n11\r\n1\r\n21\r\n1\r\n0\r\nENDBLK", text);
        Assert.Contains("$EXTMIN\r\n10\r\n0\r\n20\r\n0\r\n", text);
    }

    [Fact]
    public void Vectors_are_not_moved()
    {
        string ellipse = DxfShift.Translate(Dxf(Ellipse), 3, 3);
        Assert.Contains("10\r\n3\r\n20\r\n3\r\n11\r\n10\r\n21\r\n0\r\n", ellipse);
        string spline = DxfShift.Translate(Dxf(Spline), 3, 3);
        Assert.Contains("10\r\n4\r\n20\r\n4\r\n11\r\n5\r\n21\r\n5\r\n12\r\n1\r\n22\r\n0\r\n", spline);
    }

    [Fact]
    public void No_offset_leaves_the_text_as_it_is()
    {
        string text = Dxf(Line, Circle, Ellipse, Polyline, Insert);
        Assert.Equal(text, DxfShift.Translate(text, 0, 0));
    }

    [Fact]
    public void The_counts_are_unchanged()
    {
        string text = Dxf(Line, Circle, Polyline, Insert);
        var before = Read(text);
        var after = Read(DxfShift.Translate(text, 10, 10));
        Assert.Equal((before.Entities, before.Lines, before.Circles, before.Arcs), (after.Entities, after.Lines, after.Circles, after.Arcs));
    }
}
