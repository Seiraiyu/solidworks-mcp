using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

internal sealed partial class SolidWorksDocument
{
    public IReadOnlyList<PackAndGoName> PackAndGoNames(PackAndGoSpec spec)
    {
        var (sources, targets) = Names(Prepared(spec));
        return sources.Select((s, i) => new PackAndGoName(s, i < targets.Count ? targets[i] : "")).ToList();
    }

    public PackAndGoOutcome PackAndGo(PackAndGoSpec spec)
    {
        var pack = Prepared(spec);
        var (sources, targets) = Names(pack);
        var statuses = Doc.Extension.SavePackAndGo(pack) is Array a
            ? a.Cast<object>().Select(o => Convert.ToInt32(o, CultureInfo.InvariantCulture)).ToList()
            : new List<int>();
        var files = new List<PackedFile>();
        for (int i = 0; i < sources.Count; i++)
            files.Add(new PackedFile(sources[i], i < targets.Count ? targets[i] : "", i < statuses.Count ? statuses[i] : 4));
        return new PackAndGoOutcome(files);
    }

    /// <summary>A fresh Pack and Go, set from <paramref name="spec"/>: strings and flags only.</summary>
    SolidWorks.Interop.sldworks.PackAndGo Prepared(PackAndGoSpec spec)
    {
        var pack = Doc.Extension.GetPackAndGo()
            ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gave no Pack and Go for {Doc.GetTitle()} (IModelDocExtension.GetPackAndGo)");
        pack.IncludeDrawings = spec.IncludeDrawings;
        pack.IncludeSimulationResults = false;
        pack.IncludeToolboxComponents = spec.IncludeToolbox;
        pack.IncludeSuppressed = true;
        pack.FlattenToSingleFolder = spec.Flatten;
        if (!pack.SetSaveToName(true, spec.Folder))
            throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS' Pack and Go refused the folder {spec.Folder} (IPackAndGo.SetSaveToName)");
        if (spec.Prefix.Length > 0) pack.AddPrefix = spec.Prefix;
        if (spec.Suffix.Length > 0) pack.AddSuffix = spec.Suffix;
        return pack;
    }

    static (List<string> Sources, List<string> Targets) Names(SolidWorks.Interop.sldworks.PackAndGo pack)
    {
        pack.GetDocumentNames(out object names);
        pack.GetDocumentSaveToNames(out object savedTo, out object _);
        return (Strings(names), Strings(savedTo));
    }

    static List<string> Strings(object? o) => o is Array a ? a.Cast<object?>().Select(x => x as string ?? "").ToList() : new List<string>();
}
