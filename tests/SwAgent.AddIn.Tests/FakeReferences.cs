using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwAgent.AddIn.Tests;

/// <summary>file.references and file.where_used as SOLIDWORKS answers them on files and on open documents (design 1125).</summary>
sealed partial class FakeSolidWorks
{
    /// <summary>What each file on disk stores for the documents it uses itself, by path.</summary>
    public Dictionary<string, List<string>> Disk { get; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Files SOLIDWORKS reads nothing from (damaged, or not a SOLIDWORKS file).</summary>
    public HashSet<string> Damaged { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every DirectReferences call, in order.</summary>
    public List<(string Path, bool Search)> DirectReads { get; } = new List<(string, bool)>();

    /// <summary>Called on every DirectReferences call with its path, before it answers (a test's clock moves on).</summary>
    public Action<string>? OnDirectRead { get; set; }

    public IReadOnlyList<string>? DirectReferences(string path, bool search)
    {
        DirectReads.Add((path, search));
        OnDirectRead?.Invoke(path);
        if (Damaged.Contains(path) || !Disk.TryGetValue(path, out var stored) || stored.Count == 0) return null;
        return search ? stored.Select(s => Search(path, s)).ToList() : stored.ToList();
    }

    /// <summary>
    /// SOLIDWORKS' search rules as far as the tests need them: a file of the same name beside the file that uses it,
    /// else the stored path (the real rules look in memory and the File Locations first).
    /// </summary>
    public static string Search(string user, string stored)
    {
        string beside = Path.Combine(Path.GetDirectoryName(user)!, Path.GetFileName(stored));
        return File.Exists(beside) ? beside : stored;
    }

    public IReadOnlyList<string> VersionHistory(string path) =>
        Damaged.Contains(path) || !File.Exists(path) ? new List<string>() : new List<string> { "sldworks [35.0]" };
}

sealed partial class FakeDocument
{
    /// <summary>The paths it names in memory for the documents it uses itself (DirectReferences with search off).</summary>
    public List<string> MemoryReferences { get; } = new List<string>();

    /// <summary>Where SOLIDWORKS loaded those from (DirectReferences with search on); <see cref="MemoryReferences"/> when null.</summary>
    public List<string>? MemoryResolved { get; set; }

    public IReadOnlyList<string> DirectReferences(bool search) =>
        (search && MemoryResolved != null ? MemoryResolved : MemoryReferences).ToList();

    /// <summary>What ExternalReferences answers.</summary>
    public List<ExternalFileReference> Externals { get; } = new List<ExternalFileReference>();

    public IReadOnlyList<ExternalFileReference> ExternalReferences() => Externals.ToList();
}
