using System.ComponentModel;

namespace SwAgent.Contracts;

/// <summary>Where a cosmetic thread ends (swCosmeticThreadType_e).</summary>
public enum ThreadEnd
{
    Blind,
    Through,
    UpToNext,
}

[Operation("feature.cosmetic_thread", typeof(FeatureResult))]
[Description("Puts a cosmetic thread on a hole (an internal thread) or a shaft (an external one), starting at a circular edge of its cylinder: a thread drawn and called out, not modelled. With size it is an ISO or ANSI metric thread (M8x1.25, or M8 for the coarse pitch), and the cylinder must fit it to 0.01 mm: a hole its tap drill (6.8 mm for M8x1.25), a shaft its major diameter (8 mm); otherwise invalid_argument names the size it fits, or the nearest. Without a size, give the thread's other diameter: major_diameter_mm for a hole, minor_diameter_mm for a shaft. Lengths in mm. Checked: the feature exists as a cosmetic thread, rebuilds without error, reads back with the standard, size, end and depth asked (or the diameter given), and the part's volume is unchanged. Otherwise the thread is deleted and the part is as it was (rolled back). Busy with user_editing while the user is editing a sketch or has a command open. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class FeatureCosmeticThreadRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("A circular edge of the hole's or shaft's cylinder, where the thread starts: its reference (model.find kind edge, geometry circle).")]
    public string Edge { get; set; } = "";

    [Description("iso (the default when size is given) or ansi_metric. Only with size.")]
    public HoleStandard? Standard { get; set; }

    [Description("The thread's size: M8x1.25, or M8 for the coarse pitch. Absent for a thread given by its diameter.")]
    public string? Size { get; set; }

    [Description("blind (the default: depth_mm long), through (the whole cylinder) or up_to_next.")]
    public ThreadEnd? End { get; set; }

    [Description("How long the thread is, mm, more than 0, for blind. Not given for through or up_to_next.")]
    public double? DepthMm { get; set; }

    [Description("A shaft's thread without a size: its minor diameter, mm, less than the shaft's.")]
    public double? MinorDiameterMm { get; set; }

    [Description("A hole's thread without a size: its major diameter, mm, more than the hole's.")]
    public double? MajorDiameterMm { get; set; }
}
