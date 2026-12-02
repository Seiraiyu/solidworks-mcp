using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class TableRevisionProbeRun : LiveRun
{
    public TableRevisionProbeRun()
        : base("table-revision-probe")
    {
    }
}

/// <summary>
/// Plan 12.F's follow-up probe (the coxswain's option a, after the pass found the Revision property never followed
/// AddRevision): one revision table, revision A kept, the drawing saved, revision B kept; after each, every custom
/// property of the drawing and swDrawingCustomPropertyUsedAsRevision as the drawing and SOLIDWORKS hold it. Run by hand,
/// after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class TableRevisionProbe : IClassFixture<TableRevisionProbeRun>
{
    static TableModels? _m;
    static string? _table;
    readonly LiveRun _run;

    public TableRevisionProbe(TableRevisionProbeRun run)
    {
        _run = run;
    }

    TableModels M => _m ??= new TableModels(_run);

    Task<DiagTablesResult> Ask(DiagTablesRequest request)
    {
        request.Document = M.Drawing;
        return _run.Supervisor.CallAsync<DiagTablesRequest, DiagTablesResult>(request, TimeSpan.FromSeconds(120));
    }

    static string Said(DiagTablesResult r) =>
        $"made {r.Made}; rows [{string.Join(" // ", r.Rows)}]; current {r.CurrentRevision}; property {r.RevisionProperty}: {r.PropertyBefore ?? "none"} -> {r.PropertyAfter ?? "none"} -> after rebuild {r.PropertyAfterRebuild ?? "none"}; "
        + $"properties [{string.Join("; ", r.Properties)}]; command {r.CommandOpen ?? "none"}; said [{string.Join("; ", r.Said)}]; undone: {r.Undone}";

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready() => _run.CaseAsync(1, "SOLIDWORKS ready, diagnostics on, protocol as built", async () =>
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
        Assert.Equal(Protocol.Version, status.ProtocolVersion);
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}";
    });

    [SkippableFact, Step(2)]
    public Task The_models_are_built() => _run.CaseAsync(2, "tb-plate and tb-tables.SLDDRW", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await M.BuildAsync();
        return M.Front;
    });

    [SkippableFact, Step(3)]
    public Task Revision_A_then_saved_then_B() => _run.CaseAsync(3, "revision table kept; A kept with every property read; the drawing saved; B kept with every property read", async () =>
    {
        var t = await Ask(new DiagTablesRequest { Kind = TableCallKind.RevisionTable, Recipe = 0, Sheet = "Sheet1", Keep = true });
        _table = t.Table;
        if (_table == null) return "no revision table: " + string.Join("; ", t.Said);
        var a = await Ask(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 0, Table = _table, Revision = "A", Description = "First issue", Keep = true });
        await _run.Supervisor.CallAsync<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = M.Drawing }, TimeSpan.FromSeconds(60));
        var b = await Ask(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 0, Table = _table, Revision = "B", Description = "Second", Keep = true });
        return $"A: {Said(a)} ## after save, B: {Said(b)}";
    });

    [SkippableFact, Step(4)]
    public Task Everything_the_probe_made_is_closed() => _run.CaseAsync(4, "the probe's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Drawing ? 0 : 1))
        {
            if (!(await _run.AddinStateAsync()).Documents.Any(o => o.Path == d.Path)) continue;
            await _run.Supervisor.CallAsync<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path, Discard = true, UsersDocument = true }, TimeSpan.FromSeconds(60));
            closed++;
        }
        var open = (await _run.AddinStateAsync()).Documents;
        Assert.True(open.Count == 0, $"still open after closing {closed}: {string.Join(", ", open.Select(d => d.Path ?? d.Title))}");
        return $"closed {closed} documents; none open";
    });
}
