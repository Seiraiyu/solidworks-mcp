using System;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

namespace SwAgent.AddIn;

/// <summary>An external reference of an open document: the file, the feature that holds it, its swExternalReferenceStatus_e, and the configuration it names.</summary>
public sealed class ExternalFileReference
{
    public ExternalFileReference(string model, string feature, int status, string? configuration)
    {
        Model = model;
        Feature = feature;
        Status = status;
        Configuration = configuration;
    }

    /// <summary>Full path of the referenced file.</summary>
    public string Model { get; }

    public string Feature { get; }

    public int Status { get; }

    /// <summary>The referenced file's configuration it uses; null when it names none.</summary>
    public string? Configuration { get; }
}

/// <summary>
/// What file.references and file.where_used need of an open document (design 1125, References and where-used). On
/// SOLIDWORKS 2027 SP0 (35.0.0, 10.C diagnostic pass and live run): GetDependencies2 answers name (without extension)
/// and path in turns, with the paths it loaded, search on or off; IModelDocExtension.ListExternalFileReferences2 names a
/// derived part's base part with its feature, status (out_of_context once open) and configuration.
/// </summary>
internal sealed partial class SolidWorksDocument
{
    public IReadOnlyList<string> DirectReferences(bool search) =>
        Doc.GetDependencies2(false, search, false) is object[] pairs ? SolidWorksApplication.Paths(pairs) : new List<string>();

    public IReadOnlyList<ExternalFileReference> ExternalReferences()
    {
        var list = new List<ExternalFileReference>();
        if (Doc.Extension.ListExternalFileReferencesCount() <= 0) return list;
        Doc.Extension.ListExternalFileReferences2(out object models, out _, out object features, out _, out object statuses, out _, out _, out _, out object configurations);
        if (!(models is Array paths)) return list;
        for (int i = 0; i < paths.Length; i++)
        {
            if (!(paths.GetValue(i) is string model) || model.Length == 0) continue;
            string? configuration = At(configurations, i) as string;
            list.Add(new ExternalFileReference(model, At(features, i) as string ?? "", Convert.ToInt32(At(statuses, i) ?? -1),
                string.IsNullOrEmpty(configuration) ? null : configuration));
        }
        return list;
    }

    static object? At(object? array, int i) => array is Array a && i < a.Length ? a.GetValue(i) : null;
}
