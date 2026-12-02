using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// diag.platform_probe (design 1124, Measuring the bridge): every capability of the PLM add-in's API, every read on the
/// fixture part, the documented open by PLM id (read-only), an export of the part and the assembly, and a bookmark
/// download, once to the end and once stopped at the first step. A step that fails is recorded and the probe goes on.
/// Writes only under a new folder in the live scratch directory. Diagnostics only.
/// </summary>
public sealed class DiagPlatformProbeOperation : Operation<DiagPlatformProbeRequest, DiagPlatformProbeResult>
{
    readonly AddInServices _services;

    public DiagPlatformProbeOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DiagPlatformProbeResult Run(DiagPlatformProbeRequest request, IOperationContext context)
    {
        ProbeSteps.RequireDiagnostics(_services);
        string target = NewScratchFolder(request.Target);
        Directory.CreateDirectory(target);
        var result = new DiagPlatformProbeResult();
        string part = request.PartPlmId;

        void Step(string name, Func<string?> body) => ProbeSteps.Run(result.Steps, "diag.platform_probe", name, body, context);

        Step("state", () => WireNames.ForEnum(_services.SolidWorks.ReadPlatformState()));
        Step("addin_object", () => _services.SolidWorks.PlatformAddInObject() is object o ? PlatformApi.Describe(o) : null);
        Step("addin_path", () => _services.PlatformAddInPath());
        PlatformApi? bound = null;
        Step("bind", () =>
        {
            bound = _services.Platform();
            return $"{bound.ApiVersion}; entry {bound.EntryKind}";
        });
        if (bound is PlatformApi api)
        {
            foreach (var iface in PlatformMembers.Interfaces) Step("capability " + iface, () => api.MissingFor(iface) ?? "available");
            Step("connection", api.ConnectionStatus);
            Step("tenant", () => api.Tenant() == null ? null : "(set)");
            Step("platform_url", api.PlatformUrl);
            Step("work_folder", api.WorkFolder);
            Step("recent_bookmarks", api.RecentBookmarks);
            Step("revision", () => api.Revision(part));
            Step("maturity", () => api.MaturityState(part));
            Step("revisions", () => api.Revisions(part));
            Step("bookmarks", () => api.Bookmarks(part, withParent: true));
            Step("drawings", () => string.Join("|", api.Drawings(new[] { part })));
            Step("in_work_folder", () => api.IsFileInWorkFolder(part));
        }
        Step("open_by_plm_id", () =>
        {
            var outcome = _services.SolidWorks.OpenByPlmId(part, readOnly: true);
            if (outcome.Document == null)
            {
                return $"not opened: errors {string.Join(", ", SolidWorksCodes.LoadErrors(outcome.Errors).DefaultIfEmpty("none"))}; " +
                       $"warnings {string.Join(", ", SolidWorksCodes.LoadWarnings(outcome.Warnings).DefaultIfEmpty("none"))}";
            }
            var info = outcome.Document.Info();
            _services.Runtime.DocumentOpened(DocumentKeys.Of(info), owned: true);
            result.Opened = info;
            return $"opened {info.Title} ({info.Type}): path {info.Path ?? "none"}, read-only {outcome.Document.ReadOnly}, " +
                   $"plm_id {(info.Platform == null ? "none" : info.Platform.PlmId == part ? "the fixture's" : "another")}, model_type {info.Platform?.ModelType.ToString() ?? "none"}";
        });
        if (bound is PlatformApi calls)
        {
            if (result.Opened?.Path is string opened)
            {
                Step("phid_for_file", () => calls.PhidForFile(opened) == part ? "the fixture's" : "another");
                Step("file_status", () => calls.FileStatus(opened));
                Step("session_status", () => calls.SessionStatus(opened, ""));
            }
            Step("export_part", () => Written(calls.Export(part, Sub(target, "export-part")), Path.Combine(target, "export-part")));
            if (request.AssemblyPlmId is string assembly)
                Step("export_assembly", () => Written(calls.Export(assembly, Sub(target, "export-assembly")), Path.Combine(target, "export-assembly")));
            if (request.BookmarkId is string bookmark)
            {
                Step("check_before_download", () => calls.CheckBeforeDownload(bookmark, BookmarkMaturity.Any, (a, t) => true).ToString());
                var progress = new ProgressReporter(_services.Runtime.Events, context, _services.Runtime.UtcNow);
                Step("bookmark_download", () =>
                {
                    string dir = Sub(target, "bookmark");
                    var o = calls.DownloadBookmark(bookmark, BookmarkMaturity.Any, dir, progress.Step);
                    return $"code {o.Code}, {progress.Steps} progress step(s){(progress.Cancelled ? ", stopped at the deadline" : "")}; " +
                           $"locally modified {o.LocallyModified.Count}, duplicate {o.Duplicate.Count}, wrong {o.Wrong.Count}; {Written(null, dir)}";
                });
                Step("bookmark_download_cancelled", () =>
                {
                    string dir = Sub(target, "bookmark-cancelled");
                    int steps = 0;
                    var o = calls.DownloadBookmark(bookmark, BookmarkMaturity.Any, dir, (a, t) => { steps++; return false; });
                    return $"code {o.Code} after {steps} progress step(s); {Written(null, dir)}";
                });
            }
        }
        if (result.Opened?.Path is string packPath && Open(packPath) is ISwDocument packPart)
            Step("pack_and_go_part", () => Packed(packPart, Sub(target, "pack-part")));
        if (request.AssemblyPlmId is string assemblyId)
        {
            Step("pack_and_go_assembly", () =>
            {
                var opened = _services.SolidWorks.OpenByPlmId(assemblyId, readOnly: true);
                if (opened.Document == null)
                    return $"not opened: errors {string.Join(", ", SolidWorksCodes.LoadErrors(opened.Errors).DefaultIfEmpty("none"))}";
                try
                {
                    return Packed(opened.Document, Sub(target, "pack-assembly"));
                }
                finally
                {
                    _services.SolidWorks.Close(opened.Document);
                }
            });
        }
        return result;
    }

    /// <summary>
    /// The returned path, the files under <paramref name="dir"/>, and for each assembly or drawing how many of its
    /// references are inside it, stored and as SOLIDWORKS resolves them (plan 8.B: they differ for a Pack and Go copy).
    /// </summary>
    string Written(string? returned, string dir)
    {
        var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories) : new string[0];
        string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var references = files
            .Where(f => f.EndsWith(".SLDASM", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".SLDDRW", StringComparison.OrdinalIgnoreCase))
            .Select(f =>
            {
                var stored = _services.SolidWorks.StoredReferences(f);
                var resolved = _services.SolidWorks.ResolvedReferences(f);
                int Inside(IReadOnlyList<string> refs) => refs.Count(s => Path.GetFullPath(s).StartsWith(root, StringComparison.OrdinalIgnoreCase));
                return $"{Path.GetFileName(f)}: {Inside(stored)}/{stored.Count} stored references inside, {Inside(resolved)}/{resolved.Count} resolved inside";
            })
            .ToList();
        return $"returned {(returned == null ? "nothing" : returned.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? "a path inside the folder" : "a path elsewhere")}; " +
               $"{files.Length} file(s): {string.Join(", ", files.Select(f => $"{Path.GetFileName(f)} ({new FileInfo(f).Length} bytes)"))}" +
               (references.Count > 0 ? "; " + string.Join("; ", references) : "");
    }

    /// <summary>Pack and Go of <paramref name="doc"/> into <paramref name="dir"/>: each file's status, whether the source changed, and whether the copies carry a PLM id.</summary>
    string Packed(ISwDocument doc, string dir)
    {
        var before = doc.Info();
        var packed = doc.PackAndGo(new PackAndGoSpec { Folder = dir, IncludeDrawings = true, IncludeToolbox = true });
        var after = doc.Info();
        var copies = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
        int carry = copies.Count(f => _services.SolidWorks.FilePlmId(f) != null);
        return $"statuses {string.Join(",", packed.Files.Select(f => PackAndGoStatus.Name(f.Status)))}; " +
               $"source unchanged: dirty {before.Dirty}->{after.Dirty}, plm_id {(before.Platform?.PlmId == after.Platform?.PlmId ? "same" : "CHANGED")}; " +
               $"{carry}/{copies.Length} copies carry a PLM id; {Written(null, dir)}";
    }

    ISwDocument? Open(string path) =>
        _services.SolidWorks.Documents().FirstOrDefault(d => d.Info().Path is string p && DocumentKeys.Same(Path.GetFullPath(p), Path.GetFullPath(path)));

    static string Sub(string target, string name)
    {
        string dir = Path.Combine(target, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string NewScratchFolder(string path)
    {
        string root = Path.GetFullPath(LiveScratch.Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.IsPathRooted(path) ? Path.GetFullPath(path) : "";
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new SwAgentException(ErrorCode.InvalidArgument, $"target must be a full path under {LiveScratch.Root}, not '{path}'", new JsonObject { ["field"] = "target" });
        if (Directory.Exists(full) || File.Exists(full))
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{full} already exists; the probe writes only into a new folder", new JsonObject { ["field"] = "target" });
        return full;
    }

    /// <summary>Every step was recorded, and the part it opened is still open.</summary>
    protected override void Verify(DiagPlatformProbeRequest request, DiagPlatformProbeResult result, IOperationContext context)
    {
        if (result.Steps.Count == 0) throw new SwAgentException(ErrorCode.VerificationFailed, "the probe recorded no step");
        if (result.Opened?.Path is string path &&
            !_services.SolidWorks.Documents().Any(d => d.Info().Path is string open && DocumentKeys.Same(Path.GetFullPath(open), Path.GetFullPath(path))))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the probe opened {path}, but it is not open now");
        }
    }
}
