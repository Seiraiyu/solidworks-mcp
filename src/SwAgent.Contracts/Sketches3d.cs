using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("A line in a 3D sketch, from start to end in the part's own space.")]
public sealed class Sketch3dLine
{
    [Required]
    [Description("Your own short name for it, unique in the request: a letter, then letters, digits or _. Relations and dimensions name it, with .start or .end for its ends.")]
    public string Id { get; set; } = "";

    [Required]
    [Description("Where it starts, mm in the part.")]
    public Point3 Start { get; set; } = new Point3();

    [Required]
    [Description("Where it ends, mm in the part.")]
    public Point3 End { get; set; } = new Point3();

    [Description("A construction line (it shapes the sketch but makes no geometry). Default false.")]
    public bool? Construction { get; set; }
}

[Description("A centerline in a 3D sketch: a construction line, mm in the part.")]
public sealed class Sketch3dCenterLine
{
    [Required]
    [Description("Your own short name for it, unique in the request; .start and .end name its ends.")]
    public string Id { get; set; } = "";

    [Required]
    [Description("Where it starts, mm in the part.")]
    public Point3 Start { get; set; } = new Point3();

    [Required]
    [Description("Where it ends, mm in the part.")]
    public Point3 End { get; set; } = new Point3();
}

[Description("A spline in a 3D sketch through points, in order.")]
public sealed class Sketch3dSpline
{
    [Required]
    [Description("Your own short name for it, unique in the request.")]
    public string Id { get; set; } = "";

    [Required]
    [Description("The points it passes through, mm in the part: at least 2, no two in a row the same.")]
    public List<Point3> Points { get; set; } = new List<Point3>();
}

[Description("A point in a 3D sketch.")]
public sealed class Sketch3dPoint
{
    [Required]
    [Description("Your own short name for it, unique in the request.")]
    public string Id { get; set; } = "";

    [Required]
    [Description("Where it is, mm in the part.")]
    public Point3 At { get; set; } = new Point3();
}

[Description("The part's edges, faces' outer loops and other sketches' entities brought into this sketch as they are (SOLIDWORKS' Convert Entities), kept on them by on-edge relations. In a 2D sketch they are projected onto its plane.")]
public sealed class SketchConvert
{
    [Required]
    [Description("Your own short name for it, unique in the request. Relations and dimensions name what it made: the id alone when it made one segment, or id.1, id.2 … in SOLIDWORKS' order, which is the order of its references in the result.")]
    public string Id { get; set; } = "";

    [Required]
    [Description("What to convert, by reference exactly as a result gave it: the part's edges, faces (their outer loop), or another sketch's entities.")]
    public List<string> Entities { get; set; } = new List<string>();
}

[Description("Entities offset by a distance in a 2D sketch (SOLIDWORKS' Offset Entities): chained by default, no end caps, nothing made construction, no dimension added.")]
public sealed class SketchOffset
{
    [Required]
    [Description("Your own short name for it, unique in the request. Relations and dimensions name what it made: the id alone when it made one segment, or id.1, id.2 … in SOLIDWORKS' order, which is the order of its references in the result.")]
    public string Id { get; set; } = "";

    [Required]
    [Description("What to offset: references to the part's edges, faces (their outer loop) or sketch entities, exactly as a result gave them, or ids drawn earlier in this request (a rectangle's id offsets its four sides).")]
    public List<string> Entities { get; set; } = new List<string>();

    [Description("How far, mm; more than 0.")]
    public double DistanceMm { get; set; }

    [Description("Offset to the other side than SOLIDWORKS' own (the README says which side that is for a closed chain). Default false.")]
    public bool? Reverse { get; set; }

    [Description("Offset to both sides. Default false.")]
    public bool? BothDirections { get; set; }

    [Description("Offset the whole chain each entity is in. Default true.")]
    public bool? Chain { get; set; }
}

[Operation("sketch.create_3d", typeof(SketchCreateResult))]
[Description("Draws a whole 3D sketch in one call: lines, centerlines, splines and points anywhere in the part's own space (mm), the part's edges and faces' loops or other sketches' entities converted into it, then its relations, then its named driving dimensions; then closes it and checks it. Relations: coincident, tangent, parallel, perpendicular, equal, midpoint, collinear, fix, along_x, along_y and along_z (a line, or two points, along the part's axis), and on_plane (an entity, then a plane or planar face by reference). Dimensions: a line's length, the distance between two points, the angle between two lines. A 3D sketch can be the path or a guide of feature.sweep and a guide of feature.loft. Checked: it holds what was asked, every point is where it was asked to 1e-6 mm, every dimension reads back at its value, it is not over defined, and each convert's segments are as long as what it converted; otherwise nothing is left of it (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class SketchCreate3dRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("The sketch's name; SOLIDWORKS names it (3DSketch1, 3DSketch2 …) when absent. It must not already be a feature's name.")]
    public string? Name { get; set; }

    [Description("Lines.")]
    public List<Sketch3dLine>? Lines { get; set; }

    [Description("Centerlines (construction).")]
    public List<Sketch3dCenterLine>? CenterLines { get; set; }

    [Description("Splines.")]
    public List<Sketch3dSpline>? Splines { get; set; }

    [Description("Sketch points.")]
    public List<Sketch3dPoint>? Points { get; set; }

    [Description("The part's edges, faces' loops or other sketches' entities converted into the sketch, after everything is drawn.")]
    public List<SketchConvert>? Converts { get; set; }

    [Description("Relations, added after everything is drawn and converted.")]
    public List<SketchRelationItem>? Relations { get; set; }

    [Description("Driving dimensions, added after the relations.")]
    public List<SketchDimensionItem>? Dimensions { get; set; }

    /// <summary>The request as the sketch check reads it: its shapes are a 3D sketch's (lines3 …).</summary>
    public SketchGeometry Geometry() => new SketchGeometry
    {
        Lines3 = Lines,
        CenterLines3 = CenterLines,
        Splines3 = Splines,
        Points3 = Points,
        Converts = Converts,
        Relations = Relations,
        Dimensions = Dimensions,
    };
}
