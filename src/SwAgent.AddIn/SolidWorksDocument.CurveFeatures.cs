using System.Collections.Generic;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>Curves and cosmetic threads (plan 11.C). UI thread only. Task 12 writes these to the call shapes Task 11 measured.</summary>
internal sealed partial class SolidWorksDocument
{
    static SwAgentException NotYet(string what) => new SwAgentException(ErrorCode.ApiError, $"{what} is not written for SOLIDWORKS yet (plan 11.C, Task 12)");

    public object? Helix(object sketch, HelixSpec spec) => throw NotYet("a helix");

    public object? CurveThroughPoints(IReadOnlyList<Point3> points, bool closed) => throw NotYet("a curve through points");

    public object? ProjectedCurve(object sketch, IReadOnlyList<object> faces, object? ontoSketch, bool reverse) => throw NotYet("a projected curve");

    public object? CompositeCurve(IReadOnlyList<object> entities) => throw NotYet("a composite curve");

    public object? SplitLine(object sketch, IReadOnlyList<object> faces, bool bothDirections, bool reverse) => throw NotYet("a split line");

    public IReadOnlyList<object> CurveEdges(object feature) => new List<object>();

    public ThreadSite? ThreadSiteOf(object edge) => null;

    public object? CosmeticThread(CosmeticThreadSpec spec) => throw NotYet("a cosmetic thread");

    public CosmeticThreadFacts? ReadCosmeticThread(object feature) => null;
}
