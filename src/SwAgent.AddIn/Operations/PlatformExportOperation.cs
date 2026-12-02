using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// platform.export (design 1124, plan 8.B): each item opened read-only by its PLM id (unless open already), copied with
/// every document it uses into its own subfolder of target by SOLIDWORKS' Pack and Go, its assemblies' and drawings'
/// references checked to be inside that subfolder, and closed again. Documented calls only; nothing is written to the
/// platform. An item open with unsaved changes is skipped, since Pack and Go would copy them.
/// </summary>
public sealed class PlatformExportOperation : Operation<PlatformExportRequest, PlatformExportResult>
{
    /// <summary>An item is not started with less than this left before the deadline.</summary>
    internal static readonly TimeSpan Reserve = TimeSpan.FromSeconds(10);

    readonly AddInServices _services;
    List<string> _openBefore = new List<string>();

    public PlatformExportOperation(AddInServices services)
    {
        _services = services;
    }

    sealed class ExportItem
    {
        public ExportItem(string asked, string plmId, ISwDocument? document)
        {
            Asked = asked;
            PlmId = plmId;
            Document = document;
        }

        public string Asked { get; }
        public string PlmId { get; }
        public ISwDocument? Document { get; }
    }

    protected override PlatformExportResult Run(PlatformExportRequest request, IOperationContext context)
    {
        var items = Items(request);
        string target = PlatformExportRules.Target(request.Target);
        var state = _services.SolidWorks.ReadPlatformState();
        if (state != PlatformState.Online && items.Any(i => i.Document == null && PlatformDocuments.Find(_services.SolidWorks, i.PlmId) == null))
        {
            throw PlatformApi.Unavailable(state == PlatformState.Offline ? "offline" : "none",
                state == PlatformState.Offline
                    ? "SOLIDWORKS is working offline from 3DEXPERIENCE, so items cannot be opened by their PLM id; go online and export again"
                    : "SOLIDWORKS has no 3DEXPERIENCE session; sign in from the 3DEXPERIENCE dashboard and export again");
        }
        _openBefore = OpenKeys();
        Directory.CreateDirectory(target);
        var result = new PlatformExportResult { Target = target, Complete = true };
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (_services.Runtime.UtcNow() + Reserve >= context.DeadlineUtc)
            {
                result.Items.Add(new PlatformItemOutcome
                {
                    Item = item.Asked,
                    PlmId = item.PlmId,
                    Outcome = PlatformExportStatus.NotStarted,
                    Reason = "the request's deadline was near; export it in another call, into a new empty target",
                });
                result.Complete = false;
                continue;
            }
            result.Items.Add(ExportOne(item, target, folders, request.IncludeDrawings ?? true, result.Files, context));
        }
        return result;
    }

    List<ExportItem> Items(PlatformExportRequest request)
    {
        var items = new List<ExportItem>();
        foreach (var id in request.PlmIds ?? new List<string>()) items.Add(new ExportItem(id, PlatformExportRules.PlmId(id, "plm_ids"), null));
        foreach (var d in request.Documents ?? new List<string>())
        {
            var (doc, plmId) = PlatformDocuments.Named(_services.SolidWorks, d, "documents");
            items.Add(new ExportItem(d, plmId, doc));
        }
        if (items.Count == 0)
            throw new SwAgentException(ErrorCode.InvalidArgument, "give plm_ids, documents or both: the items to export", new JsonObject { ["field"] = "plm_ids" });
        var twice = items.GroupBy(i => i.PlmId, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (twice != null)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"the item {twice.Key} is listed more than once", new JsonObject { ["field"] = "plm_ids" });
        return items;
    }

    PlatformItemOutcome ExportOne(ExportItem item, string target, HashSet<string> folders, bool drawings, List<PlatformExportFile> files, IOperationContext context)
    {
        var outcome = new PlatformItemOutcome { Item = item.Asked, PlmId = item.PlmId };
        var doc = item.Document ?? PlatformDocuments.Find(_services.SolidWorks, item.PlmId);
        bool openedHere = false;
        if (doc != null)
        {
            var info = doc.Info();
            outcome.Title = info.Title;
            var dirty = info.Dirty ? info : DocumentUse.Used(_services.SolidWorks, doc).Select(d => d.Info()).FirstOrDefault(i => i.Dirty);
            if (dirty != null)
            {
                outcome.Outcome = PlatformExportStatus.Skipped;
                outcome.Reason = $"{dirty.Title} is open with unsaved changes, which Pack and Go would copy instead of the platform's version; " +
                                 "close it with document.close and discard, then export again";
                return outcome;
            }
        }
        else
        {
            var opened = _services.SolidWorks.OpenByPlmId(item.PlmId, readOnly: true);
            if (opened.Document == null)
            {
                outcome.Outcome = PlatformExportStatus.Failed;
                outcome.Reason = $"SOLIDWORKS could not open it by its PLM id (errors {string.Join(", ", SolidWorksCodes.LoadErrors(opened.Errors).DefaultIfEmpty("none"))}); " +
                                 "check the id, and that the item is readable on the platform";
                return outcome;
            }
            doc = opened.Document;
            openedHere = true;
        }
        try
        {
            var info = doc.Info();
            outcome.Title = info.Title;
            string folder = Path.Combine(target, PlatformExportRules.Subfolder(info.Title, folders));
            Directory.CreateDirectory(folder);
            outcome.Folder = folder;
            var packed = doc.PackAndGo(folder, drawings);
            foreach (var f in packed.Files.Where(f => f.Status == PackAndGoStatus.Succeed && File.Exists(f.SavedTo)))
            {
                files.Add(new PlatformExportFile
                {
                    Path = f.SavedTo,
                    Type = TypeOf(f.SavedTo),
                    PlmId = _services.SolidWorks.FilePlmId(f.SavedTo),
                    Item = item.Asked,
                    Bytes = new FileInfo(f.SavedTo).Length,
                });
            }
            var failed = packed.Files.Where(f => f.Status != PackAndGoStatus.Succeed).ToList();
            if (failed.Count > 0)
            {
                outcome.Outcome = PlatformExportStatus.Failed;
                outcome.Reason = "Pack and Go could not copy " + string.Join(", ", failed.Select(f => $"{Path.GetFileName(f.Source)} ({PackAndGoStatus.Name(f.Status)})"));
                return outcome;
            }
            var outside = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => TypeOf(f) is DocumentType t && t != DocumentType.Part)
                .SelectMany(f => PlatformExportRules.Outside(folder, _services.SolidWorks.StoredReferences(f)).Select(r => $"{Path.GetFileName(f)} -> {r}"))
                .ToList();
            if (outside.Count > 0)
            {
                outcome.Outcome = PlatformExportStatus.Failed;
                outcome.Reason = "the copy still refers to files outside its folder, so it would not open without the platform: " + string.Join("; ", outside);
                return outcome;
            }
            outcome.Outcome = PlatformExportStatus.Exported;
            return outcome;
        }
        catch (SwAgentException e)
        {
            context.Log.Warn($"platform.export: {item.Asked} failed: {e.Message}");
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = e.Message;
            return outcome;
        }
        finally
        {
            if (openedHere) _services.SolidWorks.Close(doc);
        }
    }

    static DocumentType? TypeOf(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".SLDPRT" => DocumentType.Part,
        ".SLDASM" => DocumentType.Assembly,
        ".SLDDRW" => DocumentType.Drawing,
        _ => null,
    };

    List<string> OpenKeys() =>
        _services.SolidWorks.Documents().Select(d => DocumentKeys.Of(d.Info())).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The open documents are the ones open before, and every file listed is on disk.</summary>
    protected override void Verify(PlatformExportRequest request, PlatformExportResult result, IOperationContext context)
    {
        var now = OpenKeys();
        if (!now.SequenceEqual(_openBefore, StringComparer.OrdinalIgnoreCase))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                "the export left SOLIDWORKS' open documents changed: " +
                string.Join(", ", now.Except(_openBefore, StringComparer.OrdinalIgnoreCase).Select(k => "+" + k)
                    .Concat(_openBefore.Except(now, StringComparer.OrdinalIgnoreCase).Select(k => "-" + k))),
                new JsonObject { ["check"] = "open_documents" });
        }
        var missing = result.Files.Where(f => !File.Exists(f.Path)).Select(f => (object?)f.Path).ToList();
        if (missing.Count > 0)
            throw new SwAgentException(ErrorCode.VerificationFailed, "files the export listed are not on disk", new JsonObject { ["check"] = "files", ["missing"] = missing });
    }
}
