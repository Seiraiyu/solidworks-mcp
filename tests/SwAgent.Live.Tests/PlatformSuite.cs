using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SwAgent.Client;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>The fixture's ids, from %LOCALAPPDATA%\solidworks-mcp\platform-fixture.json: the owner's data, never committed.</summary>
public sealed class PlatformFixture
{
    public static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "solidworks-mcp", "platform-fixture.json");

    public string Part { get; set; } = "";
    public string? Assembly { get; set; }
    public string? Bookmark { get; set; }

    public static PlatformFixture? Read() =>
        File.Exists(FilePath)
            ? JsonSerializer.Deserialize<PlatformFixture>(File.ReadAllText(FilePath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            : null;
}

/// <summary>Keeps the owner's data (ids, tenant, addresses) out of what the suite reports.</summary>
public static class Redact
{
    public static string Text(string? value, IEnumerable<(string Secret, string Label)> secrets)
    {
        if (value == null) return "null";
        foreach (var (secret, label) in secrets.Where(s => !string.IsNullOrEmpty(s.Secret)).OrderByDescending(s => s.Secret.Length))
            value = value.Replace(secret, label);
        // SOLIDWORKS' platform file folder is named for the tenant and the signed-in account, and a tenant id appears
        // in platform names (prd-<tenant>-…): both are masked even when platform.status could not read them.
        value = PlatformFolder.Replace(value, @"$1<platform folder>");
        return TenantId.Replace(value, "<tenant>");
    }

    static readonly System.Text.RegularExpressions.Regex PlatformFolder =
        new System.Text.RegularExpressions.Regex(@"(\\DassaultSystemes\\3DEXPERIENCE\\)[^\\]+", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    static readonly System.Text.RegularExpressions.Regex TenantId = new System.Text.RegularExpressions.Regex(@"\bR\d{10,}\b");

    /// <summary>What a value looks like without its content: a JSON object's keys, a JSON array's length and first item's keys, or a text's length.</summary>
    public static string Shape(string? value)
    {
        if (value == null) return "null";
        string t = value.Trim();
        if (t.StartsWith("{", StringComparison.Ordinal) || t.StartsWith("[", StringComparison.Ordinal))
        {
            try
            {
                using var doc = JsonDocument.Parse(t);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object) return "JSON object {" + string.Join(", ", root.EnumerateObject().Select(p => p.Name)) + "}";
                int n = root.GetArrayLength();
                string first = n > 0 && root[0].ValueKind == JsonValueKind.Object ? " {" + string.Join(", ", root[0].EnumerateObject().Select(p => p.Name)) + "}" : "";
                return $"JSON array of {n}{first}";
            }
            catch (JsonException)
            {
            }
        }
        return $"text, {value.Length} chars";
    }
}

/// <summary>The platform suite's run: its own id (…-platform-suite), directory, scratch directory and report, and what one case leaves for the next.</summary>
public sealed class PlatformSuiteRun : LiveRun
{
    public PlatformSuiteRun()
        : base("platform-suite")
    {
    }

    public PlatformFixture? Fixture { get; set; }
    public PlatformStatusResult? Status { get; set; }
    public DiagPlatformProbeResult? Probe { get; set; }
    public PlatformExportResult? Export { get; set; }
}

/// <summary>
/// The platform live suite (design 1124, plans 8.A to 8.C): SOLIDWORKS' 3DEXPERIENCE state, a local part with no platform
/// identity, diag.platform_probe on the owner's fixture, the guards on the platform part it opened, export, and
/// document.open by PLM id. Never writes to the platform. The report holds only shapes and redacted text; the probe's raw
/// result stays in the run's directory as platform-probe.raw.json and is never attached anywhere. Skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class PlatformSuite : IClassFixture<PlatformSuiteRun>
{
    /// <summary>Probe steps whose text is swmcp's own (with ids redacted); every other step is reported by shape only.</summary>
    static readonly string[] OwnText =
    {
        "state", "addin_object", "addin_path", "bind", "connection", "tenant", "revision", "maturity", "open_by_plm_id",
        "phid_for_file", "file_status", "session_status", "export_part", "export_assembly", "check_before_download",
        "bookmark_download", "bookmark_download_cancelled", "pack_and_go_part", "pack_and_go_assembly",
    };

    readonly PlatformSuiteRun _run;

    public PlatformSuite(PlatformSuiteRun run)
    {
        _run = run;
    }

    Supervisor Sw => _run.Supervisor;

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        Sw.CallAsync<TRequest, TResult>(request, TimeSpan.FromMinutes(10));

    static async Task<SwAgentException> Refused(Func<Task> call) => await Assert.ThrowsAsync<SwAgentException>(call);

    IEnumerable<(string, string)> Secrets()
    {
        var f = _run.Fixture;
        var s = _run.Status;
        return new[]
        {
            (f?.Part ?? "", "<part id>"), (f?.Assembly ?? "", "<assembly id>"), (f?.Bookmark ?? "", "<bookmark id>"),
            (s?.Tenant ?? "", "<tenant>"), (s?.PlatformUrl ?? "", "<platform url>"), (s?.WorkFolder ?? "", "<work folder>"),
        };
    }

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_the_fixture_named() => _run.CaseAsync(1, "SOLIDWORKS ready, diagnostics on, the fixture file there", async () =>
    {
        var fixture = PlatformFixture.Read()
            ?? throw _run.Stop($"no fixture file at {PlatformFixture.FilePath}; it names the swmcp-suites fixture's ids (plan 8.A, Task 14)");
        if (fixture.Part.Length == 0) throw _run.Stop($"{PlatformFixture.FilePath} names no part");
        _run.Fixture = fixture;
        await _run.PrepareSolidWorksAsync();
        var clock = Stopwatch.StartNew();
        SessionStatusResult status;
        while (true)
        {
            try
            {
                status = await Sw.CallAsync<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest(), TimeSpan.FromSeconds(60));
                break;
            }
            catch (SwAgentException e) when ((e.Code == ErrorCode.SwStarting || e.Code == ErrorCode.Busy) && clock.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(2000);
            }
        }
        await _run.RequireOnlyOwnDocumentsAsync();
        try
        {
            await Call<DiagSleepRequest, DiagSleepResult>(new DiagSleepRequest { Ms = 1 });
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument)
        {
            throw _run.Stop("diagnostic operations are off in this add-in load; rerun: " + e.Message);
        }
        _run.SwRevision = status.SwRevision;
        _run.AddinVersion = status.AddinVersion;
        Assert.Equal(Protocol.Version, status.ProtocolVersion);
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}, protocol {status.ProtocolVersion}; fixture names a part" +
               (fixture.Assembly == null ? "" : ", an assembly") + (fixture.Bookmark == null ? "" : ", a bookmark");
    });

    [SkippableFact, Step(2)]
    public Task SOLIDWORKS_is_online_to_the_platform() => _run.CaseAsync(2, "platform.status: online, connection and capabilities", async () =>
    {
        var status = await Call<PlatformStatusRequest, PlatformStatusResult>(new PlatformStatusRequest());
        _run.Status = status;
        if (status.State != PlatformState.Online)
            throw _run.Stop($"SOLIDWORKS is {WireNames.ForEnum(status.State)}, not online to 3DEXPERIENCE: signing in is the owner's; tell the coxswain");
        var missing = status.Capabilities.Where(c => !c.Available).Select(c => c.Name).ToList();
        return $"online; connection {(status.Connection == null ? "unknown" : WireNames.ForEnum(status.Connection.Value))}; tenant {(status.Tenant == null ? "unknown" : "set")}; " +
               $"{status.Api ?? "API not bound"}; add-in {status.AddinVersion ?? "unknown"}; capabilities available {status.Capabilities.Count - missing.Count}/{status.Capabilities.Count}" +
               (missing.Count == 0 ? "" : " (missing: " + string.Join(", ", missing) + ")") +
               (status.Unavailable == null ? "" : "; unavailable: " + Redact.Text(status.Unavailable, Secrets()));
    });

    [SkippableFact, Step(3)]
    public Task A_local_part_has_no_platform_identity_and_still_saves() => _run.CaseAsync(3, "a local part: no DocumentInfo.platform, document.save works", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string path = _run.Guard.NewScratchPath("local-part");
        _run.Guard.Created(path);
        var part = await Call<DiagScratchPartRequest, DocumentInfo>(new DiagScratchPartRequest { Path = path });
        Assert.Null(part.Platform);
        Assert.True(part.Dirty);
        var saved = await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = path });
        Assert.Null(saved.Document.Platform);
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = path, UsersDocument = true });
        return $"local part has no platform identity; document.save wrote {saved.Bytes} bytes";
    });

    [SkippableFact, Step(4)]
    public Task The_probe_measures_the_PLM_add_ins_API() => _run.CaseAsync(4, "diag.platform_probe on the fixture", async () =>
    {
        var fixture = _run.Fixture ?? throw _run.Stop("case 1 read no fixture");
        await _run.RequireOnlyOwnDocumentsAsync();
        var probe = await Call<DiagPlatformProbeRequest, DiagPlatformProbeResult>(new DiagPlatformProbeRequest
        {
            PartPlmId = fixture.Part,
            AssemblyPlmId = fixture.Assembly,
            BookmarkId = fixture.Bookmark,
            Target = Path.Combine(_run.Guard.ScratchDirectory, "probe"),
        });
        _run.Probe = probe;
        File.WriteAllText(Path.Combine(_run.Directory, "platform-probe.raw.json"), JsonCodec.Serialize(probe));
        if (probe.Opened?.Path is string opened) _run.Guard.Created(opened);
        var secrets = Secrets().ToList();
        string Report(PlatformProbeStep s) =>
            $"{s.Name}: {(s.Ok ? "ok" : "FAILED")} {s.Ms} ms, " +
            (!s.Ok ? Redact.Text(s.Error, secrets)
                : OwnText.Contains(s.Name) || s.Name.StartsWith("capability ", StringComparison.Ordinal) ? Redact.Text(s.Value, secrets)
                : Redact.Shape(s.Value));
        string evidence = string.Join("; ", probe.Steps.Select(Report));
        Assert.True(probe.Opened != null, "the fixture part did not open by its PLM id: " + evidence);
        Assert.Equal(fixture.Part, probe.Opened!.Platform?.PlmId);
        return evidence;
    });

    [SkippableFact, Step(5)]
    public Task Nothing_saves_the_platform_part() => _run.CaseAsync(5, "document.save, save_as and the escape hatch refuse the platform part", async () =>
    {
        Skip.If(_run.Probe?.Opened?.Path == null, "the probe opened no platform part");
        string doc = _run.Probe!.Opened!.Path!;
        var save = await Refused(() => Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = doc }));
        Assert.Equal(ErrorCode.PlatformDocument, save.Code);
        var saveAs = await Refused(() => Call<DocumentSaveAsRequest, DocumentSaveResult>(new DocumentSaveAsRequest { Document = doc, Path = _run.Guard.NewScratchPath("platform-copy") }));
        Assert.Equal(ErrorCode.PlatformDocument, saveAs.Code);
        var hatchSave = await Refused(() => Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "document", Document = doc, Member = "Save3", Args = new List<object?> { 1L, 0L, 0L } }));
        Assert.Equal("writes_platform", hatchSave.Error.Details!["reason"]);
        var upload = await Refused(() => Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "document", Document = doc, Member = "Extension.SaveTo3DExperience", Args = new List<object?> { null, 0L, 0L } }));
        Assert.Equal("writes_platform", upload.Error.Details!["reason"]);
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = doc, Discard = true });
        return "document.save: platform_document; document.save_as: platform_document; api.call Save3: writes_platform; " +
               "api.call Extension.SaveTo3DExperience: writes_platform; the platform part closed with discard";
    });

    [SkippableFact, Step(7)]
    public Task An_item_is_read() => _run.CaseAsync(7, "platform.item on the fixture part", async () =>
    {
        var fixture = _run.Fixture ?? throw _run.Stop("case 1 read no fixture");
        var item = await Call<PlatformItemRequest, PlatformItemResult>(new PlatformItemRequest { PlmId = fixture.Part });
        Assert.Equal(fixture.Part, item.PlmId);
        return $"open {item.Open}; title {(item.Title == null ? "unknown" : "known")}; revision {(item.Revision == null ? "absent" : "read")}; " +
               $"maturity {item.Maturity ?? "absent"}; bookmarks {item.Bookmarks?.Count.ToString() ?? "absent"}; " +
               (item.Unavailable == null ? "API readable" : "unavailable: " + Redact.Text(item.Unavailable, Secrets()));
    });

    [SkippableFact, Step(8)]
    public Task Bookmarks_are_listed_or_unavailable() => _run.CaseAsync(8, "platform.bookmarks: the recent bookmarks", async () =>
    {
        try
        {
            var list = await Call<PlatformBookmarksRequest, PlatformBookmarksResult>(new PlatformBookmarksRequest());
            Assert.True(list.Raw != null || list.Bookmarks.Any(b => b.Title == "swmcp-suites"), "swmcp-suites is not among the recent bookmarks: " + Redact.Shape(list.Raw));
            return list.Raw == null ? $"{list.Bookmarks.Count} recent bookmark(s), swmcp-suites among them" : "raw text: " + Redact.Shape(list.Raw);
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.PlatformUnavailable)
        {
            return "unavailable: " + Redact.Text(e.Message, Secrets());
        }
    });

    [SkippableFact, Step(9)]
    public Task The_assembly_exports_with_its_references_inside() => _run.CaseAsync(9, "platform.export of the fixture assembly and part", async () =>
    {
        var fixture = _run.Fixture ?? throw _run.Stop("case 1 read no fixture");
        Skip.If(fixture.Assembly == null, "the fixture names no assembly");
        await _run.RequireOnlyOwnDocumentsAsync();
        var before = (await _run.AddinStateAsync()).Documents.Count;
        string target = Path.Combine(_run.Guard.ScratchDirectory, "export");
        var export = await Call<PlatformExportRequest, PlatformExportResult>(new PlatformExportRequest { PlmIds = new List<string> { fixture.Assembly!, fixture.Part }, Target = target });
        _run.Export = export;
        Assert.True(export.Complete);
        Assert.All(export.Items, i => Assert.True(i.Outcome == PlatformExportStatus.Exported, $"{i.Title}: {i.Outcome} {Redact.Text(i.Reason, Secrets())}"));
        Assert.Equal(before, (await _run.AddinStateAsync()).Documents.Count);
        var asmFiles = export.Files.Where(f => f.Item == fixture.Assembly).ToList();
        Assert.Contains(asmFiles, f => f.Type == DocumentType.Assembly);
        return $"{export.Items.Count} item(s) exported; assembly folder: {asmFiles.Count} file(s) " +
               $"({asmFiles.Count(f => f.Type == DocumentType.Part)} part(s), {asmFiles.Count(f => f.Type == DocumentType.Drawing)} drawing(s)); " +
               $"{export.Files.Count(f => f.PlmId != null)}/{export.Files.Count} copies carry a PLM id; open documents unchanged";
    });

    [SkippableFact, Step(10)]
    public Task The_copy_opens_without_the_platform() => _run.CaseAsync(10, "offline proof: the copied assembly opens with no missing references", async () =>
    {
        var export = _run.Export;
        Skip.If(export == null, "case 9 exported nothing");
        var folder = export!.Items.First(i => i.Outcome == PlatformExportStatus.Exported && export.Files.Any(f => f.Item == i.Item && f.Type == DocumentType.Assembly)).Folder!;
        string copy = Path.Combine(_run.Guard.ScratchDirectory, "offline-copy");
        Directory.CreateDirectory(copy);
        foreach (var f in Directory.GetFiles(folder)) File.Copy(f, Path.Combine(copy, Path.GetFileName(f)));
        var report = new List<string>();
        foreach (var f in Directory.GetFiles(copy).Where(f => f.EndsWith(".SLDASM", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".SLDDRW", StringComparison.OrdinalIgnoreCase)))
        {
            _run.Guard.Created(f);
            var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = f, ReadOnly = true });
            Assert.Empty(opened.Missing);
            report.Add($"{Path.GetFileName(f)}: opened, 0 missing, platform identity {(opened.Document.Platform == null ? "none" : "kept")}");
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = f, Discard = true, UsersDocument = true });
        }
        Assert.NotEmpty(report);
        return string.Join("; ", report);
    });

    [SkippableFact, Step(11)]
    public Task A_bookmark_exports_or_is_reported_unavailable() => _run.CaseAsync(11, "platform.bookmark_export of swmcp-suites", async () =>
    {
        var fixture = _run.Fixture ?? throw _run.Stop("case 1 read no fixture");
        string target = Path.Combine(_run.Guard.ScratchDirectory, "bookmark-any");
        try
        {
            Skip.If(fixture.Bookmark == null && _run.Status?.Api != null, "the bridge binds but the fixture names no bookmark id yet (Task 15, Step 4)");
            var any = await Call<PlatformBookmarkExportRequest, PlatformBookmarkExportResult>(new PlatformBookmarkExportRequest { BookmarkId = fixture.Bookmark ?? "0", Target = target });
            Assert.True(any.Complete, $"code {any.Code}");
            var released = await Call<PlatformBookmarkExportRequest, PlatformBookmarkExportResult>(new PlatformBookmarkExportRequest
            {
                BookmarkId = fixture.Bookmark!, Maturity = PlatformMaturity.ReleasedOnly, Target = Path.Combine(_run.Guard.ScratchDirectory, "bookmark-released"),
            });
            Assert.True(released.Files.Count <= any.Files.Count);
            SwAgentException? stopped = null;
            PlatformBookmarkExportResult? cut = null;
            try
            {
                cut = await Sw.CallAsync<PlatformBookmarkExportRequest, PlatformBookmarkExportResult>(new PlatformBookmarkExportRequest
                {
                    BookmarkId = fixture.Bookmark!, Target = Path.Combine(_run.Guard.ScratchDirectory, "bookmark-cut"),
                }, TimeSpan.FromSeconds(1));
            }
            catch (SwAgentException e)
            {
                stopped = e;
            }
            return $"any: {any.Files.Count} file(s) in {any.Steps} step(s); released_only: {released.Files.Count} file(s); " +
                   $"one-second deadline: {(cut != null ? $"complete {cut.Complete}" : "answered " + WireNames.ForEnum(stopped!.Code))}; " +
                   $"outside references {any.Outside.Count}";
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.PlatformUnavailable)
        {
            Assert.Contains("platform.export", e.Message);
            return "unavailable: " + Redact.Text(e.Message, Secrets());
        }
    });

    [SkippableFact, Step(12)]
    public Task A_local_assembly_using_a_dirty_platform_part_is_not_saved_by_the_escape_hatch() => _run.CaseAsync(12, "#54: api.call Save3 on a local assembly using a dirty platform part", async () =>
    {
        Skip.If(_run.Probe?.Opened?.Path == null, "the probe opened no platform part");
        string part = _run.Probe!.Opened!.Path!;
        var reopened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = part, ReadOnly = true });
        Assert.NotNull(reopened.Document.Platform);
        string asm = _run.Guard.NewScratchPath("local-assembly", ".SLDASM");
        _run.Guard.Created(asm);
        try
        {
            await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = asm });
            await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = asm, Path = part });
            await Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "document", Document = part, Member = "SetSaveFlag" });
            var hatch = await Refused(() => Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "document", Document = asm, Member = "Save3", Args = new List<object?> { 1L, 0L, 0L } }));
            Assert.Equal("writes_platform", hatch.Error.Details!["reason"]);
            var save = await Refused(() => Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = asm }));
            Assert.Equal(ErrorCode.PlatformDocument, save.Code);
            return "api.call Save3: writes_platform; document.save: platform_document; the platform part is read-only throughout, so nothing could have been uploaded";
        }
        finally
        {
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = asm, Discard = true, UsersDocument = true });
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = part, Discard = true, UsersDocument = true });
        }
    });

    [SkippableFact, Step(13)]
    public Task A_platform_item_opens_read_only_by_its_PLM_id() => _run.CaseAsync(13, "document.open by plm_id: read-only, opened again is already_open, save refused", async () =>
    {
        var fixture = _run.Fixture ?? throw _run.Stop("case 1 read no fixture");
        await _run.RequireOnlyOwnDocumentsAsync();
        var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { PlmId = fixture.Part });
        string doc = opened.Document.Path ?? throw new InvalidOperationException("the platform part opened with no path");
        _run.Guard.Created(doc);
        try
        {
            Assert.True(opened.ReadOnly);
            Assert.False(opened.AlreadyOpen);
            Assert.Equal(fixture.Part, opened.Document.Platform?.PlmId);
            var again = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { PlmId = fixture.Part });
            Assert.True(again.AlreadyOpen);
            var save = await Refused(() => Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = doc }));
            Assert.Equal(ErrorCode.PlatformDocument, save.Code);
            var writable = await Refused(() => Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { PlmId = fixture.Part, ReadOnly = false }));
            Assert.Equal(ErrorCode.InvalidArgument, writable.Code);
            return $"read-only {opened.ReadOnly}; model type {WireNames.ForEnum(opened.Document.Platform!.ModelType)}; warnings {opened.Warnings.Count}; missing {opened.Missing.Count}; " +
                   "opened again: already_open; document.save: platform_document; read_only false: invalid_argument";
        }
        finally
        {
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = doc, Discard = true });
        }
    });

    [SkippableFact, Step(14)]
    public Task A_platform_assembly_opens_by_its_PLM_id_resolved() => _run.CaseAsync(14, "document.open by plm_id of the fixture assembly: resolved, nothing missing", async () =>
    {
        var fixture = _run.Fixture ?? throw _run.Stop("case 1 read no fixture");
        Skip.If(fixture.Assembly == null, "the fixture names no assembly");
        await _run.RequireOnlyOwnDocumentsAsync();
        var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { PlmId = fixture.Assembly });
        string doc = opened.Document.Path ?? throw new InvalidOperationException("the platform assembly opened with no path");
        _run.Guard.Created(doc);
        try
        {
            var components = await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = doc, Recursive = true });
            string states = string.Join(", ", components.Components.GroupBy(c => c.State).Select(g => $"{WireNames.ForEnum(g.Key)} {g.Count()}"));
            string evidence = $"read-only {opened.ReadOnly}; {components.Components.Count} component(s): {states}; missing {opened.Missing.Count}; substituted {opened.Substituted.Count}";
            Assert.True(opened.ReadOnly, evidence);
            Assert.Equal(DocumentType.Assembly, opened.Document.Type);
            Assert.Empty(opened.Missing);
            Assert.True(components.Components.All(c => c.State == ComponentState.Resolved), evidence);
            return evidence;
        }
        finally
        {
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = doc, Discard = true });
        }
    });

    [SkippableFact, Step(20)]
    public Task The_suite_leaves_nothing_open() => _run.CaseAsync(20, "every document the suite opened is closed", async () =>
    {
        var state = await _run.AddinStateAsync();
        var ours = state.Documents.Where(d => d.Visible && d.Path != null &&
            _run.Guard.CreatedPaths.Any(p => string.Equals(p, Path.GetFullPath(d.Path), StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var d in ours) await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path, Discard = true, UsersDocument = true });
        var after = await _run.AddinStateAsync();
        Assert.DoesNotContain(after.Documents, d => d.Visible && d.Path != null &&
            _run.Guard.CreatedPaths.Any(p => string.Equals(p, Path.GetFullPath(d.Path), StringComparison.OrdinalIgnoreCase)));
        return $"closed {ours.Count} document(s) left open";
    });
}
