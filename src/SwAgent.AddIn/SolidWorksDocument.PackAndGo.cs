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

    // 12.D diagnostic pass (SOLIDWORKS 2027 SP0, 2026-12-02, run 20261202-141949-250): names listed first match the files written, in order, in all four packs.
    // 12.D diagnostic pass: nothing went dirty after listing; after writing, a packed assembly went clean->dirty, and its drawing too with include_drawings (a drawing or a part packed alone dirtied nothing; probe 20261202-143521-919 for the assembly alone).
    // 12.D probe 20261202-143521-919: while an open drawing of the assembly held a view view.create had rolled back, GetDocumentNames listed nothing for the assembly (and only the drawing with include_drawings); with a good view, all 11.
    // 12.D diagnostic pass: copies are written from memory (an unsaved cut was in the copy); the originals' bytes and write times are unchanged; parts are copied byte for byte, assemblies and drawings rewritten.
    // 12.D diagnostic pass: 0.73 s for 6 files (0.3-0.7 s each pack).
    // 12.D diagnostic pass: FlattenToSingleFolder = false alone puts each copy under folder\<its full source path without the drive> (FullStructure), and FolderStructureOption = MinimalFolders (1) changed nothing (extra pass, run 20261202-142415-109: top\, top\sub\ and side\ all landed under folder\<full path>; the copy opened with nothing missing). document.pack_and_go therefore refuses flatten: false.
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
