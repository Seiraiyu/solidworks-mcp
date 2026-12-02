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
