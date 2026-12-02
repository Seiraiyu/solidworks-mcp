using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>Surfaces from sketches (design 1135; plan 11.D). The five features are stubs until Task 10 writes them to what Task 9 measured.</summary>
internal sealed partial class SolidWorksDocument
{
    static SwAgentException NotYet(string what) =>
        new SwAgentException(ErrorCode.ApiError, $"{what} is not written for SOLIDWORKS yet (plan 11.D, Task 10)");

    public object? SurfaceExtrude(object sketch, SurfaceExtrudeSpec spec) => throw NotYet("surface.extrude");

    public object? SurfaceRevolve(object sketch, SurfaceRevolveSpec spec) => throw NotYet("surface.revolve");

    public object? SurfaceSweep(object profile, SurfaceSweepSpec spec) => throw NotYet("surface.sweep");

    public object? SurfaceLoft(SurfaceLoftSpec spec) => throw NotYet("surface.loft");

    public object? SurfacePlanar(object? sketch, IReadOnlyList<object> edges) => throw NotYet("surface.planar");

    /// <summary>
    /// The body's edges that bound one face: IEdge.GetTwoAdjacentFaces2 gives the two faces an edge joins, and an open
    /// edge of a surface body has only one (the other is null). Read by the live suite's surface cases (Task 11).
    /// </summary>
    public IReadOnlyList<object> OpenEdges(object body) =>
        (((IBody2)body).GetEdges() as object[] ?? new object[0]).OfType<IEdge>()
            .Where(e => (e.GetTwoAdjacentFaces2() as object[] ?? new object[0]).Count(f => f != null) == 1)
            .Cast<object>()
            .ToList();
}
