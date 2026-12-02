using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("A surface extrude's second direction: the other way from the sketch plane, with its own end.")]
public sealed class SurfaceExtrudeDirection
{
    [Description("blind (depth_mm; the default), up_to_vertex or up_to_surface (both name up_to).")]
    public ExtrudeEnd? End { get; set; }

    [Description("How far, mm, for blind; more than 0. Not given for the other ends.")]
    public double? DepthMm { get; set; }

    [Description("For up_to_vertex, a vertex or point; for up_to_surface, a face or plane: its reference or name.")]
    public string? UpTo { get; set; }
}

[Operation("surface.extrude", typeof(FeatureResult))]
[Description("Extrudes a sketch's profile, open or closed, into a surface along the sketch's normal, optionally the other way too, and with both ends capped for a closed profile. A surface has area, not volume: the part's solid bodies are left as they are. Lengths in mm. Checked: the feature exists as a surface extrude, rebuilds without error, made a new surface body with faces, and left the solid bodies and their volume unchanged; blind (one way, mid_plane, or blind both ways), its area is the profile's length × the depth, plus both caps when capped (measured for a profile of lines and circles), to 1e-6 relative; one way and uncapped, the profile lies on its open edges, to 1e-6 mm; capped, it has no open edges. Otherwise the feature is deleted and the part is as it was (rolled back); the sketch stays. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceExtrudeRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The 2D sketch to extrude: its name (Sketch3) or reference. Everything drawn in it (construction geometry aside) is the profile, open or closed.")]
    public string Sketch { get; set; } = "";

    [Description("blind (depth_mm along the normal; the default), mid_plane (depth_mm in total, half each side), up_to_vertex or up_to_surface (both name up_to). A surface extrude has no through_all or up_to_next.")]
    public ExtrudeEnd? End { get; set; }

    [Description("How far, mm, for blind and mid_plane; more than 0. Not given for the other ends.")]
    public double? DepthMm { get; set; }

    [Description("For up_to_vertex, a vertex or point; for up_to_surface, a face or plane: its reference or name.")]
    public string? UpTo { get; set; }

    [Description("Extrude the other way, against the sketch's normal. Not with mid_plane. Default false.")]
    public bool? Reverse { get; set; }

    [Description("Extrude the other way from the sketch plane as well, with its own end. Not with mid_plane.")]
    public SurfaceExtrudeDirection? Direction2 { get; set; }

    [Description("Close both ends of a closed profile with flat caps, making a closed surface body. Default false. Refused for an open profile.")]
    public bool? CapEnds { get; set; }
}

[Operation("surface.revolve", typeof(FeatureResult))]
[Description("Revolves a sketch's profile, open or closed, about an axis into a surface. Angles in degrees. The axis is a line or centerline in the sketch (which is not revolved itself), a reference axis or a straight edge. Checked: the feature exists as a surface revolve, rebuilds without error, made a new surface body with faces, and left the solid bodies and their volume unchanged; when the profile is lines, arcs and circles all on one side of the axis, its area is Pappus' (the angle × each piece's length × its centroid's distance from the axis), to 1e-6 relative; less than a full turn, the profile lies on its open edges, to 1e-6 mm. Otherwise the feature is deleted and the part is as it was (rolled back); the sketch stays. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceRevolveRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The 2D sketch to revolve: its name or reference. Everything drawn in it (construction geometry and the axis aside) is the profile, open or closed, on one side of the axis.")]
    public string Sketch { get; set; } = "";

    [Required]
    [Description("The axis: the reference of a line or centerline in the sketch (sketch.create gave it), or a reference axis's name or reference, or a straight edge's reference.")]
    public string Axis { get; set; } = "";

    [Description("How far it turns, degrees: more than 0 and at most 360. Default 360.")]
    public double? AngleDeg { get; set; }

    [Description("Turn the other way. Default false.")]
    public bool? Reverse { get; set; }
}

[Operation("surface.sweep", typeof(FeatureResult))]
[Description("Sweeps a sketch's profile, open or closed, along a path into a surface, optionally following guide curves. The profile keeps its angle to the path as it goes. Checked: the feature exists as a surface sweep, rebuilds without error, made a new surface body with faces, and left the solid bodies and their volume unchanged; unless the path is closed, the profile lies on its open edges, to 1e-6 mm; along one straight sketch line parallel to the profile's normal, without guides, its area is the profile's length × the line's, to 1e-6 relative. Otherwise the feature is deleted and the part is as it was (rolled back); the sketches stay. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceSweepRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The 2D sketch to sweep: its name (Sketch2) or reference. Everything drawn in it is the profile, open or closed.")]
    public string Profile { get; set; } = "";

    [Required]
    [Description("What the profile follows: a sketch, 2D or 3D (sketch.create_3d), by name or reference, whose segments run end to end; a curve (curve.helix, curve.through_points, curve.projected, curve.composite) by name or reference; or an edge's reference exactly as a result gave it. It meets the profile's plane where the profile is.")]
    public string Path { get; set; } = "";

    [Description("Guide curves the profile follows as it sweeps: sketches, 2D or 3D, or curves (curve.*), by name or reference, each touching the profile.")]
    public List<string>? Guides { get; set; }
}

[Operation("surface.loft", typeof(FeatureResult))]
[Description("Lofts a surface through two or more sketch profiles, open or closed, in order, optionally following guide curves. Checked: the feature exists as a surface loft, rebuilds without error, made a new surface body with faces, left the solid bodies and their volume unchanged, and the first and last profiles lie on its open edges, to 1e-6 mm. Otherwise the feature is deleted and the part is as it was (rolled back); the sketches stay. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfaceLoftRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The profiles, in the order the loft passes through them: at least two 2D sketches, by name or reference, each on its own plane, open or closed (all alike).")]
    public List<string> Profiles { get; set; } = new List<string>();

    [Description("Guide curves the loft follows between its profiles: sketches, 2D or 3D, or curves (curve.*), by name or reference, each touching every profile.")]
    public List<string>? Guides { get; set; }
}

[Operation("surface.planar", typeof(FeatureResult))]
[Description("Makes a planar surface, a flat bounded face, from a 2D sketch's closed profile (sketch) or from model edges that close one loop in a plane (edges): one of them. Checked: the feature exists as a planar surface, rebuilds without error, made a new surface body whose faces are all planes, left the solid bodies and their volume unchanged; its area is the region the loop bounds (a sketch of lines and circles; edges that are lines end to end, or one circle), to 1e-6 relative; and the loop lies on its open edges, to 1e-6 mm. Otherwise the feature is deleted and the part is as it was (rolled back); the sketch stays. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SurfacePlanarRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("A 2D sketch whose closed profile bounds the surface: its name or reference. Give this or edges.")]
    public string? Sketch { get; set; }

    [Description("Model edges that close one loop in a plane: their references (model.find kind edge). Give this or sketch.")]
    public List<string>? Edges { get; set; }
}
