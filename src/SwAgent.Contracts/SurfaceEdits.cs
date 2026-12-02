using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

/// <summary>Which way a thicken grows from its surface.</summary>
public enum ThickenSide
{
    One,
    Other,
    Both,
}

/// <summary>How a filled surface meets the faces along its boundary.</summary>
public enum FillContinuity
{
    Contact,
    Tangent,
    Curvature,
}

[Operation("surface.offset", typeof(FeatureResult))]
[Description("Offsets faces, of solid or surface bodies, into a new surface body at a distance along their normals, or copies them (distance_mm 0). Lengths in mm. Checked: the feature exists as an offset surface, rebuilds without error, made a new surface body with faces, and left the solid bodies and their volume unchanged; every point along its open edges lies distance_mm from the faces it offset, to 1e-6 mm; one planar face offset, or faces copied, keep their area, to 1e-6 relative. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceOffsetRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The faces to offset: their references (model.find kind face), of solid or surface bodies.")]
    public List<string> Faces { get; set; } = new List<string>();

    [Required]
    [Description("How far, mm, along the faces' normals: 0 copies the faces; at most 100000.")]
    public double DistanceMm { get; set; }

    [Description("Offset to the faces' other side, against their normals. Not with distance_mm 0. Default false.")]
    public bool? Reverse { get; set; }
}

[Operation("surface.knit", typeof(FeatureResult))]
[Description("Knits surface bodies that meet edge to edge into one surface body, and with form_solid a set that closes into a solid. Checked: the feature exists as a knit, rebuilds without error, and has faces; without form_solid, the surface bodies not named are left as they were, exactly one other is left, and its area is the named bodies' together, to 1e-6 relative, with the solid bodies and their volume unchanged; with form_solid, none of the named surfaces is left (otherwise verification_failed naming how many open edges stay open and how long they are), it made exactly one new solid whose area is the named bodies' together, to 1e-6 relative, and the part's solid volume grew by exactly that solid's volume. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceKnitRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The surface bodies to knit: their references or names as body.list gives them; at least two, or one with form_solid.")]
    public List<string> Bodies { get; set; } = new List<string>();

    [Description("Make a solid of the knitted surfaces when they close. Default false.")]
    public bool? FormSolid { get; set; }

    [Description("The widest gap between edges the knit may close, mm: more than 0 and at most 1. SOLIDWORKS' own knit tolerance when absent.")]
    public double? GapToleranceMm { get; set; }
}

[Operation("surface.trim", typeof(FeatureResult))]
[Description("Trims surface bodies with a tool (a plane, a sketch, a face, or a surface body), keeping the pieces that hold the keep points: a standard trim. Lengths in mm, in the part. Checked: the feature exists as a trim, rebuilds without error, and has faces; the surfaces' total area fell; each keep point lies on a surface left, to 1e-6 mm; the solid bodies and their volume are unchanged. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceTrimRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The surface bodies to trim: their references or names as body.list gives them.")]
    public List<string> Bodies { get; set; } = new List<string>();

    [Required]
    [Description("What cuts them: a plane's or sketch's name or reference, a face's reference, or a surface body's name or reference (not one of bodies).")]
    public string Tool { get; set; } = "";

    [Required]
    [Description("A point on each piece to keep, mm in the part: each within 1e-6 mm of a face of bodies (model.find and model.measure give points on faces).")]
    public List<Point3> Keep { get; set; } = new List<Point3>();
}

[Operation("surface.fill", typeof(FeatureResult))]
[Description("Fills the hole a closed loop of edges bounds with a new surface patch, meeting the faces along the loop with contact, tangent or curvature continuity, and optionally merged (knitted) into the surfaces around it. Checked: the feature exists as a filled surface, rebuilds without error, has faces, and left the solid bodies and their volume unchanged; unmerged, it made a new surface body, the edges lie on its open edges, to 1e-6 mm, and its open edges are no longer than the edges, to 1e-6 relative; merged, the surfaces' open edges are shorter by exactly the edges' length, to 1e-6 relative. Its area is reported. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceFillRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The edges of one closed loop around the hole: their references (model.find kind edge), usually a surface's open edges.")]
    public List<string> Edges { get; set; } = new List<string>();

    [Description("contact (the default), tangent or curvature: how the patch meets the faces along every edge; tangent and curvature need each edge to bound a face.")]
    public FillContinuity? Continuity { get; set; }

    [Description("Knit the patch into the surfaces around it. Default false.")]
    public bool? Merge { get; set; }
}

[Operation("surface.thicken", typeof(FeatureResult))]
[Description("Thickens a surface body into solid, to one side, the other or both; or, for a closed surface, fills the volume it encloses. The solid is new, or merged into a solid it touches. Lengths in mm. Checked: the feature exists as a thicken, rebuilds without error, and has faces; the part's solid volume grew: by the surface's area × the thickness (twice that for both sides) for a surface of planes, to 1e-6 relative; within area × thickness × (1 ± thickness / (2 × its smallest radius)) for planes and cylinders; otherwise by a volume that is reported; enclosed, a new solid has the surface's area, to 1e-6 relative. The solid it adds must not overlap the part's solids. Otherwise the feature is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceThickenRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The surface body to thicken: its reference or its name as body.list gives it.")]
    public string Body { get; set; } = "";

    [Description("How thick, mm, on each side it grows to: more than 0. Required unless form_solid_from_enclosed.")]
    public double? ThicknessMm { get; set; }

    [Description("one (the default), other or both (thickness_mm to each side): which side of the surface the solid grows on.")]
    public ThickenSide? Side { get; set; }

    [Description("Fill the volume a closed surface body (no open edges) encloses instead of thickening it; then no thickness_mm or side. Default false.")]
    public bool? FormSolidFromEnclosed { get; set; }
}
