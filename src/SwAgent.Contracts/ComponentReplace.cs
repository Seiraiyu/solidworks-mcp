using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Operation("component.replace", typeof(ComponentReplaceResult))]
[Description("Replaces components' file with another part or assembly (SOLIDWORKS' Replace Components, made by selection, mates re-attached), in the configuration given or the file's active one. all_instances replaces every top-level instance of the same file. A component inside a subassembly is refused (replace it in that subassembly's own document), and so is a pattern instance (replace its seed). Checked: the same number of components; each replaced one now uses the file and configuration; and every mate that used it still solves, listed kept. A mate that now has an error is listed broken with its error, and unless allow_broken_mates is true the replacement is verification_failed and put back: replaced again with the old file and configuration, and every component that moved put back (rolled back). On SOLIDWORKS 2027 SP0 a replace usually breaks the mates of the component replaced, even with a part of the same shape: in 12.C's live measurement, a concentric and a coincident mate both broke when a pin was replaced by a pin of the same diameter, with mates re-attached. So expect verification_failed, and pass allow_broken_mates only when you will fix or re-add the broken mates yourself; they are never left broken silently. SOLIDWORKS names a replaced component after its new file, and a component replaced back gets a new instance number (pin-1 comes back as pin-2): components says which old one became which. References are opaque: pass one back exactly as it was given, and never build or change one.")]
public sealed class ComponentReplaceRequest
{
    [Description("The assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The components to replace: each a reference (r1.component.…) or a name (pin-1); top-level, resolved, and not a pattern instance.")]
    public List<string> Components { get; set; } = new List<string>();

    [Required]
    [Description("The full path of the replacement .SLDPRT or .SLDASM; it must exist, and differ from the components' own file.")]
    public string Path { get; set; } = "";

    [Description("The replacement's configuration; its active one when absent.")]
    public string? Configuration { get; set; }

    [Description("Replace every top-level instance of the same file. Default false.")]
    public bool? AllInstances { get; set; }

    [Description("Keep the replacement even when a mate breaks (listed broken). Default false: a broken mate puts everything back.")]
    public bool? AllowBrokenMates { get; set; }
}

[Description("Whether a mate survived a replacement.")]
public enum ReplacedMateState
{
    [Description("It still solves without an error.")]
    Kept,

    [Description("It has an error now, or is gone.")]
    Broken,
}

[Description("A mate that used a replaced component.")]
public sealed class ReplacedMate
{
    [Required]
    [Description("Its name.")]
    public string Name { get; set; } = "";

    [Description("kept or broken.")]
    public ReplacedMateState State { get; set; }

    [Description("Its swFeatureError_e or mate error name when broken, or gone when it no longer exists.")]
    public string? Error { get; set; }
}

[Description("A component whose file was replaced.")]
public sealed class ReplacedComponent
{
    [Required]
    [Description("Its name before.")]
    public string Was { get; set; } = "";

    [Required]
    [Description("Its name now (SOLIDWORKS names it after its new file).")]
    public string Name { get; set; } = "";

    [Description("Its reference now (r1.component.…).")]
    public string? Reference { get; set; }

    [Required]
    [Description("The file it uses now.")]
    public string Path { get; set; } = "";

    [Required]
    [Description("The configuration it uses now.")]
    public string Configuration { get; set; } = "";

    [Required]
    [Description("Its origin before, mm in the assembly.")]
    public Point3 Before { get; set; } = new Point3();

    [Required]
    [Description("Its origin now, mm in the assembly.")]
    public Point3 After { get; set; } = new Point3();

    [Description("True when its mates moved it.")]
    public bool Moved { get; set; }
}

[Description("The replacement made.")]
public sealed class ComponentReplaceResult : IAssemblyChangeResult
{
    [Required]
    [Description("Each replaced component.")]
    public List<ReplacedComponent> Components { get; set; } = new List<ReplacedComponent>();

    [Required]
    [Description("Every mate that used a replaced component: kept or broken.")]
    public List<ReplacedMate> Mates { get; set; } = new List<ReplacedMate>();

    [Required]
    [Description("What changed in the assembly: changed holds each replaced component's file.")]
    public AssemblyChange Change { get; set; } = new AssemblyChange();
}
