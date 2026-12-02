using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What file.references and file.where_used share: which open documents have a file, and whose path is to be trusted.</summary>
static class LoadedFiles
{
    /// <summary>
    /// The document's file, or null for one never saved: no path, or an imported part not yet saved, whose path SOLIDWORKS
    /// 2027 reports as an unrelated file's (10.B live run; <see cref="ImportedParts"/>).
    /// </summary>
    public static string? TrustedPath(AddInServices services, ISwDocument doc)
    {
        var info = doc.Info();
        if (string.IsNullOrEmpty(info.Path) || services.Runtime.ImportedParts.Contains(info.Title)) return null;
        return Path.GetFullPath(info.Path);
    }

    /// <summary>The open document whose file is <paramref name="path"/>, or null.</summary>
    public static ISwDocument? Find(AddInServices services, string path) =>
        services.SolidWorks.Documents().FirstOrDefault(d => TrustedPath(services, d) is string p && FilePaths.Same(p, path));
}

/// <summary>
/// file.references (design 1125, What a document uses): the files an open document or a file on disk uses, each with
/// the path it stores, where SOLIDWORKS finds it and whether that is found, substituted or missing. An open document is
/// read in memory only: once open, SOLIDWORKS holds the paths it found (4.A live run, case 7) and answers them even for
/// its file (10.C diagnostic pass), so a substitution reads as found there; a file on disk is read twice without opening it, stored and searched. Never-saved documents
/// are listed as unsaved by title, never by the path SOLIDWORKS gives them (10.B live run). Changes nothing.
/// </summary>
public sealed class FileReferencesOperation : Operation<FileReferencesRequest, FileReferencesResult>
{
    readonly AddInServices _services;

    public FileReferencesOperation(AddInServices services)
    {
        _services = services;
    }

    /// <summary>A file or open document whose references are read: how results name it, its file, and the document when open.</summary>
    sealed class Node
    {
        public Node(string label, string? path, ISwDocument? doc, DocumentType type)
        {
            Label = label;
            Path = path;
            Doc = doc;
            Type = type;
        }

        public string Label { get; }
        public string? Path { get; }
        public ISwDocument? Doc { get; }
        public DocumentType Type { get; }
    }

    Node NodeOf(ISwDocument doc)
    {
        var info = doc.Info();
        string? path = LoadedFiles.TrustedPath(_services, doc);
        return new Node(path ?? info.Title, path, doc, info.Type);
    }

    protected override FileReferencesResult Run(FileReferencesRequest request, IOperationContext context)
    {
        if (request.Document != null && request.Path != null)
            throw new SwAgentException(ErrorCode.InvalidArgument, "give document (an open document) or path (a file on disk), not both", new JsonObject { ["field"] = "/path" });
        Node root;
        if (request.Path != null)
        {
            string path = PathRules.Existing(request.Path, "path", ".SLDPRT", ".SLDASM", ".SLDDRW");
            root = LoadedFiles.Find(_services, path) is ISwDocument open ? NodeOf(open) : new Node(path, path, null, PathRules.TypeOf(path));
        }
        else root = NodeOf(DocumentLocator.Find(_services.SolidWorks, request.Document));

        bool nested = request.Nested != false;
        var result = new FileReferencesResult { Document = root.Doc?.Info(), Path = root.Path, Open = root.Doc != null, Nested = nested };
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.Path != null ? FilePaths.Normalise(root.Path) : root.Label };
        bool closedFileRead = false;
        Walk(root, 1, nested, visited, result, ref closedFileRead);
        result.Found = result.References.Count(r => r.State == FileReferenceState.Found);
        result.Substituted = result.References.Count(r => r.State == FileReferenceState.Substituted);
        result.Missing = result.References.Count(r => r.State == FileReferenceState.Missing);
        result.Unsaved = result.References.Count(r => r.State == FileReferenceState.Unsaved);
        if (closedFileRead)
            result.ExternalNote = "files read from disk list their derived and base parts and in-context references among the files they use, without the feature, status or configuration: open the file and ask again for those";
        Check(root, result);
        context.Log.Info($"file.references: {root.Label}: {result.References.Count} reference(s), {result.Found} found, {result.Substituted} substituted, {result.Missing} missing, {result.Unsaved} unsaved");
        return result;
    }

    void Walk(Node node, int level, bool nested, HashSet<string> visited, FileReferencesResult result, ref bool closedFileRead)
    {
        var externals = new List<ExternalFileReference>();
        var unsaved = new List<ISwDocument>();
        List<PairedReference> pairs;
        if (node.Doc != null)
        {
            var resolved = node.Doc.DirectReferences(search: true).ToList();
            // In memory only: on SOLIDWORKS 2027 SP0 GetDocumentDependencies2 on an open document's own file answers
            // what the document loaded, not what the file stores (10.C diagnostic pass), so a substitution is not
            // visible once the document is open; document.open reports it as it opens.
            var stored = node.Doc.DirectReferences(search: false).ToList();
            // A never-saved component is named by its title: the path SOLIDWORKS gives it may be another file's (10.B live run).
            if (node.Doc.Assembly() is ISwAssembly asm)
            {
                foreach (var component in asm.Components(topLevelOnly: true))
                {
                    if (!(asm.ModelOf(component) is ISwDocument model) || LoadedFiles.TrustedPath(_services, model) != null || unsaved.Any(u => DocumentUse.Same(u, model))) continue;
                    unsaved.Add(model);
                    if (model.Info().Path is string untrusted)
                    {
                        resolved.RemoveAll(p => FilePaths.Same(p, untrusted));
                        stored.RemoveAll(p => FilePaths.Same(p, untrusted));
                    }
                }
            }
            pairs = ReferenceStates.Pair(stored, resolved, File.Exists);
            externals.AddRange(node.Doc.ExternalReferences());
        }
        else
        {
            pairs = ReferenceStates.Pair(
                _services.SolidWorks.DirectReferences(node.Path!, search: false) ?? Array.Empty<string>(),
                _services.SolidWorks.DirectReferences(node.Path!, search: true) ?? Array.Empty<string>(),
                File.Exists);
            if (pairs.Count > 0) closedFileRead = true;
        }
        // An external reference GetDependencies2 does not list is still listed, from the external list alone.
        foreach (var e in externals.Where(e => !pairs.Any(p => FilePaths.Same(p.Stored, e.Model) || (p.Resolved != null && FilePaths.Same(p.Resolved, e.Model)))).ToList())
        {
            pairs.AddRange(ReferenceStates.Pair(new[] { e.Model }, Array.Empty<string>(), File.Exists));
        }

        foreach (var pair in pairs)
        {
            var external = externals.FirstOrDefault(e => FilePaths.Same(e.Model, pair.Stored) || (pair.Resolved != null && FilePaths.Same(e.Model, pair.Resolved)));
            var loaded = pair.Resolved != null ? LoadedFiles.Find(_services, pair.Resolved) : null;
            result.References.Add(new FileReference
            {
                Kind = external != null ? FileReferenceKind.External : KindFor(node.Type),
                Stored = pair.Stored,
                Resolved = pair.Resolved,
                State = pair.State,
                Level = level,
                UsedBy = node.Label,
                Loaded = loaded != null,
                Dirty = loaded?.Info().Dirty,
                ReadOnly = loaded?.ReadOnly,
                Feature = external?.Feature,
                Status = external == null ? null : ExternalStatus.Name(external.Status),
                Configuration = external?.Configuration,
            });
            if (!nested || pair.Resolved == null || !visited.Add(FilePaths.Normalise(pair.Resolved))) continue;
            Walk(loaded != null ? NodeOf(loaded) : new Node(pair.Resolved, pair.Resolved, null, PathRules.TypeOf(pair.Resolved)), level + 1, nested, visited, result, ref closedFileRead);
        }
        foreach (var model in unsaved)
        {
            var info = model.Info();
            result.References.Add(new FileReference
            {
                Kind = KindFor(node.Type), Stored = info.Title, State = FileReferenceState.Unsaved, Level = level, UsedBy = node.Label,
                Loaded = true, Dirty = info.Dirty, ReadOnly = model.ReadOnly,
            });
            if (nested && visited.Add(info.Title)) Walk(NodeOf(model), level + 1, nested, visited, result, ref closedFileRead);
        }
    }

    static FileReferenceKind KindFor(DocumentType type) => type switch
    {
        DocumentType.Assembly => FileReferenceKind.Component,
        DocumentType.Drawing => FileReferenceKind.DrawingModel,
        _ => FileReferenceKind.External,
    };

    /// <summary>
    /// Every found and substituted file is on disk and every missing one is not; an open assembly's components are the
    /// files assembly.components names, and an open drawing's models those drawing.read names. Else verification_failed.
    /// </summary>
    void Check(Node root, FileReferencesResult result)
    {
        foreach (var r in result.References)
        {
            bool there = r.State == FileReferenceState.Found || r.State == FileReferenceState.Substituted;
            if (there && !File.Exists(r.Resolved))
                throw Failed("on_disk", r.Resolved!, $"{r.Resolved} is listed {WireNames.ForEnum(r.State)} but is not on disk", "on disk", "not there");
            if (r.State == FileReferenceState.Missing && File.Exists(r.Stored))
                throw Failed("on_disk", r.Stored, $"{r.Stored} is listed missing but is on disk", "not there", "on disk");
        }
        result.Checks.Add($"every found and substituted file is on disk, and no missing one is ({result.References.Count(r => r.State != FileReferenceState.Unsaved)} checked)");
        var direct = result.References.Where(r => r.Level == 1 && r.State != FileReferenceState.Unsaved).ToList();
        if (root.Doc?.Assembly() is ISwAssembly asm)
        {
            var components = asm.Components(topLevelOnly: true)
                .Where(c => !(asm.ModelOf(c) is ISwDocument m) || LoadedFiles.TrustedPath(_services, m) != null)
                .Select(c => asm.Identify(c).Path).Where(p => !string.IsNullOrEmpty(p)).Select(p => p!);
            Same("components", components, direct.Where(r => r.Kind == FileReferenceKind.Component).Select(r => r.Resolved ?? r.Stored), "assembly.components");
        }
        if (root.Doc != null && root.Type == DocumentType.Drawing)
        {
            var models = root.Doc.UsedFiles();
            var listed = result.Nested ? result.References.Select(r => r.Resolved ?? r.Stored) : direct.Select(r => r.Resolved ?? r.Stored);
            var notUsed = direct.Where(r => r.Kind == FileReferenceKind.DrawingModel && !models.Any(m => FilePaths.Same(m, r.Resolved ?? r.Stored))).ToList();
            if (notUsed.Count > 0)
                throw Failed("drawing_models", notUsed[0].Resolved ?? notUsed[0].Stored, $"{notUsed[0].Resolved ?? notUsed[0].Stored} is listed as a model of the drawing, but drawing.read does not name it", "named by drawing.read", "not named");
            if (result.Nested)
            {
                var unlisted = models.Where(m => !listed.Any(l => FilePaths.Same(l, m))).ToList();
                if (unlisted.Count > 0)
                    throw Failed("drawing_models", unlisted[0], $"drawing.read names {unlisted[0]}, which is not listed", "listed", "not listed");
            }
            result.Checks.Add($"the drawing's models are those drawing.read names ({models.Count})");
        }
    }

    void Same(string check, IEnumerable<string> expected, IEnumerable<string> listed, string by)
    {
        var want = expected.Select(FilePaths.Normalise).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var have = listed.Select(FilePaths.Normalise).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string? absent = want.FirstOrDefault(w => !have.Contains(w, StringComparer.OrdinalIgnoreCase));
        if (absent != null) throw Failed(check, absent, $"{by} names {absent}, which is not listed", "listed", "not listed");
        string? extra = have.FirstOrDefault(h => !want.Contains(h, StringComparer.OrdinalIgnoreCase));
        if (extra != null) throw Failed(check, extra, $"{extra} is listed, but {by} does not name it", "not listed", "listed");
    }

    static SwAgentException Failed(string check, string file, string message, string expected, string measured) =>
        new SwAgentException(ErrorCode.VerificationFailed, message,
            new JsonObject { ["check"] = check, ["file"] = file, ["expected"] = expected, ["measured"] = measured });

    /// <summary>Reading a file on disk opened nothing: it is still not loaded.</summary>
    protected override void Verify(FileReferencesRequest request, FileReferencesResult result, IOperationContext context)
    {
        if (result.Open || result.Path == null) return;
        if (LoadedFiles.Find(_services, result.Path) != null)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{result.Path} is open after file.references read it from disk",
                new JsonObject { ["check"] = "not_opened", ["file"] = result.Path });
    }
}
