using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>A sketch of a <see cref="FakeDocument"/>: what was drawn, related and dimensioned, as SOLIDWORKS would read it back.</summary>
sealed class FakeSketch
{
    public FakeSketch(FakeDocument doc, FakeEntity feature, object on)
    {
        Doc = doc;
        Feature = feature;
        On = on;
    }

    public FakeDocument Doc { get; }
    public FakeEntity Feature { get; }

    /// <summary>The plane or face it was opened on.</summary>
    public object On { get; }

    public string Name => Feature.Info.Name!;

    public List<SketchSegmentRecord> Segments { get; } = new List<SketchSegmentRecord>();
    public List<SketchPointRecord> Points { get; } = new List<SketchPointRecord>();
    public List<(SketchRelationType Type, IReadOnlyList<object> Entities, object Token)> Relations { get; } = new List<(SketchRelationType, IReadOnlyList<object>, object)>();

    /// <summary>How many lines and arcs were ever drawn, for SOLIDWORKS-like names (Line5, Arc2).</summary>
    public int LinesDrawn { get; set; }
    public int ArcsDrawn { get; set; }
    public List<FakeDimension> Dimensions { get; } = new List<FakeDimension>();

    /// <summary>What the solver says; under defined unless a test says otherwise.</summary>
    public SolveState Solve { get; set; } = SolveState.UnderDefined;

    /// <summary>Where SOLIDWORKS put a sketch it made itself (an edge flange's): its origin and axes in model space. Null on a plane or face.</summary>
    public (Point3 Origin, Vector3 X, Vector3 Y, Vector3 Normal)? Frame { get; set; }

    /// <summary>What a 3D sketch is opened on: nothing, it is in the part's own space.</summary>
    public static readonly object Space = new object();

    /// <summary>A 3D sketch: its axes are the part's.</summary>
    public bool ThreeD { get; set; }

    /// <summary>The sketch's plane as the checks read it (never Read(), which can add a segment for SketchChangesAfterRead).</summary>
    public SketchFrame PlaneFrame()
    {
        var (x, y, n) = Axes();
        return new SketchFrame(Origin, x, y, n);
    }

    /// <summary>A sketch point in the part's model space.</summary>
    public Point3 ToModel(Point2 p)
    {
        var (x, y, _) = Axes();
        var o = Origin;
        return new Point3(o.X + p.X * x.X + p.Y * y.X, o.Y + p.X * x.Y + p.Y * y.Y, o.Z + p.X * x.Z + p.Y * y.Z);
    }

    /// <summary>A segment as a model-space curve, as SOLIDWORKS' curves would give it (the fake's arcs run counterclockwise).</summary>
    public ModelCurve ToModel(SketchSegmentRecord r)
    {
        var normal = Axes().Normal;
        Point3 At(Point2? p, Point3? p3) => p3 ?? ToModel(p!);
        switch (r.Kind)
        {
            case SketchSegmentKind.Line:
                return ModelCurve.Line(At(r.Start, r.Start3), At(r.End, r.End3));
            case SketchSegmentKind.Circle:
                return ModelCurve.Circle(At(r.Center, r.Center3), normal, r.RadiusMm!.Value);
            case SketchSegmentKind.Arc:
                return ModelCurve.Arc(At(r.Center, r.Center3), normal, At(r.Start, r.Start3), At(r.End, r.End3));
            default:
            {
                var c = new ModelCurve { Kind = CurveKind.Other, Start = At(r.Start, r.Start3), End = At(r.End, r.End3), LengthMm = r.LengthMm };
                c.Samples.Add(c.Start);
                c.Samples.Add(c.End);
                return c;
            }
        }
    }

    Point3 Origin => Frame?.Origin ?? new Point3(0, 0, 0);

    /// <summary>The sketch's axes as SOLIDWORKS sets them on the standard planes: on top, y runs along -z; on right, x runs along -z.</summary>
    (Vector3 X, Vector3 Y, Vector3 Normal) Axes()
    {
        if (ThreeD) return (new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1));
        if (Frame is { } frame) return (frame.X, frame.Y, frame.Normal);
        var n = (On as FakeEntity)?.Info.Normal ?? new Vector3(0, 0, 1);
        if (Math.Abs(n.Y) > 0.999) return (new Vector3(1, 0, 0), new Vector3(0, 0, -1), n);
        if (Math.Abs(n.X) > 0.999) return (new Vector3(0, 0, -1), new Vector3(0, 1, 0), n);
        return (new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1));
    }

    /// <summary>A model point in the sketch's coordinates: its components along the sketch's axes (the fake's origin is the part's).</summary>
    public Point2 ToSketch(Point3 p)
    {
        var (x, y, _) = Axes();
        var o = Origin;
        double dx = p.X - o.X, dy = p.Y - o.Y, dz = p.Z - o.Z;
        return new Point2(dx * x.X + dy * x.Y + dz * x.Z, dx * y.X + dy * y.Y + dz * y.Z);
    }

    public SketchContents Read()
    {
        var (x, y, normal) = Axes();
        var c = new SketchContents
        {
            Name = Name,
            Feature = Feature,
            Solve = Solve,
            ThreeD = ThreeD,
            Origin = Origin,
            XAxis = x,
            YAxis = y,
            Normal = normal,
        };
        c.Segments.AddRange(Segments);
        c.Points.AddRange(Points);
        c.Relations.AddRange(Relations.Select(r => new SketchRelationRecord(SolidWorksCodes.Constraint(r.Type), r.Entities)));
        c.Dimensions.AddRange(Dimensions.Select(d => new DimensionRecord(d.Entity, d.FullName, d.Value, d.Kind == DimensionKind.Angle, d.Driving, Name)));
        if (Doc.SketchChangesAfterRead) Segments.Add(new SketchSegmentRecord(new object(), SketchSegmentKind.Line, "Line99", false));
        return c;
    }
}

sealed class FakeDimension
{
    public FakeDimension(FakeEntity entity, string fullName, DimensionKind kind, double value)
    {
        Entity = entity;
        FullName = fullName;
        Kind = kind;
        Value = value;
    }

    public FakeEntity Entity { get; }
    public string FullName { get; }
    public DimensionKind Kind { get; }
    public double Value { get; set; }
    public bool Driving { get; set; } = true;

    /// <summary>The feature a feature's own dimension belongs to; null for a sketch's.</summary>
    public string? Feature { get; set; }
}

/// <summary>Draws into a <see cref="FakeSketch"/>; every segment and point is a <see cref="FakeEntity"/> of the document, so references to it work.</summary>
sealed class FakeSketchEditor : ISketchEditor
{
    readonly FakeSketch _sketch;
    readonly Dictionary<(object, string), FakeEntity> _points = new Dictionary<(object, string), FakeEntity>();

    public FakeSketchEditor(FakeSketch sketch)
    {
        _sketch = sketch;
    }

    public object Sketch => _sketch.Feature;

    public string Name => _sketch.Name;

    public bool ThreeD => _sketch.ThreeD;

    public bool Closed { get; private set; }

    public Point2 ToSketch(Point3 model) => _sketch.ToSketch(model);

    public void Rename(string name)
    {
        if (_sketch.Doc.RenameFails) throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS did not rename the sketch");
        _sketch.Doc.RenameFeature(_sketch.Feature, name);
    }

    FakeEntity Segment(SketchSegmentKind kind, string name, bool construction, Action<SketchSegmentRecord> shape)
    {
        var geometry = kind == SketchSegmentKind.Line ? GeometryType.Line : kind == SketchSegmentKind.Spline ? GeometryType.Spline : GeometryType.Circle;
        var e = _sketch.Doc.Add(ReferenceKind.SketchEntity, new EntityInfo { Name = name, Feature = _sketch.Name, Geometry = geometry });
        var record = new SketchSegmentRecord(e, kind, name, construction);
        shape(record);
        if (!(kind == SketchSegmentKind.Circle && _sketch.Doc.SketchLosesCircles)) _sketch.Segments.Add(record);
        return e;
    }

    public object Line(Point2 start, Point2 end, bool construction) =>
        Segment(SketchSegmentKind.Line, "Line" + ++_sketch.LinesDrawn, construction, r =>
        {
            r.Start = start;
            r.End = end;
            r.LengthMm = Math.Sqrt(Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2));
            r.Mid = new Point2((start.X + end.X) / 2, (start.Y + end.Y) / 2);
        });

    public object Arc(Point2 center, Point2 start, Point2 end, bool counterclockwise) =>
        Segment(SketchSegmentKind.Arc, "Arc" + ++_sketch.ArcsDrawn, false, r =>
        {
            r.Center = center;
            r.Start = start;
            r.End = end;
            r.RadiusMm = Math.Sqrt(Math.Pow(start.X - center.X, 2) + Math.Pow(start.Y - center.Y, 2));
            double a0 = Math.Atan2(start.Y - center.Y, start.X - center.X), a1 = Math.Atan2(end.Y - center.Y, end.X - center.X);
            double sweep = counterclockwise ? a1 - a0 : a0 - a1;
            while (sweep <= 0) sweep += 2 * Math.PI;
            double mid = a0 + (counterclockwise ? sweep : -sweep) / 2;
            r.Mid = new Point2(center.X + r.RadiusMm.Value * Math.Cos(mid), center.Y + r.RadiusMm.Value * Math.Sin(mid));
            r.LengthMm = r.RadiusMm.Value * sweep;
        });

    public object Circle(Point2 center, double radiusMm) =>
        Segment(SketchSegmentKind.Circle, "Arc" + ++_sketch.ArcsDrawn, false, r =>
        {
            r.Center = center;
            r.RadiusMm = radiusMm;
        });

    /// <summary>Top, left, bottom, right: not the order the add-in names them in.</summary>
    public IReadOnlyList<object> Rectangle(Point2 a, Point2 b)
    {
        double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
        return new[]
        {
            Line(new Point2(x1, y1), new Point2(x0, y1), false),
            Line(new Point2(x0, y1), new Point2(x0, y0), false),
            Line(new Point2(x0, y0), new Point2(x1, y0), false),
            Line(new Point2(x1, y0), new Point2(x1, y1), false),
        };
    }

    /// <summary>The sides from the last back to the first, so the add-in must order them.</summary>
    public IReadOnlyList<object> Polygon(Point2 center, Point2 vertex, int sides)
    {
        double r = Math.Sqrt(Math.Pow(vertex.X - center.X, 2) + Math.Pow(vertex.Y - center.Y, 2));
        double start = Math.Atan2(vertex.Y - center.Y, vertex.X - center.X);
        Point2 Corner(int i) => new Point2(center.X + r * Math.Cos(start + 2 * Math.PI * i / sides), center.Y + r * Math.Sin(start + 2 * Math.PI * i / sides));
        var drawn = Enumerable.Range(0, sides).Select(i => Line(Corner(i), Corner(i + 1), false)).ToList();
        drawn.Reverse();
        return drawn;
    }

    public IReadOnlyList<object> Slot(Point2 start, Point2 end, double widthMm)
    {
        double dx = end.X - start.X, dy = end.Y - start.Y, length = Math.Sqrt(dx * dx + dy * dy);
        double nx = -dy / length * widthMm / 2, ny = dx / length * widthMm / 2;
        return new[]
        {
            Line(new Point2(start.X + nx, start.Y + ny), new Point2(end.X + nx, end.Y + ny), false),
            Line(new Point2(start.X - nx, start.Y - ny), new Point2(end.X - nx, end.Y - ny), false),
            Arc(start, new Point2(start.X - nx, start.Y - ny), new Point2(start.X + nx, start.Y + ny), true),
            Arc(end, new Point2(end.X + nx, end.Y + ny), new Point2(end.X - nx, end.Y - ny), true),
        };
    }

    public object Spline(IReadOnlyList<Point2> points) =>
        Segment(SketchSegmentKind.Spline, "Spline" + ++_sketch.LinesDrawn, false, r =>
        {
            r.Start = points[0];
            r.End = points[points.Count - 1];
        });

    public object Point(Point2 at)
    {
        var e = _sketch.Doc.Add(ReferenceKind.SketchPoint, new EntityInfo { Feature = _sketch.Name, Geometry = GeometryType.Point });
        _sketch.Points.Add(new SketchPointRecord(e, at));
        return e;
    }

    public object Line3d(Point3 start, Point3 end, bool construction)
    {
        var drift = _sketch.Doc.Sketch3dMisplaces;
        var at = new Point3(start.X + drift, start.Y, start.Z);
        return Segment(SketchSegmentKind.Line, "Line" + ++_sketch.LinesDrawn, construction, r =>
        {
            r.Start3 = at;
            r.End3 = end;
            r.Start = new Point2(at.X, at.Y);
            r.End = new Point2(end.X, end.Y);
            r.LengthMm = SketchCurves.Distance(at, end);
        });
    }

    public object Spline3d(IReadOnlyList<Point3> points) =>
        Segment(SketchSegmentKind.Spline, "Spline" + ++_sketch.LinesDrawn, false, r =>
        {
            r.Start3 = points[0];
            r.End3 = points[points.Count - 1];
            r.Start = new Point2(points[0].X, points[0].Y);
            r.End = new Point2(points[points.Count - 1].X, points[points.Count - 1].Y);
            r.LengthMm = points.Zip(points.Skip(1), SketchCurves.Distance).Sum();
        });

    public object Point3d(Point3 at)
    {
        var e = _sketch.Doc.Add(ReferenceKind.SketchPoint, new EntityInfo { Feature = _sketch.Name, Geometry = GeometryType.Point });
        _sketch.Points.Add(new SketchPointRecord(e, new Point2(at.X, at.Y)) { At3 = at });
        return e;
    }

    SketchSegmentRecord Record(object entity) => _sketch.Segments.Single(s => ReferenceEquals(s.Entity, entity));

    /// <summary>Each source curve projected onto the sketch (kept as it is in a 3D sketch), its length that of its shadow plus ConvertLengthError on the first.</summary>
    public IReadOnlyList<SketchSegmentRecord> Convert(IReadOnlyList<object> entities)
    {
        if (_sketch.Doc.ConvertMakesNothing) return new SketchSegmentRecord[0];
        var plane = _sketch.PlaneFrame();
        var normal = plane.Normal;
        var frame = _sketch.ThreeD ? null : plane;
        var made = new List<SketchSegmentRecord>();
        foreach (var c in entities.SelectMany(_sketch.Doc.CurvesOf))
        {
            object drawn;
            if (_sketch.ThreeD) drawn = c.Kind == CurveKind.Line ? Line3d(c.Start, c.End, false) : Spline3d(new[] { c.Start, c.End });
            else
            {
                drawn = c.Kind switch
                {
                    CurveKind.Line => Line(ToSketch(c.Start), ToSketch(c.End), false),
                    CurveKind.Circle => Circle(ToSketch(c.Center), c.RadiusMm),
                    CurveKind.Arc => Arc(ToSketch(c.Center), ToSketch(c.Start), ToSketch(c.End), SketchCurves.Dot(c.Axis, normal) > 0),
                    _ => Spline(c.Samples.Select(ToSketch).ToList()),
                };
            }
            var record = Record(drawn);
            record.LengthMm = SketchCurves.ProjectedLength(c, frame).LengthMm;
            made.Add(record);
        }
        if (made.Count > 0) made[0].LengthMm += _sketch.Doc.ConvertLengthError;
        return made;
    }

    /// <summary>Lines move to their right (out of the fake's counterclockwise rectangles), arcs and circles grow; reverse the other way; OffsetError added to the distance.</summary>
    public IReadOnlyList<SketchSegmentRecord> Offset(IReadOnlyList<object> entities, double distanceMm, bool reverse, bool bothDirections, bool chain)
    {
        if (_sketch.Doc.OffsetMakesNothing) return new SketchSegmentRecord[0];
        var sides = bothDirections ? new[] { 1, -1 } : new[] { reverse ? -1 : 1 };
        var made = new List<SketchSegmentRecord>();
        foreach (var c in entities.SelectMany(_sketch.Doc.CurvesOf))
        {
            foreach (int side in sides)
            {
                double s = side * (distanceMm + _sketch.Doc.OffsetError);
                object drawn;
                switch (c.Kind)
                {
                    case CurveKind.Line:
                    {
                        Point2 a = ToSketch(c.Start), b = ToSketch(c.End);
                        double length = SketchCurves.Distance(a, b), nx = (b.Y - a.Y) / length, ny = -(b.X - a.X) / length;
                        drawn = Line(new Point2(a.X + s * nx, a.Y + s * ny), new Point2(b.X + s * nx, b.Y + s * ny), false);
                        break;
                    }
                    case CurveKind.Circle:
                        drawn = Circle(ToSketch(c.Center), c.RadiusMm + s);
                        break;
                    case CurveKind.Arc:
                    {
                        Point2 center = ToSketch(c.Center), a = ToSketch(c.Start), b = ToSketch(c.End);
                        double k = (c.RadiusMm + s) / c.RadiusMm;
                        drawn = Arc(center, new Point2(center.X + (a.X - center.X) * k, center.Y + (a.Y - center.Y) * k),
                            new Point2(center.X + (b.X - center.X) * k, center.Y + (b.Y - center.Y) * k), true);
                        break;
                    }
                    default:
                        drawn = Spline(c.Samples.Select(ToSketch).ToList());
                        break;
                }
                made.Add(Record(drawn));
            }
        }
        return made;
    }

    public (Point2 Start, Point2 End) Ends(object line)
    {
        var r = _sketch.Segments.First(s => ReferenceEquals(s.Entity, line));
        return (r.Start!, r.End!);
    }

    public object PointOf(object segment, string part)
    {
        if (!_points.TryGetValue((segment, part), out var point))
        {
            point = _sketch.Doc.Add(ReferenceKind.SketchPoint, new EntityInfo { Feature = _sketch.Name, Geometry = GeometryType.Point, Name = $"{((FakeEntity)segment).Info.Name}.{part}" });
            _points[(segment, part)] = point;
        }
        return point;
    }

    public object? Relate(SketchRelationType type, IReadOnlyList<object> entities)
    {
        if (_sketch.Doc.SketchRefuses == type) return null;
        if (_sketch.Doc.SketchRefusesSaying == type) throw new SwAgentException(ErrorCode.OperationFailed, "SOLIDWORKS selected 1 of 2");
        var token = new object();
        _sketch.Relations.Add((type, entities.ToList(), token));
        return token;
    }

    public void DeleteRelation(object relation) => _sketch.Relations.RemoveAll(r => ReferenceEquals(r.Token, relation));

    public void DeleteDimension(string fullName) => _sketch.Dimensions.RemoveAll(d => d.FullName == fullName);

    public string? Dimension(DimensionKind kind, IReadOnlyList<object> entities, double value, string? name)
    {
        if (_sketch.Doc.SketchRefusesDimensions) return null;
        string full = $"{name ?? "D" + (_sketch.Dimensions.Count + 1)}@{_sketch.Name}";
        var e = _sketch.Doc.Add(ReferenceKind.Dimension, new EntityInfo { Name = full, Geometry = GeometryType.Other });
        _sketch.Dimensions.Add(new FakeDimension(e, full, kind, value + _sketch.Doc.SketchDimensionError) { Driving = !_sketch.Doc.SketchDimensionsDriven });
        if (_sketch.Doc.SketchOverDefines) _sketch.Solve = SolveState.OverDefined;
        return full;
    }

    public void Delete(object entity)
    {
        _sketch.Segments.RemoveAll(s => ReferenceEquals(s.Entity, entity));
        _sketch.Points.RemoveAll(p => ReferenceEquals(p.Entity, entity));
        _sketch.Doc.Entities.Remove((FakeEntity)entity);
    }

    public void Close() => Closed = true;
}
