using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>A solid body of a fake part (plan 9.B): its name, its volume, and its own material per configuration.</summary>
sealed class FakeBody
{
    public string Name { get; set; } = "";

    public double VolumeMm3 { get; set; }

    public Dictionary<string, (string Database, string Name)> Own { get; } = new Dictionary<string, (string Database, string Name)>(StringComparer.Ordinal);
}

/// <summary>A fake part's materials (plan 9.B): each configuration's, each body's own, and the mass they give the active configuration.</summary>
sealed partial class FakeDocument
{
    /// <summary>Each configuration's material (database name, material name); absent with none.</summary>
    public Dictionary<string, (string Database, string Name)> Materials { get; } = new Dictionary<string, (string Database, string Name)>(StringComparer.Ordinal);

    /// <summary>The solid bodies the material seams see. When there are any, SolidBodyCount counts them and Mass weighs them.</summary>
    public List<FakeBody> SolidBodyList { get; } = new List<FakeBody>();

    /// <summary>Each material's density by name, kg/m³, as SOLIDWORKS takes it from its database.</summary>
    public Dictionary<string, double> Densities { get; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every write asked for: "part configuration=path/name" or "body configuration/body=path/name".</summary>
    public List<string> MaterialCalls { get; } = new List<string>();

    /// <summary>When true, SetMaterial and SetBodyMaterial answer as if they took the write, and change nothing.</summary>
    public bool MaterialIgnored { get; set; }

    /// <summary>When set, SetBodyMaterial refuses this body.</summary>
    public string? BodyMaterialRefused { get; set; }

    /// <summary>What the mass Mass reports is multiplied by: 1 is exact; anything else makes the mass check fail.</summary>
    public double MassFactor { get; set; } = 1;

    public MaterialFacts? MaterialOf(string configuration) =>
        Document.Type == DocumentType.Part && Materials.TryGetValue(configuration, out var m) ? new MaterialFacts(m.Name, m.Database) : null;

    public void SetMaterial(string configuration, string databasePath, string name)
    {
        MaterialCalls.Add($"part {configuration}={databasePath}/{name}");
        if (MaterialIgnored) return;
        if (name.Length == 0) Materials.Remove(configuration);
        else Materials[configuration] = (MaterialDatabase.NameOf(databasePath), name);
        Document.Dirty = true;
    }

    public IReadOnlyList<BodyMaterialFacts> BodyMaterials(string configuration) =>
        SolidBodyList.Select(b => b.Own.TryGetValue(configuration, out var own)
            ? new BodyMaterialFacts(b.Name, own.Name, own.Database, b.VolumeMm3)
            : new BodyMaterialFacts(b.Name, "", "", b.VolumeMm3)).ToList();

    public string? SetBodyMaterial(string configuration, string body, string databasePath, string name)
    {
        MaterialCalls.Add($"body {configuration}/{body}={databasePath}/{name}");
        if (string.Equals(body, BodyMaterialRefused, StringComparison.Ordinal)) return "swBodyMaterialApplicationError_ReadOnly";
        var b = SolidBodyList.FirstOrDefault(x => x.Name == body);
        if (b == null) return "no_such_body";
        if (MaterialIgnored) return null;
        if (name.Length == 0) b.Own.Remove(configuration);
        else b.Own[configuration] = (MaterialDatabase.NameOf(databasePath), name);
        Document.Dirty = true;
        return null;
    }

    /// <summary>
    /// The active configuration's mass from its bodies, or null with none: each body's volume at its own material's
    /// density, else its configuration's, else 1000 kg/m³ (SOLIDWORKS' density with no material).
    /// </summary>
    ModelMassResult? MaterialMass()
    {
        if (SolidBodyList.Count == 0) return null;
        double volume = 0, mass = 0;
        foreach (var b in SolidBodyList)
        {
            string? material = b.Own.TryGetValue(Active, out var own) ? own.Name : Materials.TryGetValue(Active, out var m) ? m.Name : null;
            double density = material != null && Densities.TryGetValue(material, out double d) ? d : 1000;
            volume += b.VolumeMm3;
            mass += b.VolumeMm3 * density * 1e-6;
        }
        mass *= MassFactor;
        return new ModelMassResult { VolumeMm3 = volume, MassG = mass, DensityKgM3 = volume > 0 ? mass / volume * 1e6 : 0 };
    }
}
