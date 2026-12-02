using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwAgent.AddIn.Tests;

sealed partial class FakeDocument
{
    /// <summary>Each Pack and Go: the folder and whether drawings were included.</summary>
    public List<(string Folder, bool Drawings)> PackedTo { get; } = new List<(string, bool)>();

    /// <summary>Pack and Go's status for a file, by file name; 0 (succeed) when not listed.</summary>
    public Dictionary<string, int> PackStatus { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs after Pack and Go (a test's way to make SOLIDWORKS misbehave).</summary>
    public Action? Packed { get; set; }

    /// <summary>As SOLIDWORKS packs: the document's own file and every used file, flat, into the folder.</summary>
    public PackAndGoOutcome PackAndGo(string folder, bool includeDrawings)
    {
        PackedTo.Add((folder, includeDrawings));
        var files = new List<PackedFile>();
        foreach (var source in new[] { Document.Path ?? Document.Title }.Concat(Uses))
        {
            string name = Path.GetFileName(source);
            string to = Path.Combine(folder, name);
            int status = PackStatus.TryGetValue(name, out var s) ? s : PackAndGoStatus.Succeed;
            if (status == PackAndGoStatus.Succeed)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(to, "packed " + name);
            }
            files.Add(new PackedFile(source, to, status));
        }
        Packed?.Invoke();
        return new PackAndGoOutcome(files);
    }
}
