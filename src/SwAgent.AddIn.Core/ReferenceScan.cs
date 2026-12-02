using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>A stored reference with where SOLIDWORKS finds it, and what that makes it.</summary>
public sealed class PairedReference
{
    public PairedReference(string stored, string? resolved, FileReferenceState state)
    {
        Stored = stored;
        Resolved = resolved;
        State = state;
    }

    public string Stored { get; }

    public string? Resolved { get; }

    public FileReferenceState State { get; }
}

/// <summary>
/// file.references' states (design 1125, What a document uses): each path a document stores, paired with the path
/// SOLIDWORKS finds for it by its search rules (ISldWorks.GetDocumentDependencies2 with search on, or what an open
/// document has loaded), is found when that is the stored path and on disk, substituted when it is another file of the
/// same name on disk, and missing when neither is on disk. Needs no SOLIDWORKS.
/// </summary>
public static class ReferenceStates
{
    /// <summary>
    /// Pairs <paramref name="stored"/> with <paramref name="resolved"/>: by position when the file names agree (SOLIDWORKS
    /// answers both in the same order), else the first unused resolved path of the same file name. A resolved path no
    /// stored one pairs with is added at the end as found (or missing), with itself as stored: an open document's
    /// reference added since it was last saved.
    /// </summary>
    public static List<PairedReference> Pair(IReadOnlyList<string> stored, IReadOnlyList<string> resolved, Func<string, bool> exists)
    {
        var used = new bool[resolved.Count];
        var list = new List<PairedReference>();
        for (int i = 0; i < stored.Count; i++)
        {
            int at = i < resolved.Count && !used[i] && FilePaths.SameName(stored[i], resolved[i]) ? i : -1;
            if (at < 0)
            {
                for (int j = 0; j < resolved.Count; j++)
                {
                    if (used[j] || !FilePaths.SameName(stored[i], resolved[j])) continue;
                    at = j;
                    break;
                }
            }
            if (at >= 0) used[at] = true;
            list.Add(State(stored[i], at >= 0 ? resolved[at] : null, exists));
        }
        for (int j = 0; j < resolved.Count; j++)
        {
            if (!used[j]) list.Add(State(resolved[j], resolved[j], exists));
        }
        return list;
    }

    static PairedReference State(string stored, string? resolved, Func<string, bool> exists)
    {
        if (resolved != null && exists(resolved))
            return new PairedReference(stored, resolved, FilePaths.Same(stored, resolved) ? FileReferenceState.Found : FileReferenceState.Substituted);
        if (exists(stored)) return new PairedReference(stored, stored, FileReferenceState.Found);
        return new PairedReference(stored, null, FileReferenceState.Missing);
    }
}

/// <summary>
/// When file.where_used stops reading (design 1125, Nothing hangs): at <paramref name="maxFiles"/> files read, or at
/// <see cref="Share"/> of the time from the start to the request's deadline, so it answers with what it found instead
/// of timing out. Reading the users again afterwards shares the same deadline: it stops at <see cref="CheckShare"/>,
/// leaving the rest for the read in flight and the answer, so scan and check together end before the deadline.
/// </summary>
public sealed class ScanBudget
{
    public const double Share = 0.8;

    public const double CheckShare = 0.95;

    readonly int _maxFiles;
    readonly Func<DateTime> _now;

    public ScanBudget(DateTime startUtc, DateTime deadlineUtc, int maxFiles, Func<DateTime> now)
    {
        _maxFiles = maxFiles;
        _now = now;
        var window = deadlineUtc - startUtc;
        StopAtUtc = startUtc + TimeSpan.FromTicks((long)(window.Ticks * Share));
        CheckStopAtUtc = startUtc + TimeSpan.FromTicks((long)(window.Ticks * CheckShare));
    }

    public DateTime StopAtUtc { get; }

    /// <summary>When reading the users again must stop.</summary>
    public DateTime CheckStopAtUtc { get; }

    /// <summary>True when no user may be read again: the check's share of the deadline is spent.</summary>
    public bool CheckMustStop() => _now() >= CheckStopAtUtc;

    /// <summary>max_files or deadline when the scan must stop before reading another file; null while it may go on.</summary>
    public string? StopReason(int filesRead) =>
        filesRead >= _maxFiles ? "max_files" : _now() >= StopAtUtc ? "deadline" : null;
}

/// <summary>The SOLIDWORKS files in the folders file.where_used scans, in the order it reads them. Needs no SOLIDWORKS.</summary>
public static class FolderScan
{
    static readonly string[] Order = { ".SLDASM", ".SLDDRW", ".SLDPRT" };

    /// <summary>
    /// Every .SLDASM, .SLDDRW and .SLDPRT in <paramref name="folders"/> (and their subfolders when
    /// <paramref name="recursive"/>), each once: assemblies first, then drawings, then parts (the files most likely to
    /// use another, so a scan stopped early has read them), each kind by path. SOLIDWORKS' lock files (~$…) are left
    /// out, and so is a subfolder that cannot be listed.
    /// </summary>
    public static List<string> Files(IEnumerable<string> folders, bool recursive)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        foreach (string folder in folders)
        {
            foreach (string file in List(folder, recursive))
            {
                if (Path.GetFileName(file).StartsWith("~$", StringComparison.Ordinal)) continue;
                if (Array.IndexOf(Order, Path.GetExtension(file).ToUpperInvariant()) < 0) continue;
                if (seen.Add(FilePaths.Normalise(file))) files.Add(file);
            }
        }
        return files
            .OrderBy(f => Array.IndexOf(Order, Path.GetExtension(f).ToUpperInvariant()))
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    static IEnumerable<string> List(string folder, bool recursive)
    {
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            string dir = pending.Pop();
            string[] files, dirs;
            try
            {
                files = Directory.GetFiles(dir);
                dirs = recursive ? Directory.GetDirectories(dir) : new string[0];
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                continue;
            }
            foreach (string f in files) yield return f;
            foreach (string d in dirs) pending.Push(d);
        }
    }
}

/// <summary>swExternalReferenceStatus_e by wire name (file.references' status).</summary>
public static class ExternalStatus
{
    public static string Name(int status) => status switch
    {
        0 => "broken",
        1 => "locked",
        3 => "in_context",
        4 => "out_of_context",
        5 => "dangling",
        _ => "status_" + status,
    };
}
