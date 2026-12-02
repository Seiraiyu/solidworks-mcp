using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using Xunit;
using static SwAgent.AddIn.Core.Tests.DxfFileTests;

namespace SwAgent.AddIn.Core.Tests;

public class DxfSketchCheckTests
{
    static ProfileSegment L(double x1, double y1, double x2, double y2) =>
        new ProfileSegment(SketchSegmentKind.Line, new Point2(x1, y1), new Point2(x2, y2), null, null, Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)));

    static ProfileSegment C(double cx, double cy, double r) =>
        new ProfileSegment(SketchSegmentKind.Circle, null, null, new Point2(cx, cy), r, 2 * Math.PI * r);

    /// <summary>An arc from start to end about the centre, sweeping <paramref name="sweepDeg"/> degrees (its length says which way).</summary>
    static ProfileSegment A(double cx, double cy, double r, Point2 start, Point2 end, double sweepDeg) =>
        new ProfileSegment(SketchSegmentKind.Arc, start, end, new Point2(cx, cy), r, r * sweepDeg * Math.PI / 180);

    /// <summary>A 100 x 60 rectangle from (x, y), as four lines.</summary>
    static List<ProfileSegment> Rect(double x, double y, double w = 100, double h = 60) => new List<ProfileSegment>
    {
        L(x, y, x + w, y), L(x + w, y, x + w, y + h), L(x + w, y + h, x, y + h), L(x, y + h, x, y),
    };

    /// <summary>The DXF of the same: a 100 x 60 mm rectangle and a Ø10 circle at (20, 30).</summary>
    static DxfFile Plate(int units = 4, double scale = 1) =>
        DxfFile.Parse(Drawing(new object[] { 9, "$INSUNITS", 70, units },
            Rectangle(100 / scale, 60 / scale).Concat(new[] { new object[] { 0, "CIRCLE", 8, "0", 10, 20 / scale, 20, 30 / scale, 30, 0.0, 40, 5 / scale } }).ToArray()));

    [Fact]
    public void A_rectangle_with_a_hole_has_two_closed_contours_and_no_open_ends()
    {
        var segments = Rect(0, 0);
        segments.Add(C(20, 30, 5));
        var p = DxfSketchCheck.Measure(segments);
        Assert.Equal(4, p.Counts.Lines);
        Assert.Equal(1, p.Counts.Circles);
        Assert.Equal(2, p.ClosedContours);
        Assert.Equal(0, p.OpenEnds);
        Assert.Equal(0, p.Extents!.Value.MinX, 9);
        Assert.Equal(60, p.Extents.Value.MaxY, 9);
    }

    [Fact]
    public void An_open_chain_has_two_open_ends_and_no_contour()
    {
        var p = DxfSketchCheck.Measure(new[] { L(0, 0, 10, 0), L(10, 0, 10, 10) });
        Assert.Equal(0, p.ClosedContours);
        Assert.Equal(2, p.OpenEnds);
    }

    [Fact]
    public void An_arc_reaches_the_quadrants_it_passes_in_the_direction_its_length_says()
    {
        // A slot: two lines and two half circles; each half circle bulges outwards, past x = 0 and x = 100.
        var slot = new[]
        {
            L(30, 0, 70, 0), L(70, 60, 30, 60),
            A(70, 30, 30, new Point2(70, 0), new Point2(70, 60), 180),
            A(30, 30, 30, new Point2(30, 60), new Point2(30, 0), 180),
        };
        var p = DxfSketchCheck.Measure(slot);
        Assert.Equal(1, p.ClosedContours);
        Assert.Equal(0, p.Extents!.Value.MinX, 9);
        Assert.Equal(100, p.Extents.Value.MaxX, 9);
        // A quarter arc from (10, 0) to (0, 10): counter-clockwise it stays in the first quadrant; clockwise (270°) it reaches -10.
        var shortWay = DxfSketchCheck.Measure(new[] { A(0, 0, 10, new Point2(10, 0), new Point2(0, 10), 90) });
        Assert.Equal(0, shortWay.Extents!.Value.MinX, 9);
        var longWay = DxfSketchCheck.Measure(new[] { A(0, 0, 10, new Point2(10, 0), new Point2(0, 10), 270) });
        Assert.Equal(-10, longWay.Extents!.Value.MinX, 9);
        Assert.Equal(-10, longWay.Extents.Value.MinY, 9);
    }

    [Fact]
    public void A_sketch_matching_the_DXF_passes_with_its_checks()
    {
        var segments = Rect(0, 0);
        segments.Add(C(20, 30, 5));
        var checks = DxfSketchCheck.Compare(Plate(), 1, new Point2(0, 0), DxfSketchCheck.Measure(segments), "Sketch1");
        Assert.Equal("4 lines, 0 arcs and 1 circles, as the DXF has", checks[0]);
        Assert.StartsWith("extents (0, 0) to (100, 60) mm equal the DXF's within 0 mm", checks[1]);
    }

    [Fact]
    public void An_inch_DXF_moved_by_origin_is_compared_in_millimetres()
    {
        var segments = Rect(10, -5);
        segments.Add(C(30, 25, 5));
        var checks = DxfSketchCheck.Compare(Plate(units: 1, scale: 25.4), 25.4, new Point2(10, -5), DxfSketchCheck.Measure(segments), "Sketch1");
        Assert.Equal(2, checks.Count);
    }

    [Fact]
    public void Extents_off_by_more_than_a_hundredth_fail()
    {
        var segments = Rect(0, 0, w: 100.02);
        segments.Add(C(20, 30, 5));
        var e = Assert.Throws<SwAgentException>(() => DxfSketchCheck.Compare(Plate(), 1, new Point2(0, 0), DxfSketchCheck.Measure(segments), "Sketch1"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("extents", e.Error.Details!["check"]);
        Assert.Contains("0.02 mm off", e.Message);
    }

    [Fact]
    public void A_missing_circle_fails_the_counts()
    {
        var e = Assert.Throws<SwAgentException>(() => DxfSketchCheck.Compare(Plate(), 1, new Point2(0, 0), DxfSketchCheck.Measure(Rect(0, 0)), "Sketch1"));
        Assert.Equal("entity_counts", e.Error.Details!["check"]);
        Assert.Contains("0 circles, not 1", e.Message);
    }

    [Fact]
    public void Splines_and_ellipses_are_reported_not_compared()
    {
        var dxf = DxfFile.Parse(Drawing(new object[] { 9, "$INSUNITS", 70, 4 }, Line(0, 0, 10, 0),
            new object[] { 0, "SPLINE", 8, "0", 10, 0.0, 20, 0.0, 10, 5.0, 20, 5.0, 10, 10.0, 20, 0.0 }));
        var sketch = DxfSketchCheck.Measure(new[] { L(0, 0, 10, 0), new ProfileSegment(SketchSegmentKind.Spline, new Point2(0, 0), new Point2(10, 0), null, null, 12), new ProfileSegment(SketchSegmentKind.Spline, new Point2(10, 0), new Point2(20, 0), null, null, 12) });
        var checks = DxfSketchCheck.Compare(dxf, 1, new Point2(0, 0), sketch, "Sketch1");
        Assert.Contains("2 splines and 0 ellipses against the DXF's 1 and 0, not compared", checks[0]);
    }

    [Fact]
    public void The_box_and_the_skipped_entities_read_for_the_result()
    {
        var box = DxfSketchCheck.Box(new DxfBox(1, 2, 3, 4))!;
        Assert.Equal(1, box.Min.X);
        Assert.Equal(4, box.Max.Y);
        Assert.Null(DxfSketchCheck.Box(null));
        var dxf = DxfFile.Parse(Drawing(new object[0], Line(0, 0, 1, 0), new object[] { 0, "TEXT", 8, "0", 1, "A" }, new object[] { 0, "TEXT", 8, "0", 1, "B" }));
        Assert.Equal(new[] { "TEXT × 2" }, DxfSketchCheck.Skipped(dxf));
    }
}
