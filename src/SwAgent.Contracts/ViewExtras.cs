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
