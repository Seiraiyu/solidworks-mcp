using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("diag.mirror_components", typeof(DiagMirrorResult), Internal = true)]
[Description("Live testing only (plan 12.C's diagnostic pass): asks MirrorComponents3 once, with the one recipe given, to mirror the components about the plane as copies or opposite-hand parts. It reports what SOLIDWORKS returned and made, each seed's and each new component's file, transform, volume and centre of mass, and the files on disk. Then it deletes what was made, and the files it wrote. Recipe -1 is the object-array probe, refused unless every selection recipe failed for the kind (Q1564); a recipe that crashed SOLIDWORKS is refused. Leaves the assembly as it found it. Refused unless diagnostics are on.")]
public sealed class DiagMirrorRequest
{
    [Description("The assembly: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The components to mirror, by reference or name.")]
    public List<string> Components { get; set; } = new List<string>();

    [Required]
    [Description("The plane or planar face to mirror about, as component.mirror takes it.")]
    public string Plane { get; set; } = "";

    [Description("Copies or opposite-hand parts.")]
    public ComponentMirrorKind Kind { get; set; }

    [Required]
    [Description("The one recipe to ask with: 0 to 3 (the add-in's selections, in order), or -1 for the object-array probe.")]
    public int Recipe { get; set; }

    [Description("Opposite hand: the folder for the new files; the first seed's folder when absent.")]
    public string? Folder { get; set; }

    [Description("Opposite hand: the suffix for the new files' names; -mirror when absent.")]
    public string? Suffix { get; set; }
}

[Description("What one MirrorComponents3 call made.")]
public sealed class DiagMirrorResult
{
    [Required]
    [Description("The recipe asked.")]
    public string Recipe { get; set; } = "";

    [Description("True when SOLIDWORKS made a mirror feature of the kind asked.")]
    public bool Made { get; set; }

    [Required]
    [Description("What the add-in tried and what SOLIDWORKS returned.")]
    public string Tried { get; set; } = "";

    [Description("The mirror feature's name, when one was made.")]
    public string? Feature { get; set; }

    [Description("Where its seeds were read from.")]
    public string? SeedsFrom { get; set; }

    [Description("The mirror feature's definition read raw.")]
    public string? Raw { get; set; }

    [Description("The mirror feature's rebuild error, when it has one.")]
    public string? Error { get; set; }

    [Description("Top-level components before the call.")]
    public int ComponentsBefore { get; set; }

    [Description("Top-level components after the call.")]
    public int ComponentsAfter { get; set; }

    [Required]
    [Description("The seeds as they were.")]
    public List<DiagMirrorPart> Seeds { get; set; } = new List<DiagMirrorPart>();

    [Required]
    [Description("The components the mirror made.")]
    public List<DiagMirrorPart> Copies { get; set; } = new List<DiagMirrorPart>();

    [Required]
    [Description("Each file an opposite-hand mirror named or made, on disk or not.")]
    public List<DiagFile> Files { get; set; } = new List<DiagFile>();

    [Required]
    [Description("What was undone.")]
    public string Undone { get; set; } = "";
}

[Description("A seed or a mirrored component, as read.")]
public sealed class DiagMirrorPart
{
    [Required]
    [Description("The component.")]
    public string Name { get; set; } = "";

    [Description("Its file.")]
    public string? Path { get; set; }

    [Description("Its configuration.")]
    public string? Configuration { get; set; }

    [Required]
    [Description("Its placement, mm.")]
    public Transform Transform { get; set; } = new Transform();

    [Description("Its centre of mass in the assembly, mm.")]
    public Point3? CentreOfMass { get; set; }

    [Description("Its volume, mm³.")]
    public double? VolumeMm3 { get; set; }

    [Description("Why its mass could not be read.")]
    public string? MassRefused { get; set; }

    [Description("A copy: which of the four rigid mirror placements it has, or absent when none.")]
    public string? Orientation { get; set; }

    [Description("A copy: how far its origin is from that placement's; an opposite-hand part: how far its centre of mass is from the seed's reflected one. mm.")]
    public double? OffsetMm { get; set; }
}

[Description("A file a mirror named or made.")]
public sealed class DiagFile
{
    [Required]
    [Description("Its path.")]
    public string Path { get; set; } = "";

    [Description("True when it was on disk after the call.")]
    public bool Exists { get; set; }

    [Description("Its size then, bytes.")]
    public long? Bytes { get; set; }

    [Description("True when SOLIDWORKS had it open then.")]
    public bool Open { get; set; }
}

[Operation("diag.replace_component", typeof(DiagReplaceResult), Internal = true)]
[Description("Live testing only (plan 12.C's diagnostic pass): asks ReplaceComponents2 once, with the one recipe given, to replace one component's file. It reports the component before and after (name, file, configuration, origin, and each mate's error), and whether the same component object survived. Then it replaces the file back. Refused unless diagnostics are on.")]
public sealed class DiagReplaceRequest
{
    [Description("The assembly: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The component to replace, by reference or name.")]
    public string Component { get; set; } = "";

    [Required]
    [Description("The replacement part or assembly file.")]
    public string Path { get; set; } = "";

    [Description("The replacement's configuration; its active one when absent.")]
    public string? Configuration { get; set; }

    [Required]
    [Description("The one recipe to ask with: 0 (components mark 0) or 1 (components mark 1).")]
    public int Recipe { get; set; }
}

[Description("What one ReplaceComponents2 call did.")]
public sealed class DiagReplaceResult
{
    [Required]
    [Description("What the add-in tried and what SOLIDWORKS returned.")]
    public string Tried { get; set; } = "";

    [Description("True when SOLIDWORKS reported it replaced.")]
    public bool Replaced { get; set; }

    [Required]
    [Description("The replacement's configurations, as read.")]
    public List<string> Configurations { get; set; } = new List<string>();

    [Description("True when reading them loaded the file.")]
    public bool Loaded { get; set; }

    [Required]
    [Description("The component before.")]
    public DiagReplacedState Before { get; set; } = new DiagReplacedState();

    [Description("The component after, when it was found.")]
    public DiagReplacedState? After { get; set; }

    [Description("True when the component object from before still answered after.")]
    public bool? SameObject { get; set; }

    [Required]
    [Description("How putting it back went.")]
    public string PutBack { get; set; } = "";
}

[Description("A component and its mates, as read.")]
public sealed class DiagReplacedState
{
    [Required]
    [Description("Its name.")]
    public string Name { get; set; } = "";

    [Description("Its file.")]
    public string? Path { get; set; }

    [Description("Its configuration.")]
    public string? Configuration { get; set; }

    [Required]
    [Description("Its origin, mm.")]
    public Point3 Origin { get; set; } = new Point3();

    [Description("Top-level components then.")]
    public int Components { get; set; }

    [Required]
    [Description("Each mate that uses it: name: its error, or ok, or gone.")]
    public List<string> Mates { get; set; } = new List<string>();
}
