using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class PackAndGoFolderDiagnosticsRun : LiveRun
{
    public PackAndGoFolderDiagnosticsRun()
        : base("pack-and-go-folders")
    {
    }
}

/// <summary>
/// Plan 12.D's extra diagnostic pass (asked for after Task 5): with flatten off, the seam asks Pack and Go for
/// MinimalFolders (FolderStructureOption 1), because FlattenToSingleFolder = false alone gave the full source path. This
/// measures whether MinimalFolders gives the structure below the top document's folder:
/// - top\pkf-top.SLDASM uses top\pkf-a.SLDPRT (beside it), top\sub\pkf-b.SLDPRT (below it) and side\pkf-c.SLDPRT
///   (outside its folder);
/// - diag.pack_and_go with flatten off into pk-minimal;
/// - the original closed, the copy opened: what is missing or substituted, and where each component's file is.
/// A case fails only when a call fails. Run by hand, after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class PackAndGoFolderDiagnostics : IClassFixture<PackAndGoFolderDiagnosticsRun>
{
    static string _assembly = "";
    readonly LiveRun _run;

    public PackAndGoFolderDiagnostics(PackAndGoFolderDiagnosticsRun run)
    {
        _run = run;
    }

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(300));

    string Scratch(string relative)
    {
        string path = Path.Combine(_run.Guard.ScratchDirectory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _run.Guard.Created(path);
        return path;
    }

    async Task<string> Block(string relative, double x)
    {
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = Scratch(relative), XMm = x, YMm = 20, ZMm = 10 });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = block.Path });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = block.Path });
        return block.Path!;
    }

    string Short(string path) => path.Replace(_run.Guard.ScratchDirectory, "<S>");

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
    public Task The_assembly_and_its_folders_are_built() => _run.CaseAsync(2, "top\\pkf-top.SLDASM using top\\pkf-a, top\\sub\\pkf-b and side\\pkf-c, saved", async () =>
    {
        string a = await Block(@"top\pkf-a.SLDPRT", 30);
        string b = await Block(@"top\sub\pkf-b.SLDPRT", 40);
        string c = await Block(@"side\pkf-c.SLDPRT", 50);
        _assembly = (await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = Scratch(@"top\pkf-top.SLDASM") })).Document.Path!;
        double y = 0;
        foreach (var part in new[] { a, b, c })
        {
            await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = _assembly, Path = part, At = new Point3(0, y, 0), Fixed = y == 0 });
            y += 50;
        }
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = _assembly });
        return Short(_assembly);
    });

    [SkippableFact, Step(3)]
    public Task The_assembly_packs_with_minimal_folders() => _run.CaseAsync(3, "diag.pack_and_go: pkf-top.SLDASM with flatten off (MinimalFolders) into pk-minimal: where each copy goes", async () =>
    {
        string folder = Path.Combine(_run.Guard.ScratchDirectory, "pk-minimal");
        var r = await Call<DiagPackAndGoRequest, DiagPackAndGoResult>(new DiagPackAndGoRequest { Document = _assembly, Folder = folder, Flatten = false });
        PackFixtures.Own(_run, folder);
        return $"{r.Files.Count} file(s) in {r.Seconds} s; names match {r.NamesMatch}; "
            + string.Join("; ", r.Files.Select(f => $"{Path.GetFileName(f.Source)} -> {Short(f.SavedTo)} {f.Status} stored [{string.Join(", ", f.Stored.Select(Short))}]"));
    });

    [SkippableFact, Step(4)]
    public Task The_copy_opens_on_its_own() => _run.CaseAsync(4, "with the original closed, the pk-minimal copy of pkf-top.SLDASM opens: what is missing, what is substituted, and where each component's file is", async () =>
    {
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = _assembly, Discard = true });
        string folder = Path.Combine(_run.Guard.ScratchDirectory, "pk-minimal");
        var copies = Directory.Exists(folder) ? Directory.GetFiles(folder, "pkf-top.SLDASM", SearchOption.AllDirectories) : new string[0];
        if (copies.Length != 1) return $"pkf-top.SLDASM copies found: {copies.Length} ({string.Join(", ", copies.Select(Short))})";
        var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = copies[0] });
        var components = await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = opened.Document.Path, Recursive = true });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = opened.Document.Path, Discard = true });
        return $"{Short(copies[0])}: missing [{string.Join(", ", opened.Missing)}] substituted [{string.Join(", ", opened.Substituted.Select(s => s.Loaded))}]; "
            + $"components from [{string.Join(", ", components.Components.Select(c => Short(c.Path ?? "")).Distinct())}]";
    });

    [SkippableFact, Step(5)]
    public Task Everything_the_pass_made_is_closed() => _run.CaseAsync(5, "the pass's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Assembly ? 0 : 1))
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
