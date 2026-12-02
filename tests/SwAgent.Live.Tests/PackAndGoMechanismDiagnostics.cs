using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class PackAndGoMechanismDiagnosticsRun : LiveRun
{
    public PackAndGoMechanismDiagnosticsRun()
        : base("pack-and-go-mechanisms")
    {
    }
}

/// <summary>
/// Plan 12.D's probe after live run 20261202-143026-874, where Pack and Go listed no documents for the saved mechanisms
/// assembly (and only its drawing with include_drawings) after the drawing's front view had failed view.create's extents
/// check. It packs the assembly through diag.pack_and_go before any drawing exists, after a front view (failed or not),
/// and after a top view, so the cause is the assembly or the drawing. A case fails only when a call fails. Run by hand,
/// after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class PackAndGoMechanismDiagnostics : IClassFixture<PackAndGoMechanismDiagnosticsRun>
{
    static Mechanisms? _mech;
    static string _drawing = "";
    readonly LiveRun _run;

    public PackAndGoMechanismDiagnostics(PackAndGoMechanismDiagnosticsRun run)
    {
        _run = run;
    }

    Mechanisms Mech => _mech ??= new Mechanisms(_run);

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(300));

    string Short(string path) => path.Replace(_run.Guard.ScratchDirectory, "<S>");

    async Task<string> Pack(string name, bool drawings)
    {
        string folder = PackFixtures.Folder(_run, name);
        try
        {
            var r = await Call<DiagPackAndGoRequest, DiagPackAndGoResult>(new DiagPackAndGoRequest { Document = Mech.Assembly, Folder = folder, IncludeDrawings = drawings });
            PackFixtures.Own(_run, folder);
            return $"{name}: {r.Names.Count} name(s) [{string.Join(", ", r.Names.Select(n => Path.GetFileName(n.Source)))}], {r.Files.Count} file(s), names match {r.NamesMatch}, dirty after save [{string.Join(", ", r.DirtyAfterSave.Select(Short))}]";
        }
        catch (SwAgentException e)
        {
            PackFixtures.Own(_run, folder);
            return $"{name}: {e.Code}: {e.Message}";
        }
    }

    async Task<string> View(string orientation)
    {
        try
        {
            var v = await Call<ViewCreateRequest, ViewResult>(new ViewCreateRequest { Document = _drawing, Model = Mech.Assembly, Orientation = orientation, At = new SheetPoint(150, 150) });
            return $"{orientation} view made";
        }
        catch (SwAgentException e)
        {
            return $"{orientation} view: {e.Code}: {e.Message}";
        }
    }

    async Task<string> Open()
    {
        var state = await _run.AddinStateAsync();
        return "open [" + string.Join(", ", state.Documents.Select(d => $"{d.Title}{(d.Dirty ? " (dirty)" : "")}")) + "]";
    }

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_nothing_of_the_owners_open() => _run.CaseAsync(1, "SOLIDWORKS ready, only the probe's documents open, diagnostics on", async () =>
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
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}, protocol {status.ProtocolVersion}";
    });

    [SkippableFact, Step(2)]
    public Task The_mechanisms_pack_before_any_drawing() => _run.CaseAsync(2, "mech-mechanisms.SLDASM built and saved; diag.pack_and_go of it with no drawing open, into m-before", async () =>
    {
        await Mech.BuildAsync();
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Mech.Assembly });
        return $"{await Open()}; {await Pack("m-before", false)}";
    });

    [SkippableFact, Step(3)]
    public Task The_mechanisms_pack_after_a_front_view() => _run.CaseAsync(3, "mech-mechanisms.SLDDRW made with a front view (it may fail its extents check, as in the live run) and saved; diag.pack_and_go of the assembly into m-front, and with include_drawings into m-front-drw", async () =>
    {
        _drawing = Path.ChangeExtension(Mech.Assembly, ".SLDDRW");
        _run.Guard.Created(_drawing);
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Drawing, Path = _drawing });
        string view = await View("front");
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = _drawing });
        return $"{view}; {await Open()}; {await Pack("m-front", false)}; {await Pack("m-front-drw", true)}";
    });

    [SkippableFact, Step(4)]
    public Task The_mechanisms_pack_after_a_top_view() => _run.CaseAsync(4, "a top view of the assembly added to mech-mechanisms.SLDDRW and saved; diag.pack_and_go of the assembly into m-top, and with include_drawings into m-top-drw", async () =>
    {
        string view = await View("top");
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = _drawing });
        return $"{view}; {await Open()}; {await Pack("m-top", false)}; {await Pack("m-top-drw", true)}";
    });

    [SkippableFact, Step(5)]
    public Task Everything_the_probe_made_is_closed() => _run.CaseAsync(5, "the probe's documents closed", async () =>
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
