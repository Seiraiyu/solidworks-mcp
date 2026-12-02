using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

/// <summary>A body's kind: SOLIDWORKS' solid and sheet bodies (swBodyType_e).</summary>
public enum BodyKind
{
    Solid,
    Surface,
}

/// <summary>What body.combine does with its bodies (swBodyOperationType_e).</summary>
public enum BodyBoolean
{
    Add,
    Subtract,
    Common,
}

/// <summary>An axis of the part.</summary>
public enum BodyAxis
{
    X,
    Y,
    Z,
}

[Description("A body of a part, as the Solid Bodies or Surface Bodies folder lists it. Lengths in mm, areas in mm², volumes in mm³, all in the part's coordinates.")]
public sealed class BodyInfo
{
    [Required]
    [Description("Its name, as its folder shows it, for example Boss-Extrude1. SOLIDWORKS names a body after the feature that last changed it, so a name can change when the body does; its reference does not.")]
    public string Name { get; set; } = "";

    [Description("Its reference (r1.body.…). References are opaque: pass one back exactly as it was given, and never build or change one.")]
    public string? Reference { get; set; }

    [Description("solid or surface.")]
    public BodyKind Kind { get; set; }

    [Description("How many faces it has.")]
    public int Faces { get; set; }

    [Description("Its volume, mm³; absent for a surface body.")]
    public double? VolumeMm3 { get; set; }

    [Description("Its area, mm².")]
    public double AreaMm2 { get; set; }

    [Required]
    [Description("Its centre: of its volume for a solid, of its area for a surface, mm.")]
    public Point3 Centroid { get; set; } = new Point3();

    [Description("Its exact box (from its extreme points), mm.")]
    public Box3? Box { get; set; }

    [Description("True when it is hidden.")]
    public bool Hidden { get; set; }

    [Description("The cut-list item it is in, when the part has a cut list.")]
    public string? CutListItem { get; set; }
}

[Operation("body.list", typeof(BodyListResult), ReadOnly = true)]
[Description("Lists a part's bodies, solid then surface, in their folders' order, hidden ones included: each with its name, reference, kind, faces, volume, area, centre, exact box, whether it is hidden and its cut-list item. Body names and references are what body.combine, body.split, body.move_copy, body.delete, model.find (body) and a feature's bodies (its scope) take. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class BodyListRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("Only solid or only surface bodies. Both when absent.")]
    public BodyKind? Kind { get; set; }
}

[Description("A part's bodies.")]
public sealed class BodyListResult
{
    [Required]
    [Description("The part.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("Its bodies, solid then surface.")]
    public List<BodyInfo> Bodies { get; set; } = new List<BodyInfo>();
}

[Description("A body change: the feature that made it and the bodies it left.")]
public sealed class BodyChangeResult : IModelChangeResult
{
    [Required]
    [Description("The evidence: what was made, and the part after it.")]
    public ModelChange Change { get; set; } = new ModelChange();

    [Required]
    [Description("The feature SOLIDWORKS made (Combine1, Split1, Body-Move/Copy1, Body-Delete/Keep1); feature.delete takes it back.")]
    public EntityInfo Feature { get; set; } = new EntityInfo();

    [Required]
    [Description("The bodies the change left: what a combine or split made, the bodies moved or copied (copies included), or the bodies remaining after a delete.")]
    public List<BodyInfo> Bodies { get; set; } = new List<BodyInfo>();

    [Required]
    [Description("What was checked, in words.")]
    public List<string> Checks { get; set; } = new List<string>();
}

[Operation("body.combine", typeof(BodyChangeResult))]
[Description("Combines solid bodies of a part into one feature: add merges bodies into one, subtract takes bodies from main, common keeps only what every body shares. The bodies must touch (add) or overlap (subtract, common). Checked: the bodies not named keep their volumes; the result's volume is what SOLIDWORKS' modeller gives for the same boolean on temporary copies of the bodies (within 1e-6 relative) and as many bodies as it gives; and at least, add lies between the largest body and the sum, subtract below main, common below the smallest. Otherwise the feature is deleted (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class BodyCombineRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("add, subtract or common.")]
    public BodyBoolean Operation { get; set; }

    [Description("For subtract only: the solid body the others are taken from (name or reference).")]
    public string? Main { get; set; }

    [Required]
    [Description("The solid bodies (names or references): at least two for add and common; for subtract, the bodies taken from main, at least one.")]
    public List<string> Bodies { get; set; } = new List<string>();
}

[Operation("body.split", typeof(BodyChangeResult))]
[Description("Splits a part's solid bodies with tools: planes, planar faces, sketches or surface bodies. Every body the tools cross is split, and every piece is kept. Checked: there are more bodies than before; the pieces' volumes add up to the volume of the bodies split (within 1e-6 relative); and with bodies, every other body keeps its volume. Otherwise the split is deleted (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class BodySplitRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("What splits: planes (front, top, right, a plane's name or reference), planar faces, sketches, or surface bodies, by name or reference.")]
    public List<string> Tools { get; set; } = new List<string>();

    [Description("The solid bodies the split may change (names or references). A split that changes any other body is rolled back. Every body when absent.")]
    public List<string>? Bodies { get; set; }
}

[Description("A rotation about one of the part's axes, through a point.")]
public sealed class BodyRotation
{
    [Description("The axis it turns about, parallel to the part's x, y or z axis.")]
    public BodyAxis Axis { get; set; }

    [Description("A point the axis passes through, mm. The origin when absent.")]
    public Point3? Point { get; set; }

    [Description("How far it turns, degrees, right-handed about the axis: more than -360 and less than 360, not 0.")]
    public double AngleDeg { get; set; }
}

[Operation("body.move_copy", typeof(BodyChangeResult))]
[Description("Moves bodies of a part, solid or surface, or copies them (copy), by a translation or a rotation about one of the part's axes, one per call. Checked: each body moved (or copied) keeps its volume (or area), its centre is where the transform puts it (within 1e-4 mm), a translation moves its box by as much, a copy adds exactly one body per body copied and leaves the originals where they were. Otherwise the feature is deleted (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class BodyMoveCopyRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The bodies to move or copy (names or references).")]
    public List<string> Bodies { get; set; } = new List<string>();

    [Description("Copy the bodies instead of moving them. Default false.")]
    public bool? Copy { get; set; }

    [Description("Move by this much, mm. Give this or rotate, not both.")]
    public Vector3? TranslateMm { get; set; }

    [Description("Turn about an axis. Give this or translate_mm, not both.")]
    public BodyRotation? Rotate { get; set; }
}

[Operation("body.delete", typeof(BodyChangeResult))]
[Description("Deletes bodies of a part, solid or surface, or with keep deletes every other body: a Delete/Keep Body feature, which feature.delete takes back. Checked: the bodies remaining are exactly those expected, each with its volume (or area) and centre. Otherwise the feature is deleted (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class BodyDeleteRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The bodies to delete, or with keep the bodies to keep (names or references).")]
    public List<string> Bodies { get; set; } = new List<string>();

    [Description("Keep the bodies named and delete every other body. Default false.")]
    public bool? Keep { get; set; }
}
