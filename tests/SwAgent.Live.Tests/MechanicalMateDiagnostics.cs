using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class MechanicalMateDiagnosticsRun : LiveRun
{
    public MechanicalMateDiagnosticsRun()
        : base("mechanical-mate-diagnostics")
    {
    }
}

/// <summary>
/// Plan 12.B's diagnostic pass (Task 8): builds the mechanisms, then for each mechanical kind asks diag.mechanical_mate to
/// try every AddMate5 selection the add-in knows and to drive the first that worked. It reports what SOLIDWORKS made,
/// the values read back raw and converted, and how every component moved. A case fails only when the call fails. Its
/// report is the evidence Task 9 pins from. Run by hand, after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class MechanicalMateDiagnostics : IClassFixture<MechanicalMateDiagnosticsRun>
{
    static readonly Vector3 Z = new Vector3(0, 0, 1);
    static Mechanisms? _m;
    readonly LiveRun _run;

    public MechanicalMateDiagnostics(MechanicalMateDiagnosticsRun run)
    {
        _run = run;
    }

    Mechanisms M => _m ??= new Mechanisms(_run);

    async Task<string> Diag(DiagMechanicalMateRequest request)
    {
        request.Document = M.Assembly;
        var r = await _run.Supervisor.CallAsync<DiagMechanicalMateRequest, DiagMechanicalMateResult>(request, TimeSpan.FromSeconds(300));
        return string.Join(" | ", r.Recipes.Select(o => o.Made
                ? $"{o.Recipe}: error {o.Mate!.Error ?? o.Error ?? "none"}, ratio {o.Mate.Ratio}, per turn {o.Mate.DistancePerTurnMm}, pinion {o.Mate.PinionDiameterMm}, reverse {o.Mate.Reverse}, option {o.Mate.Option}, distance {o.Mate.DistanceMm}, percent {o.Mate.Percent}, limits {o.Mate.MinDeg}..{o.Mate.MaxDeg}, {o.Mate.Entities.Count} entities [{string.Join("/", o.Mate.Entities.Select(e => e.Component ?? "assembly"))}], raw [{o.Raw}], moved [{string.Join("/", o.Moved)}]"
                : $"{o.Recipe}: {o.Error}"))
            + $" || drive: {r.DriveNote ?? "not asked"}"
            + string.Concat(r.Drive.Select(s => $" | to {s.TargetDeg:0.###}: driver {s.DriverTurnDeg:0.####}; "
                + string.Join("; ", s.Components.Select(c => $"{c.Name} turn {c.TurnDeg:0.####} moved ({c.Moved.X:0.####}, {c.Moved.Y:0.####}, {c.Moved.Z:0.####})"))));
    }

    static List<List<MateEntity>> Groups(params string[][] groups) =>
        groups.Select(g => g.Select(e => new MateEntity { Entity = e }).ToList()).ToList();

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
    public Task The_mechanisms_are_built() => _run.CaseAsync(2, "mechanisms.SLDASM: gears, rack and pinion, nut and bolt, cam and follower, knuckle, slotted plate and pin", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await M.BuildAsync();
        return string.Join(", ", M.Components.Select(c => $"{c.Key} {c.Value}"));
    });

    [SkippableFact, Step(6)]
    public Task Gear() => _run.CaseAsync(6, "gear: gear20's and gear40's cylinders, 20:40, driven by gear20 about z; then reversed", async () =>
    {
        var g = Groups(new[] { await M.CylinderOf("gear20") }, new[] { await M.CylinderOf("gear40") });
        string plain = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Gear, Groups = g, RatioA = 20, RatioB = 40, DriveComponent = M["gear20"], DriveAxis = Z });
        string reversed = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Gear, Groups = g, RatioA = 20, RatioB = 40, Reverse = true, DriveComponent = M["gear20"], DriveAxis = Z });
        // A ratio other than the cylinders' sizes shows whether SOLIDWORKS takes a ratio at all (pass 4).
        string other = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Gear, Groups = g, RatioA = 10, RatioB = 30, Recipe = 0 });
        return $"{plain} ## reversed: {reversed} ## 10:30: {other}";
    });

    [SkippableFact, Step(5)]
    public Task Rack_and_pinion() => _run.CaseAsync(5, "rack and pinion: the rack's top edge at z 10 and the pinion's cylinder, pitch diameter 20, driven by the pinion; then travel 62.832 per turn", async () =>
    {
        var g = Groups(new[] { await M.EdgeOf("rack", new Point3(0, 90, 10)) }, new[] { await M.CylinderOf("pinion") });
        string byDiameter = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.RackPinion, Groups = g, PinionDiameterMm = 20, DriveComponent = M["pinion"], DriveAxis = Z });
        string byTravel = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.RackPinion, Groups = g, DistancePerTurnMm = Math.PI * 20 });
        return $"{byDiameter} ## by travel: {byTravel}";
    });

    [SkippableFact, Step(7)]
    public Task Screw() => _run.CaseAsync(7, "screw: the nut's hole and the bolt, 1.5 mm per turn, driven by the nut", async () =>
        await Diag(new DiagMechanicalMateRequest
        {
            Kind = MateKind.Screw, Groups = Groups(new[] { await M.CylinderOf("nut") }, new[] { await M.CylinderOf("bolt") }),
            DistancePerTurnMm = 1.5, DriveComponent = M["nut"], DriveAxis = Z,
        }));

    /// <summary>
    /// The first pass crashed SOLIDWORKS inside the cam's call, trying the selections in turn and then the drive, so which
    /// step crashed is not known. Last, so a crash costs nothing else; one selection only (marks 0/0, the one SOLIDWORKS
    /// took first for gear and screw), made and undone with no drive, then the same with the drive: a crash now names its step.
    /// </summary>
    [SkippableFact, Step(8)]
    public Task Cam() => _run.CaseAsync(8, "cam: the cam's Ø30 side and the follower's bottom, selection 1 (marks 0/0) only; made without a drive, then driven by the cam", async () =>
    {
        var g = Groups(new[] { await M.CylinderOf("cam", new Point3(20, 300, 5)) }, new[] { await M.FaceOf("follower", new Vector3(0, -1, 0)) });
        string made = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Cam, Groups = g, Recipe = 1 });
        string driven = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Cam, Groups = g, Recipe = 1, DriveComponent = M["cam"], DriveAxis = Z });
        return $"{made} ## driven: {driven}";
    });

    [SkippableFact, Step(3)]
    public Task Hinge() => _run.CaseAsync(3, "hinge: the knuckle's hole and shaft5, the knuckle's bottom and the front plane; then with 0 to 90 limits on the knuckle's front face and the top plane", async () =>
    {
        string hole = await M.CylinderOf("knuckle"), axle = await M.CylinderOf("shaft5"), bottom = await M.FaceOf("knuckle", new Vector3(0, 0, -1));
        string plain = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Hinge, Groups = Groups(new[] { hole, axle }, new[] { bottom, "front" }) });
        string limited = await Diag(new DiagMechanicalMateRequest
        {
            Kind = MateKind.Hinge, MinDeg = 0, MaxDeg = 90,
            Groups = Groups(new[] { hole, axle }, new[] { bottom, "front" }, new[] { await M.FaceOf("knuckle", new Vector3(0, -1, 0)), "top" }),
        });
        return $"{plain} ## limited: {limited}";
    });

    [SkippableFact, Step(4)]
    public Task Slot() => _run.CaseAsync(4, "slot: the slot's end at x 20 and the pin, centred; then percent 25", async () =>
    {
        var g = Groups(new[] { await M.CylinderOf("slotplate", new Point3(25, 500, 5)) }, new[] { await M.CylinderOf("pin") });
        string centred = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Slot, Groups = g, Option = WidthOption.Centred });
        string percent = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Slot, Groups = g, Option = WidthOption.Percent, Percent = 25 });
        string distance = await Diag(new DiagMechanicalMateRequest { Kind = MateKind.Slot, Groups = g, Option = WidthOption.Distance, DistanceMm = 5, Recipe = 0 });
        return $"{centred} ## percent 25: {percent} ## distance 5: {distance}";
    });

    [SkippableFact, Step(9)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(9, "the suite's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        // Assemblies first: they unload their hidden components; then whatever still has a window.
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
