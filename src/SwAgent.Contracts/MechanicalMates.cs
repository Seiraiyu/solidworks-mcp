using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

internal static class MechanicalText
{
    public const string Document = "The assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.";
    public const string Name = "A name for the mate; SOLIDWORKS names it when absent.";
    public const string Rollback = " Otherwise the mate is deleted and every component the solve moved is put back. The user's selection is put back after the change. References are opaque: pass one back exactly as it was given, and never build or change one.";
    /// <summary>Why a kind SOLIDWORKS 2027 SP0 makes by no selection is refused (12.B's diagnostic passes).</summary>
    public const string NotMade = " On SOLIDWORKS 2027 SP0 the add-in makes no such mate, and this operation refuses with operation_failed before anything is selected: ";

    public const string Drive = " Driven through the mate solver, not by dragging (on SOLIDWORKS 2027 IDragOperator ignores mates): the driving component is turned 10 degrees and then 5 back by a temporary angle mate solved by rebuilding, the other's motion measured at each step to 0.01 degrees and 0.001 mm, and then the temporary mate is deleted and both are put back. drive says how, or why it was not driven (a driver its other mates hold, or no standard plane containing its axis), in which case the mate is checked statically.";
}

[Operation("mate.gear", typeof(AdvancedMateResult))]
[Description("Adds a gear mate: two components turning together, a turning ratio_b / ratio_a times as b turns once (teeth or pitch diameters). Entities are named as mate.add names them; each is a cylindrical face, a circular edge or an axis, of a component that is not fixed (mate each concentric to a fixed shaft first). Checked: it exists without an error and nothing is newly over defined; its ratio (read as SOLIDWORKS holds it, ratio_b / ratio_a) and reverse read back. Not driven on SOLIDWORKS 2027 SP0: IDragOperator ignores mates (#60), and the solve drive's second step does not couple a gear mated to its shaft (#70), so it is checked statically and drive says so." + MechanicalText.Rollback)]
public sealed class MateGearRequest
{
    [Description(MechanicalText.Document)]
    public string? Document { get; set; }

    [Required]
    [Description("The two gears' entities: a (the one driven by the check) then b.")]
    public List<MateEntity> Entities { get; set; } = new List<MateEntity>();

    [Required]
    [Description("a's teeth or pitch diameter, more than 0.")]
    public double RatioA { get; set; }

    [Required]
    [Description("b's teeth or pitch diameter, more than 0.")]
    public double RatioB { get; set; }

    [Description("Turn b the other way. Default false.")]
    public bool? Reverse { get; set; }

    [Description(MechanicalText.Name)]
    public string? Name { get; set; }
}

[Operation("mate.rack_pinion", typeof(AdvancedMateResult))]
[Description("Adds a rack and pinion mate: the rack slides as the pinion turns. rack is a straight edge (or an axis) along the rack; pinion a cylindrical face, a circular edge or an axis; neither component fixed. Give exactly one of pinion_diameter_mm and distance_per_turn_mm. Checked: it exists without an error and nothing is newly over defined; its value and reverse read back." + MechanicalText.Drive + " Each step, the rack's slide along its edge must be the pinion's turn / 360 times pi x pinion_diameter_mm (or distance_per_turn_mm)." + MechanicalText.NotMade + "SOLIDWORKS refused AddMate5 for every selection tried (#69)." + MechanicalText.Rollback)]
public sealed class MateRackPinionRequest
{
    [Description(MechanicalText.Document)]
    public string? Document { get; set; }

    [Required]
    [Description("A straight edge or axis of the rack, along its travel.")]
    public MateEntity Rack { get; set; } = new MateEntity();

    [Required]
    [Description("A cylindrical face, circular edge or axis of the pinion.")]
    public MateEntity Pinion { get; set; } = new MateEntity();

    [Description("The pinion's pitch diameter, mm, more than 0; or distance_per_turn_mm.")]
    public double? PinionDiameterMm { get; set; }

    [Description("The rack's travel per turn of the pinion, mm, more than 0; or pinion_diameter_mm.")]
    public double? DistancePerTurnMm { get; set; }

    [Description("Slide the rack the other way. Default false.")]
    public bool? Reverse { get; set; }

    [Description(MechanicalText.Name)]
    public string? Name { get; set; }
}

[Operation("mate.screw", typeof(AdvancedMateResult))]
[Description("Adds a screw mate: two cylindrical faces or axes made concentric, one advancing distance_per_turn_mm along the axis per turn relative to the other (one of the two may be fixed, as a bolt). Checked: concentric, measured as mate.add measures it to 0.001 mm and 0.01 degrees; it exists without an error and nothing is newly over defined; distance_per_turn_mm and reverse read back." + MechanicalText.Drive + " The component that is not fixed is driven; each step, the relative slide must be the relative turn / 360 x distance_per_turn_mm." + MechanicalText.Rollback)]
public sealed class MateScrewRequest
{
    [Description(MechanicalText.Document)]
    public string? Document { get; set; }

    [Required]
    [Description("The two cylindrical faces or axes: the screw's and the nut's.")]
    public List<MateEntity> Entities { get; set; } = new List<MateEntity>();

    [Required]
    [Description("The advance per turn, mm, more than 0.")]
    public double DistancePerTurnMm { get; set; }

    [Description("Advance the other way. Default false.")]
    public bool? Reverse { get; set; }

    [Description(MechanicalText.Name)]
    public string? Name { get; set; }
}

[Operation("mate.cam", typeof(AdvancedMateResult))]
[Description("Adds a cam mate: a follower kept on a cam. cam_faces are the tangent faces of the cam's closed profile (or one of them; SOLIDWORKS takes the chain); follower a vertex, face or cylinder. Checked: it exists without an error and nothing is newly over defined; the follower touches the cam (0 mm to 0.001 mm) after the solve." + MechanicalText.Drive + " The cam is turned about its first cylindrical face's axis, and the follower must still touch it at each step (where it moves to depends on the profile and is not predicted)." + MechanicalText.NotMade + "SOLIDWORKS crashed making a cam mate, twice (#67)." + MechanicalText.Rollback)]
public sealed class MateCamRequest
{
    [Description(MechanicalText.Document)]
    public string? Document { get; set; }

    [Required]
    [Description("The cam's profile faces, at least one.")]
    public List<MateEntity> CamFaces { get; set; } = new List<MateEntity>();

    [Required]
    [Description("The follower: a vertex, a face or a cylinder of another component.")]
    public MateEntity Follower { get; set; } = new MateEntity();

    [Description(MechanicalText.Name)]
    public string? Name { get; set; }
}

[Operation("mate.hinge", typeof(AdvancedMateResult))]
[Description("Adds a hinge mate: a concentric pair and a coincident pair as one mate, optionally limited in angle (min_deg and max_deg, 0 to 180, with angle: two planar faces or planes whose angle is limited). Checked: both conditions measured as mate.add measures them, to 0.001 mm and 0.01 degrees; the limits read back. A hinge couples no motion, so it is not driven." + MechanicalText.NotMade + "SOLIDWORKS refused AddMate5 for every selection tried (#68)." + MechanicalText.Rollback)]
public sealed class MateHingeRequest
{
    [Description(MechanicalText.Document)]
    public string? Document { get; set; }

    [Required]
    [Description("The concentric pair: two cylindrical faces or axes.")]
    public List<MateEntity> Concentric { get; set; } = new List<MateEntity>();

    [Required]
    [Description("The coincident pair: two planar faces or planes.")]
    public List<MateEntity> Coincident { get; set; } = new List<MateEntity>();

    [Description("With min_deg and max_deg: the two planar faces or planes whose angle is limited.")]
    public List<MateEntity>? Angle { get; set; }

    [Description("The lower angle limit, degrees; with max_deg and angle.")]
    public double? MinDeg { get; set; }

    [Description("The upper angle limit, degrees; with min_deg and angle.")]
    public double? MaxDeg { get; set; }

    [Description(MechanicalText.Name)]
    public string? Name { get; set; }
}

[Operation("mate.slot", typeof(AdvancedMateResult))]
[Description("Adds a slot mate: other (an axis, a cylinder or another slot's face) held in a slot. slot is one face of the slot (an end's cylindrical face or a side wall). option is free (the default), centred or distance (distance_mm from the slot's end); percent is refused with operation_failed before anything is made, because SOLIDWORKS 2027 SP0 holds a slot's percentage at 0 whatever is set (#72). Checked: it exists without an error and nothing is newly over defined; other's axis square to the slot (parallel to an end's axis, or at 90 degrees to a wall's normal) to 0.01 degrees; the option and its value read back. Where along the slot other sits is not measured from one face. A slot couples no motion, so it is not driven." + MechanicalText.Rollback)]
public sealed class MateSlotRequest
{
    [Description(MechanicalText.Document)]
    public string? Document { get; set; }

    [Required]
    [Description("A face of the slot.")]
    public MateEntity Slot { get; set; } = new MateEntity();

    [Required]
    [Description("The axis, cylinder or slot face held in it, of another component.")]
    public MateEntity Other { get; set; } = new MateEntity();

    [Description("free (default), centred or distance; percent is refused on SOLIDWORKS 2027 SP0 (#72).")]
    public WidthOption? Option { get; set; }

    [Description("With option distance: mm from the slot's end, 0 or more.")]
    public double? DistanceMm { get; set; }

    [Description("With option percent, which SOLIDWORKS 2027 SP0 does not hold (#72): 0 to 100.")]
    public double? Percent { get; set; }

    [Description(MechanicalText.Name)]
    public string? Name { get; set; }
}
