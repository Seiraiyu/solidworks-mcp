using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>A custom property of a fake document.</summary>
sealed class FakeCustomProperty
{
    public string Name { get; set; } = "";
    public CustomPropertyType Type { get; set; }
    public string Value { get; set; } = "";
}

/// <summary>Custom properties of a fake document (plan 9.A): the file's ("") and each configuration's, in the order they were added.</summary>
sealed partial class FakeDocument
{
    public Dictionary<string, List<FakeCustomProperty>> CustomProps { get; } = new Dictionary<string, List<FakeCustomProperty>>(StringComparer.Ordinal);

    /// <summary>Every write and delete asked for, as "write scope/name" or "delete scope/name" (scope "" for the file).</summary>
    public List<string> CustomCalls { get; } = new List<string>();

    /// <summary>When set, WriteCustomProperty refuses this name and writes nothing.</summary>
    public string? CustomWriteRefused { get; set; }

    /// <summary>When set, DeleteCustomProperty refuses this name and deletes nothing.</summary>
    public string? CustomDeleteRefused { get; set; }

    /// <summary>When true, writes and deletes answer success and change nothing (SOLIDWORKS ignoring them).</summary>
    public bool CustomIgnored { get; set; }

    /// <summary>Called after every write SOLIDWORKS takes, for a test to make something else happen at the same time.</summary>
    public Action? OnCustomWrite { get; set; }

    List<FakeCustomProperty> CustomScope(string configuration)
    {
        if (!CustomProps.TryGetValue(configuration, out var list)) CustomProps[configuration] = list = new List<FakeCustomProperty>();
        return list;
    }

    public void AddCustom(string configuration, string name, string value, CustomPropertyType type = CustomPropertyType.Text) =>
        CustomScope(configuration).Add(new FakeCustomProperty { Name = name, Type = type, Value = value });

    public IReadOnlyList<CustomPropertyFacts> CustomProperties(string configuration) =>
        CustomScope(configuration).Select(p => new CustomPropertyFacts(p.Name, p.Type, p.Value, ResolveCustom(configuration, p.Value))).ToList();

    public string? WriteCustomProperty(string configuration, string name, CustomPropertyType type, string value)
    {
        CustomCalls.Add($"write {configuration}/{name}");
        if (string.Equals(name, CustomWriteRefused, StringComparison.OrdinalIgnoreCase)) return "swCustomInfoAddResult_GenericFail";
        if (CustomIgnored) return null;
        var scope = CustomScope(configuration);
        var had = scope.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (had == null) scope.Add(new FakeCustomProperty { Name = name, Type = type, Value = value });
        else
        {
            had.Type = type;
            had.Value = value;
        }
        Document.Dirty = true;
        OnCustomWrite?.Invoke();
        return null;
    }

    public string? DeleteCustomProperty(string configuration, string name)
    {
        CustomCalls.Add($"delete {configuration}/{name}");
        if (string.Equals(name, CustomDeleteRefused, StringComparison.OrdinalIgnoreCase)) return "swCustomInfoDeleteResult_LinkedProp";
        if (CustomIgnored) return null;
        if (CustomScope(configuration).RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) == 0) return "swCustomInfoDeleteResult_NotPresent";
        Document.Dirty = true;
        return null;
    }

    /// <summary>$PRP:"name" from the same scope, then the file's (empty when neither has it); "SW-Mass@…" as the mass in g to two decimals.</summary>
    string ResolveCustom(string configuration, string text)
    {
        var lookup = CustomScope(configuration).Concat(configuration.Length == 0 ? new List<FakeCustomProperty>() : CustomScope("")).ToList();
        string resolved = Regex.Replace(text, "\\$PRP:\"([^\"]*)\"", m =>
            lookup.FirstOrDefault(p => string.Equals(p.Name, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase))?.Value ?? "");
        return Regex.Replace(resolved, "\"SW-Mass@[^\"]*\"", _ => (MassProperties?.MassG ?? 0).ToString("0.00", CultureInfo.InvariantCulture));
    }
}
