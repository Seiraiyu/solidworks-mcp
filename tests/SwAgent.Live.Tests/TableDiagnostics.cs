using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class TableDiagnosticsRun : LiveRun
{
    public TableDiagnosticsRun()
        : base("table-diagnostics")
    {
    }
}

/// <summary>
/// Plan 12.F's diagnostic pass (Task 8). It builds TableModels, then asks diag.tables one recipe at a time: a revision
/// table (where it goes, its columns, which template); a revision row with each recipe (which command it leaves open,
/// whether the add-in's end-command recipe ends it, whether the revision property follows straight away or after a
/// rebuild, whether each cell reads back); a hole table with each selection (which marks make one, which unit and
/// precision its cells are in, whether its X and Y run along the view's right and up from the origin, whether a row is one
/// hole). A recipe the add-in lists as crashed is never asked. A case fails only when a call fails. Its report is the
/// evidence Task 9 pins from. Run by hand, after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class TableDiagnostics : IClassFixture<TableDiagnosticsRun>
{
    static TableModels? _m;
    static string? _revisionTable;
    static int? _hole;
    readonly LiveRun _run;

    public TableDiagnostics(TableDiagnosticsRun run)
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
        $"{r.Recipe}: made {r.Made}; table {r.Table} kind {r.Kind} at {r.Position}; columns [{string.Join(", ", r.Columns.Zip(r.ColumnTypes, (c, t) => $"{c}={t}"))}]; "
        + $"rows [{string.Join(" // ", r.Rows)}]; current {r.CurrentRevision}; ids [{string.Join(", ", r.RevisionIds)}]; "
        + $"property {r.RevisionProperty}: {r.PropertyBefore ?? "none"} -> {r.PropertyAfter ?? "none"} -> after rebuild {r.PropertyAfterRebuild ?? "none"}; "
        + $"command {r.CommandOpen ?? "none"} -> after end {r.CommandAfterEnd ?? "-"}; unit {r.Unit} decimals {r.Decimals}; notes {r.Notes}; "
        + $"expected [{string.Join("; ", r.Expected)}]; said [{string.Join("; ", r.Said)}]; undone: {r.Undone}";

    async Task<string> Each(TableCallKind kind, int count, Func<int, DiagTablesRequest> request, Func<DiagTablesResult, bool> stop, Action<int> found)
    {
        var said = new List<string>();
        for (int recipe = 0; recipe < count; recipe++)
        {
            DiagTablesResult r;
            try
            {
                r = await Ask(request(recipe));
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument && e.Message.Contains("crashed"))
            {
                said.Add($"recipe {recipe}: not asked: {e.Message}");
                continue;
            }
            said.Add(Said(r));
            if (stop(r))
            {
                found(recipe);
                break;
            }
        }
        return string.Join(" ## ", said);
    }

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
    public Task The_models_are_built() => _run.CaseAsync(2, "tb-plate (80 x 60 x 10, four Ø6 holes on a 40 x 30 pattern from (20, 15)) and tb-tables.SLDDRW (Letter): the plate's front at (90, 120); the corner, the front face and the four holes' circles found", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await M.BuildAsync();
        return $"{M.Front}; corner {M.Corner}; face {M.Face}; holes {string.Join(", ", M.HoleEdges)}";
    });

    [SkippableFact, Step(3)]
    public Task A_revision_table_with_each_recipe() => _run.CaseAsync(3, "revision_table on Sheet1 at the format's anchor: each recipe in turn until one makes a revision table, which is kept for case 4", async () =>
    {
        string said = await Each(TableCallKind.RevisionTable, 2, recipe => new DiagTablesRequest { Kind = TableCallKind.RevisionTable, Recipe = recipe, Sheet = "Sheet1", Keep = true },
            r => r.Made && r.Kind == "revision", _ => { });
        var tables = await _run.Supervisor.CallAsync<TableReadRequest, TableReadResult>(new TableReadRequest { Document = M.Drawing }, TimeSpan.FromSeconds(60));
        _revisionTable = tables.Tables.FirstOrDefault(x => x.Kind == TableKind.Revision)?.Name;
        return $"{said} ## kept: {_revisionTable ?? "none"}";
    });

    [SkippableFact, Step(4)]
    public Task A_revision_with_each_recipe() => _run.CaseAsync(4, "revision A 'First issue' 2026-12-02 SL with recipe 0, then B with recipe 1, then C with recipe 2, each undone: which command each leaves open and whether it ends; the property before, after and after a rebuild; each cell read back", async () =>
    {
        if (_revisionTable == null) return "not asked: case 3 made no revision table";
        var said = new List<string>();
        string[] revisions = { "A", "B", "C" };
        for (int recipe = 0; recipe < 3; recipe++)
        {
            try
            {
                said.Add(Said(await Ask(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = recipe, Table = _revisionTable, Revision = revisions[recipe], Description = "First issue", Date = "2026-12-02", Approved = "SL" })));
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument && e.Message.Contains("crashed"))
            {
                said.Add($"recipe {recipe}: not asked: {e.Message}");
            }
        }
        return string.Join(" ## ", said);
    });

    [SkippableFact, Step(5)]
    public Task A_revision_with_no_revision_given_and_the_next() => _run.CaseAsync(5, "with case 4's first recipe that ended its command: A kept, then the next worked out by the add-in (B) kept; the property reads B; both rows read back", async () =>
    {
        if (_revisionTable == null) return "not asked: case 3 made no revision table";
        var a = await Ask(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 0, Table = _revisionTable, Revision = "A", Description = "First issue", Keep = true });
        var b = await Ask(new DiagTablesRequest { Kind = TableCallKind.Revision, Recipe = 0, Table = _revisionTable, Description = "Holes added", Keep = true });
        return $"{Said(a)} ## {Said(b)}";
    });

    [SkippableFact, Step(6)]
    public Task A_hole_table_of_the_front_face_with_each_selection() => _run.CaseAsync(6, "hole_table of the plate's front with the corner as origin and the front face: each selection recipe in turn until one makes a hole table of 4 rows; its unit, precision, combine flags and datum origin; the rows against the add-in's", async () =>
        await Each(TableCallKind.HoleTable, 4,
            recipe => new DiagTablesRequest { Kind = TableCallKind.HoleTable, Recipe = recipe, View = M.Front, Origin = M.On(M.Corner), Face = M.On(M.Face), At = new SheetPoint(150, 150) },
            r => r.Made && r.Kind == "hole" && r.Rows.Count > 0, recipe => _hole = recipe));

    [SkippableFact, Step(7)]
    public Task A_hole_table_of_two_holes() => _run.CaseAsync(7, "hole_table with case 6's recipe of the holes at (20, 15) and (60, 45) named by their circles: 2 rows; then the revision table deleted with table.delete", async () =>
    {
        string holes = _hole is int recipe
            ? Said(await Ask(new DiagTablesRequest { Kind = TableCallKind.HoleTable, Recipe = recipe, View = M.Front, Origin = M.On(M.Corner), Holes = new List<ViewEntity> { M.On(M.HoleEdges[0]), M.On(M.HoleEdges[3]) }, At = new SheetPoint(150, 150) }))
            : "not asked: no recipe made a hole table in case 6";
        string deleted = "no revision table";
        if (_revisionTable != null)
        {
            var d = await _run.Supervisor.CallAsync<TableDeleteRequest, TableDeleteResult>(new TableDeleteRequest { Document = M.Drawing, Tables = { _revisionTable } }, TimeSpan.FromSeconds(60));
            deleted = $"table.delete: {string.Join(", ", d.Deleted)}";
        }
        return $"{holes} ## {deleted}";
    });

    [SkippableFact, Step(8)]
    public Task Everything_the_pass_made_is_closed() => _run.CaseAsync(8, "the pass's documents closed", async () =>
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
