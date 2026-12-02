using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the property operations share (design 1123, Custom properties; plan 9.A): the scope named, and properties as results report them.</summary>
public static class PropertyScopes
{
    /// <summary>"" for the file's own properties when <paramref name="configuration"/> is absent; else a configuration the document has. A drawing has none.</summary>
    public static string Configuration(ISwDocument doc, string? configuration, string field)
    {
        if (configuration == null) return "";
        var info = doc.Info();
        if (info.Type == DocumentType.Drawing)
        {
            throw FeatureFacts.Invalid(field, $"{field}: {info.Title} is a drawing, which has no configurations; leave {field} out for its own properties");
        }
        return ConfigurationFacts.Existing(doc, configuration, field);
    }

    /// <summary>A scope as results report it.</summary>
    public static CustomPropertyScope Scope(string configuration, IReadOnlyList<CustomPropertyFacts> facts) => new CustomPropertyScope
    {
        Configuration = configuration.Length == 0 ? null : configuration,
        Properties = facts.Select(f => new CustomProperty { Name = f.Name, Type = f.Type, Value = f.Value, Resolved = f.Resolved, Linked = PropertyValues.IsLink(f.Value) }).ToList(),
    };

    /// <summary>The property of that name, in any case, or null.</summary>
    public static CustomPropertyFacts? Named(IReadOnlyList<CustomPropertyFacts> facts, string name) =>
        facts.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>How a changed item names a property: by name, with its configuration in brackets for a configuration's.</summary>
    public static string Label(string configuration, string name) => configuration.Length == 0 ? name : $"{name} ({configuration})";

    /// <summary>How a changed item shows a value: the value and its type.</summary>
    public static string Shown(CustomPropertyType type, string value) => $"{value} ({WireNames.ForEnum(type)})";
}

/// <summary>
/// Whose custom properties a property operation reads and writes: the file's, one configuration's, or a part's
/// cut-list item's (design 1135, Weldments; decided in review, Q1550). One writer, one set of types, checks and rollback.
/// </summary>
public sealed class PropertyTarget
{
    PropertyTarget(string configuration, string? cutListItem)
    {
        Configuration = configuration;
        CutListItem = cutListItem;
    }

    /// <summary>The configuration; "" for the file's own properties, and for a cut-list item's.</summary>
    public string Configuration { get; }

    /// <summary>The cut-list item's name, or null.</summary>
    public string? CutListItem { get; }

    /// <summary>
    /// The scope the request names: a cut-list item (not with a configuration; a part's; by name in any case, or by the
    /// reference weldment.cut_list gives) or else the file or a configuration as 9.A takes them.
    /// </summary>
    public static PropertyTarget Of(ISwDocument doc, ReferenceService references, string? configuration, string? cutListItem)
    {
        if (cutListItem == null) return new PropertyTarget(PropertyScopes.Configuration(doc, configuration, "configuration"), null);
        if (configuration != null) throw FeatureFacts.Invalid("cut_list_item", "cut_list_item: give configuration or cut_list_item, not both; a cut-list item's properties are its own");
        var info = doc.Info();
        if (info.Type != DocumentType.Part)
            throw FeatureFacts.Invalid("cut_list_item", $"cut_list_item: {info.Title} is a{(info.Type == DocumentType.Assembly ? "n assembly" : " drawing")}, and a cut list is a part's");
        var items = doc.CutList(false);
        if (items.Count == 0) throw FeatureFacts.Invalid("cut_list_item", $"cut_list_item: {info.Title} has no cut list (weldment.cut_list reads a part's)");
        string name = References.IsReference(cutListItem)
            ? doc.Describe(references.Resolve(doc, cutListItem, "cut_list_item", ReferenceKind.Feature).Entity).Name ?? ""
            : cutListItem.Trim();
        var item = items.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.Ordinal))
            ?? items.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw FeatureFacts.Invalid("cut_list_item", $"cut_list_item: {info.Title} has no cut-list item '{name}'; it has {string.Join(", ", items.Select(i => i.Name))}");
        return new PropertyTarget("", item.Name);
    }

    public IReadOnlyList<CustomPropertyFacts> Read(ISwDocument doc) =>
        CutListItem != null ? doc.CutListItemProperties(CutListItem) : doc.CustomProperties(Configuration);

    public string? Write(ISwDocument doc, string name, CustomPropertyType type, string value) =>
        CutListItem != null ? doc.WriteCutListItemProperty(CutListItem, name, type, value) : doc.WriteCustomProperty(Configuration, name, type, value);

    public string? Delete(ISwDocument doc, string name) =>
        CutListItem != null ? doc.DeleteCutListItemProperty(CutListItem, name) : doc.DeleteCustomProperty(Configuration, name);

    /// <summary>How a changed item names a property: with its configuration in brackets, or its cut-list item in square brackets.</summary>
    public string Label(string name) => CutListItem != null ? $"{name} [{CutListItem}]" : PropertyScopes.Label(Configuration, name);

    /// <summary>The scope in a sentence: the document's title, the configuration X of it, or the cut-list item X of it.</summary>
    public string Says(ISwDocument doc)
    {
        string title = doc.Info().Title;
        return CutListItem != null ? $"the cut-list item {CutListItem} of {title}" : Configuration.Length == 0 ? title : $"the configuration {Configuration} of {title}";
    }

    public CustomPropertyScope Scope(IReadOnlyList<CustomPropertyFacts> facts)
    {
        var scope = PropertyScopes.Scope(Configuration, facts);
        scope.CutListItem = CutListItem;
        return scope;
    }
}

public sealed class PropertyListOperation : Operation<PropertyListRequest, PropertyListResult>
{
    readonly AddInServices _services;

    public PropertyListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override PropertyListResult Run(PropertyListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, request.Document);
        if (request.AllConfigurations == true && request.Configuration != null)
            throw FeatureFacts.Invalid("all_configurations", "all_configurations: give configuration or all_configurations, not both");
        if (request.CutListItem != null)
        {
            if (request.AllConfigurations == true) throw FeatureFacts.Invalid("all_configurations", "all_configurations: give all_configurations or cut_list_item, not both");
            var target = PropertyTarget.Of(doc, _services.References, request.Configuration, request.CutListItem);
            return new PropertyListResult { Document = doc.Info(), Scopes = new List<CustomPropertyScope> { target.Scope(target.Read(doc)) } };
        }
        var scopes = new List<string>();
        if (request.AllConfigurations == true)
        {
            scopes.Add("");
            if (doc.Info().Type != DocumentType.Drawing) scopes.AddRange(doc.ConfigurationNames());
        }
        else
        {
            scopes.Add(PropertyScopes.Configuration(doc, request.Configuration, "configuration"));
        }
        return new PropertyListResult { Document = doc.Info(), Scopes = scopes.Select(s => PropertyScopes.Scope(s, doc.CustomProperties(s))).ToList() };
    }

    /// <summary>Each scope read again has the same properties in the same order.</summary>
    protected override void Verify(PropertyListRequest request, PropertyListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentKeys.Of(result.Document));
        foreach (var scope in result.Scopes)
        {
            var facts = scope.CutListItem != null ? doc.CutListItemProperties(scope.CutListItem) : doc.CustomProperties(scope.Configuration ?? "");
            var names = facts.Select(f => f.Name);
            if (!names.SequenceEqual(scope.Properties.Select(p => p.Name)))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the properties of {(scope.Configuration == null ? "the file" : "the configuration " + scope.Configuration)} changed while they were read; ask again");
            }
        }
    }
}

public sealed class PropertySetOperation : PropertyChangeOperation<PropertySetRequest>
{
    public PropertySetOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(PropertySetRequest request) => request.Document;

    protected override string? ConfigurationOf(PropertySetRequest request) => request.Configuration;

    protected override string? CutListItemOf(PropertySetRequest request) => request.CutListItem;

    protected override void Validate(PropertySetRequest request)
    {
        var list = request.Properties ?? new List<CustomPropertyValue>();
        if (list.Count == 0) throw FeatureFacts.Invalid("properties", "properties: give at least one property to write");
        for (int i = 0; i < list.Count; i++)
        {
            string name = (list[i].Name ?? "").Trim();
            if (name.Length == 0) throw FeatureFacts.Invalid($"/properties/{i}/name", $"/properties/{i}/name: a property needs a name");
            if (list.Take(i).Any(p => string.Equals((p.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)))
                throw FeatureFacts.Invalid($"/properties/{i}/name", $"/properties/{i}/name: {name} is named twice");
            if (list[i].Value == null) throw FeatureFacts.Invalid($"/properties/{i}/value", $"/properties/{i}/value: give a value (empty text clears it)");
            if (PropertyValues.Normalise(list[i].Type ?? CustomPropertyType.Text, list[i].Value, out string? why) == null)
                throw FeatureFacts.Invalid($"/properties/{i}/value", $"/properties/{i}/value: {why}");
        }
    }

    protected override void Change(ISwDocument doc, PropertyTarget target, PropertySetRequest request, ModelTransaction tx, IOperationContext context)
    {
        var before = target.Read(doc);
        foreach (var p in request.Properties)
        {
            var type = p.Type ?? CustomPropertyType.Text;
            string value = PropertyValues.Normalise(type, p.Value, out _)!;
            var had = PropertyScopes.Named(before, p.Name.Trim());
            string name = had?.Name ?? p.Name.Trim();
            string? refused = target.Write(doc, name, type, value);
            if (refused != null)
            {
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not write the property {target.Label(name)}: {refused}",
                    new JsonObject { ["property"] = name, ["result"] = refused });
            }
            tx.Edited(new ChangedItem
            {
                Name = target.Label(name),
                Property = "property",
                Before = had == null ? "" : PropertyScopes.Shown(had.Type, had.Value),
                After = PropertyScopes.Shown(type, value),
            }, () =>
            {
                string? back = had != null ? target.Write(doc, had.Name, had.Type, had.Value) : target.Delete(doc, name);
                if (back != null)
                {
                    throw new SwAgentException(ErrorCode.OperationFailed, had != null
                        ? $"SOLIDWORKS did not give {had.Name} its old value back ({back})"
                        : $"SOLIDWORKS did not delete the new property {name} ({back})");
                }
            });
        }
        context.Log.Info($"property.set: wrote {string.Join(", ", request.Properties.Select(p => p.Name.Trim()))} in {target.Says(doc)}");
    }

    /// <summary>Design 1123: each property reads back with its value and type, and a value that is not empty resolves to something.</summary>
    protected override void Check(ISwDocument doc, PropertyTarget target, PropertySetRequest request, IReadOnlyList<CustomPropertyFacts> now)
    {
        foreach (var p in request.Properties)
        {
            var type = p.Type ?? CustomPropertyType.Text;
            string expected = PropertyValues.Normalise(type, p.Value, out _)!;
            string name = p.Name.Trim();
            var read = PropertyScopes.Named(now, name);
            if (read == null || !PropertyValues.Same(type, expected, read.Value))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the property {name} failed its value check: expected '{expected}', read back {(read == null ? "no such property" : $"'{read.Value}'")}",
                    new JsonObject { ["check"] = "value", ["property"] = name, ["expected"] = expected, ["measured"] = read?.Value });
            }
            if (read.Type != type)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the property {name} failed its type check: expected {WireNames.ForEnum(type)}, read back {WireNames.ForEnum(read.Type)}",
                    new JsonObject { ["check"] = "type", ["property"] = name, ["expected"] = WireNames.ForEnum(type), ["measured"] = WireNames.ForEnum(read.Type) });
            }
            if (expected.Trim().Length > 0 && read.Resolved.Trim().Length == 0)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"SOLIDWORKS resolves the property {name} ('{expected}') to nothing: a link in it names a property or something of a model that it cannot find",
                    new JsonObject { ["check"] = "resolved", ["property"] = name, ["expected"] = expected });
            }
        }
    }
}

public sealed class PropertyDeleteOperation : PropertyChangeOperation<PropertyDeleteRequest>
{
    IReadOnlyList<CustomPropertyFacts> _before = Array.Empty<CustomPropertyFacts>();

    public PropertyDeleteOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(PropertyDeleteRequest request) => request.Document;

    protected override string? ConfigurationOf(PropertyDeleteRequest request) => request.Configuration;

    protected override string? CutListItemOf(PropertyDeleteRequest request) => request.CutListItem;

    protected override void Validate(PropertyDeleteRequest request)
    {
        var names = request.Names ?? new List<string>();
        if (names.Count == 0) throw FeatureFacts.Invalid("names", "names: give at least one property to delete");
        for (int i = 0; i < names.Count; i++)
        {
            string name = (names[i] ?? "").Trim();
            if (name.Length == 0) throw FeatureFacts.Invalid($"/names/{i}", $"/names/{i}: a property needs a name");
            if (names.Take(i).Any(n => string.Equals((n ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)))
                throw FeatureFacts.Invalid($"/names/{i}", $"/names/{i}: {name} is named twice");
        }
    }

    protected override void Change(ISwDocument doc, PropertyTarget target, PropertyDeleteRequest request, ModelTransaction tx, IOperationContext context)
    {
        _before = target.Read(doc);
        var found = new List<CustomPropertyFacts>();
        for (int i = 0; i < request.Names.Count; i++)
        {
            string name = request.Names[i].Trim();
            var had = PropertyScopes.Named(_before, name);
            if (had == null)
            {
                string scope = target.Says(doc);
                throw FeatureFacts.Invalid($"/names/{i}", $"/names/{i}: {scope} has no property '{name}'; it has {(_before.Count == 0 ? "none" : string.Join(", ", _before.Select(b => b.Name)))}");
            }
            found.Add(had);
        }
        foreach (var had in found)
        {
            string? refused = target.Delete(doc, had.Name);
            if (refused != null)
            {
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not delete the property {target.Label(had.Name)}: {refused}",
                    new JsonObject { ["property"] = had.Name, ["result"] = refused });
            }
            tx.Edited(new ChangedItem { Name = target.Label(had.Name), Property = "property", Before = PropertyScopes.Shown(had.Type, had.Value), After = "deleted" }, () =>
            {
                string? back = target.Write(doc, had.Name, had.Type, had.Value);
                if (back != null) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not add the property {had.Name} back ({back})");
            });
        }
        context.Log.Info($"property.delete: deleted {string.Join(", ", found.Select(f => f.Name))} in {target.Says(doc)}");
    }

    /// <summary>Design 1123: each is gone, and every other property of the scope is as it was.</summary>
    protected override void Check(ISwDocument doc, PropertyTarget target, PropertyDeleteRequest request, IReadOnlyList<CustomPropertyFacts> now)
    {
        foreach (string name in request.Names.Select(n => n.Trim()))
        {
            if (PropertyScopes.Named(now, name) != null)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the property {name} is still there after it was deleted",
                    new JsonObject { ["check"] = "deleted", ["property"] = name });
            }
        }
        foreach (var kept in _before.Where(b => !request.Names.Any(n => string.Equals(n.Trim(), b.Name, StringComparison.OrdinalIgnoreCase))))
        {
            var read = PropertyScopes.Named(now, kept.Name);
            if (read == null || read.Value != kept.Value || read.Type != kept.Type)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the property {kept.Name}, which was not to be deleted, changed",
                    new JsonObject { ["check"] = "kept", ["property"] = kept.Name, ["expected"] = kept.Value, ["measured"] = read?.Value });
            }
        }
    }
}
