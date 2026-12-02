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
/// document.pack_and_go (design 1142, plan 12.D): a saved document and what it uses, copied into a folder by Pack and Go
/// on the seam 8.B made. Every refusal is made before anything is written: the names come first. Checked on disk with
/// PackAndGoCheck, and the originals' sizes and times read back. A failure deletes every file the call wrote.
/// SOLIDWORKS 2027 marks a packed assembly, and its drawing with include_drawings, dirty (8.B, 12.D passes), and the API cannot
/// clear that; they are listed in marked_dirty, never
/// saved or reloaded behind the user (Deviation 2, as export.flat_pattern does).
/// </summary>
public sealed class DocumentPackAndGoOperation : Operation<DocumentPackAndGoRequest, DocumentPackAndGoResult>
{
    readonly AddInServices _services;
    Dictionary<string, (long Bytes, DateTime Written)> _originals = new Dictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);

    public DocumentPackAndGoOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentPackAndGoResult Run(DocumentPackAndGoRequest request, IOperationContext context)
    {
        var sw = _services.SolidWorks;
        var doc = DocumentLocator.Find(sw, request.Document);
        var info = doc.Info();
        var used = DocumentUse.Used(sw, doc).Select(d => d.Info()).ToList();
        PackAndGoRules.RefusePlatform(info, used);
        PackAndGoRules.RefuseUnsaved(info, used, _services.Runtime.ImportedParts.Contains);
        string folder = PackAndGoRules.Folder(request.Folder);
        bool flatten = PackAndGoRules.Flatten(request.Flatten);
        string prefix = PackAndGoRules.Affix(request.Prefix, "prefix");
        string suffix = PackAndGoRules.Affix(request.Suffix, "suffix");
        PackAndGoRules.RefuseSourceFolder(folder, info.Path!, prefix, suffix);
        var spec = new PackAndGoSpec
        {
            Folder = folder, IncludeDrawings = request.IncludeDrawings ?? false, Flatten = flatten, Prefix = prefix, Suffix = suffix, IncludeToolbox = false,
        };
        var dirtyBefore = new HashSet<string>(sw.Documents().Select(d => d.Info()).Where(i => i.Dirty).Select(DocumentKeys.Of), StringComparer.OrdinalIgnoreCase);
        var names = doc.PackAndGoNames(spec);
        // 12.D live run 20261202-143026-874: SOLIDWORKS listed no documents for a saved assembly; packing then wrote nothing and
        // every check held. The document's own copy must be among the names, or nothing is written.
        if (!names.Any(n => string.Equals(Path.GetFullPath(n.Source), Path.GetFullPath(info.Path!), StringComparison.OrdinalIgnoreCase) && PackAndGoCheck.Inside(folder, n.Target)))
        {
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"SOLIDWORKS' Pack and Go did not list {Path.GetFileName(info.Path)} itself among the {names.Count} document(s) it would copy ({string.Join(", ", names.Select(n => Path.GetFileName(n.Source)))}); nothing was written",
                new JsonObject { ["listed"] = names.Select(n => (object?)n.Source).ToList() });
        }
        // PR #85 review: Pack and Go copies every listed document from memory, and with include_drawings it lists drawings
        // the document does not use. Every open document among the names is held to the same rule, before anything is written.
        var sources = new HashSet<string>(names.Select(n => Path.GetFullPath(n.Source)), StringComparer.OrdinalIgnoreCase);
        var listedOpen = sw.Documents().Select(d => d.Info()).Where(i => i.Path != null && sources.Contains(Path.GetFullPath(i.Path))).ToList();
        PackAndGoRules.RefuseUnsaved(info, listedOpen, _services.Runtime.ImportedParts.Contains);
        PackAndGoRules.RefuseExisting(names.Select(n => n.Target).Where(t => PackAndGoCheck.Inside(folder, t)), File.Exists);
        // 12.D pass: the names listed first are the files written, so the refusal of existing targets rests on them.
        _originals = names.Select(n => n.Source).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(p => p, Stamp, StringComparer.OrdinalIgnoreCase);
        bool madeFolder = !Directory.Exists(folder);
        var before = madeFolder ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : Files(folder);
        Directory.CreateDirectory(folder);
        var clock = Stopwatch.StartNew();
        try
        {
            context.Log.Info($"{Name}: {info.Title} into {folder}, {names.Count} document(s)");
            var outcome = doc.PackAndGo(spec);
            double seconds = Math.Round(clock.Elapsed.TotalSeconds, 1);
            var failed = outcome.Files.Where(f => f.Status != PackAndGoStatus.Succeed).ToList();
            if (failed.Count > 0)
            {
                throw new SwAgentException(ErrorCode.OperationFailed,
                    "SOLIDWORKS' Pack and Go did not copy " + string.Join(", ", failed.Select(f => $"{Path.GetFileName(f.Source)} ({PackAndGoStatus.Name(f.Status)})")),
                    new JsonObject { ["failed"] = failed.Select(f => (object?)f.Source).ToList() });
            }
            var findings = PackAndGoCheck.Check(folder, outcome.Files.Select(f => new PackCopy(f.Source, f.SavedTo)).ToList(), SizeOf, sw.StoredReferences);
            if (findings.Missing.Count > 0)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"Pack and Go reported copies that are not on disk, or are empty: {string.Join(", ", findings.Missing)}",
                    new JsonObject { ["check"] = "copies_missing", ["missing"] = findings.Missing.Select(m => (object?)m).ToList() });
            }
            var outside = findings.Outside.ToList();
            if (outside.Count > 0)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the copies store references SOLIDWORKS would open outside {folder}: {string.Join("; ", outside)}",
                    new JsonObject { ["check"] = "references_outside", ["outside"] = outside.Select(o => (object?)o.ToString()).ToList() });
            }
            var changed = ChangedOriginals();
            if (changed.Count > 0)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"packing changed the originals: {string.Join(", ", changed)}",
                    new JsonObject { ["check"] = "originals_changed", ["changed"] = changed.Select(c => (object?)c).ToList() });
            }
            var result = new DocumentPackAndGoResult { Document = doc.Info(), Folder = folder, Seconds = seconds };
            foreach (var f in outcome.Files.Where(f => PackAndGoCheck.Inside(folder, f.SavedTo)))
                result.Copies.Add(new PackedCopy { Source = f.Source, Copy = f.SavedTo, Bytes = new FileInfo(f.SavedTo).Length });
            result.KeptOutside.AddRange(findings.KeptOutside);
            result.References.AddRange(findings.References.Select(r => new PackedReference
            {
                Copy = r.Copy, Reference = r.Reference, FoundAt = r.FoundAt ?? r.Reference, KeptOutside = r.State == PackReferenceState.KeptOutside,
            }));
            result.MarkedDirty.AddRange(sw.Documents().Select(d => d.Info()).Where(i => i.Dirty && !dirtyBefore.Contains(DocumentKeys.Of(i))).Select(DocumentLocator.Label));
            context.Log.Info($"{Name}: {result.Copies.Count} copies in {seconds} s, {result.References.Count} references found, {result.KeptOutside.Count} kept outside, marked dirty [{string.Join(", ", result.MarkedDirty)}]");
            return result;
        }
        catch (SwAgentException e)
        {
            var deleted = Clean(folder, before, madeFolder, context);
            var details = e.Error.Details ?? new JsonObject();
            details["deleted"] = deleted.Select(d => (object?)d).ToList();
            throw new SwAgentException(e.Code, $"{e.Message}. {(deleted.Count == 0 ? "Nothing was written" : $"The {deleted.Count} file(s) this call wrote were deleted")}", details);
        }
        catch (Exception)
        {
            Clean(folder, before, madeFolder, context);
            throw;
        }
    }

    /// <summary>The copies listed are still on disk, and the originals still as they were.</summary>
    protected override void Verify(DocumentPackAndGoRequest request, DocumentPackAndGoResult result, IOperationContext context)
    {
        var missing = result.Copies.Where(c => !File.Exists(c.Copy)).Select(c => (object?)c.Copy).ToList();
        if (missing.Count > 0)
            throw new SwAgentException(ErrorCode.VerificationFailed, "copies the call listed are not on disk", new JsonObject { ["check"] = "copies_missing", ["missing"] = missing });
        var changed = ChangedOriginals();
        if (changed.Count > 0)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the originals changed: {string.Join(", ", changed)}", new JsonObject { ["check"] = "originals_changed" });
    }

    List<string> ChangedOriginals() => _originals.Where(o => Stamp(o.Key) != o.Value).Select(o => o.Key).ToList();

    static (long Bytes, DateTime Written) Stamp(string path)
    {
        var f = new FileInfo(path);
        return f.Exists ? (f.Length, f.LastWriteTimeUtc) : (-1, DateTime.MinValue);
    }

    static long? SizeOf(string path)
    {
        var f = new FileInfo(path);
        return f.Exists ? f.Length : (long?)null;
    }

    static HashSet<string> Files(string folder) =>
        new HashSet<string>(Directory.GetFiles(folder, "*", SearchOption.AllDirectories), StringComparer.OrdinalIgnoreCase);

    /// <summary>Deletes every file in <paramref name="folder"/> that was not there before; the folders too, when this call made the folder.</summary>
    static List<string> Clean(string folder, HashSet<string> before, bool madeFolder, IOperationContext context)
    {
        var deleted = new List<string>();
        if (!Directory.Exists(folder)) return deleted;
        foreach (var f in Files(folder).Where(f => !before.Contains(f)))
        {
            try
            {
                File.Delete(f);
                deleted.Add(f);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                context.Log.Warn($"document.pack_and_go: could not delete {f}: {e.Message}");
            }
        }
        if (madeFolder)
        {
            foreach (var d in Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        return deleted;
    }
}
