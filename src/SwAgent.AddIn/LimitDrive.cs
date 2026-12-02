using System;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// The drive check of a limit distance mate (design 1142, Advanced mates): after the solve, the component on the side that
/// can move is dragged past the upper limit by 5 mm along the first side's plane normal, the distance is measured where
/// SOLIDWORKS stopped it (expected: the upper limit), and every component is put back where the solve left it. When no side
/// can move, or SOLIDWORKS does not move the component, nothing is measured and the note says why: the limits were then
/// checked by reading them back only.
/// </summary>
public static class LimitDrive
{
    public const double PastMm = 5;

    public static (MateMeasurement? Measured, string Note) Distance(ISwDocument doc, ISwAssembly asm, ReferenceService references,
        ResolvedSide a, ResolvedSide b, double measuredMm, double maxMm)
    {
        var (side, other) = Mover(asm, b, a) is object ? (b, a) : (a, b);
        var component = Mover(asm, side, other);
        if (component == null) return (null, "neither side's component can move (fixed, or the assembly's own), so the limits were checked by reading them back only");
        // Read both sides again: the infos resolved before the mate was made say where they were before the solve.
        var nowSide = MateChecks.Again(references, doc, side, "/entities").Info;
        var nowOther = MateChecks.Again(references, doc, other, "/entities").Info;
        var normal = nowOther.Normal ?? nowSide.Normal;
        if (normal == null || nowSide.Origin == null || nowOther.Origin == null)
            return (null, "the sides have no plane normal to drive along, so the limits were checked by reading them back only");
        var o1 = nowOther.Origin;
        var o2 = nowSide.Origin;
        double sign = Math.Sign((o2.X - o1.X) * normal.X + (o2.Y - o1.Y) * normal.Y + (o2.Z - o1.Z) * normal.Z);
        if (sign == 0) sign = 1;
        double step = maxMm - measuredMm + PastMm;
        var by = new Vector3(normal.X * sign * step, normal.Y * sign * step, normal.Z * sign * step);
        string name = asm.Identify(component).Name;
        var before = Snapshot.Take(asm);
        var outcome = asm.Drag(component, MateDrive.Translated(asm.Read(component).Transform, by));
        try
        {
            if (!outcome.Moved)
                return (null, $"SOLIDWORKS did not move {name} when driven ({outcome.How}), so the limits were checked by reading them back only");
            double dragged = Separation(doc, references, side, other);
            // The drag can leave the component where it was asked to go and correct it only on the next solve: rebuild,
            // then measure where SOLIDWORKS holds it. Both are reported.
            asm.Rebuild();
            double now = Separation(doc, references, side, other);
            var m = new MateMeasurement { Condition = "driven_distance_mm", Expected = maxMm, Measured = now, Tolerance = MateGeometry.DistanceToleranceMm };
            return (m, $"{name} driven {step:0.###} mm towards {maxMm:0.###} mm + {PastMm} mm; {dragged:0.###} mm after the drag, {now:0.###} mm after the rebuild ({outcome.How}); put back");
        }
        finally
        {
            before.Restore(asm);
            asm.Rebuild();
        }
    }

    static double Separation(ISwDocument doc, ReferenceService references, ResolvedSide side, ResolvedSide other)
    {
        var sa = MateChecks.Again(references, doc, side, "/entities");
        var sb = MateChecks.Again(references, doc, other, "/entities");
        return MateGeometry.Separation(sa.Info, sb.Info, () => doc.ClosestDistance(sa.Entity, sb.Entity, out _, out _));
    }

    /// <summary>The component of <paramref name="side"/> when it can be driven: a component, not fixed, not the other side's.</summary>
    static object? Mover(ISwAssembly asm, ResolvedSide side, ResolvedSide other)
    {
        if (side.Info.Component == null || string.Equals(side.Info.Component, other.Info.Component, StringComparison.OrdinalIgnoreCase)) return null;
        var c = asm.ComponentByName(side.Info.Component);
        return c != null && !asm.Read(c).Fixed ? c : null;
    }
}
