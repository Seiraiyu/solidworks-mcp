using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>What the mechanical mates check of a request, and of the values SOLIDWORKS holds.</summary>
public static class MechanicalRequests
{
    public static void Positive(string field, double value, double max = 100_000)
    {
        if (!(value > 0 && value <= max))
            throw MateRequests.Invalid(field, $"{field.TrimStart('/')} must be more than 0 and at most {max.ToString(CultureInfo.InvariantCulture)}, not {value.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>verification_failed when a value SOLIDWORKS holds is not the one asked, within <paramref name="tolerance"/>.</summary>
    public static void Value(MateFacts facts, string check, double asked, double? held, double tolerance)
    {
        if (held is double got && Math.Abs(got - asked) <= tolerance) return;
        throw new SwAgentException(ErrorCode.VerificationFailed,
            $"{facts.Name}'s {check} reads {(held == null ? "nothing" : held.Value.ToString("0.######", CultureInfo.InvariantCulture))}, not {asked.ToString("0.######", CultureInfo.InvariantCulture)}",
            new JsonObject { ["check"] = check, ["expected"] = asked, ["measured"] = held });
    }

    public static void Flag(MateFacts facts, string check, bool asked, bool? held)
    {
        if ((held ?? false) == asked) return;
        throw new SwAgentException(ErrorCode.VerificationFailed,
            $"{facts.Name}'s {check} reads {(held == null ? "nothing" : held.Value ? "true" : "false")}, not {(asked ? "true" : "false")}",
            new JsonObject { ["check"] = check, ["expected"] = asked, ["measured"] = held });
    }
}

/// <summary>
/// A mechanical mate (design 1142, Mechanical mates; plan 12.B): made as every advanced mate is, its values read back,
/// and, where MechanicalDrive allows, its coupling driven by SolveDrive and measured at each step. Otherwise it is
/// checked statically, and drive says why.
/// </summary>
public abstract class MechanicalMateOperation<TRequest> : AdvancedMateOperation<TRequest>
    where TRequest : class
{
    protected MechanicalMateOperation(AddInServices services)
        : base(services)
    {
    }

    /// <summary>Resolves the drive's standard planes (document, assembly, plane, component or null for the assembly's); tests replace it.</summary>
    public Func<ISwDocument, ISwAssembly, string, string?, ResolvedSide?>? Planes { get; set; }

    /// <summary>invalid_argument naming the field when a side's component is fixed.</summary>
    protected void RefuseFixed(ISwAssembly asm, PlacedSide side, string why)
    {
        if (side.Side.Info.Component is string name && asm.ComponentByName(name) is object c && asm.Read(c).Fixed)
            throw MateRequests.Invalid(side.Field, $"{name} is fixed: {why}");
    }

    protected bool IsFixed(ISwAssembly asm, PlacedSide side) =>
        side.Side.Info.Component is string name && asm.ComponentByName(name) is object c && asm.Read(c).Fixed;

    /// <summary>A side as it is now, after the solve.</summary>
    protected (object Entity, EntityInfo Info) Now(ISwDocument doc, PlacedSide side) => MateChecks.Again(Services.References, doc, side.Side, side.Field + "/entity");

    protected static string Step(string condition, int i) => i == 0 ? condition : condition + "_back";

    protected static MateMeasurement Mm(string condition, double expected, double measured) =>
        new MateMeasurement { Condition = condition, Expected = expected, Measured = measured, Tolerance = MateGeometry.DistanceToleranceMm };

    /// <summary>
    /// Drives <paramref name="driver"/>'s component about <paramref name="axis"/>, watching <paramref name="watched"/>, and
    /// adds what <paramref name="perStep"/> measures of each step (and <paramref name="atStep"/> while it stands there) to
    /// <paramref name="measured"/>. Returns drive's text.
    /// </summary>
    protected string Driven(ISwDocument doc, ISwAssembly asm, PlacedSide driver, Vector3 axis, IEnumerable<string?> watched,
        Func<DriveStep, int, IEnumerable<MateMeasurement>> perStep, List<MateMeasurement> measured, Func<int, IEnumerable<MateMeasurement>>? atStep = null)
    {
        if (!MechanicalDrive.Enabled(Kind)) return "not driven: " + MechanicalDrive.Off(Kind);
        string name = driver.Side.Info.Component ?? throw MateRequests.Invalid(driver.Field, "the driving side must belong to a component, not the assembly");
        Func<string, string?, ResolvedSide?> planes = Planes != null ? (p, c) => Planes(doc, asm, p, c) : SolveDrive.Planes(Services.References, doc, asm);
        var outcome = SolveDrive.Run(asm, name, axis, watched.Where(w => w != null).Select(w => w!).ToList(), planes, atStep);
        if (!outcome.Driven) return "not driven: " + outcome.Note + "; checked statically";
        for (int i = 0; i < outcome.Steps.Count; i++) measured.AddRange(perStep(outcome.Steps[i], i));
        measured.AddRange(outcome.AtSteps);
        return outcome.Note;
    }
}
