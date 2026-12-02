using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("How components are mirrored.")]
public enum ComponentMirrorKind
{
    [Description("Another instance of each component's own file, placed at its mirror image (right for parts symmetric about one of their own planes).")]
    Copy,

    [Description("A new, mirrored file for each part (SOLIDWORKS' opposite-hand part), inserted at its mirror image.")]
    OppositeHand,
}
