using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>One step of a solve drive: the angle asked of the driving mate, how far the driver turned, and every watched component's transform before and after.</summary>
public sealed class DriveStep
{
    public DriveStep(double targetDeg, double driverTurnDeg, IReadOnlyDictionary<string, Transform> before, IReadOnlyDictionary<string, Transform> after)
    {
        TargetDeg = targetDeg;
        DriverTurnDeg = driverTurnDeg;
        Before = before;
        After = after;
    }

    public double TargetDeg { get; }

    public double DriverTurnDeg { get; }

    public IReadOnlyDictionary<string, Transform> Before { get; }

    public IReadOnlyDictionary<string, Transform> After { get; }

    /// <summary>How far a component turned about <paramref name="axis"/> in this step, degrees; 0 for one not watched (the assembly's own side).</summary>
    public double TurnDeg(string? component, Vector3 axis) =>
        component != null && Before.ContainsKey(component) ? MateDrive.TurnDeg(Before[component], After[component], axis) : 0;

    /// <summary>How far a component's origin moved along <paramref name="direction"/> in this step, mm; 0 for one not watched.</summary>
    public double SlideMm(string? component, Vector3 direction) =>
        component != null && Before.ContainsKey(component) ? MateDrive.SlideMm(Before[component], After[component], direction) : 0;
}

/// <summary>What a solve drive did: driven or not (and why), its steps, and what the caller measured at each.</summary>
public sealed class DriveOutcome
{
    public bool Driven { get; set; }

    public string Note { get; set; } = "";

    public List<DriveStep> Steps { get; } = new List<DriveStep>();

    public List<MateMeasurement> AtSteps { get; } = new List<MateMeasurement>();
}

/// <summary>
/// The mechanical mates' drive (plan 12.B, in place of design 1142's IDragOperator drive). On SOLIDWORKS 2027,
/// IDragOperator moves a component without respecting its mates (#60), but the mate solver does respect them. So the
/// driver is turned by a temporary angle mate between one of its standard planes and one of the assembly's, both
/// containing the turn axis, solved by rebuilding: first StepDeg past the current angle, then BackDeg back, each step
/// measured from the components' transforms. Afterwards the temporary mate is deleted and every watched component put
/// back where the solve left it, read back to 0.001 mm and 1e-6 (Placement). A driver that is fixed, has no such
/// plane, gets no angle mate, or does not turn on the first step, is not driven, and the note says why. A driver that
/// turns on the first step but is held on the second is driven by the first alone: that step is kept and measured,
/// so a wrong coupling it shows still fails, and the note says why the second step was not measured.
/// </summary>
public static class SolveDrive
{
    public const double StepDeg = 10;
    public const double BackDeg = 5;
    static readonly string[] Standard = { "front", "top", "right" };

    /// <summary>The operations' plane resolver: front, top or right of a component (name@component) or of the assembly; null when it does not resolve.</summary>
    public static Func<string, string?, ResolvedSide?> Planes(ReferenceService references, ISwDocument doc, ISwAssembly asm) => (plane, component) =>
    {
        try
        {
            return MateEntities.ResolveAt(references, doc, asm, new MateEntity { Entity = component == null ? plane : $"{plane}@{component}" }, "/drive");
        }
        catch (SwAgentException)
        {
            return null;
        }
    };

    public static DriveOutcome Run(ISwAssembly asm, string driver, Vector3 axis, IReadOnlyList<string> watched,
        Func<string, string?, ResolvedSide?> plane, Func<int, IEnumerable<MateMeasurement>>? atStep = null)
    {
        var outcome = new DriveOutcome();
        var names = new[] { driver }.Concat(watched).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var parts = names.ToDictionary(n => n,
            n => asm.ComponentByName(n) ?? throw new SwAgentException(ErrorCode.ReferenceUnresolved, $"{n} is not a component of the assembly"),
            StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Transform> Where() => names.ToDictionary(n => n, n => asm.Read(parts[n]).Transform, StringComparer.OrdinalIgnoreCase);

        if (asm.Read(parts[driver]).Fixed)
        {
            outcome.Note = $"{driver} is fixed, so it cannot be turned";
            return outcome;
        }
        var own = Pick(Standard.Select(p => plane(p, driver)), axis);
        var still = Pick(Standard.Select(p => plane(p, null)), axis);
        if (own == null || still == null)
        {
            outcome.Note = $"no front, top or right plane of {(own == null ? driver : "the assembly")} contains the turn axis ({Say(axis)})";
            return outcome;
        }

        var start = Where();
        double phi = AngleDeg(own.Info.Normal!, still.Info.Normal!);
        bool up = phi + StepDeg <= 180;
        double first = up ? phi + StepDeg : phi - StepDeg;
        double second = up ? first - BackDeg : first + BackDeg;
        object? temp = null;
        string? held = null;

        string? Steps()
        {
            temp = asm.AddMate(new MateSpec { Type = MateType.Angle, Entities = new[] { own.Entity, still.Entity }, AngleDeg = first }, out string? error);
            if (temp == null || error != null) return $"SOLIDWORKS {(temp == null ? "made no" : "reported " + error + " for the")} angle mate to turn {driver}";
            asm.Rebuild();
            var before = start;
            for (int i = 0; i < 2; i++)
            {
                double target = i == 0 ? first : second;
                if (i == 1)
                {
                    if (!asm.EditMate(temp, new MateSpec { Type = MateType.Angle, AngleDeg = target }))
                    {
                        held = $"the second step was not taken (SOLIDWORKS refused to set the driving angle mate to {target.ToString("0.###", CultureInfo.InvariantCulture)} degrees)";
                        break;
                    }
                    asm.Rebuild();
                }
                var after = Where();
                var step = new DriveStep(target, MateDrive.TurnDeg(before[driver], after[driver], axis), before, after);
                if (Math.Abs(step.DriverTurnDeg) < 1)
                {
                    string reason = $"{driver} turned {step.DriverTurnDeg.ToString("0.###", CultureInfo.InvariantCulture)} degrees when the angle mate asked {(i == 0 ? StepDeg : BackDeg)}: its other mates hold it";
                    if (i == 0) return reason;
                    held = $"the second step was held ({reason})";
                    break;
                }
                outcome.Steps.Add(step);
                if (atStep != null) outcome.AtSteps.AddRange(atStep(i));
                before = after;
            }
            return null;
        }

        string? why;
        try
        {
            why = Steps();
        }
        finally
        {
            if (temp != null) asm.DeleteMates(new[] { temp });
            foreach (var n in names) asm.SetTransform(parts[n], start[n]);
            asm.Rebuild();
        }
        var off = names.Where(n => Placement.Moved(start[n], asm.Read(parts[n]).Transform)).ToList();
        if (off.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the drive could not put {string.Join(", ", off)} back where the solve left {(off.Count == 1 ? "it" : "them")}",
                new JsonObject { ["check"] = "drive_put_back", ["components"] = off.Select(o => (object?)o).ToList() });
        }
        if (why != null)
        {
            outcome.Steps.Clear();
            outcome.AtSteps.Clear();
            outcome.Note = why;
            return outcome;
        }
        outcome.Driven = true;
        outcome.Note = $"driven: {driver} turned {string.Join(" then ", outcome.Steps.Select(st => st.DriverTurnDeg.ToString("0.###", CultureInfo.InvariantCulture)))} "
            + $"degrees about ({Say(axis)}) by a temporary angle mate "
            + $"between its {own.Info.Name ?? "plane"} and the assembly's {still.Info.Name ?? "plane"}, solved by rebuilding "
            + "(IDragOperator ignores mates on SOLIDWORKS 2027, #60), then put back"
            + (held == null ? "" : $"; {held}, so the first step alone is measured");
        return outcome;
    }

    static ResolvedSide? Pick(IEnumerable<ResolvedSide?> planes, Vector3 axis) =>
        planes.FirstOrDefault(p => p?.Info.Normal is Vector3 n && Math.Abs(MateDrive.Dot(MateDrive.Unit(n), MateDrive.Unit(axis))) <= 1e-6);

    static double AngleDeg(Vector3 a, Vector3 b)
    {
        double c = MateDrive.Dot(MateDrive.Unit(a), MateDrive.Unit(b));
        return Math.Acos(Math.Max(-1, Math.Min(1, c))) * 180 / Math.PI;
    }

    static string Say(Vector3 v) => string.Join(", ", new[] { v.X, v.Y, v.Z }.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture)));
}

/// <summary>
/// Which mechanical kinds are driven (plan 12.B). Every kind that couples motion is driven until the diagnostic pass
/// (Task 9) finds that SolveDrive does not move it; its entry then holds why, and the kind is checked statically.
/// </summary>
public static class MechanicalDrive
{
    static readonly Dictionary<MateKind, string?> State = new Dictionary<MateKind, string?>
    {
        [MateKind.Gear] = "the 12.B diagnostic pass found the drive's second step not coupling a gear mated to its shaft (gear40 turned 0 when gear20 turned 5; SOLIDWORKS 2027 SP0, #70), so it is checked statically: values read back",
        [MateKind.RackPinion] = null,
        [MateKind.Screw] = null,
        [MateKind.Cam] = null,
    };

    public static bool Enabled(MateKind kind) => State.TryGetValue(kind, out var off) && off == null;

    /// <summary>Why a kind is not driven.</summary>
    public static string Off(MateKind kind) =>
        State.TryGetValue(kind, out var off) && off != null ? off : $"a {WireNames.ForEnum(kind)} mate couples no motion to drive";
}
