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
