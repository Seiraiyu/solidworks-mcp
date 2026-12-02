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
            var names = doc.CustomProperties(scope.Configuration ?? "").Select(f => f.Name);
            if (!names.SequenceEqual(scope.Properties.Select(p => p.Name)))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the properties of {(scope.Configuration == null ? "the file" : "the configuration " + scope.Configuration)} changed while they were read; ask again");
            }
        }
    }
}
