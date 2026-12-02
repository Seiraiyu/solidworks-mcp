using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the weldment operations (design 1135, Weldments; plan 11.F) share: SOLIDWORKS' type names, the tolerances and the checks.</summary>
public static partial class WeldmentFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2) [MEASURED: Task 13 reads them on 2027; Task 14 writes what it read].
    public const string MemberType = "WeldMemberFeat";
    public const string TrimType = "WeldCornerFeat";
    public const string EndCapType = "EndCapFeat";
    public const string GussetType = "GussetFeat";

    /// <summary>A cut-list item's folder (11.A's body.list reads them by this name).</summary>
    public const string CutListType = "CutListFolder";

    /// <summary>How close an end must lie to its boundary, or a corner to a member's box, mm.</summary>
    public const double PositionMm = 1e-6;

    /// <summary>A cap's or gusset's volume to its prediction, relative (design 1135).</summary>
    public const double VolumeTolerance = 1e-6;
}
