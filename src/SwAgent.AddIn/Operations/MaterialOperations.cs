using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the material operations share (design 1123, Material; plan 9.B): the databases, and materials as results report them.</summary>
public static class MaterialScopes
{
    /// <summary>The materials of the databases SOLIDWORKS uses, read now: a database edited since the last call is read as it is.</summary>
    public static MaterialLibrary Library(AddInServices services) => MaterialLibrary.Load(services.SolidWorks.MaterialDatabases());

    public static bool Same(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when a body's material is its own: named, and not its configuration's.</summary>
    public static bool IsOwn(BodyMaterialFacts body, MaterialFacts? configuration) =>
        body.Material.Length > 0 && !(configuration != null && Same(body.Material, configuration.Name) && Same(body.Database, configuration.Database));

    /// <summary>A configuration's material and its bodies', as results report them.</summary>
    public static ConfigurationMaterial Of(ISwDocument doc, string configuration, string active)
    {
        var material = doc.MaterialOf(configuration);
        return new ConfigurationMaterial
        {
            Configuration = configuration,
            Material = material?.Name,
            Database = material?.Database,
            Active = configuration == active,
            Bodies = doc.BodyMaterials(configuration).Select(b =>
            {
                bool own = IsOwn(b, material);
                return new BodyMaterial
                {
                    Body = b.Body,
                    Material = own ? b.Material : material?.Name,
                    Database = own ? b.Database : material?.Database,
                    Own = own,
                    VolumeMm3 = b.VolumeMm3,
                };
            }).ToList(),
        };
    }

    /// <summary>How a changed item shows a material: "AISI 1020 (solidworks materials)", or "" with none.</summary>
    public static string Shown(string? name, string? database) => string.IsNullOrEmpty(name) ? "" : $"{name} ({database})";
}

public sealed class MaterialListOperation : Operation<MaterialListRequest, MaterialListResult>
{
    readonly AddInServices _services;

    public MaterialListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override MaterialListResult Run(MaterialListRequest request, IOperationContext context)
    {
        var library = MaterialScopes.Library(_services);
        library.RequireDatabase(request.Database, "database");
        return new MaterialListResult
        {
            Databases = library.Paths.ToList(),
            Materials = library.Filter(request.Database, request.Classification, request.Match).ToList(),
            Unreadable = library.Unreadable.ToList(),
        };
    }

    /// <summary>Every material listed comes from a database listed.</summary>
    protected override void Verify(MaterialListRequest request, MaterialListResult result, IOperationContext context)
    {
        var names = new HashSet<string>(result.Databases.Select(MaterialDatabase.NameOf), StringComparer.OrdinalIgnoreCase);
        var stray = result.Materials.FirstOrDefault(m => !names.Contains(m.Database));
        if (stray != null)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{stray.Name} is listed from {stray.Database}, which is not among the databases read",
                new JsonObject { ["check"] = "database", ["material"] = stray.Name });
        }
    }
}

public sealed class MaterialGetOperation : Operation<MaterialGetRequest, MaterialGetResult>
{
    readonly AddInServices _services;

    public MaterialGetOperation(AddInServices services)
    {
        _services = services;
    }

    protected override MaterialGetResult Run(MaterialGetRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindPart(_services.SolidWorks, request.Document, Name);
        string active = doc.ActiveConfiguration();
        return new MaterialGetResult { Document = doc.Info(), Configurations = doc.ConfigurationNames().Select(c => MaterialScopes.Of(doc, c, active)).ToList() };
    }

    /// <summary>Each configuration read again has the same material.</summary>
    protected override void Verify(MaterialGetRequest request, MaterialGetResult result, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentKeys.Of(result.Document));
        if (!doc.ConfigurationNames().SequenceEqual(result.Configurations.Select(c => c.Configuration)))
            throw new SwAgentException(ErrorCode.VerificationFailed, "the part's configurations changed while they were read; ask again");
        foreach (var c in result.Configurations)
        {
            if (!MaterialScopes.Same(doc.MaterialOf(c.Configuration)?.Name, c.Material))
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the material of {c.Configuration} changed while it was read; ask again");
        }
    }
}

/// <summary>
/// material.set (design 1123, Material; plan 9.B): a part's material in its configurations, or its bodies' own. A model
/// change: guarded, recorded in the transaction, rebuilt once, checked by reading each material back and by weighing the
/// active configuration, and rolled back on any failure; Verify adds the rebuild-error check. One request runs at a time
/// on the UI thread, so what Check needs is held in fields.
/// </summary>
public sealed class MaterialSetOperation : ModelChangeOperation<MaterialSetRequest, MaterialSetResult>
{
    MaterialLibrary _library = MaterialLibrary.Load(Array.Empty<string>());
    MaterialEntry? _entry;
    List<string> _configurations = new List<string>();
    List<string> _bodies = new List<string>();
    string _active = "";

    public MaterialSetOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(MaterialSetRequest request) => request.Document;

    protected override MaterialSetResult Change(ISwDocument doc, MaterialSetRequest request, ModelTransaction tx, IOperationContext context)
    {
        if (request.Material == null) throw FeatureFacts.Invalid("material", "material: give a material's name (material.list lists them), or \"\" to remove it");
        _library = MaterialScopes.Library(Services);
        string name = request.Material.Trim();
        _entry = name.Length == 0 ? null : _library.Find(name, request.Database, "material");
        _configurations = Configurations(doc, request.Configurations);
        _bodies = Bodies(doc, request.Bodies);
        _active = doc.ActiveConfiguration();
        double massBefore = BodiesBefore == 0 ? 0 : doc.Mass()?.MassG ?? 0;
        string path = _entry == null ? "" : _library.PathOf(_entry.Database, _entry.Name)!;
        string value = _entry?.Name ?? "";
        string after = MaterialScopes.Shown(_entry?.Name, _entry?.Database);
        if (_bodies.Count == 0)
        {
            foreach (string c in _configurations)
            {
                var before = doc.MaterialOf(c);
                doc.SetMaterial(c, path, value);
                tx.Edited(new ChangedItem { Name = c, Property = "material", Before = MaterialScopes.Shown(before?.Name, before?.Database), After = after },
                    () => doc.SetMaterial(c, before == null ? "" : _library.PathOf(before.Database, before.Name) ?? before.Database, before?.Name ?? ""));
            }
        }
        else
        {
            SetBodies(doc, path, value, after, tx);
        }
        if (!doc.Rebuild(false)) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not rebuild {doc.Info().Title} after its material was set");
        context.Log.Info($"material.set: {(value.Length == 0 ? "removed the material" : value)} in {string.Join(", ", _configurations)}{(_bodies.Count == 0 ? "" : " of " + string.Join(", ", _bodies))} of {doc.Info().Title}");
        return new MaterialSetResult
        {
            Material = _entry,
            Configurations = _configurations.Select(c => MaterialScopes.Of(doc, c, _active)).ToList(),
            MassBeforeG = massBefore,
            MassAfterG = BodiesBefore == 0 ? 0 : doc.Mass()?.MassG ?? 0,
        };
    }

    /// <summary>
    /// The named bodies' own material, in each configuration: recorded per body with how to put its own back, or to
    /// remove it again when it had none (IBody2.SetMaterialProperty with "", measured by plan 9.B's live run).
    /// </summary>
    void SetBodies(ISwDocument doc, string path, string value, string after, ModelTransaction tx)
    {
        foreach (string c in _configurations)
        {
            var configuration = doc.MaterialOf(c);
            var facts = doc.BodyMaterials(c);
            foreach (string body in _bodies)
            {
                var had = facts.First(b => b.Body == body);
                bool own = MaterialScopes.IsOwn(had, configuration);
                string? refused = doc.SetBodyMaterial(c, body, path, value);
                if (refused != null)
                {
                    throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not set the material of the body {body} in {c}: {refused}",
                        new JsonObject { ["body"] = body, ["configuration"] = c, ["result"] = refused });
                }
                tx.Edited(new ChangedItem { Name = $"{body} ({c})", Property = "body_material", Before = own ? MaterialScopes.Shown(had.Material, had.Database) : "", After = after }, () =>
                {
                    string? back = own
                        ? doc.SetBodyMaterial(c, body, _library.PathOf(had.Database, had.Material) ?? had.Database, had.Material)
                        : doc.SetBodyMaterial(c, body, "", "");
                    if (back != null) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not give the body {body} its old material back in {c} ({back})");
                });
            }
        }
    }

    /// <summary>
    /// Design 1123: each configuration reads its material back, the active configuration is still active, and the active
    /// configuration's mass is checked when it was set. A configuration that is not active is checked by name and
    /// database only, as SOLIDWORKS gives mass properties for the active configuration only.
    /// </summary>
    protected override void Check(ISwDocument doc, MaterialSetRequest request, MaterialSetResult result)
    {
        string active = doc.ActiveConfiguration();
        if (active != _active)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the active configuration became {active}; it was {_active}",
                new JsonObject { ["check"] = "active_configuration", ["expected"] = _active, ["measured"] = active });
        }
        if (_bodies.Count == 0)
        {
            foreach (string c in _configurations)
            {
                var read = doc.MaterialOf(c);
                bool same = _entry == null ? read == null : read != null && MaterialScopes.Same(read.Name, _entry.Name) && MaterialScopes.Same(read.Database, _entry.Database);
                if (!same) throw Failed(c, read?.Name, read?.Database);
            }
        }
        else
        {
            CheckBodies(doc);
        }
        if (_configurations.Contains(_active)) CheckMass(doc, result);
    }

    /// <summary>Each named body reads back the material set, or, when it was removed, has none of its own.</summary>
    void CheckBodies(ISwDocument doc)
    {
        foreach (string c in _configurations)
        {
            var configuration = doc.MaterialOf(c);
            var facts = doc.BodyMaterials(c);
            foreach (string body in _bodies)
            {
                var read = facts.FirstOrDefault(b => b.Body == body);
                bool same = read != null && (_entry == null
                    ? !MaterialScopes.IsOwn(read, configuration)
                    : MaterialScopes.Same(read.Material, _entry.Name) && MaterialScopes.Same(read.Database, _entry.Database));
                if (!same) throw Failed(c, read?.Material, read?.Database, body);
            }
        }
    }

    SwAgentException Failed(string configuration, string? name, string? database, string? body = null)
    {
        string expected = _entry == null ? "none" : MaterialScopes.Shown(_entry.Name, _entry.Database);
        string measured = string.IsNullOrEmpty(name) ? "none" : MaterialScopes.Shown(name, database);
        var details = new JsonObject { ["check"] = "material", ["configuration"] = configuration, ["expected"] = expected, ["measured"] = measured };
        if (body != null) details["body"] = body;
        return new SwAgentException(ErrorCode.VerificationFailed,
            $"{(body == null ? "the configuration " + configuration : $"the body {body} in {configuration}")} failed its material check: expected {expected}, read back {measured}", details);
    }

    /// <summary>
    /// Design 1123: in the active configuration the mass is each body's volume times its material's density from the
    /// database, and with one material the density is the database's, both within 1e-6 relative (as model.mass). Not
    /// checked when a body has no material or one whose database gives no density: SOLIDWORKS then uses its own default.
    /// </summary>
    void CheckMass(ISwDocument doc, MaterialSetResult result)
    {
        if (BodiesBefore == 0) return;
        var mass = doc.Mass();
        if (mass == null) throw new SwAgentException(ErrorCode.VerificationFailed, $"SOLIDWORKS gave no mass properties for {doc.Info().Title} after its material was set", new JsonObject { ["check"] = "mass" });
        var configuration = doc.MaterialOf(_active);
        double expected = 0;
        var densities = new HashSet<double>();
        foreach (var b in doc.BodyMaterials(_active))
        {
            bool own = MaterialScopes.IsOwn(b, configuration);
            string? name = own ? b.Material : configuration?.Name;
            string? database = own ? b.Database : configuration?.Database;
            double? density = name == null ? null : _library.Filter(database, null, null).FirstOrDefault(m => MaterialScopes.Same(m.Name, name))?.DensityKgM3;
            if (density == null) return;
            expected += b.VolumeMm3 * density.Value * 1e-6;
            densities.Add(density.Value);
        }
        if (Math.Abs(mass.MassG - expected) > 1e-6 * Math.Max(1, expected))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"{doc.Info().Title} weighs {mass.MassG} g in {_active}, but its bodies' volumes at their materials' densities give {expected} g",
                new JsonObject { ["check"] = "mass", ["configuration"] = _active, ["expected"] = expected, ["measured"] = mass.MassG });
        }
        if (densities.Count == 1 && Math.Abs(mass.DensityKgM3 - densities.Single()) > 1e-6 * densities.Single())
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"SOLIDWORKS gives {doc.Info().Title} a density of {mass.DensityKgM3} kg/m³ in {_active}, but the database gives {densities.Single()}",
                new JsonObject { ["check"] = "density", ["configuration"] = _active, ["expected"] = densities.Single(), ["measured"] = mass.DensityKgM3 });
        }
        result.MassChecked.Add(_active);
    }

    /// <summary>Every configuration when none is named; else each named once, each one the part has.</summary>
    static List<string> Configurations(ISwDocument doc, List<string>? named)
    {
        if (named == null) return doc.ConfigurationNames().ToList();
        if (named.Count == 0) throw FeatureFacts.Invalid("configurations", "configurations: name at least one, or leave it out for every configuration");
        var list = new List<string>();
        for (int i = 0; i < named.Count; i++)
        {
            string c = ConfigurationFacts.Existing(doc, named[i], $"/configurations/{i}");
            if (list.Contains(c)) throw FeatureFacts.Invalid($"/configurations/{i}", $"/configurations/{i}: {c} is named twice");
            list.Add(c);
        }
        return list;
    }

    /// <summary>No bodies when none are named; else each named once, each a solid body of the part, by its own spelling.</summary>
    static List<string> Bodies(ISwDocument doc, List<string>? named)
    {
        if (named == null) return new List<string>();
        if (named.Count == 0) throw FeatureFacts.Invalid("bodies", "bodies: name at least one, or leave it out to set the part's material");
        var have = doc.BodyMaterials(doc.ActiveConfiguration()).Select(b => b.Body).ToList();
        var list = new List<string>();
        for (int i = 0; i < named.Count; i++)
        {
            string n = (named[i] ?? "").Trim();
            string? found = have.FirstOrDefault(h => string.Equals(h, n, StringComparison.OrdinalIgnoreCase));
            if (found == null)
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"/bodies/{i}: {doc.Info().Title} has no solid body '{n}'; it has {(have.Count == 0 ? "none" : string.Join(", ", have))}",
                    new JsonObject { ["field"] = $"/bodies/{i}", ["bodies"] = have.Select(h => (object?)h).ToList() });
            }
            if (list.Contains(found)) throw FeatureFacts.Invalid($"/bodies/{i}", $"/bodies/{i}: {found} is named twice");
            list.Add(found);
        }
        return list;
    }
}
