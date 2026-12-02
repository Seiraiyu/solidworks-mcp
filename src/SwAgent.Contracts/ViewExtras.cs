using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("Which way a break shortens a view on the sheet.")]
public enum BreakOrientation
{
    [Description("Along the sheet's x: a band of the model across the view is left out between two upright break lines, and the two sides close up to the gap.")]
    Horizontal,

    [Description("Along the sheet's y: a band of the model up the view is left out between two level break lines.")]
    Vertical,
}

[Description("How a break's lines are drawn.")]
public enum BreakStyle
{
    [Description("Straight lines.")]
    Straight,

    [Description("Zigzag lines.")]
    Zigzag,

    [Description("Curved lines.")]
    Curve,

    [Description("Small zigzag lines.")]
    SmallZigzag,
}

[Description("What diag.view_extras asks SOLIDWORKS for.")]
public enum ViewExtraKind
{
    [Description("An auxiliary view.")]
    Auxiliary,

    [Description("A break in a view.")]
    Break,

    [Description("A crop of a view.")]
    Crop,

    [Description("A crop taken off a view.")]
    Uncrop,
}

[Description("A crop's circle: its centre in the view's model and its radius.")]
public sealed class CropCircle
{
    [Required]
    [Description("The circle's centre: a point in the view's model (model mm) or an entity whose position is taken (a vertex, a straight edge's midpoint, a circular edge's centre, an axis), as view.detail takes its centre.")]
    public ModelPlace Centre { get; set; } = new ModelPlace();

    [Description("Its radius, model mm (drawn at the view's scale), more than 0.")]
    public double RadiusMm { get; set; }
}

[Description("A crop's rectangle: two opposite corners in the view's model. The rectangle is square to the sheet, through where the view draws them.")]
public sealed class CropRectangle
{
    [Required]
    [Description("One corner: a point in the view's model (model mm) or an entity whose position is taken.")]
    public ModelPlace CornerA { get; set; } = new ModelPlace();

    [Required]
    [Description("The opposite corner, in the same forms.")]
    public ModelPlace CornerB { get; set; } = new ModelPlace();
}

[Operation("view.auxiliary", typeof(ViewAuxiliaryResult))]
[Description("Makes an auxiliary view: the parent's model seen square to one of its straight edges, as a draftsman shows an inclined face at its true size (IDrawingDoc.CreateAuxiliaryViewAt2, the edge selected through the parent). edge is a ViewEntity the parent shows, drawn as a line; an edge seen end on is refused. The view goes off the edge on the side at (sheet mm) names, or, when at is absent, away from the parent: 20 mm past what the parent draws. aligned (true when absent) keeps it on its projection line, where SOLIDWORKS keeps it, so only at's distance along that line is taken. Checked by measuring: an auxiliary view of the parent at its scale; the model direction it faces (from its transform) is square to the edge and lies in the parent's view plane within 0.01°, facing the side it went on; aligned, it shares the parent's projection line within 0.01 mm and sits at the distance along it asked, otherwise its centre is where asked within 0.01 mm; what it draws lies within the model's box projected through its transform (an oblique box is larger than most parts, so this is not an equality); and the model is unchanged. Otherwise the view is deleted again (rolled back). Not offered on SOLIDWORKS 2027 SP0: label, since the label asked does not read back (#91), so SOLIDWORKS' own next label is used and none is reported; and flip, since IView.FlipView does not read back (#92). Each is refused when given." + DrawingChangeText.Waits)]
public sealed class ViewAuxiliaryRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The view to look from: a reference (r1.view.…) or its name (Drawing View1). A model or projected view.")]
    public string Parent { get; set; } = "";

    [Required]
    [Description("The straight edge the view looks square to, as the parent shows it (its view is the parent).")]
    public ViewEntity Edge { get; set; } = new ViewEntity();

    [Description("Where the view's centre goes, sheet mm, to one side of the edge's drawn line: the side it names is the side the view goes on. Away from the parent when absent.")]
    public SheetPoint? At { get; set; }

    [Description("The arrow's label. Not offered on SOLIDWORKS 2027 SP0, where the label asked does not read back (#91): refused when given.")]
    public string? Label { get; set; }

    [Description("True to look from the other side of the edge. Not offered on SOLIDWORKS 2027 SP0, where IView.FlipView does not read back (#92): refused when given.")]
    public bool? Flip { get; set; }

    [Description("False to place it freely, off its projection line. True when absent.")]
    public bool? Aligned { get; set; }
}

[Description("The auxiliary view made.")]
public sealed class ViewAuxiliaryResult : IDrawingChangeResult
{
    [Required]
    [Description("The auxiliary view, as read back.")]
    public ViewInfo View { get; set; } = new ViewInfo();

    [Description("Its arrow's label, as read back; absent when SOLIDWORKS gives none to read.")]
    public string? Label { get; set; }

    [Required]
    [Description("The edge it looks square to, as resolved.")]
    public string Edge { get; set; } = "";

    [Required]
    [Description("The model direction it faces toward the reader, from its transform.")]
    public Vector3 Facing { get; set; } = new Vector3();

    [Description("True when it is aligned with its parent.")]
    public bool Aligned { get; set; }

    [Description("True when it looks from the other side.")]
    public bool Flipped { get; set; }

    [Description("True when its model has unsaved changes: the view shows the model as it is in memory.")]
    public bool ModelUnsaved { get; set; }

    [Required]
    [Description("What changed in the drawing: created holds the view; models each model shown, unchanged.")]
    public DrawingChange Change { get; set; } = new DrawingChange();
}

[Operation("view.break", typeof(ViewBreakResult))]
[Description("Breaks a long view: it leaves out the band of its model from from_mm to to_mm and closes the two sides up to a gap. from_mm and to_mm are model mm along the view's horizontal axis (orientation horizontal) or its vertical axis (vertical): the coordinates the view's transform draws along the sheet's x or y, which for a front view are the model's x or y. The lines are drawn in style (straight when absent), and the view keeps its own gap. It calls IView.InsertBreak3, then IDrawingDoc.BreakView with the view selected. It takes a model, projected or auxiliary view. A view already broken is refused: there is one break per view here, so take it out with view.set broken: false and break once across the wider band. A cropped view is refused too. The band must lie inside the model's extent along that axis, with some of the model left on both sides. Checked by measuring: the view reads broken, with one break whose two positions read back as from_mm and to_mm within 0.01 mm and in the style asked; every dimension in the view still reads its value (a 200 mm length across the break still reads 200); and the model is unchanged. Otherwise the break is taken out (rolled back). On SOLIDWORKS 2027 SP0 a broken view's drawn edges do not read (neither IView.GetPolylines5 nor IView.GetOutline shows the band left out), so the length it draws is not measured: length_after_mm is the length it should draw. Not offered on SOLIDWORKS 2027 SP0: gap_mm, since the gap's unit cannot be measured (#93); refused when given." + DrawingChangeText.Waits)]
public sealed class ViewBreakRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The view to break: a reference (r1.view.…) or its name (Drawing View1). A model, projected or auxiliary view.")]
    public string View { get; set; } = "";

    [Description("horizontal (shortened along the sheet's x) or vertical (along its y).")]
    public BreakOrientation Orientation { get; set; }

    [Description("Where the band left out starts, model mm along the view's axis.")]
    public double FromMm { get; set; }

    [Description("Where it ends, model mm along the view's axis; more than from_mm.")]
    public double ToMm { get; set; }

    [Description("The gap the two sides close up to, sheet mm. Not offered on SOLIDWORKS 2027 SP0, where its unit cannot be measured (#93): refused when given; the view keeps its own gap.")]
    public double? GapMm { get; set; }

    [Description("straight, zigzag, curve or small_zigzag. Straight when absent.")]
    public BreakStyle? Style { get; set; }
}

[Description("The break made.")]
public sealed class ViewBreakResult : IDrawingChangeResult
{
    [Required]
    [Description("The broken view, as read back.")]
    public ViewInfo View { get; set; } = new ViewInfo();

    [Description("Which way it is shortened.")]
    public BreakOrientation Orientation { get; set; }

    [Description("Where the band starts, model mm along the view's axis, as read back.")]
    public double FromMm { get; set; }

    [Description("Where it ends, model mm, as read back.")]
    public double ToMm { get; set; }

    [Description("Where the view drew the band's start before the break, sheet mm along the sheet's x or y.")]
    public double SheetFromMm { get; set; }

    [Description("Where it drew the band's end, sheet mm.")]
    public double SheetToMm { get; set; }

    [Description("The style its lines are drawn in, as read back.")]
    public BreakStyle Style { get; set; }

    [Description("The view's gap (IView.BreakLineGap) as read back, in mm, taken as sheet mm: its unit is not measured on SOLIDWORKS 2027 SP0 (#93).")]
    public double GapMm { get; set; }

    [Description("What it drew along that axis before the break, sheet mm.")]
    public double LengthBeforeMm { get; set; }

    [Description("The length it should draw along that axis now, sheet mm: before, less the band at its scale, plus the gap. Computed, not measured: on SOLIDWORKS 2027 SP0 a broken view's drawn edges do not read.")]
    public double LengthAfterMm { get; set; }

    [Required]
    [Description("Each dimension in the view, with the value it still reads (name and value, model mm or degrees).")]
    public List<string> Dimensions { get; set; } = new List<string>();

    [Description("True when its model has unsaved changes.")]
    public bool ModelUnsaved { get; set; }

    [Required]
    [Description("What changed in the drawing: changed holds the break; models each model shown, unchanged.")]
    public DrawingChange Change { get; set; } = new DrawingChange();
}

[Operation("view.crop", typeof(ViewCropResult))]
[Description("Crops a view to a circle or a rectangle. The add-in draws the closed profile in the view's own sketch, through where the view draws its points, selects it and crops (IView.Crop). A circle is its centre and radius_mm in model mm, drawn at the view's scale; a rectangle is two opposite corners, square to the sheet. Give exactly one of circle and rectangle. Their points are model points, or entities whose position is taken, as view.detail takes its centre. It takes a model, projected, auxiliary or section view. A broken view is refused (SOLIDWORKS crops none), and so is one already cropped (take its crop off with view.set cropped: false first), a profile drawn outside what the view draws, and one holding all of it. Checked by measuring: the view reads cropped; it draws edges, every point of which lies inside the profile as the view draws it now, within 0.01 mm; what it draws is smaller than before; and the model is unchanged. Otherwise the crop is taken off again (rolled back). On SOLIDWORKS 2027 SP0 it is refused with operation_failed: no call takes a crop off again, so a failed crop could not be rolled back (#94)." + DrawingChangeText.Waits)]
public sealed class ViewCropRequest
{
    [Description("The drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The view to crop: a reference (r1.view.…) or its name (Drawing View1). A model, projected, auxiliary or section view.")]
    public string View { get; set; } = "";

    [Description("A circular profile. One of circle and rectangle.")]
    public CropCircle? Circle { get; set; }

    [Description("A rectangular profile. One of circle and rectangle.")]
    public CropRectangle? Rectangle { get; set; }
}

[Description("The crop made.")]
public sealed class ViewCropResult : IDrawingChangeResult
{
    [Required]
    [Description("The cropped view, as read back.")]
    public ViewInfo View { get; set; } = new ViewInfo();

    [Required]
    [Description("circle or rectangle.")]
    public string Shape { get; set; } = "";

    [Required]
    [Description("The box around the profile as the view draws it now, sheet mm.")]
    public SheetBox Profile { get; set; } = new SheetBox();

    [Description("How many points of its drawn edges were measured inside the profile.")]
    public int PointsInside { get; set; }

    [Required]
    [Description("What the view drew before the crop, sheet mm.")]
    public SheetBox ExtentsBefore { get; set; } = new SheetBox();

    [Description("True when its model has unsaved changes.")]
    public bool ModelUnsaved { get; set; }

    [Required]
    [Description("What changed in the drawing: changed holds the crop; models each model shown, unchanged.")]
    public DrawingChange Change { get; set; } = new DrawingChange();
}
