using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("diag.view_extras", typeof(DiagViewExtrasResult), Internal = true)]
[Description("Live testing only (plan 12.E's diagnostic pass): one auxiliary view, break, crop or uncrop with one recipe (the add-in's ViewExtraRecipes), logged before SOLIDWORKS is asked so that a crash names it. What it made is read back raw: the view's type, transform, position and drawn extents; its break lines as SOLIDWORKS gives them and as model mm in each frame; its gap; whether it is broken or cropped; an auxiliary view's arrow label, flip and alignment. Then it is undone unless keep: an auxiliary view deleted, a break taken out and the gap put back, a crop taken off with undo_recipe. A recipe that crashed SOLIDWORKS before is refused. Refused unless diagnostics are on.")]
public sealed class DiagViewExtrasRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The view: the parent of an auxiliary view, or the view to break, crop or uncrop; a reference or a name.")]
    public string View { get; set; } = "";

    [Description("auxiliary, break, crop or uncrop.")]
    public ViewExtraKind Kind { get; set; }

    [Description("The recipe's index (ViewExtraRecipes).")]
    public int Recipe { get; set; }

    [Description("auxiliary: the straight edge, shown by view.")]
    public ViewEntity? Edge { get; set; }

    [Description("auxiliary: where the view's centre goes, sheet mm.")]
    public SheetPoint? At { get; set; }

    [Description("auxiliary: false to ask for a view that is not aligned. True when absent.")]
    public bool? Aligned { get; set; }

    [Description("auxiliary: true to ask for the view flipped.")]
    public bool? Flip { get; set; }

    [Description("auxiliary: the arrow's label. A when absent.")]
    public string? Label { get; set; }

    [Description("break: which way it shortens the view.")]
    public BreakOrientation? Orientation { get; set; }

    [Description("break: the band's start, model mm along the view's axis.")]
    public double? FromMm { get; set; }

    [Description("break: the band's end, model mm along the view's axis.")]
    public double? ToMm { get; set; }

    [Description("break: the gap given to IView.BreakLineGap as this many thousandths (mm read as sheet metres); the view's own when absent.")]
    public double? GapMm { get; set; }

    [Description("break: its lines' style. Straight when absent.")]
    public BreakStyle? Style { get; set; }

    [Description("crop: a circle.")]
    public CropCircle? Circle { get; set; }

    [Description("crop: a rectangle.")]
    public CropRectangle? Rectangle { get; set; }

    [Description("crop: the uncrop recipe that undoes it. 0 when absent.")]
    public int? UndoRecipe { get; set; }

    [Description("True to leave what was made (a crop for an uncrop to take off).")]
    public bool? Keep { get; set; }
}

[Description("What one diag.view_extras call made, read back raw.")]
public sealed class DiagViewExtrasResult
{
    [Required]
    [Description("The recipe asked, in words.")]
    public string Recipe { get; set; } = "";

    [Description("True when SOLIDWORKS made what was asked: a view, a break line on a broken view, a crop it answered no error to, or a crop taken off.")]
    public bool Made { get; set; }

    [Description("The view made or changed.")]
    public string? View { get; set; }

    [Description("Its type as the add-in reads it.")]
    public string? Type { get; set; }

    [Description("The view it was made from.")]
    public string? Parent { get; set; }

    [Description("Its model-to-sheet transform after the call.")]
    public string? Transform { get; set; }

    [Description("The model direction it faces toward the reader, from its transform.")]
    public Vector3? Facing { get; set; }

    [Description("Its position after the call, sheet mm.")]
    public SheetPoint? Position { get; set; }

    [Description("What the view asked about drew before the call, sheet mm.")]
    public SheetBox? ExtentsBefore { get; set; }

    [Description("What the view made or changed draws after the call, sheet mm.")]
    public SheetBox? ExtentsAfter { get; set; }

    [Description("IView.IsBroken after the call.")]
    public bool? Broken { get; set; }

    [Description("IView.IsCropped after the call.")]
    public bool? Cropped { get; set; }

    [Required]
    [Description("Each break line the view holds after the call.")]
    public List<DiagBreakLine> BreakLines { get; set; } = new List<DiagBreakLine>();

    [Description("IView.BreakLineGap after the call, as SOLIDWORKS gives it.")]
    public double? GapRaw { get; set; }

    [Description("SOLIDWORKS' answer to a crop (swCropViewErrors_e).")]
    public int? CropAnswer { get; set; }

    [Description("An auxiliary view's arrow label, as read back.")]
    public string? Label { get; set; }

    [Description("An auxiliary view's IView.FlipView.")]
    public bool? Flipped { get; set; }

    [Description("An auxiliary view's IView.GetAlignment.")]
    public int? Alignment { get; set; }

    [Description("Views in the drawing before the call.")]
    public int ViewsBefore { get; set; }

    [Description("Views in the drawing after the call and its undoing.")]
    public int ViewsAfter { get; set; }

    [Required]
    [Description("What else was read, in words.")]
    public List<string> Notes { get; set; } = new List<string>();

    [Required]
    [Description("How it was undone, and what was read after.")]
    public string Undone { get; set; } = "";
}

[Description("A break line as SOLIDWORKS gives it.")]
public sealed class DiagBreakLine
{
    [Description("Its swBreakLineOrientation_e.")]
    public int Orientation { get; set; }

    [Description("Its swBreakLineStyle_e.")]
    public int Style { get; set; }

    [Description("IBreakLine.GetPosition(0).")]
    public double Raw1 { get; set; }

    [Description("IBreakLine.GetPosition(1).")]
    public double Raw2 { get; set; }

    [Required]
    [Description("Both positions as model mm along the view's axis, read in each frame (sheet, sketch, model), from the transform and position before the call.")]
    public string AsModelMm { get; set; } = "";
}
