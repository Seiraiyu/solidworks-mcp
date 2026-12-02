using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class MirrorArrayProbeRun : LiveRun
{
    public MirrorArrayProbeRun()
        : base("mirror-array-probe")
    {
    }
}

/// <summary>
/// Plan 12.C, Task 9: the object-array probe (Q1564). For one kind every selection recipe failed for, 20 mirrors in a
/// scratch assembly through diag.mirror_components with recipe -1, each made and undone. It stops at the first failure,
/// crash or hang, and nothing more is tried after one. Skipped unless SWMCP_LIVE=1 and SWMCP_MIRROR_PROBE names the kind
/// (copy or opposite_hand).
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class MirrorArrayProbe : IClassFixture<MirrorArrayProbeRun>
{
    static MirrorModels? _m;
    readonly LiveRun _run;

    public MirrorArrayProbe(MirrorArrayProbeRun run)
    {
        _run = run;
    }

    MirrorModels M => _m ??= new MirrorModels(_run);

    static ComponentMirrorKind Kind()
    {
        string? asked = Environment.GetEnvironmentVariable("SWMCP_MIRROR_PROBE");
        Skip.If(asked == null, "SWMCP_MIRROR_PROBE is not set");
        return asked == "opposite_hand" ? ComponentMirrorKind.OppositeHand : ComponentMirrorKind.Copy;
    }

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready() => _run.CaseAsync(1, "SOLIDWORKS ready, only the probe's documents open, diagnostics on", async () =>
    {
        Kind();
        await _run.PrepareSolidWorksAsync();
        await _run.RequireOnlyOwnDocumentsAsync();
        var status = await _run.Supervisor.CallAsync<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest(), TimeSpan.FromSeconds(60));
        _run.SwRevision = status.SwRevision;
        _run.AddinVersion = status.AddinVersion;
        return $"SOLIDWORKS {status.SwRevision}, protocol {status.ProtocolVersion}";
    });

    [SkippableFact, Step(2)]
    public Task Twenty_mirrors_by_object_array() => _run.CaseAsync(2, "the models built; 20 mirrors with the components passed as an argument, each made, measured and undone; stop at the first failure", async () =>
    {
        var kind = Kind();
        await M.BuildAsync();
        string role = kind == ComponentMirrorKind.Copy ? "bracket" : "lbracket";
        var said = new List<string>();
        for (int i = 1; i <= 20; i++)
        {
            var r = await _run.Supervisor.CallAsync<DiagMirrorRequest, DiagMirrorResult>(new DiagMirrorRequest
            {
                Document = M.Assembly, Components = { M[role] }, Plane = "right", Kind = kind, Recipe = -1,
            }, TimeSpan.FromSeconds(120));
            var made = r.Copies.FirstOrDefault();
            said.Add($"{i}: made {r.Made}, offset {made?.OffsetMm:0.######}, orientation {made?.Orientation}, undone {r.Undone}");
            Assert.True(r.Made, $"mirror {i} made nothing: {r.Tried}");
            Assert.True(made?.OffsetMm < 0.001, $"mirror {i} is off by {made?.OffsetMm} mm");
        }
        return string.Join(" | ", said);
    });

    [SkippableFact, Step(3)]
    public Task Everything_the_probe_made_is_closed() => _run.CaseAsync(3, "the probe's documents closed", async () =>
    {
        Kind();
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Assembly ? 0 : 1))
        {
            if (!(await _run.AddinStateAsync()).Documents.Any(o => o.Path == d.Path)) continue;
            await _run.Supervisor.CallAsync<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path, Discard = true, UsersDocument = true }, TimeSpan.FromSeconds(120));
        }
        Assert.Empty((await _run.AddinStateAsync()).Documents);
        return "none open";
    });
}
