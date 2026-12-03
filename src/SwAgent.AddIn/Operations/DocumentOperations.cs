using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

public sealed class DocumentNewOperation : Operation<DocumentNewRequest, DocumentNewResult>
{
    readonly AddInServices _services;

    public DocumentNewOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentNewResult Run(DocumentNewRequest request, IOperationContext context)
    {
        var type = request.Type ?? DocumentType.Part;
        var kind = Kind.Of(type);
        if (request.Sheet != null)
        {
            if (type != DocumentType.Drawing)
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"sheet sets a drawing's first sheet, and this makes {kind.Article}; leave it out or pass type: drawing",
                    new JsonObject { ["field"] = "sheet" });
            }
            SheetSetups.Validate(request.Sheet, "sheet");
        }
        string? path = request.Path == null ? null : PathRules.Writable(request.Path, "path", overwrite: false, kind.Extension);
        string template;
        if (request.Template != null)
        {
            template = PathRules.Existing(request.Template, "template", kind.TemplateExtension);
        }
        else
        {
            template = type switch
                {
                    DocumentType.Assembly => _services.SolidWorks.DefaultAssemblyTemplate(),
                    DocumentType.Drawing => _services.SolidWorks.DefaultDrawingTemplate(),
                    _ => _services.SolidWorks.DefaultPartTemplate(),
                }
                ?? throw new SwAgentException(ErrorCode.OperationFailed,
                    $"SOLIDWORKS has no default {kind.Noun} template; set one in Tools > Options > Default Templates, or pass template");
            if (!File.Exists(template))
            {
                throw new SwAgentException(ErrorCode.OperationFailed,
                    $"the default {kind.Noun} template {template} does not exist; fix it in Tools > Options > Default Templates, or pass template",
                    new JsonObject { ["template"] = template });
            }
        }

        var doc = _services.SolidWorks.NewDocument(template);
        _wanted = null;
        if (type == DocumentType.Drawing) SetUpDrawing(doc, request.Sheet, context);
        if (path != null)
        {
            var saved = doc.SaveAs(path);
            if (!saved.Saved || !File.Exists(path))
            {
                string title = doc.Info().Title;
                _services.SolidWorks.Close(doc);
                throw new SwAgentException(ErrorCode.OperationFailed,
                    $"the new {kind.Noun} could not be saved to {path}, so it was closed: {string.Join(", ", SolidWorksCodes.SaveErrors(saved.Errors).DefaultIfEmpty("no error reported"))}",
                    new JsonObject
                    {
                        ["path"] = path,
                        ["errors"] = SolidWorksCodes.SaveErrors(saved.Errors).Select(n => (object?)n).ToList(),
                        ["rolled_back"] = new System.Collections.Generic.List<object?> { title },
                    });
            }
        }
        var info = doc.Info();
        // Read after any save, so the sheet's reference names the drawing by its path.
        var sheet = type == DocumentType.Drawing && doc.Drawing() is ISwDrawing made && made.SheetNames().FirstOrDefault() is string first && made.ReadSheet(first) is SheetFacts facts
            ? DrawingReader.Sheet(_services.References, doc, made, facts, withViews: false)
            : null;
        _services.Runtime.DocumentOpened(DocumentKeys.Of(info), owned: true);
        context.Log.Info($"document.new: {DocumentKeys.Of(info)} from {template}{(sheet == null ? "" : $", sheet {sheet.Name} {SheetSetups.Describe(_wanted!)}")}");
        return new DocumentNewResult { Document = info, Template = template, Sheet = sheet };
    }

    /// <summary>The first sheet's values document.new asked for, for Verify.</summary>
    SheetFacts? _wanted;

    /// <summary>
    /// A new drawing (design 611, Drawing documents): it is the agent's own, so its views hide the model's scaffolding and
    /// insert nothing when made (DrawingSettings), and its first sheet takes what was asked. A drawing that cannot be set
    /// up is closed again, unsaved: it is new, so nothing of the user's is lost.
    /// </summary>
    void SetUpDrawing(ISwDocument doc, SheetSetup? setup, IOperationContext context)
    {
        try
        {
            var drawing = doc.Drawing() ?? throw new SwAgentException(ErrorCode.ApiError, $"{doc.Info().Title} says it is a drawing, but SOLIDWORKS gives no drawing for it");
            foreach (var name in DrawingSettings.All) drawing.SetSetting(name, DrawingSettings.Value);
            string first = drawing.SheetNames().FirstOrDefault()
                ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"the template made a drawing with no sheet");
            var facts = drawing.ReadSheet(first)!;
            _wanted = setup == null ? facts : SheetSetups.Apply(facts, setup, null);
            if (setup != null) drawing.SetSheet(first, _wanted);
        }
        catch (Exception e)
        {
            string title = doc.Info().Title;
            _services.SolidWorks.Close(doc);
            context.Log.Warn($"document.new: the new drawing {title} could not be set up, so it was closed: {e.Message}");
            var known = e as SwAgentException;
            var details = known?.Error.Details ?? new JsonObject { ["exception"] = e.GetType().FullName };
            details["rolled_back"] = new System.Collections.Generic.List<object?> { title };
            throw new SwAgentException(known?.Code ?? ErrorCode.OperationFailed,
                $"{(known != null ? known.Error.Message : "SOLIDWORKS failed setting up the new drawing: " + e.Message)}; the new drawing {title} was closed", details);
        }
    }

    /// <summary>
    /// The document exists, is active, is of the type asked, and is on disk when a path was given. A part or assembly has
    /// the template's three planes and origin; a new assembly or drawing has no command left open (Begin Assembly, Model
    /// View: designs 455 and 611, Session preferences); a drawing has one sheet that reads back as asked, no view, and
    /// the agent's settings (DrawingSettings) as set.
    /// </summary>
    protected override void Verify(DocumentNewRequest request, DocumentNewResult result, IOperationContext context)
    {
        var type = request.Type ?? DocumentType.Part;
        var kind = Kind.Of(type);
        var active = _services.SolidWorks.ActiveDoc();
        var info = active?.Info();
        if (info == null || !DocumentKeys.Same(DocumentKeys.Of(info), DocumentKeys.Of(result.Document)))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the new {kind.Noun} {result.Document.Title} is not the active document");
        if (info.Type != type)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the template {result.Template} made {info.Type}, not {kind.Article}");
        if (type != DocumentType.Drawing && (active!.StandardPlane(2) == null || active.Origin() == null))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the new {kind.Noun} has no three default planes and origin; is {result.Template} {kind.Article} template?");
        if (request.Path != null && !File.Exists(request.Path))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"SOLIDWORKS reported the {kind.Noun} saved to {request.Path}, but the file is not there");
        if (type != DocumentType.Part && _services.SolidWorks.OpenCommand() is string command)
        {
            string preference = type == DocumentType.Assembly ? "insert_component_for_new_assembly" : "insert_view_for_new_drawing";
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"SOLIDWORKS left '{command}' open on the new {kind.Noun} {info.Title}: the automation preference {preference} did not take (addin.state lists it under preferences_not_applied). Cancel it in SOLIDWORKS before the next change",
                new JsonObject { ["command"] = command, ["document"] = DocumentLocator.Label(info) });
        }
        if (type == DocumentType.Drawing) VerifyDrawing(active!, info);
    }

    void VerifyDrawing(ISwDocument doc, DocumentInfo info)
    {
        var drawing = doc.Drawing() ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"{info.Title} gives no drawing");
        var sheets = drawing.SheetNames();
        if (sheets.Count != 1)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the new drawing has {sheets.Count} sheets, not one ({string.Join(", ", sheets)})",
                new JsonObject { ["check"] = "sheets", ["expected"] = 1, ["measured"] = sheets.Count });
        }
        int views = drawing.ViewNames(sheets[0]).Count;
        if (views != 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the new drawing has {views} views, not none: the template or the automation preference insert_view_for_new_drawing put them there",
                new JsonObject { ["check"] = "views", ["expected"] = 0, ["measured"] = views });
        }
        var actual = drawing.ReadSheet(sheets[0]) ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"the sheet {sheets[0]} cannot be read back");
        var wanted = _wanted!.Copy();
        wanted.Name = actual.Name;
        if (SheetSetups.Mismatch(wanted, actual) is { } mismatch) throw SheetSetups.NotAsAsked(actual.Name, mismatch);
        var settings = drawing.Settings();
        var off = DrawingSettings.All.Where(n => !settings.TryGetValue(n, out var v) || v != DrawingSettings.Value).ToList();
        if (off.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the new drawing did not take its settings: {string.Join(", ", off)} still on",
                new JsonObject { ["check"] = "settings", ["settings"] = off.Select(o => (object?)o).ToList() });
        }
    }

    /// <summary>The words and extensions that differ between a new part, assembly and drawing.</summary>
    sealed class Kind
    {
        static readonly Kind Part = new Kind("part", "a part", ".SLDPRT", ".PRTDOT");
        static readonly Kind Assembly = new Kind("assembly", "an assembly", ".SLDASM", ".ASMDOT");
        static readonly Kind Drawing = new Kind("drawing", "a drawing", ".SLDDRW", ".DRWDOT");

        Kind(string noun, string article, string extension, string templateExtension)
        {
            Noun = noun;
            Article = article;
            Extension = extension;
            TemplateExtension = templateExtension;
        }

        public string Noun { get; }
        public string Article { get; }
        public string Extension { get; }
        public string TemplateExtension { get; }

        public static Kind Of(DocumentType type) => type switch
        {
            DocumentType.Assembly => Assembly,
            DocumentType.Drawing => Drawing,
            _ => Part,
        };
    }
}

public sealed class DocumentOpenOperation : Operation<DocumentOpenRequest, DocumentOpenResult>
{
    readonly AddInServices _services;

    /// <summary>For plm_id: SOLIDWORKS held the item before this call, with no window, so it stays as SOLIDWORKS loaded it.</summary>
    bool _itemLoadedBefore;

    public DocumentOpenOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentOpenResult Run(DocumentOpenRequest request, IOperationContext context)
    {
        if ((request.Path == null) == (request.PlmId == null))
            throw new SwAgentException(ErrorCode.InvalidArgument, "give path or plm_id, one of them", new JsonObject { ["field"] = "path" });
        return request.PlmId != null ? OpenItem(request, context) : OpenFile(request, context);
    }

    DocumentOpenResult OpenFile(DocumentOpenRequest request, IOperationContext context)
    {
        string path = PathRules.Existing(request.Path, "path", ".SLDPRT", ".SLDASM", ".SLDDRW");
        bool readOnly = request.ReadOnly == true;
        var open = _services.SolidWorks.Documents().FirstOrDefault(d => d.Info().Path is string p && DocumentKeys.Same(Path.GetFullPath(p), path));
        // A document loaded only because an assembly uses it has no window: opening it gives it one (design 455).
        if (open != null && open.Info().Visible)
        {
            open.Activate();
            return new DocumentOpenResult { Document = open.Info(), AlreadyOpen = true, ReadOnly = open.ReadOnly };
        }

        // Read before opening: once open, SOLIDWORKS holds the paths it found instead (plan 4.B; 4.A live run, case 7).
        var stored = PathRules.TypeOf(path) != DocumentType.Part ? _services.SolidWorks.StoredReferences(path) : new string[0];
        var outcome = _services.SolidWorks.OpenDocument(path, PathRules.TypeOf(path), readOnly);
        return Opened(outcome, path, "path", path, stored, context);
    }

    /// <summary>
    /// Design 1124: a 3DEXPERIENCE item by its PLM id, always read-only (question 1536), so an agent never edits one by
    /// accident. OpenDoc7 with PLMObjectSpecification, measured in 8.A and used by platform.export since 8.B.
    /// </summary>
    DocumentOpenResult OpenItem(DocumentOpenRequest request, IOperationContext context)
    {
        string plmId = PlatformExportRules.PlmId(request.PlmId, "plm_id");
        if (request.ReadOnly == false)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                "a 3DEXPERIENCE item always opens read-only, since swmcp never writes to the platform; leave read_only out, or use platform.export for a local copy to change",
                new JsonObject { ["field"] = "read_only" });
        }
        var loaded = PlatformDocuments.Find(_services.SolidWorks, plmId);
        if (loaded != null && loaded.Info().Visible)
        {
            loaded.Activate();
            return new DocumentOpenResult { Document = loaded.Info(), AlreadyOpen = true, ReadOnly = loaded.ReadOnly };
        }
        _itemLoadedBefore = loaded != null;
        var state = _services.SolidWorks.ReadPlatformState();
        if (state != PlatformState.Online)
        {
            throw PlatformApi.Unavailable(state == PlatformState.Offline ? "offline" : "none",
                state == PlatformState.Offline
                    ? "SOLIDWORKS is working offline from 3DEXPERIENCE, so an item cannot be opened by its PLM id; go online and open it again"
                    : "SOLIDWORKS has no 3DEXPERIENCE session; sign in from the 3DEXPERIENCE dashboard and open it again");
        }
        var outcome = _services.SolidWorks.OpenByPlmId(plmId, readOnly: true);
        if (outcome.Document == null && PlatformConnecting.Age(_services, outcome.Errors) is TimeSpan age)
            throw PlatformConnecting.Error(age, "the 3DEXPERIENCE item " + plmId);
        if (outcome.Document != null && !outcome.Document.Info().Visible) outcome.Document.Activate();
        if (_itemLoadedBefore && outcome.Document != null && !outcome.Document.ReadOnly)
        {
            context.Log.Warn($"document.open: the 3DEXPERIENCE item {plmId} was already loaded, writable, for an assembly that uses it; " +
                             "SOLIDWORKS keeps it as it was loaded, and swmcp still refuses to save it");
        }
        return Opened(outcome, "the 3DEXPERIENCE item " + plmId, "plm_id", plmId, new string[0], context);
    }

    /// <summary>What an open by path and by PLM id share once SOLIDWORKS has answered: warnings, missing and substituted files, the drawing left active.</summary>
    DocumentOpenResult Opened(OpenOutcome outcome, string label, string field, string value, IReadOnlyList<string> stored, IOperationContext context)
    {
        var warnings = SolidWorksCodes.LoadWarnings(outcome.Warnings).ToList();
        if (outcome.Document == null)
        {
            var errors = SolidWorksCodes.LoadErrors(outcome.Errors);
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"SOLIDWORKS did not open {label}: {string.Join(", ", errors.DefaultIfEmpty("no error reported"))}",
                new JsonObject
                {
                    [field] = value,
                    ["errors"] = errors.Select(n => (object?)n).ToList(),
                    ["warnings"] = warnings.Select(n => (object?)n).ToList(),
                });
        }
        var info = outcome.Document.Info();
        _services.Runtime.DocumentOpened(DocumentKeys.Of(info), owned: true);
        // Design 455: opened silently, so SOLIDWORKS never asked where a component's file went: the files it uses that are not there.
        var used = outcome.Document.UsedFiles();
        var missing = used.Where(f => !File.Exists(f)).ToList();
        if (missing.Count > 0)
        {
            context.Log.Warn($"document.open: {label} uses {missing.Count} file(s) that are not there: {string.Join(", ", missing)}");
            // SOLIDWORKS 2027 SP0 then asks, just after the open, to locate them (7.C live run; 2026 SP4 did not): cancelled,
            // so they stay missing as before.
            if (_services.CancelMissingReferencesPrompt(info.Path ?? label))
            {
                warnings.Add(MissingReferencesPrompt.WarningName);
                context.Log.Warn($"document.open: SOLIDWORKS asked to locate {label}'s missing files; the prompt was cancelled, so they stay missing");
            }
        }
        var substituted = Substitutions.Find(stored, used);
        foreach (var s in substituted) context.Log.Warn($"document.open: {label} names {s.Expected}, which is not there; SOLIDWORKS loaded {s.Loaded} instead");
        // Design 611: CADapter saw an older SOLIDWORKS leave one of a drawing's models active after opening it.
        if (info.Type == DocumentType.Drawing && !(_services.SolidWorks.ActiveDoc() is ISwDocument active && DocumentUse.Same(active, outcome.Document)))
        {
            context.Log.Warn($"document.open: SOLIDWORKS left {_services.SolidWorks.ActiveDoc()?.Info().Title ?? "nothing"} active after opening {label}; activating the drawing");
            outcome.Document.Activate();
        }
        return new DocumentOpenResult { Document = info, ReadOnly = outcome.Document.ReadOnly, Warnings = warnings, Missing = missing, Substituted = substituted };
    }

    /// <summary>The file or item is open, with a window, read-only when asked (always, for an item this call loaded).</summary>
    protected override void Verify(DocumentOpenRequest request, DocumentOpenResult result, IOperationContext context)
    {
        string what;
        ISwDocument? doc;
        bool readOnlyAsked;
        if (request.PlmId != null)
        {
            what = "the 3DEXPERIENCE item " + request.PlmId;
            doc = PlatformDocuments.Find(_services.SolidWorks, request.PlmId);
            readOnlyAsked = !_itemLoadedBefore;
        }
        else
        {
            string path = Path.GetFullPath(request.Path!);
            what = path;
            doc = _services.SolidWorks.Documents().FirstOrDefault(d => d.Info().Path is string p && DocumentKeys.Same(Path.GetFullPath(p), path));
            readOnlyAsked = request.ReadOnly == true;
        }
        if (doc == null) throw new SwAgentException(ErrorCode.VerificationFailed, $"{what} is not open after document.open");
        if (!doc.Info().Visible) throw new SwAgentException(ErrorCode.VerificationFailed, $"{what} is loaded but has no window after document.open");
        if (readOnlyAsked && !result.AlreadyOpen && !doc.ReadOnly)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{what} was asked to open read-only but is writable");
        if (doc.Info().Type == DocumentType.Drawing && !(_services.SolidWorks.ActiveDoc() is ISwDocument active && DocumentUse.Same(active, doc)))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"{what} is open but {_services.SolidWorks.ActiveDoc()?.Info().Title ?? "no document"} is the active document, although the drawing was activated after opening",
                new JsonObject { ["check"] = "active", ["document"] = what });
        }
    }
}

/// <summary>Design 1124, Guards: swmcp never saves a document that lives on the 3DEXPERIENCE platform.</summary>
internal static class PlatformGuard
{
    /// <summary>platform_document when <paramref name="info"/> lives on the platform; <paramref name="why"/> says what would have saved it.</summary>
    public static void RefuseSave(DocumentInfo info, string why)
    {
        if (info.Platform == null) return;
        throw new SwAgentException(ErrorCode.PlatformDocument,
            $"{info.Title} lives on the 3DEXPERIENCE platform (PLM id {info.Platform.PlmId}): {why}. swmcp never writes to the platform; " +
            "use platform.export to keep a local copy, or document.close with discard to leave it",
            new JsonObject
            {
                ["document"] = DocumentLocator.Label(info),
                ["plm_id"] = info.Platform.PlmId,
                ["use"] = "platform.export",
            });
    }

    /// <summary>
    /// The open platform document with unsaved changes that saving <paramref name="doc"/> would save first (SaveUsed), or
    /// null. A part saves nothing it uses, so for a part it is always null, as document.save has done since 8.A.
    /// </summary>
    public static DocumentInfo? DirtyPlatformUsed(ISolidWorksApplication sw, ISwDocument doc) =>
        doc.Info().Type == DocumentType.Part
            ? null
            : DocumentUse.Used(sw, doc).Select(d => d.Info()).FirstOrDefault(i => i.Dirty && i.Platform != null);
}

/// <summary>What document.save and document.save_as share: the save itself, then proof on disk that it happened.</summary>
static class Saving
{
    /// <summary>File times are not exact; a write within this much before the call began still counts as this call's.</summary>
    static readonly TimeSpan Slack = TimeSpan.FromSeconds(2);

    public static DocumentSaveResult Save(ISwDocument doc, string path, Func<SaveOutcome> save, IOperationContext context)
    {
        PlatformGuard.RefuseSave(doc.Info(), "saving it would save it to the platform");
        if (doc.ReadOnly)
        {
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"{doc.Info().Title} is open read-only and cannot be saved; close it and open it again without read_only",
                new JsonObject { ["errors"] = new System.Collections.Generic.List<object?> { "swReadOnlySaveError" } });
        }
        var started = DateTime.UtcNow;
        var outcome = save();
        var warnings = SolidWorksCodes.SaveWarnings(outcome.Warnings).ToList();
        if (!outcome.Saved)
        {
            var errors = SolidWorksCodes.SaveErrors(outcome.Errors);
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"SOLIDWORKS did not save {path}: {string.Join(", ", errors.DefaultIfEmpty("no error reported"))}",
                new JsonObject
                {
                    ["path"] = path,
                    ["errors"] = errors.Select(n => (object?)n).ToList(),
                    ["warnings"] = warnings.Select(n => (object?)n).ToList(),
                });
        }
        var file = new FileInfo(path);
        if (!file.Exists || file.LastWriteTimeUtc < started - Slack)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"SOLIDWORKS reported {path} saved, but {(file.Exists ? $"the file was last written at {file.LastWriteTimeUtc:o}, before this call" : "the file is not there")}",
                new JsonObject { ["path"] = path });
        }
        context.Log.Info($"saved {path} ({file.Length} bytes)");
        return new DocumentSaveResult { Document = doc.Info(), Path = path, Bytes = file.Length, Warnings = warnings };
    }

    /// <summary>The document is open at <paramref name="path"/> with no unsaved changes.</summary>
    public static void Verify(ISolidWorksApplication sw, string path)
    {
        var doc = sw.Documents().FirstOrDefault(d => d.Info().Path is string p && DocumentKeys.Same(Path.GetFullPath(p), path));
        if (doc == null) throw new SwAgentException(ErrorCode.VerificationFailed, $"no open document is {path} after saving it");
        if (doc.Info().Dirty) throw new SwAgentException(ErrorCode.VerificationFailed, $"{path} still has unsaved changes after saving it");
    }
}

public sealed class DocumentSaveOperation : Operation<DocumentSaveRequest, DocumentSaveResult>
{
    readonly AddInServices _services;

    public DocumentSaveOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentSaveResult Run(DocumentSaveRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, request.Document);
        var info = doc.Info();
        PlatformGuard.RefuseSave(info, "document.save would save it to the platform");
        // Before anything is saved: SaveUsed saves the dirty documents this one uses first.
        if (PlatformGuard.DirtyPlatformUsed(_services.SolidWorks, doc) is DocumentInfo used)
            PlatformGuard.RefuseSave(used, $"document.save of {info.Title}, which uses it, would save it to the platform first");
        if (info.Path == null)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{info.Title} has never been saved, so it has nowhere to be saved to; use document.save_as with a path",
                new JsonObject { ["field"] = "document", ["document"] = info.Title });
        }
        string path = Path.GetFullPath(info.Path);
        var referenced = info.Type != DocumentType.Part ? SaveUsed(doc, info, context) : new System.Collections.Generic.List<SavedFile>();
        var result = Saving.Save(doc, path, doc.Save, context);
        result.Referenced = referenced;
        return result;
    }

    /// <summary>
    /// Design 455, owner's answer 454: every document the assembly uses that has unsaved changes is saved first, where it
    /// is, and checked on disk. A failure stops before the assembly is saved and says which were saved already. A drawing
    /// saves the models it shows the same way (design 611, Drawing documents).
    /// </summary>
    System.Collections.Generic.List<SavedFile> SaveUsed(ISwDocument user, DocumentInfo info, IOperationContext context)
    {
        var dirty = DocumentUse.Used(_services.SolidWorks, user).Where(d => d.Info().Dirty).ToList();
        var saved = new System.Collections.Generic.List<SavedFile>();
        foreach (var used in dirty)
        {
            string path = Path.GetFullPath(used.Info().Path!);
            try
            {
                var one = Saving.Save(used, path, used.Save, context);
                saved.Add(new SavedFile { Document = one.Document, Path = one.Path, Bytes = one.Bytes });
            }
            catch (SwAgentException e)
            {
                var details = e.Error.Details ?? new JsonObject();
                details["saved"] = saved.Select(s => (object?)s.Path).ToList();
                details[info.Type == DocumentType.Drawing ? "drawing" : "assembly"] = DocumentLocator.Label(info);
                throw new SwAgentException(e.Code,
                    $"{e.Message}. {info.Title} was not saved{(saved.Count == 0 ? "" : $"; {saved.Count} of the documents it uses were saved before this one (details.saved)")}",
                    details);
            }
        }
        return saved;
    }

    protected override void Verify(DocumentSaveRequest request, DocumentSaveResult result, IOperationContext context)
    {
        foreach (var used in result.Referenced) Saving.Verify(_services.SolidWorks, used.Path);
        Saving.Verify(_services.SolidWorks, result.Path);
    }
}

public sealed class DocumentSaveAsOperation : Operation<DocumentSaveAsRequest, DocumentSaveResult>
{
    readonly AddInServices _services;

    public DocumentSaveAsOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentSaveResult Run(DocumentSaveAsRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, request.Document);
        var info = doc.Info();
        PlatformGuard.RefuseSave(info, "document.save_as of a platform document is not known to stay local, so it is refused");
        RefuseNeverSavedParts(doc, info, _services.Runtime.ImportedParts);
        string extension = info.Type switch
        {
            DocumentType.Assembly => ".SLDASM",
            DocumentType.Drawing => ".SLDDRW",
            _ => ".SLDPRT",
        };
        string path = PathRules.Writable(request.Path, "path", request.Overwrite == true, extension);
        string oldKey = DocumentKeys.Of(info);
        var other = _services.SolidWorks.Documents().FirstOrDefault(d =>
            d.Info().Path is string p && DocumentKeys.Same(Path.GetFullPath(p), path) && !DocumentKeys.Same(DocumentKeys.Of(d.Info()), oldKey));
        if (other != null)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{path} is open as another document ({other.Info().Title}); close it first or choose another path",
                new JsonObject { ["field"] = "path", ["path"] = path });
        }
        var result = Saving.Save(doc, path, () => doc.SaveAs(path), context);
        if (!DocumentKeys.Same(DocumentKeys.Of(result.Document), path))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"SOLIDWORKS wrote {path} but the document is still {DocumentKeys.Of(result.Document)}",
                new JsonObject { ["path"] = path });
        }
        _services.Runtime.DocumentRenamed(oldKey, path);
        _services.Runtime.ImportedParts.Remove(info.Title);
        return result;
    }

    protected override void Verify(DocumentSaveAsRequest request, DocumentSaveResult result, IOperationContext context) =>
        Saving.Verify(_services.SolidWorks, result.Path);

    /// <summary>
    /// Design 1125, Import: an imported assembly's parts are new documents that have never been saved, and saving the
    /// assembly first would have SOLIDWORKS ask where to put them. Refused, naming them, before anything is saved. A part
    /// file.import made counts as never saved until the agent saves it, whatever path SOLIDWORKS gives it (10.B live run).
    /// </summary>
    static void RefuseNeverSavedParts(ISwDocument doc, DocumentInfo info, ImportedParts imported)
    {
        if (info.Type != DocumentType.Assembly || !(doc.Assembly() is ISwAssembly asm)) return;
        var never = asm.Components(false).Select(asm.ModelOf).OfType<ISwDocument>().Select(m => m.Info())
            .Where(m => m.Path == null || imported.Contains(m.Title)).Select(m => m.Title).Distinct(StringComparer.Ordinal).ToList();
        if (never.Count == 0) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{info.Title} uses {never.Count} part(s) that have never been saved ({string.Join(", ", never)}), which SOLIDWORKS would ask where to save. " +
            "Save each with document.save_as first (document: its title), then the assembly",
            new JsonObject { ["field"] = "document", ["never_saved"] = never.Select(n => (object?)n).ToList() });
    }
}

public sealed class DocumentCloseOperation : Operation<DocumentCloseRequest, DocumentCloseResult>
{
    readonly AddInServices _services;

    public DocumentCloseOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentCloseResult Run(DocumentCloseRequest request, IOperationContext context)
    {
        var sw = _services.SolidWorks;
        var doc = DocumentLocator.Find(sw, request.Document);
        var info = doc.Info();
        string key = DocumentKeys.Of(info);
        var usedBy = DocumentUse.UsedBy(sw, doc).Select(d => DocumentLocator.Label(d.Info())).ToList();
        if (!info.Visible)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{info.Title} has no window: it is loaded only because {(usedBy.Count == 0 ? "an open assembly or drawing" : string.Join(", ", usedBy))} uses it. Close {(usedBy.Count == 1 ? usedBy[0] : "what uses it")} instead",
                new JsonObject { ["field"] = "document", ["document"] = key, ["used_by"] = usedBy.Select(u => (object?)u).ToList() });
        }
        // Designs 455 and 611: a document an assembly or drawing the agent owns uses is the agent's too.
        bool owned = DocumentUse.OwnedByAgent(sw, doc, _services.Runtime.Owned);
        if (!owned && request.UsersDocument != true)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{info.Title} was not opened or created by the agent, so it is the user's and was not closed; pass users_document: true only if the user asked for it to be closed",
                new JsonObject { ["field"] = "users_document", ["document"] = key });
        }
        // A document still used stays loaded with its changes; otherwise it and everything only it used go.
        var unloaded = usedBy.Count == 0 ? DocumentUse.WouldUnload(sw, doc).Select(d => d.Info()).ToList() : new System.Collections.Generic.List<DocumentInfo>();
        var lost = (usedBy.Count == 0 && info.Dirty ? new[] { info } : new DocumentInfo[0]).Concat(unloaded.Where(u => u.Dirty)).ToList();
        if (lost.Count > 0 && request.Discard != true)
        {
            string what = lost.Count == 1 && ReferenceEquals(lost[0], info)
                ? $"{info.Title} has unsaved changes"
                : $"closing {info.Title} would lose the unsaved changes of {string.Join(", ", lost.Select(l => l.Title))}";
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{what} and it was not closed; save {SaveFirst(info.Type)} first, or pass discard: true to lose them",
                new JsonObject { ["field"] = "discard", ["document"] = key, ["unsaved"] = lost.Select(l => (object?)DocumentLocator.Label(l)).ToList() });
        }
        sw.Close(doc);
        // SOLIDWORKS keeps a used part's changes in memory but clears its save flag with the window: set it again, so the
        // assembly's save writes the part and closing the assembly asks for discard (4.A live run, round 4).
        if (usedBy.Count > 0 && info.Dirty) doc.MarkDirty();
        _services.Runtime.Owned.Remove(key);
        foreach (var gone in unloaded) _services.Runtime.Owned.Remove(DocumentKeys.Of(gone));
        // An imported part closed with its assembly is gone: its title must not mark a later part of that name never saved.
        _services.Runtime.ImportedParts.KeepOnly(sw.Documents().Select(d => d.Info().Title));
        context.Log.Info($"document.close: {key}{(lost.Count > 0 ? $", unsaved changes discarded ({string.Join(", ", lost.Select(l => l.Title))})" : "")}"
            + $"{(unloaded.Count > 0 ? $", unloaded {string.Join(", ", unloaded.Select(u => u.Title))}" : "")}{(usedBy.Count > 0 ? $", still used by {string.Join(", ", usedBy)}" : "")}{(owned ? "" : ", the user's document, as asked")}");
        return new DocumentCloseResult { Closed = info, Discarded = lost.Count > 0, Unloaded = unloaded, StillUsedBy = usedBy };
    }

    /// <summary>What to save before closing: an assembly or drawing saves the documents it uses too.</summary>
    static string SaveFirst(DocumentType type) => type switch
    {
        DocumentType.Assembly => "the assembly (document.save saves its components too)",
        DocumentType.Drawing => "the drawing (document.save saves the models it shows too)",
        _ => "it",
    };

    /// <summary>
    /// The closed document is no longer open, nor anything it unloaded; or, when an assembly or drawing still uses it, it is still
    /// loaded but has no window.
    /// </summary>
    protected override void Verify(DocumentCloseRequest request, DocumentCloseResult result, IOperationContext context)
    {
        var open = _services.SolidWorks.Documents().Select(d => d.Info()).ToList();
        string key = DocumentKeys.Of(result.Closed);
        var still = open.FirstOrDefault(d => DocumentKeys.Same(DocumentKeys.Of(d), key));
        if (result.StillUsedBy.Count > 0)
        {
            if (still != null && still.Visible)
                throw new SwAgentException(ErrorCode.VerificationFailed, $"{key} still has its window after closing it");
            if (still != null && result.Closed.Dirty && !still.Dirty)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"{result.Closed.Title} lost its window, and SOLIDWORKS keeps its changes in memory but reports it saved, so nothing would save or protect them; " +
                    $"save it through what uses it (document.save of {string.Join(", ", result.StillUsedBy)}) now",
                    new JsonObject { ["document"] = key, ["dirty"] = false });
            }
            if (still == null)
            {
                // SOLIDWORKS unloaded it although an open document was read as using it (4.A live run, case 6).
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"{result.Closed.Title} was unloaded although {string.Join(", ", result.StillUsedBy)} was read as using it" +
                    (result.Closed.Dirty ? "; its unsaved changes are lost" : "; it had no unsaved changes"),
                    new JsonObject { ["document"] = key, ["unloaded"] = true, ["dirty"] = result.Closed.Dirty });
            }
            return;
        }
        if (still != null) throw new SwAgentException(ErrorCode.VerificationFailed, $"{key} is still open after closing it");
        var left = result.Unloaded.Where(u => open.Any(d => DocumentKeys.Same(DocumentKeys.Of(d), DocumentKeys.Of(u)))).Select(u => u.Title).ToList();
        if (left.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"{result.Closed.Title} closed, but SOLIDWORKS kept {string.Join(", ", left)} loaded, which nothing open uses",
                new JsonObject { ["loaded"] = left.Select(l => (object?)l).ToList() });
        }
    }
}

/// <summary>What document.rebuild and model.rebuild_status share.</summary>
static class RebuildStatus
{
    public static RebuildResult Of(ISwDocument doc)
    {
        var items = doc.WhatsWrong().ToList();
        return new RebuildResult
        {
            Document = doc.Info(),
            Errors = items.Count(i => !i.Warning),
            Warnings = items.Count(i => i.Warning),
            Items = items,
        };
    }

    public static void Verify(ISolidWorksApplication sw, RebuildResult result)
    {
        var doc = DocumentLocator.Find(sw, DocumentKeys.Of(result.Document));
        var now = Of(doc);
        if (now.Errors != result.Errors || now.Warnings != result.Warnings)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the rebuild status changed while it was read ({result.Errors} errors, {result.Warnings} warnings, now {now.Errors} and {now.Warnings}); ask again");
        }
    }
}

public sealed class DocumentRebuildOperation : Operation<DocumentRebuildRequest, RebuildResult>
{
    readonly AddInServices _services;

    public DocumentRebuildOperation(AddInServices services)
    {
        _services = services;
    }

    protected override RebuildResult Run(DocumentRebuildRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, request.Document);
        var kept = KeptSelection.Take(doc, _services.References);
        bool rebuilt = doc.Rebuild(request.Force == true);
        var lost = kept.Restore(doc, _services.References);
        var result = RebuildStatus.Of(doc);
        result.SelectionLost = KeptSelection.Reported(lost);
        if (!rebuilt && result.Items.Count == 0)
        {
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"SOLIDWORKS reported that {result.Document.Title} did not rebuild, but lists no feature with an error");
        }
        return result;
    }

    protected override void Verify(DocumentRebuildRequest request, RebuildResult result, IOperationContext context) =>
        RebuildStatus.Verify(_services.SolidWorks, result);
}

public sealed class ModelRebuildStatusOperation : Operation<ModelRebuildStatusRequest, RebuildResult>
{
    readonly AddInServices _services;

    public ModelRebuildStatusOperation(AddInServices services)
    {
        _services = services;
    }

    protected override RebuildResult Run(ModelRebuildStatusRequest request, IOperationContext context) =>
        RebuildStatus.Of(DocumentLocator.Find(_services.SolidWorks, request.Document));

    protected override void Verify(ModelRebuildStatusRequest request, RebuildResult result, IOperationContext context) =>
        RebuildStatus.Verify(_services.SolidWorks, result);
}
