using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// file.import (design 1125, Import): a STEP or IGES file read by swmcp first (<see cref="StepFile"/>, <see cref="IgesFile"/>),
/// imported by SOLIDWORKS as a new native part or assembly with the import preferences set for the call, then checked
/// against what the file holds. A check that fails closes the new document without saving it: the import is the only
/// thing it did. The file is never written.
/// </summary>
public sealed class FileImportOperation : Operation<FileImportRequest, FileImportResult>
{
    readonly AddInServices _services;

    public FileImportOperation(AddInServices services)
    {
        _services = services;
    }

    /// <summary>What the file holds, as read before the import: the counts the document is checked against.</summary>
    sealed class Expected
    {
        public ImportFileFacts Facts { get; } = new ImportFileFacts();
        public DocumentType Type { get; set; }
        public IReadOnlyList<string> Products { get; set; } = Array.Empty<string>();
        public string Described { get; set; } = "";

        /// <summary>The box around the file's vertices in mm (STEP, when its unit is known); a part's box must hold it.</summary>
        public Box3? VerticesMm { get; set; }
    }

    protected override FileImportResult Run(FileImportRequest request, IOperationContext context)
    {
        string path = PathRules.Existing(request.Path, "path", ".step", ".stp", ".igs", ".iges");
        var format = FormatOf(path, request.Format);
        var expected = Read(path, format);
        var (saveAs, folder) = Destination(request, expected);
        if (expected.Type == DocumentType.Assembly) RefuseSameNamedParts(path, expected);
        if (_services.SolidWorks.OpenCommand() is string command)
        {
            throw new SwAgentException(ErrorCode.Busy,
                $"file.import was not started: the user has '{command}' open in SOLIDWORKS. That is the user's to finish or cancel; wait for it (or ask them), then try again. Nothing was imported",
                new JsonObject { ["reason"] = "user_editing", ["detected"] = "before", ["started"] = false, ["command"] = command });
        }
        var preferences = _services.ExportPreferences
            ?? throw new SwAgentException(ErrorCode.ApiError, "the scoped preferences are not set up in this add-in load, so nothing can be imported");

        var settings = ImportSettings.For();
        OpenOutcome outcome;
        IReadOnlyList<string> held;
        using (preferences.Apply(Name, settings))
        {
            held = preferences.ReadBack(settings);
            outcome = _services.SolidWorks.Import(path);
        }
        if (outcome.Document == null)
        {
            var errors = SolidWorksCodes.LoadErrors(outcome.Errors);
            throw new SwAgentException(ErrorCode.OperationFailed,
                errors.Count == 0
                    ? $"SOLIDWORKS imported nothing from {path}, and reported no error; the file holds {expected.Described}"
                    : $"SOLIDWORKS did not import {path}: {string.Join(", ", errors)}",
                new JsonObject
                {
                    ["path"] = path,
                    ["errors"] = errors.Select(n => (object?)n).ToList(),
                    ["file"] = expected.Described,
                    ["preferences"] = held.Select(p => (object?)p).ToList(),
                });
        }
        var doc = outcome.Document;
        var info = doc.Info();
        _services.Runtime.DocumentOpened(DocumentKeys.Of(info), owned: true);
        context.Log.Info($"file.import: {path} ({expected.Described}) imported as {info.Title}");
        var result = new FileImportResult { Document = info, Format = format, File = expected.Facts };
        result.Preferences.AddRange(settings.Select(s => s.ToString()));
        try
        {
            Check(doc, expected, result);
            if (saveAs != null) Save(doc, expected.Type, saveAs, folder!, result, context);
            else if (expected.Type == DocumentType.Assembly)
                foreach (var part in Parts(doc)) _services.Runtime.ImportedParts.Add(part.Info().Title);
            if (saveAs == null) result.Advice = expected.Type == DocumentType.Assembly
                ? $"Not saved. Save each component's part with document.save_as (by its title: {string.Join(", ", Parts(doc).Select(p => p.Info().Title))}) before the assembly; or import again with save_as and folder"
                : "Not saved. Save it with document.save_as and a .SLDPRT path";
        }
        catch (Exception e)
        {
            string title = info.Title;
            _services.SolidWorks.Close(doc);
            _services.Runtime.Owned.Remove(DocumentKeys.Of(info));
            context.Log.Warn($"file.import: {title} was closed without saving: {e.Message}");
            var known = e as SwAgentException;
            var details = known?.Error.Details ?? new JsonObject { ["exception"] = e.GetType().FullName };
            details["closed"] = title;
            details["file"] = expected.Described;
            throw new SwAgentException(known?.Code ?? ErrorCode.OperationFailed,
                $"{known?.Error.Message ?? e.Message}; the imported document {title} was closed without saving", details);
        }
        result.Document = doc.Info();
        return result;
    }

    /// <summary>The new document is still the active one, of the type the file implies, and what save_as saved has no unsaved changes.</summary>
    protected override void Verify(FileImportRequest request, FileImportResult result, IOperationContext context)
    {
        var active = _services.SolidWorks.ActiveDoc()?.Info();
        if (active == null || !DocumentKeys.Same(DocumentKeys.Of(active), DocumentKeys.Of(result.Document)))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the imported document {result.Document.Title} is not the active document after the import");
        if (active.Type != result.Document.Type)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{active.Title} is {WireNames.ForEnum(active.Type)} now, not {WireNames.ForEnum(result.Document.Type)}");
        foreach (var saved in result.Saved) Saving.Verify(_services.SolidWorks, saved.Path);
    }

    /// <summary>
    /// invalid_argument, before anything is imported, when a part open in SOLIDWORKS has the name of one of the file's
    /// products: SOLIDWORKS then uses that document for the product's components instead of the file's geometry (10.B
    /// live run, 2027 SP0: the pair's STEP names its part "block", and with block.SLDPRT open both components were it).
    /// </summary>
    void RefuseSameNamedParts(string path, Expected expected)
    {
        static string Bare(string name) => Path.GetFileNameWithoutExtension(name.Trim());
        var products = new HashSet<string>(expected.Products.Select(Bare), StringComparer.OrdinalIgnoreCase);
        var clashes = _services.SolidWorks.Documents().Select(d => d.Info())
            .Where(d => d.Type == DocumentType.Part && products.Contains(Bare(d.Path ?? d.Title)))
            .Select(d => d.Path ?? d.Title)
            .ToList();
        if (clashes.Count == 0) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"path: {Path.GetFileName(path)} names a part {string.Join(", ", clashes.Select(Bare))}, and {string.Join(", ", clashes)} is open with that name; SOLIDWORKS would use the open document for those components instead of the file's. Save and close it, then import again. Nothing was imported",
            new JsonObject { ["field"] = "path", ["open_documents"] = clashes.Select(c => (object?)c).ToList() });
    }

    static ImportFormat FormatOf(string path, ImportFormat? asked)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        var byExtension = extension == ".igs" || extension == ".iges" ? ImportFormat.Iges : ImportFormat.Step;
        if (asked != null && asked != byExtension)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"format: {WireNames.ForEnum(asked.Value)} was asked, but {Path.GetFileName(path)} has the {extension} extension of {WireNames.ForEnum(byExtension)}; rename the file or leave format out",
                new JsonObject { ["field"] = "format" });
        }
        return byExtension;
    }

    /// <summary>Reads the file; invalid_argument when it is not the format its extension says.</summary>
    static Expected Read(string path, ImportFormat format)
    {
        var expected = new Expected();
        try
        {
            if (format == ImportFormat.Step)
            {
                var step = StepFile.Read(path);
                expected.Type = step.IsAssembly ? DocumentType.Assembly : DocumentType.Part;
                expected.Products = step.ProductNames;
                expected.Facts.Schema = step.Schema;
                expected.Facts.Solids = step.Solids;
                expected.Facts.Surfaces = step.Surfaces;
                expected.Facts.Occurrences = step.Occurrences;
                expected.Facts.Unit = step.LengthUnit;
                expected.Facts.MmPerUnit = step.MmPerUnit;
                expected.Described = step.ToString();
                if (step.VertexExtents is Box3 v && step.MmPerUnit is double mm)
                {
                    expected.VerticesMm = new Box3
                    {
                        Min = new Point3(v.Min.X * mm, v.Min.Y * mm, v.Min.Z * mm),
                        Max = new Point3(v.Max.X * mm, v.Max.Y * mm, v.Max.Z * mm),
                    };
                }
            }
            else
            {
                var iges = IgesFile.Read(path);
                expected.Type = DocumentType.Part;
                expected.Facts.Solids = iges.Solids;
                expected.Facts.Surfaces = iges.Faces;
                expected.Facts.Unit = iges.UnitsName.Length > 0 ? iges.UnitsName : null;
                expected.Facts.MmPerUnit = iges.MmPerUnit;
                expected.Described = iges.ToString();
            }
        }
        catch (Exception e) when (e is FormatException || e is IOException)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"path: {Path.GetFileName(path)} is not {(format == ImportFormat.Step ? "a STEP" : "an IGES")} file as its extension says: {e.Message}",
                new JsonObject { ["field"] = "path", ["path"] = path });
        }
        if (expected.Facts.Solids + expected.Facts.Surfaces == 0 && expected.Type == DocumentType.Part)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"path: {Path.GetFileName(path)} holds no solid or surface body ({expected.Described}), so there is nothing to import",
                new JsonObject { ["field"] = "path", ["path"] = path });
        }
        return expected;
    }

    /// <summary>
    /// Where save_as puts the document and, for an assembly, its components: both checked before SOLIDWORKS is called,
    /// each component file (named for the file's products) refused if it exists. Nulls when nothing is to be saved.
    /// </summary>
    static (string? SaveAs, string? Folder) Destination(FileImportRequest request, Expected expected)
    {
        bool assembly = expected.Type == DocumentType.Assembly;
        if (request.SaveAs == null)
        {
            if (request.Folder != null)
                throw new SwAgentException(ErrorCode.InvalidArgument, "folder: it is where save_as saves an assembly's components, and save_as is not given", new JsonObject { ["field"] = "folder" });
            return (null, null);
        }
        string want = assembly ? ".SLDASM" : ".SLDPRT";
        if (!string.Equals(Path.GetExtension(request.SaveAs), want, StringComparison.OrdinalIgnoreCase))
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"save_as: the file is {(assembly ? $"an assembly ({expected.Facts.Occurrences} component occurrences)" : "a part")}, so save_as must be a {want} path",
                new JsonObject { ["field"] = "save_as" });
        }
        string saveAs = PathRules.Writable(request.SaveAs, "save_as", overwrite: false, want);
        if (!assembly)
        {
            if (request.Folder != null)
                throw new SwAgentException(ErrorCode.InvalidArgument, "folder: it is for an assembly's components, and the file is a part", new JsonObject { ["field"] = "folder" });
            return (saveAs, null);
        }
        string folder = Path.GetFullPath(request.Folder ?? Path.GetDirectoryName(saveAs)!);
        if (!Directory.Exists(folder))
            throw new SwAgentException(ErrorCode.InvalidArgument, $"folder: {folder} does not exist", new JsonObject { ["field"] = "folder" });
        var taken = expected.Products.Select(p => ComponentPath(folder, p)).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (taken.Count > 0) throw Taken(taken);
        return (saveAs, folder);
    }

    static string ComponentPath(string folder, string title)
    {
        string name = title;
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        if (name.EndsWith(".SLDPRT", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 7);
        return Path.Combine(folder, name + ".SLDPRT");
    }

    static SwAgentException Taken(IReadOnlyList<string> files) =>
        new SwAgentException(ErrorCode.InvalidArgument,
            $"folder: saving the assembly's components would overwrite {string.Join(", ", files)}; choose another folder or move those files",
            new JsonObject { ["field"] = "folder", ["files"] = files.Select(f => (object?)f).ToList() });

    /// <summary>The imported assembly's part documents, each once (two instances of a part are one document).</summary>
    static List<ISwDocument> Parts(ISwDocument doc)
    {
        var asm = doc.Assembly();
        if (asm == null) return new List<ISwDocument>();
        var parts = new List<ISwDocument>();
        foreach (var c in asm.Components(false))
        {
            if (asm.Read(c).Subassembly) continue;
            var model = asm.ModelOf(c);
            if (model != null && !parts.Any(p => p.Info().Title == model.Info().Title)) parts.Add(model);
        }
        return parts;
    }

    /// <summary>The new document against the file: type, rebuild, bodies or components, then its size and faults reported.</summary>
    void Check(ISwDocument doc, Expected expected, FileImportResult result)
    {
        var info = doc.Info();
        var active = _services.SolidWorks.ActiveDoc()?.Info();
        if (active == null || !DocumentKeys.Same(DocumentKeys.Of(active), DocumentKeys.Of(info)))
            throw Failed("active", $"the imported document {info.Title} is not the active document", info.Title, active?.Title ?? "none");
        if (info.Type != expected.Type)
            throw Failed("document_type", $"SOLIDWORKS made {WireNames.ForEnum(info.Type)} of a file that holds {expected.Described}", WireNames.ForEnum(expected.Type), WireNames.ForEnum(info.Type));
        result.Checks.Add($"{info.Title} is the active document, {(expected.Type == DocumentType.Assembly ? "an assembly, as the file's occurrences say" : "a part, as the file has no assembly structure")}");
        var errors = doc.WhatsWrong().Where(p => !p.Warning).ToList();
        if (errors.Count > 0)
            throw Failed("rebuild", $"{info.Title} has rebuild errors after the import: {string.Join(", ", errors.Select(e => $"{e.Feature} ({e.Code})"))}", "none", errors.Count.ToString());
        result.Checks.Add("no rebuild errors");

        var bodies = new List<(string Owner, BodyCheck Body)>();
        if (expected.Type == DocumentType.Assembly)
        {
            var asm = doc.Assembly() ?? throw Failed("document_type", $"{info.Title} says it is an assembly, but SOLIDWORKS gives no assembly for it", "assembly", "none");
            var components = asm.Components(false);
            result.Components = components.Count;
            if (components.Count != expected.Facts.Occurrences)
                throw Failed("components", $"{info.Title} has {components.Count} components, nested ones included, where the file places {expected.Facts.Occurrences}", expected.Facts.Occurrences.ToString(), components.Count.ToString());
            // Each part's bodies count once, however many components use it: a STEP file holds a product's B-reps once and
            // places them by each occurrence (10.B live run, SOLIDWORKS 2027 SP0: the pair's two blocks, one B-rep, one part).
            var counted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in components)
            {
                var read = asm.Read(c);
                if (read.Subassembly) continue;
                var model = asm.ModelOf(c) ?? throw Failed("component_bodies", $"the component {read.Name} has no part loaded", "a part with a body", "nothing loaded");
                var own = model.BodyChecks();
                if (own.Count == 0) throw Failed("component_bodies", $"the component {read.Name} has no body", "at least one body", "none");
                var part = model.Info();
                if (counted.Add(part.Path ?? part.Title)) bodies.AddRange(own.Select(b => (part.Title, b)));
            }
            result.Checks.Add($"{components.Count} components, nested ones included, as the file's {expected.Facts.Occurrences} NEXT_ASSEMBLY_USAGE_OCCURRENCE; each part has a body");
        }
        else
        {
            bodies.AddRange(doc.BodyChecks().Select(b => (info.Title, b)));
            // "BaseBody" is the Imported feature's type on SOLIDWORKS 2027 SP0 (10.B live run: one per imported STEP or IGES body).
            result.ImportedFeatures = doc.Features().Count(f => f.Type == "BaseBody");
            if (bodies.Count > 0 && result.ImportedFeatures == 0)
                throw Failed("imported_features", $"{info.Title} has bodies but no Imported feature: SOLIDWORKS did not import it as a native part (is 3D Interconnect still on?)", "at least one", "0");
        }
        result.SolidBodies = bodies.Count(b => b.Body.Solid);
        result.SurfaceBodies = bodies.Count(b => !b.Body.Solid);
        var surfaces = bodies.Where(b => !b.Body.Solid).Select(b => $"{b.Owner}/{b.Body.Name}").ToList();
        if (expected.Facts.Solids > 0)
        {
            foreach (var s in surfaces) result.Warnings.Add($"{s} is a surface body; the file's solids may have come in as surfaces");
            if (result.SolidBodies != expected.Facts.Solids)
            {
                throw Failed("solid_bodies",
                    $"{info.Title} has {result.SolidBodies} solid bodies where the file holds {expected.Facts.Solids}{(surfaces.Count == 0 ? "" : $"; SOLIDWORKS left {string.Join(", ", surfaces)} as surfaces")}",
                    expected.Facts.Solids.ToString(), result.SolidBodies.ToString());
            }
            result.Checks.Add($"{result.SolidBodies} solid bodies{(expected.Type == DocumentType.Assembly ? ", each part once" : "")}, as the file's {expected.Facts.Solids} solid B-reps; {result.SurfaceBodies} surface bodies");
        }
        else
        {
            if (bodies.Count == 0)
                throw Failed("bodies", $"{info.Title} has no body from a file of {expected.Facts.Surfaces} surfaces", "at least one body", "none");
            result.Checks.Add($"the file has no solid, only {expected.Facts.Surfaces} surfaces: SOLIDWORKS made {result.SolidBodies} solid and {result.SurfaceBodies} surface bodies of them");
        }
        foreach (var (owner, body) in bodies.Where(b => b.Body.Faults > 0))
            result.Warnings.Add($"{owner}/{body.Name} has {body.Faults} faults (IBody2.Check3); the geometry is the file's");
        // The exact box: right after an import SOLIDWORKS 2027 SP0's quick box is empty, 0, 0, 0 to 0, 0, 0 (10.B live run).
        result.Box = result.SolidBodies == 0 ? null : doc.BoundingBox(true);
        if (expected.Type == DocumentType.Part && expected.VerticesMm is Box3 vertices && result.Box is Box3 box)
        {
            // The scale check (10.B live run): a file whose unit SOLIDWORKS did not take comes in 25.4 times too small or
            // big. The part's exact box must hold every vertex of the file.
            double size = Math.Max(vertices.Max.X - vertices.Min.X, Math.Max(vertices.Max.Y - vertices.Min.Y, vertices.Max.Z - vertices.Min.Z));
            double tolerance = 0.01 + 1e-6 * size;
            bool holds = box.Min.X <= vertices.Min.X + tolerance && box.Min.Y <= vertices.Min.Y + tolerance && box.Min.Z <= vertices.Min.Z + tolerance
                && box.Max.X >= vertices.Max.X - tolerance && box.Max.Y >= vertices.Max.Y - tolerance && box.Max.Z >= vertices.Max.Z - tolerance;
            string Said(Box3 b) => FormattableString.Invariant($"({b.Min.X:0.###}, {b.Min.Y:0.###}, {b.Min.Z:0.###}) to ({b.Max.X:0.###}, {b.Max.Y:0.###}, {b.Max.Z:0.###}) mm");
            if (!holds)
            {
                throw Failed("box",
                    $"{info.Title}'s box {Said(box)} does not hold the file's vertices {Said(vertices)} (read in {expected.Facts.Unit}): SOLIDWORKS did not take the file's unit",
                    Said(vertices), Said(box));
            }
            result.Checks.Add($"the part's box holds the file's vertices, {Said(vertices)}, within {tolerance:0.###} mm");
        }
        result.VolumeMm3 = result.SolidBodies == 0 ? 0 : doc.Mass()?.VolumeMm3 ?? 0;
    }

    /// <summary>save_as: an assembly's parts first, each to folder by its title (refused if one exists now), then the document.</summary>
    void Save(ISwDocument doc, DocumentType type, string saveAs, string folder, FileImportResult result, IOperationContext context)
    {
        if (type == DocumentType.Assembly)
        {
            var parts = Parts(doc).Select(p => (Doc: p, Path: ComponentPath(folder, p.Info().Title))).ToList();
            var taken = parts.Select(p => p.Path).Where(File.Exists).ToList();
            if (taken.Count > 0) throw Taken(taken);
            foreach (var (part, path) in parts)
            {
                var one = Saving.Save(part, path, () => part.SaveAs(path), context);
                result.Saved.Add(new SavedFile { Document = one.Document, Path = one.Path, Bytes = one.Bytes });
            }
        }
        var saved = Saving.Save(doc, saveAs, () => doc.SaveAs(saveAs), context);
        _services.Runtime.DocumentRenamed(DocumentKeys.Of(result.Document), saveAs);
        result.Saved.Add(new SavedFile { Document = saved.Document, Path = saved.Path, Bytes = saved.Bytes });
        result.Checks.Add($"saved to {saveAs}{(result.Saved.Count > 1 ? $" after its {result.Saved.Count - 1} parts in {folder}" : "")}");
    }

    static SwAgentException Failed(string check, string message, string expected, string measured) =>
        new SwAgentException(ErrorCode.VerificationFailed, message, new JsonObject { ["check"] = check, ["expected"] = expected, ["measured"] = measured });
}
