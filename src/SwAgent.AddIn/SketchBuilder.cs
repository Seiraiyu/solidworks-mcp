using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>
/// What was drawn, filled in as it is drawn so a failure part-way can be taken back: each id's entities in their named
/// order (a rectangle's bottom, right, top, left; a polygon's side1 …), each relation added, and each dimension's full name.
/// </summary>
public sealed class BuiltSketch
{
    public Dictionary<string, IReadOnlyList<object>> Drawn { get; } = new Dictionary<string, IReadOnlyList<object>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The ids in the order they were drawn.</summary>
    public List<string> Order { get; } = new List<string>();

    public List<object> Relations { get; } = new List<object>();

    public List<string> Dimensions { get; } = new List<string>();

    /// <summary>The segments each convert and offset made, read back as SOLIDWORKS made them, by id.</summary>
    public Dictionary<string, IReadOnlyList<SketchSegmentRecord>> Derived { get; } = new Dictionary<string, IReadOnlyList<SketchSegmentRecord>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many segments of each kind the converts and offsets made, for the count check.</summary>
    public SketchCounts DerivedCounts()
    {
        var all = Derived.Values.SelectMany(x => x).ToList();
        return new SketchCounts
        {
            Lines = all.Count(s => s.Kind == SketchSegmentKind.Line && !s.Construction),
            ConstructionLines = all.Count(s => s.Kind == SketchSegmentKind.Line && s.Construction),
            Arcs = all.Count(s => s.Kind == SketchSegmentKind.Arc && !s.Construction),
            Circles = all.Count(s => s.Kind == SketchSegmentKind.Circle && !s.Construction),
            Splines = all.Count(s => s.Kind == SketchSegmentKind.Spline && !s.Construction),
        };
    }
}

/// <summary>
/// Draws a checked sketch request into an open sketch (design 371, Sketches): every entity, then every relation, then
/// every dimension, in the request's order. A relation or dimension SOLIDWORKS does not add is operation_failed naming
/// its field, and the operation rolls the sketch back. References to the part's edges and vertices are resolved by the
/// caller before anything is drawn. <paramref name="built"/> records each step as it is made.
/// </summary>
public static class SketchBuilder
{
    static readonly string[] RectangleSides = { "bottom", "right", "top", "left" };

    public static void Draw(ISketchEditor editor, SketchDraft draft, Func<DraftTarget, object> external, BuiltSketch built)
    {
        foreach (var e in draft.Entities)
        {
            built.Drawn[e.Id] = e.Kind == SketchItemKind.Convert || e.Kind == SketchItemKind.Offset
                ? Derive(editor, e, built, external)
                : DrawOne(editor, e);
            built.Order.Add(e.Id);
        }
        foreach (var r in draft.Relations)
        {
            var targets = r.Targets.Select(t => Target(editor, draft, built, t, external)).ToList();
            string refused = $"{r.Field}: SOLIDWORKS did not add the {WireNames.ForEnum(r.Type)} relation between {string.Join(", ", r.Targets.Select(t => t.Text))}";
            object? relation;
            try
            {
                relation = editor.Relate(r.Type, targets);
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.OperationFailed)
            {
                // The editor's own reason (what SOLIDWORKS selected, which points), kept with the field.
                throw new SwAgentException(ErrorCode.OperationFailed, $"{refused}: {e.Message}", new JsonObject { ["field"] = r.Field });
            }
            if (relation == null)
                throw new SwAgentException(ErrorCode.OperationFailed, $"{refused}; check that they can be related that way", new JsonObject { ["field"] = r.Field });
            built.Relations.Add(relation);
        }
        foreach (var d in draft.Dimensions)
        {
            var targets = d.Targets.Select(t => Target(editor, draft, built, t, external)).ToList();
            string? name = editor.Dimension(d.Kind, targets, d.Value, d.Name);
            if (name == null)
            {
                throw new SwAgentException(ErrorCode.OperationFailed,
                    $"{d.Field}: SOLIDWORKS did not add a {WireNames.ForEnum(d.Kind)} dimension to {string.Join(", ", d.Targets.Select(t => t.Text))}",
                    new JsonObject { ["field"] = d.Field });
            }
            built.Dimensions.Add(name);
        }
    }

    static IReadOnlyList<object> DrawOne(ISketchEditor editor, DraftEntity e)
    {
        switch (e.Item)
        {
            case SketchLine l:
                return new[] { editor.Line(l.Start, l.End, l.Construction == true) };
            case SketchCenterLine c:
                return new[] { editor.Line(c.Start, c.End, construction: true) };
            case SketchArc a:
                return new[] { editor.Arc(a.Center, a.Start, a.End, a.Direction != ArcDirection.Clockwise) };
            case SketchCircle c:
                return new[] { editor.Circle(c.Center, c.RadiusMm) };
            case SketchRectangle r:
            {
                var corner1 = r.Centered == true ? new Point2(2 * r.Corner1.X - r.Corner2.X, 2 * r.Corner1.Y - r.Corner2.Y) : r.Corner1;
                return RectangleOrder(editor, editor.Rectangle(corner1, r.Corner2));
            }
            case SketchPolygon p:
                return PolygonOrder(editor, editor.Polygon(p.Center, p.Vertex, p.Sides), p);
            case SketchSlot s:
                return editor.Slot(s.Start, s.End, s.WidthMm);
            case SketchSpline s:
                return new[] { editor.Spline(s.Points) };
            case SketchPointItem p:
                return new[] { editor.Point(p.At) };
            case Sketch3dLine l:
                return new[] { editor.Line3d(l.Start, l.End, l.Construction == true) };
            case Sketch3dCenterLine c:
                return new[] { editor.Line3d(c.Start, c.End, construction: true) };
            case Sketch3dSpline s:
                return new[] { editor.Spline3d(s.Points) };
            case Sketch3dPoint p:
                return new[] { editor.Point3d(p.At) };
            default:
                throw new InvalidOperationException($"cannot draw a {e.Item.GetType().Name}");
        }
    }

    /// <summary>A rectangle's lines as bottom, right, top, left.</summary>
    static IReadOnlyList<object> RectangleOrder(ISketchEditor editor, IReadOnlyList<object> lines)
    {
        if (lines.Count != 4) throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS drew a rectangle with {lines.Count} lines");
        var measured = lines.Select(l => (Line: l, Ends: editor.Ends(l))).ToList();
        bool Horizontal((object Line, (Point2 Start, Point2 End) Ends) m) => Math.Abs(m.Ends.End.Y - m.Ends.Start.Y) < Math.Abs(m.Ends.End.X - m.Ends.Start.X);
        double MidX((object Line, (Point2 Start, Point2 End) Ends) m) => (m.Ends.Start.X + m.Ends.End.X) / 2;
        double MidY((object Line, (Point2 Start, Point2 End) Ends) m) => (m.Ends.Start.Y + m.Ends.End.Y) / 2;
        var horizontal = measured.Where(Horizontal).OrderBy(MidY).ToList();
        var vertical = measured.Where(m => !Horizontal(m)).OrderBy(MidX).ToList();
        if (horizontal.Count != 2 || vertical.Count != 2) throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS drew a rectangle whose sides are not along the sketch's axes");
        return new[] { horizontal[0].Line, vertical[1].Line, horizontal[1].Line, vertical[0].Line };
    }

    /// <summary>A polygon's sides counterclockwise, side1 the first after the vertex.</summary>
    static IReadOnlyList<object> PolygonOrder(ISketchEditor editor, IReadOnlyList<object> sides, SketchPolygon p)
    {
        if (sides.Count != p.Sides) throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS drew a polygon with {sides.Count} sides, not {p.Sides}");
        double start = Math.Atan2(p.Vertex.Y - p.Center.Y, p.Vertex.X - p.Center.X);
        double Angle(object side)
        {
            var (a, b) = editor.Ends(side);
            double angle = Math.Atan2((a.Y + b.Y) / 2 - p.Center.Y, (a.X + b.X) / 2 - p.Center.X) - start;
            while (angle < 0) angle += 2 * Math.PI;
            return angle;
        }
        return sides.OrderBy(Angle).ToList();
    }

    /// <summary>A convert or offset: its sources (references resolved by the caller, ids as what they drew), what SOLIDWORKS made, recorded in <paramref name="built"/>.</summary>
    static IReadOnlyList<object> Derive(ISketchEditor editor, DraftEntity e, BuiltSketch built, Func<DraftTarget, object> external)
    {
        var sources = e.Sources.SelectMany(t => t.IsReference ? new[] { external(t) } : built.Drawn[t.Id!]).ToList();
        IReadOnlyList<SketchSegmentRecord> made;
        string what;
        if (e.Item is SketchOffset o)
        {
            what = "offset";
            made = editor.Offset(sources, o.DistanceMm, o.Reverse == true, o.BothDirections == true, o.Chain != false);
        }
        else
        {
            what = "convert";
            made = editor.Convert(sources);
        }
        if (made.Count == 0)
        {
            throw new SwAgentException(ErrorCode.OperationFailed, $"{e.Field}: SOLIDWORKS made nothing from the {what} of {string.Join(", ", e.Sources.Select(s => s.Text))}",
                new JsonObject { ["field"] = e.Field });
        }
        built.Derived[e.Id] = made;
        return made.Select(r => r.Entity).ToList();
    }

    static object Target(ISketchEditor editor, SketchDraft draft, BuiltSketch built, DraftTarget t, Func<DraftTarget, object> external)
    {
        if (t.IsOrigin) return SketchOrigin.Instance;
        if (t.IsReference) return external(t);
        var drawn = built.Drawn[t.Id!];
        var kind = draft.KindOf(t.Id!);
        if (kind == SketchItemKind.Convert || kind == SketchItemKind.Offset)
        {
            int index = t.Part == null ? 0 : int.Parse(t.Part, System.Globalization.CultureInfo.InvariantCulture) - 1;
            if ((t.Part == null && drawn.Count != 1) || index >= drawn.Count)
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"{t.Field}: '{t.Text}': the {WireNames.ForEnum(kind)} made {drawn.Count} segments; name one as {t.Id}.1 to {t.Id}.{drawn.Count}",
                    new JsonObject { ["field"] = t.Field });
            }
            return drawn[index];
        }
        switch (t.Part)
        {
            case null:
                return drawn[0];
            case "start":
            case "end":
            case "center":
                return editor.PointOf(drawn[0], t.Part);
            default:
                int side = Array.IndexOf(RectangleSides, t.Part);
                if (side < 0) side = int.Parse(t.Part.Substring("side".Length), System.Globalization.CultureInfo.InvariantCulture) - 1;
                return drawn[side];
        }
    }
}
