using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>Paths as file.references and file.where_used compare them: full, without a trailing separator, case-insensitive.</summary>
public static class FilePaths
{
    public static string Normalise(string path) => Path.GetFullPath(path.Trim()).TrimEnd('\\', '/');

    public static bool Same(string a, string b) => string.Equals(Normalise(a), Normalise(b), StringComparison.OrdinalIgnoreCase);

    public static bool SameName(string a, string b) => string.Equals(Path.GetFileName(a.Trim()), Path.GetFileName(b.Trim()), StringComparison.OrdinalIgnoreCase);
}

/// <summary>A file that uses the file asked about: how it names it, and the way down to it.</summary>
public sealed class WhereUsedHit
{
    public WhereUsedHit(string file, string stored, WhereUsedMatch match, WhereUsedVia via, IReadOnlyList<string> chain)
    {
        File = file;
        Stored = stored;
        Match = match;
        Via = via;
        Chain = chain;
    }

    public string File { get; }

    /// <summary>The path <see cref="File"/> stores for the next file of <see cref="Chain"/>.</summary>
    public string Stored { get; }

    public WhereUsedMatch Match { get; }

    public WhereUsedVia Via { get; }

    /// <summary>From <see cref="File"/> down to the file asked about, both included.</summary>
    public IReadOnlyList<string> Chain { get; }
}

/// <summary>
/// What each scanned file stores, and who uses a file through it (design 1125, Where a file is used). A file uses the
/// target directly when it stores the target's path (stored_path) or, failing that, another path with the target's file
/// name (same_name: SOLIDWORKS would load the target for it if that path were missing). It uses it through another
/// scanned file when it uses, the same way, a file that uses the target; each such user is found once, by the shortest
/// chain, and cycles end where they meet a file already found. Needs no SOLIDWORKS.
/// </summary>
public sealed class ReferenceGraph
{
    readonly Dictionary<string, (string File, List<string> Stored)> _files = new Dictionary<string, (string, List<string>)>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Records what <paramref name="file"/> stores; a second call for the same file replaces the first.</summary>
    public void Add(string file, IEnumerable<string> stored)
    {
        _files[FilePaths.Normalise(file)] = (file, stored.Where(s => !string.IsNullOrWhiteSpace(s)).ToList());
    }

    public int Count => _files.Count;

    /// <summary>What <paramref name="file"/> stores, or null when it was not added.</summary>
    public IReadOnlyList<string>? StoredBy(string file) => _files.TryGetValue(FilePaths.Normalise(file), out var f) ? f.Stored : null;

    /// <summary>Every file that uses <paramref name="target"/>: the direct users sorted by path, then those through them, nearest first.</summary>
    public List<WhereUsedHit> UsersOf(string target)
    {
        var hits = new List<WhereUsedHit>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { FilePaths.Normalise(target) };
        foreach (var hit in UsersOfOne(target, seen).OrderBy(h => h.File, StringComparer.OrdinalIgnoreCase))
        {
            hits.Add(new WhereUsedHit(hit.File, hit.Stored, hit.Match, WhereUsedVia.Direct, new[] { hit.File, target }));
        }
        var queue = new Queue<WhereUsedHit>(hits);
        while (queue.Count > 0)
        {
            var user = queue.Dequeue();
            foreach (var hit in UsersOfOne(user.File, seen).OrderBy(h => h.File, StringComparer.OrdinalIgnoreCase))
            {
                var through = new WhereUsedHit(hit.File, hit.Stored, hit.Match, WhereUsedVia.Through, new[] { hit.File }.Concat(user.Chain).ToList());
                hits.Add(through);
                queue.Enqueue(through);
            }
        }
        return hits;
    }

    /// <summary>The files not yet <paramref name="seen"/> that store <paramref name="used"/>, by path first, else by name; adds them to seen.</summary>
    List<WhereUsedHit> UsersOfOne(string used, HashSet<string> seen)
    {
        var found = new List<WhereUsedHit>();
        foreach (var entry in _files)
        {
            if (seen.Contains(entry.Key)) continue;
            string? exact = entry.Value.Stored.FirstOrDefault(s => FilePaths.Same(s, used));
            string? named = exact == null ? entry.Value.Stored.FirstOrDefault(s => FilePaths.SameName(s, used)) : null;
            if (exact == null && named == null) continue;
            found.Add(new WhereUsedHit(entry.Value.File, exact ?? named!, exact != null ? WhereUsedMatch.StoredPath : WhereUsedMatch.SameName, WhereUsedVia.Direct, Array.Empty<string>()));
        }
        foreach (var hit in found) seen.Add(FilePaths.Normalise(hit.File));
        return found;
    }
}
