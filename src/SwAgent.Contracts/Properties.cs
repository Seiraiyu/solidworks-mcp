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
