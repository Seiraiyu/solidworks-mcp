using System;

namespace SwAgent.AddIn.Core;

/// <summary>
/// What surface edits must measure (design 1135, Surfaces; plan 11.E), mm, mm² and mm³. No SOLIDWORKS: the operations
/// read the surfaces' areas (their faces' GetArea, 11.D's fix) and the faces' geometry through ISwDocument.
/// </summary>
public static class SurfaceEdits
{
    /// <summary>
    /// The volume a surface of <paramref name="areaMm2"/> thickened by <paramref name="thicknessMm"/> fills, as a range:
    /// exactly area × thickness for planes (<paramref name="minRadiusMm"/> null); for planes and cylinders, Steiner's
    /// formula for a cylinder of radius r thickened to one side, area × thickness × (1 ± thickness / (2r)), bounds it with
    /// the smallest radius (both sides give area × thickness exactly, inside the range).
    /// </summary>
    public static (double Low, double High) Thickened(double areaMm2, double thicknessMm, double? minRadiusMm)
    {
        double v = areaMm2 * thicknessMm;
        if (minRadiusMm == null) return (v, v);
        double slack = v * thicknessMm / (2 * minRadiusMm.Value);
        return (v - slack, v + slack);
    }

    /// <summary><paramref name="measured"/> lies in [<paramref name="low"/>, <paramref name="high"/>], each end widened by <paramref name="relative"/> × max(1, |end|).</summary>
    public static bool Within(double measured, double low, double high, double relative) =>
        measured >= low - relative * Math.Max(1, Math.Abs(low)) && measured <= high + relative * Math.Max(1, Math.Abs(high));
}
