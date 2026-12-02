using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwAgent.AddIn.Tests;

sealed partial class FakeDocument
{
    /// <summary>Each Pack and Go that wrote: the folder and whether drawings were included.</summary>
    public List<(string Folder, bool Drawings)> PackedTo { get; } = new List<(string, bool)>();

    /// <summary>Each spec Pack and Go wrote with.</summary>
    public List<PackAndGoSpec> PackSpecs { get; } = new List<PackAndGoSpec>();

    /// <summary>How many times the names were asked for.</summary>
    public int PackNamesAsked { get; private set; }

    /// <summary>Pack and Go's status for a file, by file name; 0 (succeed) when not listed.</summary>
    public Dictionary<string, int> PackStatus { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Files Pack and Go does not copy (Toolbox), by file name: listed with no target.</summary>
    public HashSet<string> PackKeeps { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs after Pack and Go (a test's way to make SOLIDWORKS misbehave).</summary>
    public Action? Packed { get; set; }

    /// <summary>Drawings Pack and Go finds of this document: listed and copied only with include_drawings.</summary>
    public List<string> PackDrawings { get; } = new List<string>();

    IEnumerable<string> PackSources(PackAndGoSpec spec) =>
        new[] { Document.Path ?? Document.Title }.Concat(Uses).Concat(spec.IncludeDrawings ? PackDrawings : Enumerable.Empty<string>());

    /// <summary>
    /// As SOLIDWORKS 2027 SP0 names a copy: prefix + name + suffix, flat, or unflattened under the folder at the source's
    /// full path without the drive (12.D passes, run 20261202-142415-109).
    /// </summary>
    string PackTarget(PackAndGoSpec spec, string source)
    {
        if (PackKeeps.Contains(Path.GetFileName(source))) return "";
        string renamed = spec.Prefix + Path.GetFileNameWithoutExtension(source) + spec.Suffix + Path.GetExtension(source);
        if (spec.Flatten || !Path.IsPathRooted(source)) return Path.Combine(spec.Folder, renamed);
        string dir = Path.GetDirectoryName(Path.GetFullPath(source))!;
        string withoutDrive = dir.Substring(Path.GetPathRoot(dir)!.Length);
        return Path.Combine(spec.Folder, withoutDrive, renamed);
    }

    /// <summary>When set, the names Pack and Go lists instead of the document and what it uses (a test's way to make SOLIDWORKS misbehave).</summary>
    public List<PackAndGoName>? PackNamesOverride { get; set; }

    public IReadOnlyList<PackAndGoName> PackAndGoNames(PackAndGoSpec spec)
    {
        PackNamesAsked++;
        if (PackNamesOverride != null) return PackNamesOverride;
        return PackSources(spec).Select(s => new PackAndGoName(s, PackTarget(spec, s))).ToList();
    }

    public PackAndGoOutcome PackAndGo(PackAndGoSpec spec)
    {
        PackedTo.Add((spec.Folder, spec.IncludeDrawings));
        PackSpecs.Add(spec);
        var files = new List<PackedFile>();
        foreach (var source in PackSources(spec))
        {
            string to = PackTarget(spec, source);
            string name = Path.GetFileName(source);
            int status = PackStatus.TryGetValue(name, out var s) ? s : PackAndGoStatus.Succeed;
            if (status == PackAndGoStatus.Succeed && to.Length > 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.WriteAllText(to, "packed " + name);
            }
            files.Add(new PackedFile(source, to, status));
        }
        Packed?.Invoke();
        return new PackAndGoOutcome(files);
    }
}
