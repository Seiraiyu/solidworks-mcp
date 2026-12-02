using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>The curves converts and offsets are checked against (plan 11.B), in model space, mm. UI thread only.</summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>Samples along a curve that is not a line or circle.</summary>
    const int CurveSamples = 64;

    public IReadOnlyList<ModelCurve> CurvesOf(object entity) => entity switch
    {
        IFace2 face => OuterLoop(face).Select(EdgeCurve).ToList(),
        IEdge edge => new[] { EdgeCurve(edge) },
        ISketchSegment segment => new[] { SegmentCurve(segment) },
        _ => throw new SwAgentException(ErrorCode.InvalidArgument, "only edges, faces and sketch segments have curves to convert or offset"),
    };

    static IEnumerable<IEdge> OuterLoop(IFace2 face)
    {
        var loops = face.GetLoops() as object[] ?? new object[0];
        var outer = loops.OfType<ILoop2>().FirstOrDefault(l => l.IsOuter())
            ?? throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS gave the face no outer loop");
        return (outer.GetEdges() as object[] ?? new object[0]).OfType<IEdge>();
    }

    /// <summary>
    /// The edge's curve between its own parameters: a circle's parametrisation turns counterclockwise about its axis, so
    /// the arc runs that way from the first point to the last. Its ends are the edge's own (GetCurveParams3's StartPoint
    /// and EndPoint): plan 11.C's live run measured Evaluate2 on a line whose parameters run negative 20 mm off the edge
    /// (a block's left-top edge, u -0.02 to 0, evaluated to (0, 40, 10) and (0, 20, 10) for an edge from (0, 20, 10) to
    /// (0, 0, 10)), while StartPoint and EndPoint were right.
    /// </summary>
    static ModelCurve EdgeCurve(IEdge edge)
    {
        var curve = (ICurve)edge.GetCurve();
        var span = edge.GetCurveParams3();
        double u0 = span.UMinValue, u1 = span.UMaxValue;
        Point3 At(double u)
        {
            var p = (double[])curve.Evaluate2(u, 0);
            return new Point3(p[0] * Mm, p[1] * Mm, p[2] * Mm);
        }
        Point3 Model(object point)
        {
            var p = (double[])point;
            return new Point3(p[0] * Mm, p[1] * Mm, p[2] * Mm);
        }
        Point3 start = Model(span.StartPoint), end = Model(span.EndPoint);
        if (curve.IsLine()) return ModelCurve.Line(start, end);
        double length = curve.GetLength3(u0, u1) * Mm;
        if (curve.IsCircle())
        {
            var c = (double[])curve.CircleParams;
            var center = new Point3(c[0] * Mm, c[1] * Mm, c[2] * Mm);
            var axis = new Vector3(c[3], c[4], c[5]);
            if (SketchCurves.Distance(start, end) < 1e-6 && length > Math.PI * c[6] * Mm) return ModelCurve.Circle(center, axis, c[6] * Mm);
            return ModelCurve.Arc(center, axis, start, end);
        }
        var other = new ModelCurve { Kind = CurveKind.Other, Start = start, End = end, LengthMm = length };
        for (int i = 0; i <= CurveSamples; i++) other.Samples.Add(At(u0 + (u1 - u0) * i / CurveSamples));
        return other;
    }

    /// <summary>A sketch segment in model space: a 2D sketch's points through its sketch-to-model transform, a 3D sketch's as they are.</summary>
    static ModelCurve SegmentCurve(ISketchSegment segment)
    {
        var sketch = segment.GetSketch();
        bool threeD = sketch.Is3D();
        var t = SolidWorksSketchReader.SketchToModel(sketch);
        Point3 Model(object point)
        {
            var p = (ISketchPoint)point;
            if (threeD) return new Point3(p.X * Mm, p.Y * Mm, p.Z * Mm);
            return new Point3((p.X * t[0] + p.Y * t[3] + t[9]) * Mm, (p.X * t[1] + p.Y * t[4] + t[10]) * Mm, (p.X * t[2] + p.Y * t[5] + t[11]) * Mm);
        }
        var normal = threeD ? new Vector3(0, 0, 1) : Unit(t[6], t[7], t[8]);
        switch (segment)
        {
            case ISketchLine l:
                return ModelCurve.Line(Model(l.GetStartPoint2()), Model(l.GetEndPoint2()));
            case ISketchArc a when a.IsCircle() == 1:
                return ModelCurve.Circle(Model(a.GetCenterPoint2()), threeD ? ArcNormal(a) : normal, a.GetRadius() * Mm);
            case ISketchArc a:
            {
                var axis = threeD ? ArcNormal(a) : normal;
                if (a.GetRotationDir() != 1) axis = new Vector3(-axis.X, -axis.Y, -axis.Z);
                return ModelCurve.Arc(Model(a.GetCenterPoint2()), axis, Model(a.GetStartPoint2()), Model(a.GetEndPoint2()));
            }
            default:
            {
                var points = (segment as ISketchSpline)?.GetPoints2() as object[] ?? new object[0];
                var other = new ModelCurve { Kind = CurveKind.Other, LengthMm = segment.GetLength() * Mm };
                other.Samples.AddRange(points.Select(Model));
                if (other.Samples.Count > 0)
                {
                    other.Start = other.Samples[0];
                    other.End = other.Samples[other.Samples.Count - 1];
                }
                return other;
            }
        }
    }

    static Vector3 ArcNormal(ISketchArc a)
    {
        var n = (double[])a.GetNormalVector();
        return Unit(n[0], n[1], n[2]);
    }
}
