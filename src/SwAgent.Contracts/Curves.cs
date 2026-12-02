using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

/// <summary>How a helix's size is given (SOLIDWORKS' swHelixDefinedBy_e).</summary>
public enum HelixMode
{
    PitchAndRevolutions,
    HeightAndRevolutions,
    HeightAndPitch,
    Spiral,
}

[Operation("curve.helix", typeof(FeatureResult))]
[Description("Makes a helix, or a flat spiral, from a sketch that holds exactly one circle: the curve starts on the circle and winds about its centre, rising along the sketch's normal (a helix) or moving out in its plane (a spiral). A curve is a feature: feature.sweep takes it as a path or guide, feature.loft as a guide. Lengths in mm, angles in degrees. Checked: the feature exists as a helix and rebuilds without error; its ends are where the parameters put them, to 1e-6 mm (its start on the circle at start_angle_deg); a helix without taper is revolutions × √((2πr)² + pitch²) long, to 1e-6 relative; and the part's volume is unchanged. Otherwise the curve is deleted and the part is as it was (rolled back); the sketch stays. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class CurveHelixRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The sketch: its name (Sketch2) or reference. A 2D sketch holding exactly one circle (construction geometry aside), which sets the helix's centre, radius and axis.")]
    public string Sketch { get; set; } = "";

    [Description("pitch_and_revolutions (the default: pitch_mm and revolutions), height_and_revolutions (height_mm and revolutions), height_and_pitch (height_mm and pitch_mm), or spiral (a flat spiral: pitch_mm, how far it moves out per revolution, and revolutions).")]
    public HelixMode? Mode { get; set; }

    [Description("How far it rises per revolution, mm, more than 0; for a spiral, how far it moves out per revolution. For pitch_and_revolutions, height_and_pitch and spiral.")]
    public double? PitchMm { get; set; }

    [Description("How many turns, more than 0 and at most 1000; fractions are allowed. For pitch_and_revolutions, height_and_revolutions and spiral.")]
    public double? Revolutions { get; set; }

    [Description("Its height along the circle's axis, mm, more than 0. For height_and_revolutions and height_and_pitch.")]
    public double? HeightMm { get; set; }

    [Description("Where on the circle it starts, degrees, 0 (the default) to less than 360, measured from the sketch's x axis.")]
    public double? StartAngleDeg { get; set; }

    [Description("Wind clockwise instead of counterclockwise, as SOLIDWORKS' Clockwise option does. Default false.")]
    public bool? Clockwise { get; set; }

    [Description("A taper, degrees, more than 0 and less than 90: the radius changes by the height × tan(taper). A helix only.")]
    public double? TaperDeg { get; set; }

    [Description("The taper widens the helix as it rises, instead of narrowing it (the default). Only with taper_deg.")]
    public bool? TaperOutward { get; set; }

    [Description("Rise the other way, against the sketch's normal. Default false. A helix only.")]
    public bool? Reverse { get; set; }
}

[Operation("curve.through_points", typeof(FeatureResult))]
[Description("Makes a curve through points in the part's space, in order (SOLIDWORKS' Curve Through XYZ Points). A curve is a feature: feature.sweep takes it as a path or guide, feature.loft as a guide. Points in mm. Checked: the feature exists and rebuilds without error, every point lies on the curve to 1e-6 mm, its ends are the first and last points (closed: its ends meet), and the part's volume is unchanged. Otherwise the curve is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class CurveThroughPointsRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The points, mm in the part, in the order the curve passes through them: at least two (three for a closed curve), no two the same.")]
    public List<Point3> Points { get; set; } = new List<Point3>();

    [Description("Close the curve back to the first point. Default false.")]
    public bool? Closed { get; set; }
}

[Operation("curve.projected", typeof(FeatureResult))]
[Description("Projects a sketch onto faces (onto_faces), or onto another sketch (onto_sketch: the curve where the two sketches, each pulled along its own normal, meet). A curve is a feature: feature.sweep takes it as a path or guide, feature.loft as a guide. Checked: the feature exists as a projected curve, rebuilds without error and has length; onto faces, every point sampled along it lies on one of the faces to 1e-6 mm; onto a sketch, every point lies over both sketches seen along each one's normal (to 1e-6 mm for lines, arcs and circles, 0.01 mm for other curves); and the part's volume is unchanged. Otherwise the curve is deleted and the part is as it was (rolled back); the sketches stay. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class CurveProjectedRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The 2D sketch to project: its name or reference.")]
    public string Sketch { get; set; } = "";

    [Description("The faces to project onto: their references (model.find kind face). Give this or onto_sketch.")]
    public List<string>? OntoFaces { get; set; }

    [Description("Another 2D sketch, on a plane not parallel to the first: its name or reference. Give this or onto_faces.")]
    public string? OntoSketch { get; set; }

    [Description("Onto faces: project against the sketch's normal instead of along it. Default false.")]
    public bool? Reverse { get; set; }
}

[Operation("curve.composite", typeof(FeatureResult))]
[Description("Joins edges, sketch segments and curves end to end into one curve (a composite curve). A curve is a feature: feature.sweep takes it as a path or guide, feature.loft as a guide. Checked before anything is made: the entities meet end to end (invalid_argument names the gap otherwise). Afterwards: the feature exists as a composite curve, rebuilds without error, is one connected chain as long as the entities together to 1e-6 mm, and the part's volume is unchanged. Otherwise the curve is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class CurveCompositeRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("What to join, each once: edges' and sketch segments' references (model.find, sketch.read), and curves by name or reference. Their ends must meet.")]
    public List<string> Entities { get; set; } = new List<string>();
}

[Operation("curve.split_line", typeof(FeatureResult))]
[Description("Splits faces along a sketch projected onto them (a projection split line): each face the sketch's shadow crosses becomes two or more. Checked: the feature exists as a split line, rebuilds without error, the part has more faces than before and the same total face area to 1e-6 relative, more of its edges lie over the sketch (seen along its normal, to 1e-6 mm) than before, and its volume is unchanged. Otherwise the split line is deleted and the part is as it was (rolled back); the sketch stays. Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class CurveSplitLineRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The 2D sketch: its name or reference.")]
    public string Sketch { get; set; } = "";

    [Required]
    [Description("The faces to split: their references (model.find kind face).")]
    public List<string> Faces { get; set; } = new List<string>();

    [Description("Project both ways from the sketch's plane, not only along its normal. Default false.")]
    public bool? BothDirections { get; set; }

    [Description("Project against the sketch's normal instead of along it. Default false. Not with both_directions.")]
    public bool? Reverse { get; set; }
}
