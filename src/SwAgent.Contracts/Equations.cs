using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("What an equation sets: a global variable, a dimension, or a feature's suppression state.")]
public enum EquationKind
{
    GlobalVariable,
    Dimension,
    Suppression,
}

[Description("An equation or global variable as SOLIDWORKS holds it, read in the active configuration.")]
public sealed class Equation
{
    [Description("Its place in SOLIDWORKS' list, from 0. Equations solve in this order.")]
    public int Index { get; set; }

    [Required]
    [Description("Its text as SOLIDWORKS holds it in the active configuration, for example \"D1@Boss-Extrude1\" = \"Width\" * 2.")]
    public string Text { get; set; } = "";

    [Description("What it sets: global_variable, dimension, or suppression (a feature's state).")]
    public EquationKind Kind { get; set; }

    [Required]
    [Description("Its left side unquoted: a global variable's name (Width), a dimension's full name (D1@Boss-Extrude1), or a feature's name. equation.set and equation.delete take it.")]
    public string Target { get; set; } = "";

    [Required]
    [Description("Its right side as SOLIDWORKS holds it.")]
    public string Expression { get; set; } = "";

    [Description("What it evaluates to in the active configuration. For a dimension, its value in mm or degrees (unit says which), read from the dimension. For a global variable, SOLIDWORKS' bare number, in the document's units (length_unit, angle_unit). Absent for a suppression, and when SOLIDWORKS gives no value.")]
    public double? Value { get; set; }

    [Description("mm or deg for a dimension's value; absent otherwise.")]
    public string? Unit { get; set; }

    [Description("For a suppression: suppressed or unsuppressed, as its expression says.")]
    public string? State { get; set; }

    [Description("True when it applies in every configuration. False when it applies in some only (SOLIDWORKS' This configuration or Specify configurations): SOLIDWORKS' API does not say which, and its text and value are the active configuration's.")]
    public bool AllConfigurations { get; set; }

    [Description("True when it does not apply in the active configuration.")]
    public bool Suppressed { get; set; }

    [Description("Why SOLIDWORKS cannot solve it; absent when it solves.")]
    public string? Error { get; set; }
}

[Operation("equation.list", typeof(EquationListResult), ReadOnly = true)]
[Description("Lists a part's or an assembly's equations and global variables in SOLIDWORKS' order, read in the active configuration: each with its text, kind (global_variable, dimension, suppression), target, expression, what it evaluates to (a dimension in mm or degrees, whatever the document's units; a global variable as SOLIDWORKS' bare number in the document's units), whether it applies in every configuration, and why it does not solve when it does not. Also the document's length unit and the equations' angle unit, in which a bare number is read. Equations linked to an external file are listed with linked_file. A drawing is refused.")]
public sealed class EquationListRequest
{
    [Description("The part or assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }
}

[Description("A document's equations and global variables.")]
public sealed class EquationListResult
{
    [Required]
    [Description("The part or assembly.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("Each equation and global variable, in SOLIDWORKS' order.")]
    public List<Equation> Equations { get; set; } = new List<Equation>();

    [Required]
    [Description("The document's length unit, in which a bare number in an equation is read: mm, cm, m, in, ft, ft_in, angstrom, nm, um, mil or uin.")]
    public string LengthUnit { get; set; } = "mm";

    [Required]
    [Description("The equations' angle unit: deg or rad.")]
    public string AngleUnit { get; set; } = "deg";

    [Description("The external file the equations are linked to; absent when they are not. Linked equations are listed, not changed.")]
    public string? LinkedFile { get; set; }
}

[Description("An equation to add or replace.")]
public sealed class EquationValue
{
    [Required]
    [Description("Its left side, unquoted: a global variable's name (Width), or a dimension's full name as model.dimensions gives it (D1@Boss-Extrude1; in an assembly, a component's dimension as D1@Sketch1@bracket-1.Part). An equation for this target, in any case, is replaced; otherwise one is added at the end.")]
    public string Target { get; set; } = "";

    [Required]
    [Description("Its right side in SOLIDWORKS' equation language, passed as written: 40mm, \"Width\" * 2, iif(\"Width\" > 50, 5mm, 3mm). Write units: a bare number is in the document's units.")]
    public string Expression { get; set; } = "";

    [Description("The configurations it is written in, by name; they must include the active configuration, as SOLIDWORKS writes an equation only there (make another active with configuration.activate first). Every configuration when absent. An equation that already applies in some configurations only is changed only in the active one, named alone.")]
    public List<string>? Configurations { get; set; }
}

[Operation("equation.set", typeof(EquationChangeResult))]
[Description("Adds or replaces equations and global variables of a part or an assembly, by target: a global variable's name (Width) or a dimension's full name (D1@Boss-Extrude1). The expression is SOLIDWORKS' own and is passed as written (40mm, \"Width\" * 2); the add-in writes the quoted left side. Write units: a bare number is in the document's units. Every configuration takes it, or those named, which must include the active configuration (SOLIDWORKS writes an equation only there: make another active with configuration.activate first); the active configuration stays active. An equation that already applies in some configurations only is changed only in the active configuration. Then the equations are solved once and the model rebuilt once. Checked: each equation reads back as written, none that solved before fails to solve, and each dimension an equation drives in the active configuration reads the value its equation gives, in mm or degrees; a configuration that is not active is checked by scope only (activate it to see its values). Otherwise every equation is put back (rolled back). Equations linked to an external file are refused. The document is rebuilt, not saved. Busy with user_editing while the user is editing a sketch or has a command open.")]
public sealed class EquationSetRequest
{
    [Description("The part or assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The equations to add or replace, in order; each target once.")]
    public List<EquationValue> Equations { get; set; } = new List<EquationValue>();
}

[Operation("equation.delete", typeof(EquationChangeResult))]
[Description("Deletes equations and global variables of a part or an assembly, by target (equation.list lists them). A global variable that an equation left behind uses is refused, naming the equations that use it; delete them in the same call. An equation that applies in some configurations only is refused. A dimension keeps its value when its equation is deleted. Checked: they are gone, the others still solve, and each dimension an equation still drives reads its equation's value; otherwise each is added back where it was. The document is rebuilt, not saved. Busy with user_editing while the user is editing a sketch or has a command open.")]
public sealed class EquationDeleteRequest
{
    [Description("The part or assembly: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The targets whose equations are deleted: global variables' names and dimensions' full names, as equation.list gives them, case not mattering.")]
    public List<string> Targets { get; set; } = new List<string>();
}

[Description("A dimension an equation drives, before and after the change.")]
public sealed class DrivenDimension
{
    [Required]
    [Description("Its full name, as the equation names it.")]
    public string Name { get; set; } = "";

    [Required]
    [Description("mm, or deg for an angle.")]
    public string Unit { get; set; } = "mm";

    [Description("Its value before the change; absent when it could not be read.")]
    public double? Before { get; set; }

    [Description("Its value after the change; absent when it could not be read.")]
    public double? After { get; set; }
}

[Description("The equations after the change, and the dimensions they drive.")]
public sealed class EquationChangeResult : IModelChangeResult
{
    [Required]
    [Description("The evidence: each equation's text before and after, and the model rebuilt.")]
    public ModelChange Change { get; set; } = new ModelChange();

    [Required]
    [Description("Every equation and global variable after the change, as equation.list gives them.")]
    public List<Equation> Equations { get; set; } = new List<Equation>();

    [Required]
    [Description("Each dimension an equation drove before or drives now in the active configuration, and each dimension target written, with its value before and after.")]
    public List<DrivenDimension> Dimensions { get; set; } = new List<DrivenDimension>();

    [Required]
    [Description("The document's length unit, as equation.list gives it.")]
    public string LengthUnit { get; set; } = "mm";

    [Required]
    [Description("The equations' angle unit: deg or rad.")]
    public string AngleUnit { get; set; } = "deg";
}
