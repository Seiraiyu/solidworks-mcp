using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class ComponentDiagnosticsRun : LiveRun
{
    public ComponentDiagnosticsRun()
        : base("component-diagnostics")
    {
    }
}

/// <summary>
/// Plan 12.C's diagnostic pass (Task 7). It builds MirrorModels, then asks diag.replace_component and
/// diag.mirror_components one recipe at a time. A kind stops at its first recipe that makes what was asked. A recipe
/// ComponentRecipes lists as crashed is never asked. A case fails only when a call fails. Its report is the evidence
/// Task 8 pins from. Run by hand, after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class ComponentDiagnostics : IClassFixture<ComponentDiagnosticsRun>
{
    static MirrorModels? _m;
    readonly LiveRun _run;

    public ComponentDiagnostics(ComponentDiagnosticsRun run)
    {
        _run = run;
    }

    MirrorModels M => _m ??= new MirrorModels(_run);

    static string Said(DiagMirrorResult r) =>
        $"{r.Recipe}: made {r.Made}, {r.Tried}; feature {r.Feature ?? "none"} ({r.Error ?? "no error"}), seeds from {r.SeedsFrom}, raw [{r.Raw}]; components {r.ComponentsBefore} -> {r.ComponentsAfter}; "
        + string.Join("; ", r.Seeds.Select(s => $"seed {s.Name} {System.IO.Path.GetFileName(s.Path)} at {s.Transform.Origin} com {s.CentreOfMass} vol {s.VolumeMm3:0.###}"))
        + "; " + string.Join("; ", r.Copies.Select(c => $"made {c.Name} {System.IO.Path.GetFileName(c.Path)} ({c.Configuration}) at {c.Transform} com {c.CentreOfMass} vol {c.VolumeMm3:0.###} orientation {c.Orientation ?? "none"} offset {c.OffsetMm:0.######}"))
        + "; " + string.Join("; ", r.Files.Select(f => $"file {f.Path} exists {f.Exists} bytes {f.Bytes} open {f.Open}"))
        + $"; undone: {r.Undone}";

    static string Said(DiagReplaceResult r) =>
        $"{r.Tried}; configurations [{string.Join(", ", r.Configurations)}] loaded {r.Loaded}; before {r.Before.Name} {System.IO.Path.GetFileName(r.Before.Path)} ({r.Before.Configuration}) at {r.Before.Origin} [{string.Join("; ", r.Before.Mates)}]; "
        + (r.After == null ? "after: none" : $"after {r.After.Name} {System.IO.Path.GetFileName(r.After.Path)} ({r.After.Configuration}) at {r.After.Origin} [{string.Join("; ", r.After.Mates)}], components {r.Before.Components} -> {r.After.Components}")
        + $"; same object {r.SameObject}; put back {r.PutBack}";

    async Task<string> Mirror(ComponentMirrorKind kind, string role)
    {
        var said = new List<string>();
        // The four selection recipes in the add-in's order (ComponentRecipes.Candidates). The add-in refuses one that
        // crashed SOLIDWORKS before (ComponentRecipes.Crashed); per Q1594 a crash ends that kind, so this never re-asks.
        for (int recipe = 0; recipe < 4; recipe++)
        {
            DiagMirrorResult r;
            try
            {
                r = await _run.Supervisor.CallAsync<DiagMirrorRequest, DiagMirrorResult>(new DiagMirrorRequest
                {
                    Document = M.Assembly, Components = { M[role] }, Plane = "right", Kind = kind, Recipe = recipe,
                }, TimeSpan.FromSeconds(120));
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument && e.Message.Contains("crashed"))
            {
                said.Add($"recipe {recipe}: not asked: {e.Message}");
                continue;
            }
            said.Add(Said(r));
            if (r.Made) break;
        }
        return string.Join(" ## ", said);
    }

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_nothing_of_the_owners_open() => _run.CaseAsync(1, "SOLIDWORKS ready, only the suite's documents open, diagnostics on, protocol as built", async () =>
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
    public Task The_models_are_built() => _run.CaseAsync(2, "mir-mirrors.SLDASM: bracket 40 x 20 x 10 at (30, 0, 0), L-bracket at (30, 100, 0), plate fixed at (-30, 270, 0), pin concentric in its hole; longpin and stub saved", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await M.BuildAsync();
        return string.Join(", ", M.Components.Select(c => $"{c.Key} {c.Value}"));
    });

    [SkippableFact, Step(3)]
    public Task Replace() => _run.CaseAsync(3, "replace: the pin by longpin with recipe 0 (recipe 1 only if 0 returned false), then by stub with the recipe that worked; each put back", async () =>
    {
        // A put-back gives the pin a new instance number (mir-pin-1 came back as mir-pin-2, 12.C's pass), so each ask finds
        // the pin by its file first.
        string pinPath = "";
        async Task<string> Pin()
        {
            var all = await _run.Supervisor.CallAsync<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = M.Assembly }, TimeSpan.FromSeconds(60));
            if (pinPath.Length == 0) pinPath = all.Components.Single(c => c.Name == M["pin"]).Path!;
            return all.Components.Single(c => string.Equals(c.Path, pinPath, StringComparison.OrdinalIgnoreCase)).Name;
        }
        async Task<DiagReplaceResult> Ask(string path, int recipe) =>
            await _run.Supervisor.CallAsync<DiagReplaceRequest, DiagReplaceResult>(new DiagReplaceRequest { Document = M.Assembly, Component = await Pin(), Path = path, Recipe = recipe }, TimeSpan.FromSeconds(120));
        var first = await Ask(M.LongPin, 0);
        int recipe = 0;
        string said = $"longpin, recipe 0: {Said(first)}";
        if (!first.Replaced)
        {
            var second = await Ask(M.LongPin, 1);
            said += $" ## longpin, recipe 1: {Said(second)}";
            if (!second.Replaced) return said;
            recipe = 1;
        }
        return said + $" ## stub, recipe {recipe}: {Said(await Ask(M.Stub, recipe))}";
    });

    [SkippableFact, Step(4)]
    public Task Mirror_a_copy() => _run.CaseAsync(4, "copy: the bracket about the right plane, each selection recipe in turn until one makes copies", async () =>
        await Mirror(ComponentMirrorKind.Copy, "bracket"));

    [SkippableFact, Step(5)]
    public Task Mirror_an_opposite_hand_part() => _run.CaseAsync(5, "opposite hand: the L-bracket about the right plane into the scratch directory, suffix -mirror, each selection recipe in turn until one makes an opposite-hand part", async () =>
        await Mirror(ComponentMirrorKind.OppositeHand, "lbracket"));

    [SkippableFact, Step(6)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(6, "the suite's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Assembly ? 0 : 1))
        {
            if (!(await _run.AddinStateAsync()).Documents.Any(o => o.Path == d.Path)) continue;
            await _run.Supervisor.CallAsync<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path, Discard = true, UsersDocument = true }, TimeSpan.FromSeconds(120));
            closed++;
        }
        var open = (await _run.AddinStateAsync()).Documents;
        Assert.True(open.Count == 0, $"still open after closing {closed}: {string.Join(", ", open.Select(d => d.Path ?? d.Title))}");
        return $"closed {closed} documents; none open";
    });
}
