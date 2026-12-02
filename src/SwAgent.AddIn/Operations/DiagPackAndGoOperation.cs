using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// diag.pack_and_go (plan 12.D's diagnostic pass): one Pack and Go, names first, then written, with everything 12.D
/// needs to know read back raw. Logged before SOLIDWORKS is asked. It opens and closes nothing, and leaves the copies.
/// </summary>
public sealed class DiagPackAndGoOperation : Operation<DiagPackAndGoRequest, DiagPackAndGoResult>
{
    readonly AddInServices _services;
    List<string> _openBefore = new List<string>();

    public DiagPackAndGoOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DiagPackAndGoResult Run(DiagPackAndGoRequest request, IOperationContext context)
    {
        DiagGate.Require(_services);
        var sw = _services.SolidWorks;
        var doc = DocumentLocator.Find(sw, request.Document);
        if (string.IsNullOrWhiteSpace(request.Folder) || !Path.IsPathRooted(request.Folder))
            throw new SwAgentException(ErrorCode.InvalidArgument, $"folder must be a full path, not '{request.Folder}'", new JsonObject { ["field"] = "/folder" });
        string folder = Path.GetFullPath(request.Folder);
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{folder} is not empty; the diagnostic writes only into a new or empty folder", new JsonObject { ["field"] = "/folder" });
        var spec = new PackAndGoSpec
        {
            Folder = folder, IncludeDrawings = request.IncludeDrawings ?? false, Flatten = request.Flatten ?? true, Prefix = request.Prefix ?? "", Suffix = request.Suffix ?? "",
        };
        var flags = Flags(sw);
        _openBefore = flags.Keys.ToList();
        var result = new DiagPackAndGoResult();
        context.Log.Info($"{Name}: listing names for {doc.Info().Title} into {folder} (drawings {spec.IncludeDrawings}, flatten {spec.Flatten}, prefix '{spec.Prefix}', suffix '{spec.Suffix}')");
        var names = doc.PackAndGoNames(spec);
        result.Names.AddRange(names.Select(n => new DiagPackName { Source = n.Source, Target = n.Target }));
        var afterNames = Flags(sw);
        result.DirtyAfterNames.AddRange(Changed(flags, afterNames));
        var originals = names.Select(n => n.Source).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(p => p, Stamp, StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(folder);
        context.Log.Info($"{Name}: SavePackAndGo, {names.Count} document(s)");
        var clock = Stopwatch.StartNew();
        var outcome = doc.PackAndGo(spec);
        result.Seconds = Math.Round(clock.Elapsed.TotalSeconds, 2);
        result.DirtyAfterSave.AddRange(Changed(afterNames, Flags(sw)));
        result.NamesMatch = outcome.Files.Select(f => f.SavedTo).SequenceEqual(names.Select(n => n.Target), StringComparer.OrdinalIgnoreCase);
        foreach (var f in outcome.Files)
        {
            var file = new DiagPackFile { Source = f.Source, SavedTo = f.SavedTo, Status = PackAndGoStatus.Name(f.Status) };
            if (f.SavedTo.Length > 0 && File.Exists(f.SavedTo))
            {
                file.Bytes = new FileInfo(f.SavedTo).Length;
                file.Stored.AddRange(sw.StoredReferences(f.SavedTo));
                file.Resolved.AddRange(sw.ResolvedReferences(f.SavedTo));
                if (File.Exists(f.Source))
                {
                    file.SourceBytes = new FileInfo(f.Source).Length;
                    file.SameBytes = SameBytes(f.Source, f.SavedTo, context);
                }
            }
            result.Files.Add(file);
        }
        foreach (var o in originals)
        {
            var now = Stamp(o.Key);
            result.Originals.Add($"{o.Key}: bytes {o.Value.Bytes}->{now.Bytes}, written {o.Value.Written:O}->{now.Written:O}");
        }
        context.Log.Info($"{Name}: {result.Files.Count} file(s) in {result.Seconds} s; names match {result.NamesMatch}; dirty after names [{string.Join(", ", result.DirtyAfterNames)}], after save [{string.Join(", ", result.DirtyAfterSave)}]");
        return result;
    }

    static Dictionary<string, bool> Flags(ISolidWorksApplication sw)
    {
        var flags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in sw.Documents().Select(d => d.Info())) flags[DocumentKeys.Of(info)] = info.Dirty;
        return flags;
    }

    static IEnumerable<string> Changed(Dictionary<string, bool> before, Dictionary<string, bool> after) =>
        after.Where(a => before.TryGetValue(a.Key, out var was) && was != a.Value)
            .Select(a => $"{a.Key}: {(before[a.Key] ? "dirty" : "clean")}->{(a.Value ? "dirty" : "clean")}")
            .ToList();

    /// <summary>
    /// Whether two files hold the same bytes; null when either cannot be read. SOLIDWORKS 2027 holds an open document's file
    /// so that a plain read is refused (12.D's first diagnostic run), so both are read sharing read and write.
    /// </summary>
    static bool? SameBytes(string a, string b, IOperationContext context)
    {
        try
        {
            return Read(a).SequenceEqual(Read(b));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            context.Log.Warn($"diag.pack_and_go: could not compare {a} with {b}: {e.Message}");
            return null;
        }
    }

    static byte[] Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    static (long Bytes, DateTime Written) Stamp(string path)
    {
        var f = new FileInfo(path);
        return f.Exists ? (f.Length, f.LastWriteTimeUtc) : (-1, DateTime.MinValue);
    }

    /// <summary>The diagnostic opens and closes nothing.</summary>
    protected override void Verify(DiagPackAndGoRequest request, DiagPackAndGoResult result, IOperationContext context)
    {
        var now = Flags(_services.SolidWorks).Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        var before = _openBefore.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        if (!now.SequenceEqual(before, StringComparer.OrdinalIgnoreCase))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the diagnostic changed the open documents: before {string.Join(", ", before)}; now {string.Join(", ", now)}");
        }
    }
}
