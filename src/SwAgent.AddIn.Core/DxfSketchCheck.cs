using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>A sketch segment as the DXF check reads it: its kind and geometry, mm in the sketch.</summary>
public sealed class ProfileSegment
{
    public ProfileSegment(SketchSegmentKind kind, Point2? start, Point2? end, Point2? center, double? radiusMm, double lengthMm)
    {
        Kind = kind;
        Start = start;
        End = end;
        Center = center;
        RadiusMm = radiusMm;
        LengthMm = lengthMm;
    }

    public SketchSegmentKind Kind { get; }
    public Point2? Start { get; }
    public Point2? End { get; }
    public Point2? Center { get; }
    public double? RadiusMm { get; }
    public double LengthMm { get; }
}

/// <summary>What a sketch holds, as the DXF check measures it.</summary>
public sealed class SketchProfile
{
    public ProfileCounts Counts { get; } = new ProfileCounts();

    /// <summary>The extents of the lines, arcs and circles, mm in the sketch; null when there are none.</summary>
    public DxfBox? Extents { get; set; }

    /// <summary>Circles and full ellipses, and loops of segments joined end to end where every end meets exactly one other.</summary>
    public int ClosedContours { get; set; }

    /// <summary>Segment ends no other segment meets.</summary>
    public int OpenEnds { get; set; }
}

/// <summary>
/// sketch.import_dxf's check (design 1125, DXF into a sketch): the sketch SOLIDWORKS made, read back, against swmcp's
/// own reading of the DXF. Lines, arcs and circles must be as many as the DXF's (a polyline counts as its segments) and
/// their extents must equal the DXF's, converted to mm and moved by origin, within <see cref="ExtentsToleranceMm"/>.
/// Splines and ellipses are counted, never compared. Pure, so the whole of it is unit-tested.
/// </summary>
public static class DxfSketchCheck
{
    public const double ExtentsToleranceMm = 0.01;

    /// <summary>Two segment ends this close, mm, are one point of a contour.</summary>
    public const double JoinToleranceMm = 1e-4;

    /// <summary>What the DXF holds, as counts to compare.</summary>
    public static ProfileCounts Counts(DxfFile dxf) => new ProfileCounts
    {
        Lines = dxf.Lines,
        Arcs = dxf.Arcs,
        Circles = dxf.Circles,
        Splines = dxf.Splines,
        Ellipses = dxf.Ellipses,
    };

    /// <summary>The DXF's lines, arcs and circles in the sketch: scaled to mm and moved by <paramref name="origin"/>.</summary>
    public static DxfBox? Expected(DxfFile dxf, double mmPerUnit, Point2 origin) =>
        dxf.CurveExtents is DxfBox box
            ? new DxfBox(box.MinX * mmPerUnit + origin.X, box.MinY * mmPerUnit + origin.Y, box.MaxX * mmPerUnit + origin.X, box.MaxY * mmPerUnit + origin.Y)
            : (DxfBox?)null;

    /// <summary>Measures the sketch's segments (construction geometry already left out).</summary>
    public static SketchProfile Measure(IReadOnlyList<ProfileSegment> segments)
    {
        var profile = new SketchProfile();
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        void Add(double x, double y)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }
        var ends = new List<Point2>();
        foreach (var s in segments)
        {
            switch (s.Kind)
            {
                case SketchSegmentKind.Line:
                    profile.Counts.Lines++;
                    Add(s.Start!.X, s.Start.Y);
                    Add(s.End!.X, s.End.Y);
                    break;
                case SketchSegmentKind.Circle:
                    profile.Counts.Circles++;
                    Add(s.Center!.X - s.RadiusMm!.Value, s.Center.Y - s.RadiusMm.Value);
                    Add(s.Center.X + s.RadiusMm.Value, s.Center.Y + s.RadiusMm.Value);
                    profile.ClosedContours++;
                    continue;
                case SketchSegmentKind.Arc:
                    profile.Counts.Arcs++;
                    foreach (var (x, y) in ArcPoints(s)) Add(x, y);
                    break;
                case SketchSegmentKind.Spline:
                    profile.Counts.Splines++;
                    break;
                case SketchSegmentKind.Ellipse:
                    profile.Counts.Ellipses++;
                    if (s.Start == null || s.End == null || Same(s.Start, s.End))
                    {
                        profile.ClosedContours++;
                        continue;
                    }
                    break;
                default:
                    continue;
            }
            if (s.Start != null && s.End != null)
            {
                ends.Add(s.Start);
                ends.Add(s.End);
            }
        }
        if (minX <= maxX) profile.Extents = new DxfBox(minX, minY, maxX, maxY);
        Contours(ends, profile);
        return profile;
    }

    /// <summary>
    /// Compares the sketch with the DXF; the checks made, or verification_failed naming the first that fails, with what
    /// was expected and measured.
    /// </summary>
    public static List<string> Compare(DxfFile dxf, double mmPerUnit, Point2 origin, SketchProfile sketch, string sketchName)
    {
        var checks = new List<string>();
        var expected = Counts(dxf);
        var wrong = new List<string>();
        if (sketch.Counts.Lines != expected.Lines) wrong.Add($"{sketch.Counts.Lines} lines, not {expected.Lines}");
        if (sketch.Counts.Arcs != expected.Arcs) wrong.Add($"{sketch.Counts.Arcs} arcs, not {expected.Arcs}");
        if (sketch.Counts.Circles != expected.Circles) wrong.Add($"{sketch.Counts.Circles} circles, not {expected.Circles}");
        if (wrong.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"{sketchName} holds {string.Join(", ", wrong)} as the DXF has them (a polyline counted as its segments)",
                new JsonObject { ["check"] = "entity_counts", ["expected"] = expected.ToString(), ["measured"] = sketch.Counts.ToString() });
        }
        checks.Add($"{expected.Lines} lines, {expected.Arcs} arcs and {expected.Circles} circles, as the DXF has" +
            (expected.Splines + expected.Ellipses == 0 ? "" : $"; {sketch.Counts.Splines} splines and {sketch.Counts.Ellipses} ellipses against the DXF's {expected.Splines} and {expected.Ellipses}, not compared"));
        var want = Expected(dxf, mmPerUnit, origin);
        if (want == null && sketch.Extents == null) return checks;
        if (want == null || sketch.Extents == null)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"{sketchName} {(sketch.Extents == null ? "has no lines, arcs or circles" : "has lines, arcs or circles")} where the DXF {(want == null ? "has none" : "has some")}",
                new JsonObject { ["check"] = "extents", ["expected"] = want?.ToString(), ["measured"] = sketch.Extents?.ToString() });
        }
        var w = want.Value;
        var m = sketch.Extents.Value;
        double off = new[] { Math.Abs(w.MinX - m.MinX), Math.Abs(w.MinY - m.MinY), Math.Abs(w.MaxX - m.MaxX), Math.Abs(w.MaxY - m.MaxY) }.Max();
        if (off > ExtentsToleranceMm)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"{sketchName}'s extents {m} mm are not the DXF's {w} mm (converted at {mmPerUnit:0.####} mm per unit and moved by origin {origin}): {off:0.####} mm off, more than {ExtentsToleranceMm} mm"),
                new JsonObject { ["check"] = "extents", ["expected"] = w.ToString(), ["measured"] = m.ToString(), ["off_mm"] = off });
        }
        checks.Add(FormattableString.Invariant($"extents {m} mm equal the DXF's within {off:0.####} mm (at most {ExtentsToleranceMm} mm)"));
        return checks;
    }

    /// <summary>An arc's ends and the quadrant points it passes, in the direction its length says it runs.</summary>
    static IEnumerable<(double X, double Y)> ArcPoints(ProfileSegment s)
    {
        double cx = s.Center!.X, cy = s.Center.Y, r = s.RadiusMm!.Value;
        double a = Degrees(s.Start!.Y - cy, s.Start.X - cx), b = Degrees(s.End!.Y - cy, s.End.X - cx);
        double ccw = Normal(b - a);
        if (ccw == 0) ccw = 360;
        // SOLIDWORKS gives the ends and the length, not the direction: the sweep whose length matches is the arc's.
        double ccwLength = r * ccw * Math.PI / 180, cwLength = r * (360 - ccw) * Math.PI / 180;
        if (Math.Abs(cwLength - s.LengthMm) < Math.Abs(ccwLength - s.LengthMm))
        {
            (a, b) = (b, a);
            ccw = 360 - ccw;
        }
        yield return (s.Start.X, s.Start.Y);
        yield return (s.End.X, s.End.Y);
        for (int q = 0; q < 360; q += 90)
        {
            if (Normal(q - a) <= ccw) yield return (cx + r * Math.Cos(q * Math.PI / 180), cy + r * Math.Sin(q * Math.PI / 180));
        }
    }

    /// <summary>Joins segment ends into points; a group of segments is a closed contour when every point in it joins exactly two ends.</summary>
    static void Contours(List<Point2> ends, SketchProfile profile)
    {
        var points = new List<Point2>();
        var degree = new List<int>();
        var parent = new List<int>();
        int Find(int i) => parent[i] == i ? i : parent[i] = Find(parent[i]);
        int PointOf(Point2 p)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (Same(points[i], p))
                {
                    degree[i]++;
                    return i;
                }
            }
            points.Add(p);
            degree.Add(1);
            parent.Add(points.Count - 1);
            return points.Count - 1;
        }
        for (int i = 0; i < ends.Count; i += 2)
        {
            int a = PointOf(ends[i]), b = PointOf(ends[i + 1]);
            parent[Find(a)] = Find(b);
        }
        profile.OpenEnds = degree.Count(d => d == 1);
        profile.ClosedContours += Enumerable.Range(0, points.Count).GroupBy(Find).Count(g => g.All(i => degree[i] == 2));
    }

    static bool Same(Point2 a, Point2 b) => Math.Abs(a.X - b.X) <= JoinToleranceMm && Math.Abs(a.Y - b.Y) <= JoinToleranceMm;

    static double Degrees(double y, double x) => Math.Atan2(y, x) * 180 / Math.PI;

    static double Normal(double degrees)
    {
        double d = degrees % 360;
        return d < 0 ? d + 360 : d;
    }

    /// <summary>A DxfBox as the contract's sketch box.</summary>
    public static SketchBox? Box(DxfBox? box) =>
        box is DxfBox b ? new SketchBox { Min = new Point2(b.MinX, b.MinY), Max = new Point2(b.MaxX, b.MaxY) } : null;

    /// <summary>DXF entities that are not curves, as type × count, for the result.</summary>
    public static List<string> Skipped(DxfFile dxf) =>
        dxf.Skipped.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} × {1}", p.Key, p.Value)).ToList();
}
