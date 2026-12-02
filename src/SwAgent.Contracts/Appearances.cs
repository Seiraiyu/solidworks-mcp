using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("What has an appearance: the part or assembly itself, a solid body, a feature, a face, or an assembly's component.")]
public enum AppearanceTargetKind
{
    Document,
    Body,
    Feature,
    Face,
    Component,
}

[Description("Where the colour a target shows comes from.")]
public enum AppearanceSource
{
    Own,
    Inherited,
    Material,
}

[Description("A target of an appearance: its kind, and its name or reference.")]
public sealed class AppearanceTarget
{
    [Description("What it is: document (the part or assembly itself, the default), body, feature, face or component. In an assembly only document and component.")]
    public AppearanceTargetKind Kind { get; set; }

    [Description("A body's name (as material.get and appearance.list give it), a feature's name (Boss-Extrude1) or a component's (bracket-1, sub-1/pin-1). A face has no name: give its reference.")]
    public string? Name { get; set; }

    [Description("A feature's, face's or component's reference exactly as a result gave it (model.find, a feature tool, appearance.list). Used instead of name when both are given. A body has none.")]
    public string? Reference { get; set; }

    [Description("For a face in a result: the feature that made it.")]
    public string? Feature { get; set; }
}

[Description("A target's colour and transparency in one configuration.")]
public sealed class AppearanceEntry
{
    [Required]
    [Description("What has it.")]
    public AppearanceTarget Target { get; set; } = new AppearanceTarget();

    [Required]
    [Description("The configuration.")]
    public string Configuration { get; set; } = "";

    [Required]
    [Description("Its colour as #RRGGBB.")]
    public string Colour { get; set; } = "";

    [Description("Its transparency, 0 (opaque) to 1 (clear).")]
    public double Transparency { get; set; }

    [Description("own: the target's own appearance. inherited: it has none, and shows what is beneath it (a face its feature's or body's, a feature or body the part's, a component its file's). material: the document's colour from its material, or SOLIDWORKS' default with none.")]
    public AppearanceSource Source { get; set; }
}

[Operation("appearance.list", typeof(AppearanceListResult), ReadOnly = true)]
[Description("Reads the colour and transparency of a part or assembly in one configuration: the document's first, then each target with an appearance of its own there, as SOLIDWORKS stacks them (a face over its feature over its body over the part; a component over its file). A part lists bodies, features and faces; an assembly lists components. A body's appearance is in the active configuration only, so bodies are listed only there. Colours are #RRGGBB, transparency 0 to 1. A drawing is refused.")]
public sealed class AppearanceListRequest
{
    [Description("The part or assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("The configuration to read. The active one when absent.")]
    public string? Configuration { get; set; }
}

[Description("A document's appearances in one configuration.")]
public sealed class AppearanceListResult
{
    [Required]
    [Description("The part or assembly.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("The configuration read.")]
    public string Configuration { get; set; } = "";

    [Description("True when it is the active configuration.")]
    public bool Active { get; set; }

    [Required]
    [Description("The document's appearance first, then each target with its own, in the order body, feature, face (or component).")]
    public List<AppearanceEntry> Appearances { get; set; } = new List<AppearanceEntry>();
}

[Operation("appearance.set", typeof(AppearanceChangeResult))]
[Description("Sets the colour and/or transparency of a part or assembly (no target), or of a body, feature, face or component, as its own appearance: in every configuration, or in those named. A body's is set in the active configuration only. Giving only colour keeps the transparency it shows, and giving only transparency keeps its colour; its other optical values (ambient, diffuse, specular, shininess, emission) are kept. The active configuration stays active. Checked: the target reads its new appearance back in each configuration, within 1/255 per channel; otherwise every old appearance is put back, and a target that had none of its own has it removed again (rolled back). Nothing is rebuilt or saved. In an assembly the targets are the assembly and its components: a component's body, feature or face belongs to its file, so open the file with document.open and set it there. Busy with user_editing while the user is editing a sketch or has a command open.")]
public sealed class AppearanceSetRequest
{
    [Description("The part or assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("What to set: {kind, name or reference}. The part or assembly itself when absent.")]
    public AppearanceTarget? Target { get; set; }

    [Description("The colour as #RRGGBB, for example #3366CC. The colour it shows now when absent.")]
    public string? Colour { get; set; }

    [Description("The transparency, 0 (opaque) to 1 (clear). The transparency it shows now when absent.")]
    public double? Transparency { get; set; }

    [Description("The configurations to set it in, each once. Every configuration when absent; for a body, the active one, and only the active one may be named.")]
    public List<string>? Configurations { get; set; }
}

[Operation("appearance.clear", typeof(AppearanceChangeResult))]
[Description("Removes a target's own appearance, so it shows what is beneath it again (a face its feature's, a feature or body the part's, a component its file's, the part its material's): in every configuration, or in those named; for a body, in the active one. A configuration where it has none of its own is left alone. Checked: it has none of its own in each configuration afterwards; otherwise each one removed is put back (rolled back). Nothing is rebuilt or saved. Targets as for appearance.set.")]
public sealed class AppearanceClearRequest
{
    [Description("The part or assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("What to clear: {kind, name or reference}. The part or assembly itself when absent.")]
    public AppearanceTarget? Target { get; set; }

    [Description("The configurations to clear it in, each once. Every configuration when absent; for a body, the active one, and only the active one may be named.")]
    public List<string>? Configurations { get; set; }
}

[Description("An appearance change's evidence: the model change, and the target's appearance in each configuration afterwards.")]
public sealed class AppearanceChangeResult : IModelChangeResult
{
    [Required]
    [Description("The evidence: each configuration's appearance before and after.")]
    public ModelChange Change { get; set; } = new ModelChange();

    [Required]
    [Description("The target in each configuration named (or every one), read back after the change.")]
    public List<AppearanceEntry> Appearances { get; set; } = new List<AppearanceEntry>();
}
