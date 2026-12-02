using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the curve operations (design 1135, Curves; plan 11.C) and the cosmetic thread share.</summary>
public static class CurveFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2), as plan 11.C's diagnostic pass (Task 11) read them on 2027.
    public const string HelixType = "Helix";
    public const string ThroughPointsType = "CurveInFile";
    public const string ProjectedType = "ProjCurve";
    public const string CompositeType = "CompositeCurve";
    public const string SplitLineType = "SplitLine";
    public const string CosmeticThreadType = "CosmeticThread";

    /// <summary>How close a curve's points must be to where they belong, mm (design 1135).</summary>
    public const double PointToleranceMm = 1e-6;
}
