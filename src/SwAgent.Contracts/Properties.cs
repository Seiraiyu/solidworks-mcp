using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("A custom property's type, as SOLIDWORKS' Custom and Configuration Specific tabs show it: text, number, date or yes_no.")]
public enum CustomPropertyType
{
    Text,
    Number,
    Date,
    YesNo,
}

[Description("A custom property as SOLIDWORKS holds it.")]
public sealed class CustomProperty
{
    [Required]
    [Description("Its name, for example PartNo, Description or Weight.")]
    public string Name { get; set; } = "";

    [Description("Its type: text, number, date or yes_no. SOLIDWORKS' equation type reads as text.")]
    public CustomPropertyType Type { get; set; }

    [Required]
    [Description("Its value as written, links unresolved, for example \"SW-Mass@block.SLDPRT\" or $PRP:\"PartNo\".")]
    public string Value { get; set; } = "";

    [Required]
    [Description("Its value as SOLIDWORKS resolves it, which BOMs and title blocks show.")]
    public string Resolved { get; set; } = "";

    [Description("True when the value links another property ($PRP:\"name\", $PRPSHEET:\"name\") or something of a model (\"SW-Mass@block.SLDPRT\", \"D1@Sketch1@block.SLDPRT\").")]
    public bool Linked { get; set; }
}

[Description("The custom properties of one scope: the file's own, or one configuration's.")]
public sealed class CustomPropertyScope
{
    [Description("The configuration they belong to; absent for the file's own properties (SOLIDWORKS' Custom tab).")]
    public string? Configuration { get; set; }

    [Description("The cut-list item they belong to (weldment.cut_list names them); absent for the file's or a configuration's.")]
    public string? CutListItem { get; set; }

    [Required]
    [Description("Every property of the scope, in SOLIDWORKS' order.")]
    public List<CustomProperty> Properties { get; set; } = new List<CustomProperty>();
}

[Description("A custom property to write.")]
public sealed class CustomPropertyValue
{
    [Required]
    [Description("Its name. One the scope has (in any case) is overwritten and keeps its own spelling; another is added.")]
    public string Name { get; set; } = "";

    [Required]
    [Description("Its value as text. A number with a point for decimals (12.5); a date as yyyy-mm-dd (2026-12-02); yes or no. Text may link another property ($PRP:\"PartNo\") or something of a model (\"SW-Mass@block.SLDPRT\"). Empty text clears it.")]
    public string Value { get; set; } = "";

    [Description("Its type: text (the default), number, date or yes_no. A property whose type changes is deleted and added again with the new one, as the Custom tab does.")]
    public CustomPropertyType? Type { get; set; }
}

[Description("What a property change did: the document and each property written or deleted, its value before and after.")]
public sealed class PropertyChange
{
    [Required]
    [Description("The part, assembly or drawing it acted on.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("Each property written or deleted: name (with its configuration in brackets for a configuration's), property 'property', before and after as 'value (type)'; before is empty for a new one and after is 'deleted' for a deleted one.")]
    public List<ChangedItem> Changed { get; set; } = new List<ChangedItem>();
}

[Description("A property change's evidence and the scope it changed, read back after the change.")]
public sealed class PropertyChangeResult
{
    [Required]
    [Description("What changed.")]
    public PropertyChange Change { get; set; } = new PropertyChange();

    [Required]
    [Description("The scope changed, every property read back after the change.")]
    public CustomPropertyScope Scope { get; set; } = new CustomPropertyScope();
}

[Operation("property.list", typeof(PropertyListResult), ReadOnly = true)]
[Description("Lists a part's, an assembly's or a drawing's custom properties: the file's own (SOLIDWORKS' Custom tab) by default, one configuration's (Configuration Specific tab) with configuration, or the file's and every configuration's with all_configurations. Each property with its type (text, number, date, yes_no), its value as written, and its value as SOLIDWORKS resolves it (a link such as $PRP:\"PartNo\" or \"SW-Mass@block.SLDPRT\" resolved), which BOMs and title blocks show. A drawing has only its own. With cut_list_item, a part's cut-list item's properties (weldment.cut_list lists the items).")]
public sealed class PropertyListRequest
{
    [Description("The part, assembly or drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("A configuration's name: list its properties instead of the file's. Not for a drawing.")]
    public string? Configuration { get; set; }

    [Description("List the file's own properties and then every configuration's, in SOLIDWORKS' order. Not with configuration. Default false.")]
    public bool? AllConfigurations { get; set; }

    [Description("A cut-list item of a part, by its name or reference as weldment.cut_list gives them: its properties instead of the file's. Not with configuration (or all_configurations).")]
    public string? CutListItem { get; set; }
}

[Description("A document's custom properties, by scope.")]
public sealed class PropertyListResult
{
    [Required]
    [Description("The part, assembly or drawing.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("Each scope listed: the file's own first (no configuration), then each configuration's.")]
    public List<CustomPropertyScope> Scopes { get; set; } = new List<CustomPropertyScope>();
}

[Operation("property.set", typeof(PropertyChangeResult))]
[Description("Writes custom properties of a part, an assembly or a drawing: the file's own (SOLIDWORKS' Custom tab) by default, or one configuration's with configuration (not for a drawing), without making that configuration active. Each typed: text (the default), number (12.5), date (yyyy-mm-dd) or yes_no; a value not of its type is refused before anything is written. A name the scope has, in any case, is overwritten; a new one is added. Text may link another property ($PRP:\"PartNo\") or something of a model (\"SW-Mass@block.SLDPRT\"). Checked: each property reads back with its value and type, and a value that is not empty resolves to something (a link to nothing is refused); no other open document is marked as changed. Otherwise each old value and type is put back and each new property deleted (rolled back). With cut_list_item, a part's cut-list item's properties (weldment.cut_list lists the items). Nothing is rebuilt or saved. Busy with user_editing while the user is editing a sketch, has a command open, edits a component in an assembly's context or edits a drawing's sheet format.")]
public sealed class PropertySetRequest
{
    [Description("The part, assembly or drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("A configuration's name: write its properties instead of the file's. Not for a drawing.")]
    public string? Configuration { get; set; }

    [Description("A cut-list item of a part, by its name or reference as weldment.cut_list gives them: its properties instead of the file's. Not with configuration (or all_configurations).")]
    public string? CutListItem { get; set; }

    [Required]
    [Description("The properties to write, at least one, each name once.")]
    public List<CustomPropertyValue> Properties { get; set; } = new List<CustomPropertyValue>();
}

[Operation("property.delete", typeof(PropertyChangeResult))]
[Description("Deletes custom properties of a part, an assembly or a drawing: the file's own by default, or one configuration's with configuration (not for a drawing). A name the scope does not have is refused, with those it has, before anything is deleted. Checked: each is gone, every other property of the scope is as it was, and no other open document is marked as changed. Otherwise each deleted property is added back with its old type and value (rolled back; it then comes last in SOLIDWORKS' order). With cut_list_item, a part's cut-list item's properties (weldment.cut_list lists the items). Nothing is rebuilt or saved. Busy with user_editing as property.set is.")]
public sealed class PropertyDeleteRequest
{
    [Description("The part, assembly or drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("A configuration's name: delete from its properties instead of the file's. Not for a drawing.")]
    public string? Configuration { get; set; }

    [Description("A cut-list item of a part, by its name or reference as weldment.cut_list gives them: its properties instead of the file's. Not with configuration (or all_configurations).")]
    public string? CutListItem { get; set; }

    [Required]
    [Description("The names of the properties to delete, at least one, each once; case does not matter.")]
    public List<string> Names { get; set; } = new List<string>();
}
