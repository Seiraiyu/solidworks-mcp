using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("diag.mechanical_mate", typeof(DiagMechanicalMateResult), Internal = true)]
[Description("Live testing only (plan 12.B's diagnostic pass): tries every selection the add-in knows for a mechanical mate's AddMate5 call, one at a time, on the entities given. Each mate made is read back (its values and SOLIDWORKS' raw definition values), then deleted with the components put back. Then, when drive_component and drive_axis are given, makes the mate again with the first selection that worked, turns drive_component through a temporary angle mate solved by rebuilding, reports how every component of the groups moved, and undoes it all. Leaves the assembly as it found it. Refused unless diagnostics are on.")]
public sealed class DiagMechanicalMateRequest
{
    [Description("The assembly: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The mechanical kind to make: gear, rack_pinion, screw, cam, hinge or slot.")]
    public MateKind Kind { get; set; }

    [Required]
    [Description("The entities in their groups, in the order the kind's operation selects them (gear {a} {b}; rack_pinion {rack} {pinion}; screw {a} {b}; cam {cam faces} {follower}; hinge {concentric pair} {coincident pair} [{angle pair}]; slot {slot face} {other}), each named as mate.add names entities.")]
    public List<List<MateEntity>> Groups { get; set; } = new List<List<MateEntity>>();

    [Description("A gear's ratio_a (AddMate5's numerator).")]
    public double? RatioA { get; set; }

    [Description("A gear's ratio_b (AddMate5's denominator).")]
    public double? RatioB { get; set; }

    [Description("A rack and pinion's pinion pitch diameter, mm.")]
    public double? PinionDiameterMm { get; set; }

    [Description("A rack and pinion's or a screw's travel per turn, mm.")]
    public double? DistancePerTurnMm { get; set; }

    [Description("Reverse a gear, rack and pinion or screw.")]
    public bool? Reverse { get; set; }

    [Description("A slot mate's option.")]
    public WidthOption? Option { get; set; }

    [Description("A slot mate's distance (option distance), mm.")]
    public double? DistanceMm { get; set; }

    [Description("A slot mate's percent (option percent).")]
    public double? Percent { get; set; }

    [Description("A hinge's lower angle limit, degrees.")]
    public double? MinDeg { get; set; }

    [Description("A hinge's upper angle limit, degrees.")]
    public double? MaxDeg { get; set; }

    [Description("Only this selection (0-based, in the add-in's order for the kind); every one when absent.")]
    public int? Recipe { get; set; }

    [Description("The component to turn after the selections are tried; with drive_axis.")]
    public string? DriveComponent { get; set; }

    [Description("The direction to turn drive_component about, in the assembly's coordinates.")]
    public Vector3? DriveAxis { get; set; }
}

[Description("What each selection made, and how the components moved when one was driven.")]
public sealed class DiagMechanicalMateResult
{
    [Required]
    [Description("Each selection tried, in order.")]
    public List<DiagRecipeOutcome> Recipes { get; set; } = new List<DiagRecipeOutcome>();

    [Description("How the drive went, or why it did not; absent when no drive was asked.")]
    public string? DriveNote { get; set; }

    [Required]
    [Description("Each drive step.")]
    public List<DiagDriveStep> Drive { get; set; } = new List<DiagDriveStep>();
}

[Description("One selection tried.")]
public sealed class DiagRecipeOutcome
{
    [Required]
    [Description("The marks and order, and what SOLIDWORKS said.")]
    public string Recipe { get; set; } = "";

    [Description("True when SOLIDWORKS made a mate.")]
    public bool Made { get; set; }

    [Description("SOLIDWORKS' swAddMateError_e name, when it gave one.")]
    public string? Error { get; set; }

    [Description("The mate as mate.list reads it, when one was made.")]
    public MateInfo? Mate { get; set; }

    [Description("The definition's raw scalar values (SOLIDWORKS' units), when one was made.")]
    public string? Raw { get; set; }

    [Required]
    [Description("The components the solve moved.")]
    public List<string> Moved { get; set; } = new List<string>();
}

[Description("One drive step.")]
public sealed class DiagDriveStep
{
    [Description("The angle asked of the temporary angle mate, degrees.")]
    public double TargetDeg { get; set; }

    [Description("How far the driver turned about drive_axis, degrees.")]
    public double DriverTurnDeg { get; set; }

    [Required]
    [Description("Every watched component's turn about drive_axis and how far its origin moved.")]
    public List<DiagComponentMove> Components { get; set; } = new List<DiagComponentMove>();
}

[Description("How one component moved in a drive step.")]
public sealed class DiagComponentMove
{
    [Required]
    [Description("The component.")]
    public string Name { get; set; } = "";

    [Description("Its turn about drive_axis, degrees, signed by the right-hand rule.")]
    public double TurnDeg { get; set; }

    [Required]
    [Description("How far its origin moved, mm.")]
    public Vector3 Moved { get; set; } = new Vector3();
}
