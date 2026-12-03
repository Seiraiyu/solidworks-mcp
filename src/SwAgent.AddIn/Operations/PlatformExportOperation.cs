using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// platform.export (design 1124, plan 8.B): each item opened read-only by its PLM id, copied with every document it uses
/// into its own subfolder of target by SOLIDWORKS' Pack and Go, and closed again with its changes discarded; then its
/// assemblies' and drawings' references, as SOLIDWORKS resolves them, checked to be inside that subfolder. Documented
/// calls only; nothing is written to the platform. Pack and Go marks an assembly changed (8.B route probe), so it only
/// ever packs documents this export opened itself: an item already open, or one using a document already open, is
/// skipped, and the user's documents are never left changed.
/// </summary>
public sealed class PlatformExportOperation : Operation<PlatformExportRequest, PlatformExportResult>
{
    /// <summary>An item is not started with less than this left before the deadline.</summary>
    internal static readonly TimeSpan Reserve = TimeSpan.FromSeconds(10);

    readonly AddInServices _services;
    Dictionary<string, bool> _openBefore = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

    public PlatformExportOperation(AddInServices services)
    {
        _services = services;
    }

    protected override PlatformExportResult Run(PlatformExportRequest request, IOperationContext context)
    {
        // One instance serves every call for the add-in's life (6.A review): what a call counts starts from nothing.
        _connecting = 0;
        _connectingAge = null;
        _deadlineStopped = false;
        var items = Items(request);
        string target = PlatformExportRules.Target(request.Target);
        var state = _services.SolidWorks.ReadPlatformState();
        if (state != PlatformState.Online)
        {
            throw PlatformApi.Unavailable(state == PlatformState.Offline ? "offline" : "none",
                state == PlatformState.Offline
                    ? "SOLIDWORKS is working offline from 3DEXPERIENCE, so items cannot be opened by their PLM id; go online and export again"
                    : "SOLIDWORKS has no 3DEXPERIENCE session; sign in from the 3DEXPERIENCE dashboard and export again");
        }
        _openBefore = OpenNow();
        Directory.CreateDirectory(target);
        var result = new PlatformExportResult { Target = target, Complete = true };
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (_services.Runtime.UtcNow() + Reserve >= context.DeadlineUtc)
            {
                result.Items.Add(new PlatformItemOutcome
                {
                    Item = item,
                    PlmId = item,
                    Outcome = PlatformExportStatus.NotStarted,
                    Reason = "the request's deadline was near; export it in another call, into a new empty target",
                });
                result.Complete = false;
                continue;
            }
            var outcome = ExportOne(item, target, folders, request.IncludeDrawings ?? true, result.Files, context);
            if (outcome.Outcome == PlatformExportStatus.NotStarted || _deadlineStopped) result.Complete = false;
            result.Items.Add(outcome);
        }
        // #103: when no item could be opened because SOLIDWORKS is likely still connecting, the call as a whole is to be retried.
        if (_connecting == items.Count && _connectingAge is TimeSpan age)
            throw PlatformConnecting.Error(age, items.Count == 1 ? "the item" : $"each of the {items.Count} items");
        return result;
    }

    /// <summary>How many items answered not-found while SOLIDWORKS was likely still connecting (#103), and its age then.</summary>
    int _connecting;
    TimeSpan? _connectingAge;

    /// <summary>Set when an item was stopped before one of its steps because the request's deadline was near.</summary>
    bool _deadlineStopped;

    /// <summary>The request's deadline is near before a step of an item (#101): the item stops there, with what it had done.</summary>
    sealed class DeadlineNear : Exception
    {
        public DeadlineNear(string step)
            : base(step)
        {
        }
    }

    /// <summary>
    /// Before each SOLIDWORKS step of an item (#101): refuses to start it when the request's deadline is near, and logs it,
    /// so a step SOLIDWORKS never returns from is named in the add-in log. A step that never returns cannot be interrupted
    /// from inside SOLIDWORKS; the client's deadline then answers timeout while the add-in stays busy with it.
    /// </summary>
    DateTime Step(string plmId, string step, IOperationContext context)
    {
        var now = _services.Runtime.UtcNow();
        if (now + Reserve >= context.DeadlineUtc) throw new DeadlineNear(step);
        context.Log.Info($"platform.export: {plmId}: {step}");
        return now;
    }

    /// <summary>Logs that a step returned, with how long it took.</summary>
    void Done(string plmId, string step, DateTime started, IOperationContext context) =>
        context.Log.Info($"platform.export: {plmId}: {step} done in {(long)(_services.Runtime.UtcNow() - started).TotalMilliseconds} ms");

    static string NearReason(string step) =>
        $"the request's deadline was near before {step}, so the item was stopped there; export it in another call, into a new empty target";

    static List<string> Items(PlatformExportRequest request)
    {
        var items = (request.PlmIds ?? new List<string>()).Select(id => PlatformExportRules.PlmId(id, "plm_ids")).ToList();
        if (items.Count == 0)
            throw new SwAgentException(ErrorCode.InvalidArgument, "give plm_ids: the items to export", new JsonObject { ["field"] = "plm_ids" });
        var twice = items.GroupBy(i => i, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (twice != null)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"the item {twice.Key} is listed more than once", new JsonObject { ["field"] = "plm_ids" });
        return items;
    }

    PlatformItemOutcome ExportOne(string plmId, string target, HashSet<string> folders, bool drawings, List<PlatformExportFile> files, IOperationContext context)
    {
        var outcome = new PlatformItemOutcome { Item = plmId, PlmId = plmId };
        if (PlatformDocuments.Find(_services.SolidWorks, plmId) is ISwDocument open)
        {
            outcome.Title = open.Info().Title;
            return Skip(outcome, $"{outcome.Title} is open in SOLIDWORKS; platform.export packs only what it opens itself, so close it and export again");
        }
        DateTime started;
        try
        {
            started = Step(plmId, "opening it by its PLM id", context);
        }
        catch (DeadlineNear near)
        {
            outcome.Outcome = PlatformExportStatus.NotStarted;
            outcome.Reason = NearReason(near.Message);
            return outcome;
        }
        var opened = _services.SolidWorks.OpenByPlmId(plmId, readOnly: true);
        Done(plmId, "opening it by its PLM id", started, context);
        if (opened.Document == null && PlatformConnecting.Age(_services, opened.Errors) is TimeSpan age)
        {
            // #103: SOLIDWORKS may still be connecting; the call answers platform_unavailable if every item met this.
            _connecting++;
            _connectingAge = age;
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = PlatformConnecting.Error(age, "it").Message;
            return outcome;
        }
        if (opened.Document == null)
        {
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = $"SOLIDWORKS could not open it by its PLM id (errors {string.Join(", ", SolidWorksCodes.LoadErrors(opened.Errors).DefaultIfEmpty("none"))}); " +
                             "check the id, and that the item is readable on the platform";
            return outcome;
        }
        var doc = opened.Document;
        string folder;
        try
        {
            var info = doc.Info();
            outcome.Title = info.Title;
            // Pack and Go marks what it packs changed (8.B route probe): it never touches a document the user had open.
            started = Step(plmId, $"reading the documents {info.Title} uses", context);
            var shared = DocumentUse.Used(_services.SolidWorks, doc).Select(d => d.Info()).FirstOrDefault(i => _openBefore.ContainsKey(DocumentKeys.Of(i)));
            Done(plmId, $"reading the documents {info.Title} uses", started, context);
            if (shared != null)
                return Skip(outcome, $"it uses {shared.Title}, which is open in SOLIDWORKS; platform.export packs only what it opens itself, so close it and export again");
            folder = Path.Combine(target, PlatformExportRules.Subfolder(info.Title, folders));
            Directory.CreateDirectory(folder);
            outcome.Folder = folder;
            started = Step(plmId, $"packing {info.Title} with Pack and Go into {folder}", context);
            var packed = doc.PackAndGo(new PackAndGoSpec { Folder = folder, IncludeDrawings = drawings, IncludeToolbox = true });
            Done(plmId, $"packing {info.Title} with Pack and Go", started, context);
            foreach (var f in packed.Files.Where(f => f.Status == PackAndGoStatus.Succeed && File.Exists(f.SavedTo)))
            {
                files.Add(new PlatformExportFile
                {
                    Path = f.SavedTo,
                    Type = TypeOf(f.SavedTo),
                    PlmId = _services.SolidWorks.FilePlmId(f.SavedTo),
                    Item = plmId,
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
        }
        catch (DeadlineNear near)
        {
            context.Log.Warn($"platform.export: {plmId}: stopped before {near.Message}: the request's deadline was near");
            _deadlineStopped = true;
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = NearReason(near.Message);
            return outcome;
        }
        catch (Exception e) when (e is SwAgentException || e is COMException)
        {
            context.Log.Warn($"platform.export: {plmId} failed: {e.Message}");
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = Reason(e);
            return outcome;
        }
        finally
        {
            // Closed without saving: whatever Pack and Go marked changed is discarded with it. Always, deadline or not.
            context.Log.Info($"platform.export: {plmId}: closing it without saving");
            var closing = _services.Runtime.UtcNow();
            _services.SolidWorks.Close(doc);
            Done(plmId, "closing it", closing, context);
        }
        // Checked once the item is closed, so SOLIDWORKS resolves the copy's references on disk, not to what it holds open.
        List<string> outside;
        try
        {
            started = Step(plmId, "checking the copy's references", context);
        }
        catch (DeadlineNear near)
        {
            context.Log.Warn($"platform.export: {plmId}: stopped before {near.Message}: the request's deadline was near");
            _deadlineStopped = true;
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = NearReason(near.Message);
            return outcome;
        }
        try
        {
            outside = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => TypeOf(f) is DocumentType t && t != DocumentType.Part)
                .SelectMany(f => PlatformExportRules.Outside(folder, _services.SolidWorks.ResolvedReferences(f)).Select(r => $"{Path.GetFileName(f)} -> {r}"))
                .ToList();
        }
        catch (COMException e)
        {
            context.Log.Warn($"platform.export: {plmId}'s references could not be checked: {e.Message}");
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = "the copy's references could not be checked: " + Reason(e);
            return outcome;
        }
        Done(plmId, "checking the copy's references", started, context);
        if (outside.Count > 0)
        {
            outcome.Outcome = PlatformExportStatus.Failed;
            outcome.Reason = "SOLIDWORKS resolves the copy's references to files outside its folder, so it would not open without the platform: " + string.Join("; ", outside);
            return outcome;
        }
        outcome.Outcome = PlatformExportStatus.Exported;
        return outcome;
    }

    /// <summary>Why an item failed: swmcp's own message, or SOLIDWORKS' COM error with its HRESULT.</summary>
    static string Reason(Exception e) =>
        e is COMException com ? $"SOLIDWORKS failed: {e.Message} (HRESULT 0x{com.ErrorCode:X8})" : e.Message;

    static PlatformItemOutcome Skip(PlatformItemOutcome outcome, string reason)
    {
        outcome.Outcome = PlatformExportStatus.Skipped;
        outcome.Reason = reason;
        return outcome;
    }

    static DocumentType? TypeOf(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".SLDPRT" => DocumentType.Part,
        ".SLDASM" => DocumentType.Assembly,
        ".SLDDRW" => DocumentType.Drawing,
        _ => null,
    };

    /// <summary>Every open document by its key, with whether it has unsaved changes.</summary>
    Dictionary<string, bool> OpenNow()
    {
        var open = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in _services.SolidWorks.Documents().Select(d => d.Info())) open[DocumentKeys.Of(info)] = info.Dirty;
        return open;
    }

    /// <summary>The open documents are the ones open before, none changed, and every file listed is on disk.</summary>
    protected override void Verify(PlatformExportRequest request, PlatformExportResult result, IOperationContext context)
    {
        var now = OpenNow();
        var added = now.Keys.Except(_openBefore.Keys, StringComparer.OrdinalIgnoreCase).Select(k => "+" + k);
        var gone = _openBefore.Keys.Except(now.Keys, StringComparer.OrdinalIgnoreCase).Select(k => "-" + k);
        var changed = _openBefore.Where(b => now.TryGetValue(b.Key, out var dirty) && dirty != b.Value).Select(b => "changed " + b.Key);
        var differences = added.Concat(gone).Concat(changed).ToList();
        if (differences.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                "the export left SOLIDWORKS' open documents changed: " + string.Join(", ", differences),
                new JsonObject { ["check"] = "open_documents" });
        }
        var missing = result.Files.Where(f => !File.Exists(f.Path)).Select(f => (object?)f.Path).ToList();
        if (missing.Count > 0)
            throw new SwAgentException(ErrorCode.VerificationFailed, "files the export listed are not on disk", new JsonObject { ["check"] = "files", ["missing"] = missing });
    }
}
