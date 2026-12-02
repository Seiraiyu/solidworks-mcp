using System.Collections.Generic;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>Surface editing (design 1135; plan 11.E). Stubs until Task 10 writes them to what Task 9 measured.</summary>
internal sealed partial class SolidWorksDocument
{
    static SwAgentException NotWritten(string what) =>
        new SwAgentException(ErrorCode.ApiError, $"{what} is not written for SOLIDWORKS yet (plan 11.E, Task 10)");

    public object? SurfaceOffset(IReadOnlyList<object> faces, double distanceMm, bool reverse) => throw NotWritten("surface.offset");

    public object? SurfaceKnit(IReadOnlyList<object> bodies, SurfaceKnitSpec spec) => throw NotWritten("surface.knit");

    public object? SurfaceTrim(IReadOnlyList<object> bodies, object tool, IReadOnlyList<Point3> keep) => throw NotWritten("surface.trim");

    public object? SurfaceFill(IReadOnlyList<object> edges, SurfaceFillSpec spec) => throw NotWritten("surface.fill");

    public object? SurfaceThicken(object body, SurfaceThickenSpec spec) => throw NotWritten("surface.thicken");
}
