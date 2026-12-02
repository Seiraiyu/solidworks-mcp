using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class PackAndGoDiagnosticsRun : LiveRun
{
    public PackAndGoDiagnosticsRun()
        : base("pack-and-go-diagnostics")
    {
    }
}

/// <summary>
/// Plan 12.D's diagnostic pass (Task 5). It builds MirrorModels and a drawing of their assembly, then asks diag.pack_and_go:
/// - the assembly with its drawing, flat;
/// - the drawing renamed;
/// - the assembly with flatten off;
/// - a part with an unsaved change (does Pack and Go write from memory or from disk?).
/// Then it closes the originals and opens the copies (do they resolve inside their folder?). A case fails only when a call
/// fails. Its report is the evidence Task 6 records. Run by hand, after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class PackAndGoDiagnostics : IClassFixture<PackAndGoDiagnosticsRun>
{
    static MirrorModels? _m;
    static string _drawing = "";
    readonly LiveRun _run;

    public PackAndGoDiagnostics(PackAndGoDiagnosticsRun run)
    {
        _run = run;
    }

    MirrorModels M => _m ??= new MirrorModels(_run);

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(300));

    async Task<DiagPackAndGoResult> Pack(DiagPackAndGoRequest request)
    {
        var r = await Call<DiagPackAndGoRequest, DiagPackAndGoResult>(request);
        PackFixtures.Own(_run, request.Folder);
        return r;
    }

    static string Said(DiagPackAndGoResult r) =>
        $"{r.Files.Count} file(s) in {r.Seconds} s; names match {r.NamesMatch}; dirty after names [{string.Join(", ", r.DirtyAfterNames)}]; dirty after save [{string.Join(", ", r.DirtyAfterSave)}]; "
        + string.Join("; ", r.Names.Select(n => $"name {Path.GetFileName(n.Source)} -> {n.Target}"))
        + "; " + string.Join("; ", r.Files.Select(f => $"file {Path.GetFileName(f.Source)} -> {f.SavedTo} {f.Status} {f.Bytes} bytes (source {f.SourceBytes}, same {f.SameBytes}) stored [{string.Join(", ", f.Stored)}] resolved [{string.Join(", ", f.Resolved)}]"))
        + "; " + string.Join("; ", r.Originals);

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_nothing_of_the_owners_open() => _run.CaseAsync(1, "SOLIDWORKS ready, only the pass's documents open, diagnostics on, protocol as built", async () =>
    {
        await _run.PrepareSolidWorksAsync();
        var clock = Stopwatch.StartNew();
        SessionStatusResult status;
        while (true)
        {
            try
            {
                status = await _run.Supervisor.CallAsync<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest(), TimeSpan.FromSeconds(60));
                break;
            }
            catch (SwAgentException e) when ((e.Code == ErrorCode.SwStarting || e.Code == ErrorCode.Busy) && clock.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(2000);
            }
        }
        await _run.RequireOnlyOwnDocumentsAsync();
        _run.SwRevision = status.SwRevision;
        _run.AddinVersion = status.AddinVersion;
        Assert.Equal(Protocol.Version, status.ProtocolVersion);
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}, protocol {status.ProtocolVersion}";
    });

    [SkippableFact, Step(2)]
    public Task The_models_are_built() => _run.CaseAsync(2, "mir-mirrors.SLDASM saved (bracket, L-bracket, plate, pin); mir-mirrors.SLDDRW beside it with a front view, saved", async () =>
    {
        await M.BuildAsync();
        _drawing = await PackFixtures.DrawingOfAsync(_run, M.Assembly);
        return $"{M.Assembly}; {_drawing}";
    });

    [SkippableFact, Step(3)]
    public Task The_assembly_packs_flat_with_its_drawing() => _run.CaseAsync(3, "diag.pack_and_go: mir-mirrors.SLDASM, include_drawings, flat, into pk-flat", async () =>
        Said(await Pack(new DiagPackAndGoRequest { Document = M.Assembly, Folder = PackFixtures.Folder(_run, "pk-flat"), IncludeDrawings = true })));

    [SkippableFact, Step(4)]
    public Task The_drawing_packs_renamed() => _run.CaseAsync(4, "diag.pack_and_go: mir-mirrors.SLDDRW with prefix p- and suffix -c, flat, into pk-renamed", async () =>
        Said(await Pack(new DiagPackAndGoRequest { Document = _drawing, Folder = PackFixtures.Folder(_run, "pk-renamed"), Prefix = "p-", Suffix = "-c" })));

    [SkippableFact, Step(5)]
    public Task The_assembly_packs_with_its_folders() => _run.CaseAsync(5, "diag.pack_and_go: mir-mirrors.SLDASM with flatten off, into pk-tree", async () =>
        Said(await Pack(new DiagPackAndGoRequest { Document = M.Assembly, Folder = PackFixtures.Folder(_run, "pk-tree"), Flatten = false })));

    [SkippableFact, Step(6)]
    public Task A_part_with_an_unsaved_change_packs_from_memory_or_from_disk() => _run.CaseAsync(6, "pk-solo, a 40 x 20 x 10 block (8000 mm³ on disk), with an unsaved 10 x 10 corner cut (7000 mm³ in memory), packed with prefix m- into pk-memory; the copy opened and measured: 7000 is from memory, 8000 from disk", async () =>
    {
        string path = _run.Guard.NewScratchPath("pk-solo");
        _run.Guard.Created(path);
        await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = path, XMm = 40, YMm = 20, ZMm = 10 });
        var cut = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = path, On = "front", Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "n", Corner1 = new Point2(30, 10), Corner2 = new Point2(45, 25) } },
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = path, Sketch = cut.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
        string folder = PackFixtures.Folder(_run, "pk-memory");
        var r = await Pack(new DiagPackAndGoRequest { Document = path, Folder = folder, Prefix = "m-" });
        string copy = Path.Combine(folder, "m-pk-solo.SLDPRT");
        var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = copy });
        var mass = await Call<ModelMassRequest, ModelMassResult>(new ModelMassRequest { Document = opened.Document.Path });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = opened.Document.Path, Discard = true });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = path, Discard = true });
        string from = Math.Abs(mass.VolumeMm3 - 7000) < 1 ? "FROM MEMORY" : Math.Abs(mass.VolumeMm3 - 8000) < 1 ? "FROM DISK" : "NEITHER";
        return $"copy volume {mass.VolumeMm3:0.###} mm³: {from}; {Said(r)}";
    });

    [SkippableFact, Step(7)]
    public Task The_copies_open_on_their_own() => _run.CaseAsync(7, "with the drawing and the assembly closed, each copy (pk-flat assembly and drawing, pk-renamed drawing, pk-tree assembly) opens: what is missing, what is substituted and from where, and where each component's file is", async () =>
    {
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = _drawing, Discard = true });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = M.Assembly, Discard = true });
        var said = new List<string>();
        foreach (var file in new[] { "pk-flat\\mir-mirrors.SLDASM", "pk-flat\\mir-mirrors.SLDDRW", "pk-renamed\\p-mir-mirrors-c.SLDDRW", "pk-tree\\mir-mirrors.SLDASM" })
        {
            string path = Path.Combine(_run.Guard.ScratchDirectory, file);
            if (!File.Exists(path))
            {
                said.Add($"{file}: not on disk ({string.Join(", ", Directory.Exists(Path.GetDirectoryName(path)) ? Directory.GetFiles(Path.GetDirectoryName(path)!, "*", SearchOption.AllDirectories).Select(Path.GetFileName) : new string[0])})");
                continue;
            }
            var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = path });
            string line = $"{file}: missing [{string.Join(", ", opened.Missing)}] substituted [{string.Join(", ", opened.Substituted.Select(s => s.Loaded))}]";
            if (opened.Document.Type == DocumentType.Assembly)
            {
                var components = await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = opened.Document.Path, Recursive = true });
                line += $"; components from [{string.Join(", ", components.Components.Select(c => c.Path).Distinct())}]";
            }
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = opened.Document.Path, Discard = true });
            said.Add(line);
        }
        return string.Join(" || ", said);
    });

    [SkippableFact, Step(8)]
    public Task Everything_the_pass_made_is_closed() => _run.CaseAsync(8, "the pass's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Drawing ? 0 : d.Type == DocumentType.Assembly ? 1 : 2))
        {
            if (!(await _run.AddinStateAsync()).Documents.Any(o => o.Path == d.Path)) continue;
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path, Discard = true, UsersDocument = true });
            closed++;
        }
        var open = (await _run.AddinStateAsync()).Documents;
        Assert.True(open.Count == 0, $"still open after closing {closed}: {string.Join(", ", open.Select(d => d.Path ?? d.Title))}");
        return $"closed {closed} documents; none open";
    });
}
