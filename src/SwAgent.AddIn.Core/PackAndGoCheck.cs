using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwAgent.AddIn.Core;

/// <summary>One document Pack and Go lists: its file, and where its copy goes (empty when Pack and Go does not copy it).</summary>
public sealed class PackCopy
{
    public PackCopy(string source, string copy)
    {
        Source = source;
        Copy = copy;
    }

    public string Source { get; }

    public string Copy { get; }
}

/// <summary>Where a reference a copy stores is found when the copy is opened without the originals in memory.</summary>
public enum PackReferenceState
{
    /// <summary>A copy in the folder, which SOLIDWORKS finds before the stored path.</summary>
    Inside,

    /// <summary>A document Pack and Go did not copy (Toolbox, or one it leaves out): the original is used.</summary>
    KeptOutside,

    /// <summary>Neither: the copy would open the original, or nothing.</summary>
    Outside,
}

/// <summary>One reference of one copy, and where it is found.</summary>
public sealed class PackReference
{
    public PackReference(string copy, string reference, PackReferenceState state, string? foundAt)
    {
        Copy = copy;
        Reference = reference;
        State = state;
        FoundAt = foundAt;
    }

    public string Copy { get; }

    public string Reference { get; }

    public PackReferenceState State { get; }

    /// <summary>The copy it resolves to when Inside; null otherwise.</summary>
    public string? FoundAt { get; }

    public override string ToString() => $"{Path.GetFileName(Copy)} -> {Reference} ({State}{(FoundAt == null ? "" : ", found at " + FoundAt)})";
}

/// <summary>What the check found.</summary>
public sealed class PackFindings
{
    /// <summary>Copies listed but not on disk, or empty.</summary>
    public List<string> Missing { get; } = new List<string>();

    /// <summary>Sources Pack and Go did not copy into the folder.</summary>
    public List<string> KeptOutside { get; } = new List<string>();

    public List<PackReference> References { get; } = new List<PackReference>();

    public IEnumerable<PackReference> Outside => References.Where(r => r.State == PackReferenceState.Outside);

    public bool Holds => Missing.Count == 0 && !Outside.Any();
}

/// <summary>
/// Design 1142, Pack and Go: a copy set checked on disk, with no SOLIDWORKS. A copy is missing when its file is not there
/// or is empty. Each reference a copy stores is looked for as SOLIDWORKS looks when the originals are not in memory:
/// - the copy at the stored path itself;
/// - else a copy of that file name in the referencing copy's own folder (8.B: a copy keeps its source's stored paths,
///   yet opens from its own folder);
/// - else a copy at the same relative path from the referencing copy as the reference had from its source (flatten off).
/// A reference to a document Pack and Go did not copy is kept outside; anything else is outside, and the check fails.
/// Measured by 12.D's diagnostic pass (run 20261202-141949-250): copies store their sources' paths, renamed copies store the new
/// names, and with the originals open, ResolvedReferences found the originals in memory; with the originals closed the flat copies
/// opened with nothing missing and every component from the folder.
/// </summary>
public static class PackAndGoCheck
{
    /// <summary>Whether <paramref name="path"/> is below <paramref name="folder"/>.</summary>
    public static bool Inside(string folder, string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    public static PackFindings Check(string folder, IReadOnlyList<PackCopy> copies, Func<string, long?> sizeOf, Func<string, IReadOnlyList<string>> storedReferences)
    {
        var findings = new PackFindings();
        var copied = copies.Where(c => Inside(folder, c.Copy)).ToList();
        foreach (var kept in copies.Where(c => !Inside(folder, c.Copy))) findings.KeptOutside.Add(kept.Source);
        foreach (var c in copied)
        {
            long? size = sizeOf(c.Copy);
            if (size == null || size.Value <= 0) findings.Missing.Add(c.Copy);
        }
        foreach (var c in copied.Where(c => !findings.Missing.Contains(c.Copy)))
        {
            foreach (var reference in storedReferences(c.Copy)) findings.References.Add(Find(c, reference, copied, findings.KeptOutside));
        }
        return findings;
    }

    static PackReference Find(PackCopy from, string reference, IReadOnlyList<PackCopy> copied, IReadOnlyList<string> kept)
    {
        var exact = copied.FirstOrDefault(t => Same(t.Copy, reference));
        if (exact != null) return new PackReference(from.Copy, reference, PackReferenceState.Inside, exact.Copy);
        string dir = Path.GetDirectoryName(from.Copy)!;
        string name = Path.GetFileName(reference);
        var beside = copied.FirstOrDefault(t => Same(Path.GetDirectoryName(t.Copy)!, dir) && string.Equals(Path.GetFileName(t.Copy), name, StringComparison.OrdinalIgnoreCase));
        if (beside != null) return new PackReference(from.Copy, reference, PackReferenceState.Inside, beside.Copy);
        string relative = Relative(Path.GetDirectoryName(from.Source)!, reference);
        if (!Path.IsPathRooted(relative))
        {
            string there = Path.GetFullPath(Path.Combine(dir, relative));
            var moved = copied.FirstOrDefault(t => Same(t.Copy, there));
            if (moved != null) return new PackReference(from.Copy, reference, PackReferenceState.Inside, moved.Copy);
        }
        if (kept.Any(k => Same(k, reference))) return new PackReference(from.Copy, reference, PackReferenceState.KeptOutside, null);
        return new PackReference(from.Copy, reference, PackReferenceState.Outside, null);
    }

    static bool Same(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="path"/> relative to <paramref name="fromFolder"/>, or the full path when there is none (another
    /// drive). Path.GetRelativePath is not on .NET Framework.
    /// </summary>
    static string Relative(string fromFolder, string path)
    {
        var from = new Uri(Path.GetFullPath(fromFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
        var to = new Uri(Path.GetFullPath(path));
        var relative = from.MakeRelativeUri(to);
        return relative.IsAbsoluteUri ? Path.GetFullPath(path) : Uri.UnescapeDataString(relative.ToString()).Replace('/', Path.DirectorySeparatorChar);
    }
}
