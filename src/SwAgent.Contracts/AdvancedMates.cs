using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("mate.symmetric", typeof(AdvancedMateResult))]
[Description("Adds a symmetric mate: two entities of components held symmetric about a plane. Entities are named as mate.add names them (a reference issued in the assembly, name@component, the assembly's own planes, or a part reference with its component); both are the same kind: two points or vertices, two planes or planar faces, two straight edges or axes, two cylinders, or two spheres. plane is a plane or planar face. Checked by measuring after the solve, to 0.001 mm and 0.01 degrees: points reflect into each other through the plane; planes and faces lie at equal and opposite distances with mirrored normals; axes reflect into each other. Otherwise the mate is deleted and every component the solve moved is put back. The user's selection is put back after the change. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class MateSymmetricRequest
{
    [Description("The assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The two entities held symmetric, each from a component (or one of them the assembly's own).")]
    public List<MateEntity> Entities { get; set; } = new List<MateEntity>();

    [Required]
    [Description("The plane of symmetry: a plane or planar face, of the assembly or a component.")]
    public MateEntity Plane { get; set; } = new MateEntity();

    [Description("A name for the mate; SOLIDWORKS names it (Symmetric1) when absent.")]
    public string? Name { get; set; }
}

[Operation("mate.profile_center", typeof(AdvancedMateResult))]
[Description("Adds a profile-centre mate: two circular or rectangular profiles (planar faces, or circular edges) centred on each other, offset_mm apart along their normal. Checked by measuring after the solve, to 0.001 mm: their centres coincide in the shared plane and their planes are offset_mm apart; with lock_rotation the lock reads back. Otherwise the mate is deleted and every component the solve moved is put back. The user's selection is put back after the change. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class MateProfileCenterRequest
{
    [Description("The assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The two profiles: planar faces or circular edges, each from a component.")]
    public List<MateEntity> Entities { get; set; } = new List<MateEntity>();

    [Description("How far apart the two profiles' planes are held, mm, 0 or more. Default 0 (touching).")]
    public double? OffsetMm { get; set; }

    [Description("Put the offset on the other side. Default false.")]
    public bool? Flip { get; set; }

    [Description("Lock the rotation of rectangular profiles to each other. Default false.")]
    public bool? LockRotation { get; set; }

    [Description("A name for the mate; SOLIDWORKS names it (ProfileCenter1) when absent.")]
    public string? Name { get; set; }
}

[Description("The advanced mate added.")]
public sealed class AdvancedMateResult : IAssemblyChangeResult
{
    [Required]
    [Description("The new mate, with its kind, values and every entity.")]
    public MateInfo Mate { get; set; } = new MateInfo();

    [Required]
    [Description("Each condition the mate imposes, as measured after the solve.")]
    public List<MateMeasurement> Measured { get; set; } = new List<MateMeasurement>();

    [Description("For a mechanical mate, how its coupling was checked: 'driven: …' with the steps (their measurements are in measured), or 'not driven: …' and why, when it was checked statically. Absent for the advanced mates.")]
    public string? Drive { get; set; }

    [Required]
    [Description("What changed in the assembly; moved lists the components the solve moved.")]
    public AssemblyChange Change { get; set; } = new AssemblyChange();
}
