namespace SwAgent.AddIn.Operations;

/// <summary>What the surface operations (design 1135, Surfaces; plan 11.D) share.</summary>
public static class SurfaceFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2) for surface features, as SOLIDWORKS has named them; plan 11.D's
    // diagnostic pass (Task 9) reads them on 2027 and Task 10 corrects any that differ.
    public const string ExtrudeType = "ExtruRefSurface";
    public const string RevolveType = "RevolvRefSurf";
    public const string SweepType = "SweepRefSurface";
    public const string LoftType = "BlendRefSurface";
    public const string PlanarType = "PlanarSurface";
}
