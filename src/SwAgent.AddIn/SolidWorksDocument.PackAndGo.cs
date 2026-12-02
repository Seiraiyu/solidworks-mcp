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
    public PackAndGoOutcome PackAndGo(string folder, bool includeDrawings)
    {
        var pack = Doc.Extension.GetPackAndGo()
            ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gave no Pack and Go for {Doc.GetTitle()} (IModelDocExtension.GetPackAndGo)");
        pack.IncludeDrawings = includeDrawings;
        pack.IncludeSimulationResults = false;
        pack.IncludeToolboxComponents = true;
        pack.IncludeSuppressed = true;
        pack.FlattenToSingleFolder = true;
        if (!pack.SetSaveToName(true, folder))
            throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS' Pack and Go refused the folder {folder} (IPackAndGo.SetSaveToName)");
        pack.GetDocumentNames(out object names);
        pack.GetDocumentSaveToNames(out object savedTo, out object _);
        var sources = Strings(names);
        var targets = Strings(savedTo);
        var statuses = Doc.Extension.SavePackAndGo(pack) is Array a
            ? a.Cast<object>().Select(o => Convert.ToInt32(o, CultureInfo.InvariantCulture)).ToList()
            : new List<int>();
        var files = new List<PackedFile>();
        for (int i = 0; i < sources.Count; i++)
            files.Add(new PackedFile(sources[i], i < targets.Count ? targets[i] : "", i < statuses.Count ? statuses[i] : 4));
        return new PackAndGoOutcome(files);
    }

    static List<string> Strings(object? o) => o is Array a ? a.Cast<object?>().Select(x => x as string ?? "").ToList() : new List<string>();
}
