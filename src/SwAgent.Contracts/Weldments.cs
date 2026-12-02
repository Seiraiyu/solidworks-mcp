using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

/// <summary>How structural members meet where their segments meet (SOLIDWORKS' corner treatment).</summary>
public enum CornerTreatment
{
    EndMiter,
    EndButt1,
    EndButt2,
}

/// <summary>How weldment.trim_extend ends members at their boundary.</summary>
public enum MemberTrim
{
    EndTrim,
    EndMiter,
    EndButt1,
    EndButt2,
}

/// <summary>One of a profile's own axes, as SOLIDWORKS mirrors and aligns profiles about them.</summary>
public enum ProfileAxis
{
    Horizontal,
    Vertical,
}

/// <summary>A gusset's profile shape.</summary>
public enum GussetShape
{
    Triangular,
    Polygonal,
}

/// <summary>Where a gusset sits along the edge its two faces share.</summary>
public enum GussetLocation
{
    Start,
    Middle,
    End,
}

[Description("A weldment profile size as the profile folders hold it.")]
public sealed class WeldmentProfileSize
{
    [Required]
    [Description("Its size, as SOLIDWORKS names it (40 x 40 x 4): the library feature's configuration, or the file's name for a type kept as one file per size.")]
    public string Size { get; set; } = "";

    [Description("The profile's area, mm², from SOLIDWORKS' weldment_profiles_data.json; absent when the data file does not list the size.")]
    public double? AreaMm2 { get; set; }

    [Description("The profile's width, mm (its box, from the data file).")]
    public double? WidthMm { get; set; }

    [Description("The profile's height, mm (its box, from the data file).")]
    public double? HeightMm { get; set; }
}

[Description("A profile type of a standard: its library file and, when a standard was asked, its sizes.")]
public sealed class WeldmentProfileType
{
    [Required]
    [Description("The standard, as its folder is named (iso, ansi inch).")]
    public string Standard { get; set; } = "";

    [Required]
    [Description("The type, as its library file is named (square tube).")]
    public string Type { get; set; } = "";

    [Required]
    [Description("Its library feature file (.sldlfp), or the folder holding one file per size.")]
    public string Path { get; set; } = "";

    [Description("Its sizes, in the data file's order (else the library's); listed only when the request names a standard.")]
    public List<WeldmentProfileSize>? Sizes { get; set; }
}

[Operation("weldment.profiles", typeof(WeldmentProfilesResult), ReadOnly = true)]
[Description("Lists the weldment profiles SOLIDWORKS offers: the standards and types in the user's weldment profile folders (Options > File Locations > Weldment Profiles), and with standard (and type) each type's sizes with the profile's area, width and height from SOLIDWORKS' weldment_profiles_data.json. A folder the preference names that does not exist is listed in missing; when none of them exists, the running version's own folder (C:\\ProgramData\\SOLIDWORKS\\SOLIDWORKS <year>\\weldment profiles) is read and named in fallback. The preference is never changed. A standard or type the folders do not hold is refused with the nearest names.")]
public sealed class WeldmentProfilesRequest
{
    [Description("A standard (iso, ansi inch, din …), any case: list its types with their sizes.")]
    public string? Standard { get; set; }

    [Description("A type of that standard (square tube, any case): list only its sizes. Needs standard.")]
    public string? Type { get; set; }
}

[Description("The weldment profiles SOLIDWORKS offers.")]
public sealed class WeldmentProfilesResult
{
    [Required]
    [Description("The profile folders read, in order: the preference's that exist, or the fallback.")]
    public List<string> Folders { get; set; } = new List<string>();

    [Required]
    [Description("The preference's folders that do not exist.")]
    public List<string> Missing { get; set; } = new List<string>();

    [Description("The running version's own profile folder, read because none of the preference's exists; absent otherwise.")]
    public string? Fallback { get; set; }

    [Required]
    [Description("Every standard the folders hold.")]
    public List<string> Standards { get; set; } = new List<string>();

    [Required]
    [Description("The types: of every standard (without sizes), or of the standard asked (with sizes), or the one type asked.")]
    public List<WeldmentProfileType> Types { get; set; } = new List<WeldmentProfileType>();
}

[Description("One run of segments a structural member follows.")]
public sealed class StructuralMemberGroup
{
    [Required]
    [Description("The segments: references (sketch.create, sketch.create_3d, sketch.read) to straight lines of 2D or 3D sketches, at least one, each in one group only. SOLIDWORKS needs a group's segments to be parallel or to join end to end.")]
    public List<string> Segments { get; set; } = new List<string>();
}

[Description("Which way a profile's own axis is turned: towards a line, edge or axis.")]
public sealed class ProfileAlignment
{
    [Required]
    [Description("A straight sketch segment, linear edge or reference axis, by reference or name.")]
    public string To { get; set; } = "";

    [Description("The profile's axis aligned with it: horizontal (the default) or vertical.")]
    public ProfileAxis? Axis { get; set; }
}

[Description("A body a weldment change made or changed.")]
public sealed class WeldmentBody
{
    [Required]
    [Description("Its name, as body.list gives it.")]
    public string Name { get; set; } = "";

    [Required]
    [Description("Its reference (r1.body.…).")]
    public string Reference { get; set; } = "";

    [Description("Its volume, mm³.")]
    public double VolumeMm3 { get; set; }

    [Description("A member's length, mm: its straight edges along its segment, shortest to longest (one number when they are the same); else the length its volume gives. Absent for caps and gussets.")]
    public string? Length { get; set; }

    [Description("The segment a member follows (its reference).")]
    public string? Segment { get; set; }

    [Description("The cut-list item it is in, when the part has a cut list.")]
    public string? CutListItem { get; set; }
}

[Description("What a weldment change made: the feature, the bodies it made or changed, and the checks.")]
public sealed class WeldmentResult : IModelChangeResult
{
    [Required]
    [Description("The evidence: what was made, and the part's rebuild status, bodies and volume before and after.")]
    public ModelChange Change { get; set; } = new ModelChange();

    [Required]
    [Description("The feature: its name (Structural Member1, End cap1), reference and kind.")]
    public EntityInfo Feature { get; set; } = new EntityInfo();

    [Required]
    [Description("The bodies it made (members, caps, a gusset) or changed (members trimmed), in SOLIDWORKS' order.")]
    public List<WeldmentBody> Bodies { get; set; } = new List<WeldmentBody>();

    [Required]
    [Description("The exact checks made beyond the common ones, each as a sentence with what was expected and measured.")]
    public List<string> Checks { get; set; } = new List<string>();
}

[Operation("weldment.structural_member", typeof(WeldmentResult))]
[Description("Makes structural members of one profile from SOLIDWORKS' weldment profile library (weldment.profiles lists them) along straight segments of 2D or 3D sketches, one group per run of segments, and makes the part a weldment when it is not. Lengths in mm, angles in degrees. corner trims or extends members where segments meet: end_miter, end_butt1 or end_butt2, with gap_mm between them; without it they overlap. Checked: the feature exists as a structural member and reads back with the profile, size, rotation and gap asked; one new solid body per segment, each the profile's area × its length: between area × its shortest and area × its longest straight edge along its segment, to 1e-4 relative (exact where those are the same), or for a round profile area × its segment's length as the corner treatment changes it; each free end of a segment in its member's box and each shared corner in the box of one of the two members there, to 1e-6 mm; every member in a cut-list item; the part's other bodies unchanged. Otherwise the feature (and the Weldment feature it added) is deleted and the part is as it was (rolled back). A standard, type or size the profile folders do not hold is refused with the nearest names. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class WeldmentStructuralMemberRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The profile's standard, as weldment.profiles names it (iso), any case.")]
    public string Standard { get; set; } = "";

    [Required]
    [Description("The profile's type (square tube), any case.")]
    public string Type { get; set; } = "";

    [Required]
    [Description("The profile's size (40 x 40 x 4), any case.")]
    public string Size { get; set; } = "";

    [Required]
    [Description("The groups of segments, at least one.")]
    public List<StructuralMemberGroup> Groups { get; set; } = new List<StructuralMemberGroup>();

    [Description("end_miter, end_butt1 or end_butt2: where two segments meet, the members are mitred, or one runs through and the other stops (butt1 and butt2 swap which). None when absent: the members overlap.")]
    public CornerTreatment? Corner { get; set; }

    [Description("The gap between members at a treated corner, mm: at least 0, with corner only. Default 0.")]
    public double? GapMm { get; set; }

    [Description("The profile turned about its segment, degrees: more than -360 and less than 360. Default 0.")]
    public double? RotationDeg { get; set; }

    [Description("Mirror the profile about its horizontal or vertical axis. Not mirrored when absent.")]
    public ProfileAxis? MirrorProfile { get; set; }

    [Description("Align one of the profile's axes with a line, edge or axis. SOLIDWORKS' default orientation when absent.")]
    public ProfileAlignment? Alignment { get; set; }
}

[Operation("weldment.trim_extend", typeof(WeldmentResult))]
[Description("Trims or extends structural members to a boundary: faces, reference planes or other members. type end_trim (the default) ends the members at the boundary; end_miter, end_butt1 and end_butt2 treat the corner the members make with boundary members. Lengths in mm. Checked: the feature exists as a trim/extend and reads back with the type asked; the part has as many solid bodies as before; each member changed, and an edge of each lies on the boundary (gap_mm from it with a gap), to 1e-6 mm; with end_trim every other body keeps its volume and centre. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class WeldmentTrimExtendRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The members to trim or extend: solid bodies, by reference or by name as body.list gives them.")]
    public List<string> Members { get; set; } = new List<string>();

    [Required]
    [Description("What they end at: faces (references), reference planes (names or references) or other members (bodies, by reference or name), not one of members.")]
    public List<string> Boundary { get; set; } = new List<string>();

    [Description("end_trim (the default), end_miter, end_butt1 or end_butt2.")]
    public MemberTrim? Type { get; set; }

    [Description("A weld gap left at the boundary, mm: at least 0. Default 0.")]
    public double? GapMm { get; set; }
}

[Operation("weldment.end_cap", typeof(WeldmentResult))]
[Description("Closes the open ends of structural members with end caps: one cap body on each planar end face, thickness_mm thick, its outline the face's outer edges, inset by inset_mm, its corners chamfered by chamfer_mm. Lengths in mm. Checked: the feature exists as an end cap and reads back with the thickness, inset and chamfer asked; one new solid body per face, each the outline's area × the thickness, to 1e-6 relative (with an inset, the outline offset inward by it, where that is predictable; with a chamfer, less than unchamfered, and reported); the part's other bodies unchanged. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class WeldmentEndCapRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The members' planar end faces (model.find kind face), each once.")]
    public List<string> Faces { get; set; } = new List<string>();

    [Required]
    [Description("The cap's thickness, mm: more than 0.")]
    public double ThicknessMm { get; set; }

    [Description("How far the cap's outline lies inside the face's outer edges, mm: at least 0. Default 0.")]
    public double? InsetMm { get; set; }

    [Description("Chamfer the cap's corners by this much, mm: more than 0. Not chamfered when absent.")]
    public double? ChamferMm { get; set; }
}

[Description("A gusset's profile, along its two faces from the edge they share.")]
public sealed class GussetProfile
{
    [Description("triangular (the default) or polygonal (its tip cut square).")]
    public GussetShape? Shape { get; set; }

    [Required]
    [Description("Its leg along the first face, mm: more than 0.")]
    public double D1Mm { get; set; }

    [Required]
    [Description("Its leg along the second face, mm: more than 0.")]
    public double D2Mm { get; set; }

    [Description("Polygonal only: the height of its square-cut tip at the end of d1, measured along the second face, mm: more than 0 and less than d2_mm.")]
    public double? D3Mm { get; set; }

    [Description("A chamfer on its inner corner (for a weld), mm along each face: more than 0 and less than both legs. None when absent.")]
    public double? ChamferMm { get; set; }
}

[Operation("weldment.gusset", typeof(WeldmentResult))]
[Description("Adds a gusset plate between two planar faces of structural members that meet at an edge: its profile along the two faces, thickness_mm thick, centred on its profile, at the start, middle or end of the shared edge. Lengths in mm. Checked: the feature exists as a gusset and reads back with the legs, height and thickness asked; one new solid body, of the profile's area × the thickness, to 1e-6 relative: d1 × d2 × sin α / 2 for a triangle with the faces at α, d1 × (d2 + d3) / 2 for a polygon with the faces square (otherwise reported), less c² × sin α / 2 for a chamfer c; the part's other bodies unchanged. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class WeldmentGussetRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The two planar faces (model.find kind face) the gusset joins, first the one d1 runs along.")]
    public List<string> Faces { get; set; } = new List<string>();

    [Required]
    [Description("The gusset's profile.")]
    public GussetProfile Profile { get; set; } = new GussetProfile();

    [Required]
    [Description("The plate's thickness, mm: more than 0.")]
    public double ThicknessMm { get; set; }

    [Description("start, middle (the default) or end of the faces' shared edge.")]
    public GussetLocation? Location { get; set; }
}

[Description("One item of a part's cut list.")]
public sealed class CutListItemInfo
{
    [Required]
    [Description("Its folder's name (Cut-List-Item1), as property.* takes it in cut_list_item.")]
    public string Name { get; set; } = "";

    [Required]
    [Description("Its reference, which property.* also takes.")]
    public string Reference { get; set; } = "";

    [Description("How many bodies it holds.")]
    public int Quantity { get; set; }

    [Required]
    [Description("The names of its bodies, as body.list gives them.")]
    public List<string> Bodies { get; set; } = new List<string>();

    [Required]
    [Description("Its properties, as property.list reads them.")]
    public List<CustomProperty> Properties { get; set; } = new List<CustomProperty>();
}

[Operation("weldment.cut_list", typeof(WeldmentCutListResult), ReadOnly = true)]
[Description("Reads a part's cut list (a weldment's or a sheet-metal part's): each item's name, reference, quantity, bodies and properties (as property.list reads them; write them with property.set and cut_list_item). Updates SOLIDWORKS' cut list first unless update is false; that changes no geometry. A part with no cut list has no items.")]
public sealed class WeldmentCutListRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("Update the cut list before reading it. Default true.")]
    public bool? Update { get; set; }
}

[Description("A part's cut list.")]
public sealed class WeldmentCutListResult
{
    [Required]
    [Description("The part.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("Its items, in the Solid Bodies folder's order; empty when it has no cut list.")]
    public List<CutListItemInfo> Items { get; set; } = new List<CutListItemInfo>();
}
