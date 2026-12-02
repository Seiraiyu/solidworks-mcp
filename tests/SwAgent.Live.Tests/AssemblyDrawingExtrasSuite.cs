using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Client;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>The assembly and drawing extras suite's run: its own id (…-assembly-drawing-extras-suite), directory, scratch directory and report.</summary>
public sealed class AssemblyDrawingExtrasSuiteRun : LiveRun
{
    public AssemblyDrawingExtrasSuiteRun()
        : base("assembly-drawing-extras-suite")
    {
    }
}

/// <summary>
/// The assembly and drawing extras live suite (design 1142; plans 12.A and 12.B cover the user's selection kept across
/// changes, the advanced mates and the mechanical mates, each driven or measured): every case drives seiraiyu2's SOLIDWORKS through SwAgent.Client exactly as swmcp serve does, in
/// [Step] order. It builds its own blocks and one assembly of them, checks that a model change, an assembly change and a
/// rebuild put the user's selection back (issue #52), and makes a limit, a symmetric and a profile-centre mate,
/// each measured. It never ends SOLIDWORKS, stops the run if a document it did not create is open, and closes everything
/// it made at the end. Skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class AssemblyDrawingExtrasSuite : IClassFixture<AssemblyDrawingExtrasSuiteRun>
{
    readonly LiveRun _run;

    static readonly Dictionary<string, string> Made = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>When the suite started, for reading the add-in log's recipe lines (case 7).</summary>
    static readonly DateTime Started = DateTime.Now;

    public AssemblyDrawingExtrasSuite(AssemblyDrawingExtrasSuiteRun run)
    {
        _run = run;
    }

    Supervisor Sw => _run.Supervisor;

    static Mechanisms? _mech;

    Mechanisms Mech => _mech ??= new Mechanisms(_run);

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        Sw.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    string New(string name, string extension)
    {
        string path = _run.Guard.NewScratchPath(name, extension);
        _run.Guard.Created(path);
        return path;
    }

    /// <summary>A block part saved in the scratch directory and closed again, so inserting it loads it as SOLIDWORKS does (hidden).</summary>
    async Task<string> ClosedBlock(string name, double x, double y, double z)
    {
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New(name, ".SLDPRT"), XMm = x, YMm = y, ZMm = z });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = block.Path });
        return block.Path!;
    }

    async Task<string> NewAssembly(string name)
    {
        var made = await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New(name, ".SLDASM") });
        return made.Document.Path!;
    }

    string Extras => Made["assembly"];

    /// <summary>The face of a component that faces <paramref name="direction"/> nearest <paramref name="near"/> (assembly mm), by model.find.</summary>
    async Task<string> FaceOf(string component, Vector3 direction, Point3 near)
    {
        var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Extras, Component = component, Kind = TopologyKind.Face, Geometry = GeometryType.Plane, Direction = direction, Near = near, Limit = 1,
        });
        return Assert.Single(found.Entities).Reference!;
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
                status = await Sw.CallAsync<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest(), TimeSpan.FromSeconds(60));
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
    public Task The_extras_assembly_is_built() => _run.CaseAsync(2, "extras.SLDASM: base 100 x 60 x 10 fixed; slider 20 x 20 x 20 at (40, 20, 10); cubes 10 mm at (-30, 80, 0) and (25, 80, 0); pads 20 x 20 x 10 fixed at (0, 300, 0) and at (40, 300, 30)", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string baseBlock = await ClosedBlock("base", 100, 60, 10);
        string slider = await ClosedBlock("slider", 20, 20, 20);
        string cube = await ClosedBlock("cube", 10, 10, 10);
        string pad = await ClosedBlock("pad", 20, 20, 10);
        Made["assembly"] = await NewAssembly("extras");
        async Task<string> Insert(string path, Point3 at, bool fix)
        {
            var r = await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = Extras, Path = path, At = at, Fixed = fix });
            return r.Component.Name;
        }
        Made["base"] = await Insert(baseBlock, new Point3(0, 0, 0), true);
        Made["slider"] = await Insert(slider, new Point3(40, 20, 10), false);
        Made["cube1"] = await Insert(cube, new Point3(-30, 80, 0), false);
        Made["cube2"] = await Insert(cube, new Point3(25, 80, 0), false);
        Made["pad1"] = await Insert(pad, new Point3(0, 300, 0), true);
        Made["pad2"] = await Insert(pad, new Point3(40, 300, 30), false);
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Extras });
        return string.Join(", ", Made.Select(m => $"{m.Key} {Path.GetFileName(m.Value)}"));
    });

    [SkippableFact, Step(3)]
    public Task A_model_change_and_a_rebuild_keep_the_users_selection() => _run.CaseAsync(3, "the base block part's front plane and its Boss-Extrude1 selected; document.rebuild, then refgeom.plane 5 mm off the top plane: the same two selected after each (issue #52)", async () =>
    {
        string part = Path.Combine(_run.Guard.ScratchDirectory, "base.SLDPRT");
        await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = part });
        await Call<DiagSelectRequest, SelectionResult>(new DiagSelectRequest { Document = part, Items = new List<string> { "front", "Boss-Extrude1" } });
        var rebuilt = await Call<DocumentRebuildRequest, RebuildResult>(new DocumentRebuildRequest { Document = part, Force = true });
        var after = await Call<SelectionGetRequest, SelectionResult>(new SelectionGetRequest { Document = part });
        Assert.Equal(2, after.Total);
        Assert.Null(rebuilt.SelectionLost);
        var refGeom = await Call<RefgeomPlaneRequest, FeatureResult>(new RefgeomPlaneRequest { Document = part, Mode = PlaneMode.Offset, From = "top", DistanceMm = 5 });
        var afterChange = await Call<SelectionGetRequest, SelectionResult>(new SelectionGetRequest { Document = part });
        Assert.Equal(2, afterChange.Total);
        Assert.Null(refGeom.Change.SelectionLost);
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = part, Discard = true });
        return $"after document.rebuild {after.Total} selected ({string.Join(", ", after.Items.Select(i => i.Type))}); after refgeom.plane {afterChange.Total}";
    });

    [SkippableFact, Step(4)]
    public Task An_assembly_change_keeps_the_users_selection() => _run.CaseAsync(4, "the assembly's front plane and the base component selected; a coincident of the slider's bottom on the base's top; the same two selected after", async () =>
    {
        await Call<DiagSelectRequest, SelectionResult>(new DiagSelectRequest { Document = Extras, Items = new List<string> { "front", Made["base"] } });
        var r = await Call<MateAddRequest, MateAddResult>(new MateAddRequest
        {
            Document = Extras, Type = MateType.Coincident,
            Entities = { new MateEntity { Entity = await FaceOf(Made["slider"], new Vector3(0, 0, -1), new Point3(50, 30, 10)) }, new MateEntity { Entity = await FaceOf(Made["base"], new Vector3(0, 0, 1), new Point3(50, 30, 10)) } },
        });
        var after = await Call<SelectionGetRequest, SelectionResult>(new SelectionGetRequest { Document = Extras });
        Assert.Equal(2, after.Total);
        Assert.Null(r.Change.SelectionLost);
        Made["slider_on_base"] = r.Mate.Name;
        return $"{r.Mate.Name}; {after.Total} selected after: {string.Join(", ", after.Items.Select(i => i.Entity?.Name ?? i.Type))}";
    });

    [SkippableFact, Step(5)]
    public Task A_limit_distance_mate_reads_back_its_limits_and_value() => _run.CaseAsync(5, "limit distance 10 mm (5 to 15) between the base's left face (x 0) and the slider's left face; reads back 5 and 15 with the value 10 within them; not driven, and drive says why", async () =>
    {
        var r = await Call<MateAddRequest, MateAddResult>(new MateAddRequest
        {
            Document = Extras, Type = MateType.Distance, DistanceMm = 10, MinMm = 5, MaxMm = 15,
            Entities = { new MateEntity { Entity = await FaceOf(Made["base"], new Vector3(-1, 0, 0), new Point3(0, 30, 5)) }, new MateEntity { Entity = await FaceOf(Made["slider"], new Vector3(-1, 0, 0), new Point3(40, 30, 20)) } },
        });
        Assert.Equal((5.0, 15.0), (r.Mate.MinMm!.Value, r.Mate.MaxMm!.Value));
        var within = r.Measured.Single(m => m.Condition == "distance_within_limits_mm");
        Assert.Equal(10, within.Measured, 3);
        Assert.DoesNotContain(r.Measured, m => m.Condition == "driven_distance_mm");
        Assert.Contains("IDragOperator", r.Drive);
        return $"{r.Mate.Name}: limits {r.Mate.MinMm:0.###} to {r.Mate.MaxMm:0.###}; within {within.Measured:0.###}; drive: {r.Drive}";
    });

    [SkippableFact, Step(6)]
    public Task Two_cubes_are_held_symmetric_about_the_right_plane() => _run.CaseAsync(6, "symmetric: cube1's left face and cube2's right face about the assembly's right plane; measured offsets and mirror angle 0", async () =>
    {
        var r = await Call<MateSymmetricRequest, AdvancedMateResult>(new MateSymmetricRequest
        {
            Document = Extras, Plane = new MateEntity { Entity = "right" },
            Entities = { new MateEntity { Entity = await FaceOf(Made["cube1"], new Vector3(-1, 0, 0), new Point3(-30, 85, 5)) }, new MateEntity { Entity = await FaceOf(Made["cube2"], new Vector3(1, 0, 0), new Point3(35, 85, 5)) } },
        });
        Assert.Equal(MateKind.Symmetric, r.Mate.Kind);
        return $"{r.Mate.Name}: {string.Join(", ", r.Measured.Select(m => $"{m.Condition} {m.Measured:0.####}"))}; {r.Mate.Entities.Count} entities listed; moved {string.Join(", ", r.Change.Moved.Select(m => m.Name))}";
    });

    [SkippableFact, Step(7)]
    public Task Two_pads_are_profile_centred_and_the_recipes_are_recorded() => _run.CaseAsync(7, "profile centre: pad1's top face and pad2's bottom face, offset 0; pad2's origin at (0, 300, 10); the selection recipe of every advanced mate read from the add-in log", async () =>
    {
        var r = await Call<MateProfileCenterRequest, AdvancedMateResult>(new MateProfileCenterRequest
        {
            Document = Extras,
            Entities = { new MateEntity { Entity = await FaceOf(Made["pad1"], new Vector3(0, 0, 1), new Point3(10, 310, 10)) }, new MateEntity { Entity = await FaceOf(Made["pad2"], new Vector3(0, 0, -1), new Point3(50, 310, 30)) } },
        });
        var pad2 = (await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = Extras })).Components.Single(c => c.Name == Made["pad2"]);
        Assert.Equal(0, pad2.Transform.Origin.X, 3);
        Assert.Equal(10, pad2.Transform.Origin.Z, 3);
        var recipes = new List<string>();
        foreach (var op in new[] { "mate.symmetric", "mate.profile_center" })
            recipes.Add(await AddinLog.LastLineAsync($"{op}: selection recipe", Started) ?? $"{op}: no recipe line in the add-in log");
        return $"{r.Mate.Name}: {string.Join(", ", r.Measured.Select(m => $"{m.Condition} {m.Measured:0.####}"))}; recipes: {string.Join(" | ", recipes)}";
    });

    [SkippableFact, Step(8)]
    public Task Every_mate_reads_in_full_and_an_advanced_one_suppresses() => _run.CaseAsync(8, "mate.list: the limit mate with 5 and 15, symmetric and profile centre with their kinds and entity counts; mate.edit suppresses and unsuppresses the symmetric mate", async () =>
    {
        var list = await Call<MateListRequest, MateListResult>(new MateListRequest { Document = Extras });
        Assert.Contains(list.Mates, m => m.MinMm == 5 && m.MaxMm == 15);
        foreach (var kind in new[] { MateKind.Symmetric, MateKind.ProfileCenter })
        {
            if (!list.Mates.Any(m => m.Kind == kind))
                throw new Xunit.Sdk.XunitException($"mate.list has no {WireNames.ForEnum(kind)} mate (listed: {string.Join(", ", list.Mates.Select(m => m.Name))})");
        }
        string symmetric = list.Mates.First(m => m.Kind == MateKind.Symmetric).Name;
        var off = await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Extras, Mate = symmetric, Suppressed = true });
        var on = await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Extras, Mate = symmetric, Suppressed = false });
        Assert.True(off.Mate.Suppressed);
        Assert.False(on.Mate.Suppressed);
        return string.Join("; ", list.Mates.Select(m => $"{m.Name} {(m.Kind is MateKind k ? WireNames.ForEnum(k) : m.SolidWorksType)} ({m.Entities.Count} entities)"));
    });

    static readonly Vector3 Z = new Vector3(0, 0, 1);

    static string Said(AdvancedMateResult r) =>
        $"{r.Mate.Name}: {string.Join(", ", r.Measured.Select(m => $"{m.Condition} {m.Measured:0.####} (want {m.Expected:0.####})"))}; drive: {r.Drive}";

    /// <summary>When the kind was driven, the named condition was measured at both steps with the value expected.</summary>
    static void DrivenAs(AdvancedMateResult r, string condition, double expected, int places)
    {
        if (!r.Drive!.StartsWith("driven", StringComparison.Ordinal)) return;
        Assert.Equal(expected, r.Measured.Single(m => m.Condition == condition).Measured, places);
        Assert.Contains(r.Measured, m => m.Condition == condition + "_back");
    }

    [SkippableFact, Step(9)]
    public Task The_mechanisms_are_built() => _run.CaseAsync(9, "mechanisms.SLDASM: gears 20 and 40, rack and pinion, nut and bolt, cam and follower, knuckle, slotted plate and pin, each part on its shaft or guide", async () =>
    {
        await Mech.BuildAsync();
        return string.Join(", ", Mech.Components.Select(c => $"{c.Key} {c.Value}"));
    });

    [SkippableFact, Step(10)]
    public Task Two_gears_turn_at_half() => _run.CaseAsync(10, "gear 20:40 between gear20 and gear40: ratio 0.5 reads back; driven 10 degrees, gear40 turns 5", async () =>
    {
        var r = await Call<MateGearRequest, AdvancedMateResult>(new MateGearRequest
        {
            Document = Mech.Assembly, RatioA = 20, RatioB = 40,
            Entities = { new MateEntity { Entity = await Mech.CylinderOf("gear20") }, new MateEntity { Entity = await Mech.CylinderOf("gear40") } },
        });
        Assert.Equal(0.5, r.Mate.Ratio!.Value, 9);
        DrivenAs(r, "driven_turn_deg", 5, 2);
        return Said(r);
    });

    [SkippableFact, Step(11)]
    public Task A_rack_slides_as_the_pinion_turns() => _run.CaseAsync(11, "rack and pinion, pitch diameter 20: reads back 20 and pi x 20 per turn; driven 10 degrees, the rack slides pi x 20 / 36 = 1.745 mm", async () =>
    {
        var r = await Call<MateRackPinionRequest, AdvancedMateResult>(new MateRackPinionRequest
        {
            Document = Mech.Assembly, PinionDiameterMm = 20,
            Rack = new MateEntity { Entity = await Mech.EdgeOf("rack", new Point3(0, 90, 10)) }, Pinion = new MateEntity { Entity = await Mech.CylinderOf("pinion") },
        });
        Assert.Equal(Math.PI * 20, r.Mate.DistancePerTurnMm!.Value, 3);
        DrivenAs(r, "rack_slide_mm", Math.PI * 20 / 36, 3);
        return Said(r);
    });

    [SkippableFact, Step(12)]
    public Task A_nut_advances_on_its_bolt() => _run.CaseAsync(12, "screw 1.5 mm per turn between the nut's hole and the fixed bolt: concentric; driven 10 degrees, the nut advances 1.5 / 36 = 0.0417 mm", async () =>
    {
        var r = await Call<MateScrewRequest, AdvancedMateResult>(new MateScrewRequest
        {
            Document = Mech.Assembly, DistancePerTurnMm = 1.5,
            Entities = { new MateEntity { Entity = await Mech.CylinderOf("nut") }, new MateEntity { Entity = await Mech.CylinderOf("bolt") } },
        });
        Assert.Equal(1.5, r.Mate.DistancePerTurnMm!.Value, 6);
        DrivenAs(r, "screw_slide_mm", 1.5 / 36, 3);
        return Said(r);
    });

    [SkippableFact, Step(13)]
    public Task A_follower_rides_the_eccentric_cam() => _run.CaseAsync(13, "cam: the Ø30 cam's side and the follower's bottom; touching 0 at rest and at each drive step", async () =>
    {
        var r = await Call<MateCamRequest, AdvancedMateResult>(new MateCamRequest
        {
            Document = Mech.Assembly,
            CamFaces = { new MateEntity { Entity = await Mech.CylinderOf("cam", new Point3(20, 300, 5)) } },
            Follower = new MateEntity { Entity = await Mech.FaceOf("follower", new Vector3(0, -1, 0)) },
        });
        Assert.Equal(0, r.Measured.Single(m => m.Condition == "touching_mm").Measured, 3);
        DrivenAs(r, "touching_mm_driven", 0, 3);
        return Said(r);
    });

    [SkippableFact, Step(14)]
    public Task A_knuckle_hinges_on_its_shaft_with_limits() => _run.CaseAsync(14, "hinge: the knuckle's hole on shaft5, its bottom on the front plane, limited 0 to 90 between its front face and the top plane; both conditions measured, the limits read back", async () =>
    {
        var r = await Call<MateHingeRequest, AdvancedMateResult>(new MateHingeRequest
        {
            Document = Mech.Assembly, MinDeg = 0, MaxDeg = 90,
            Concentric = { new MateEntity { Entity = await Mech.CylinderOf("knuckle") }, new MateEntity { Entity = await Mech.CylinderOf("shaft5") } },
            Coincident = { new MateEntity { Entity = await Mech.FaceOf("knuckle", new Vector3(0, 0, -1)) }, new MateEntity { Entity = "front" } },
            Angle = new List<MateEntity> { new MateEntity { Entity = await Mech.FaceOf("knuckle", new Vector3(0, -1, 0)) }, new MateEntity { Entity = "top" } },
        });
        Assert.Equal((0.0, 90.0), (Math.Round(r.Mate.MinDeg!.Value, 6), Math.Round(r.Mate.MaxDeg!.Value, 6)));
        return Said(r);
    });

    [SkippableFact, Step(15)]
    public Task A_pin_sits_centred_in_the_slot() => _run.CaseAsync(15, "slot centred: the slot's end and the pin; the pin's axis at (0, 500), the slot's middle, to 0.001 mm", async () =>
    {
        var r = await Call<MateSlotRequest, AdvancedMateResult>(new MateSlotRequest
        {
            Document = Mech.Assembly, Option = WidthOption.Centred,
            Slot = new MateEntity { Entity = await Mech.CylinderOf("slotplate", new Point3(25, 500, 5)) }, Other = new MateEntity { Entity = await Mech.CylinderOf("pin") },
        });
        var pin = await Mech.TransformOf("pin");
        Assert.Equal(0, pin.Origin.X, 3);
        Assert.Equal(500, pin.Origin.Y, 3);
        return $"{Said(r)}; pin at ({pin.Origin.X:0.###}, {pin.Origin.Y:0.###})";
    });

    [SkippableFact, Step(16)]
    public Task Every_mechanical_mate_reads_in_full_and_one_suppresses() => _run.CaseAsync(16, "mate.list in mechanisms: all six kinds with their values; mate.edit suppresses and unsuppresses the gear; the selection recipe of each from the add-in log", async () =>
    {
        var list = await Call<MateListRequest, MateListResult>(new MateListRequest { Document = Mech.Assembly });
        foreach (var kind in new[] { MateKind.Gear, MateKind.RackPinion, MateKind.Screw, MateKind.Cam, MateKind.Hinge, MateKind.Slot })
        {
            if (!list.Mates.Any(m => m.Kind == kind))
                throw new Xunit.Sdk.XunitException($"mate.list has no {WireNames.ForEnum(kind)} mate (listed: {string.Join(", ", list.Mates.Select(m => m.Name))})");
        }
        string gear = list.Mates.First(m => m.Kind == MateKind.Gear).Name;
        Assert.True((await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Mech.Assembly, Mate = gear, Suppressed = true })).Mate.Suppressed);
        Assert.False((await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Mech.Assembly, Mate = gear, Suppressed = false })).Mate.Suppressed);
        var recipes = new List<string>();
        foreach (var op in new[] { "mate.gear", "mate.rack_pinion", "mate.screw", "mate.cam", "mate.hinge", "mate.slot" })
            recipes.Add(await AddinLog.LastLineAsync($"{op}: selection recipe", Started) ?? $"{op}: no recipe line in the add-in log");
        return string.Join("; ", list.Mates.Where(m => m.Kind != null).Select(m => $"{m.Name} {WireNames.ForEnum(m.Kind!.Value)} ratio {m.Ratio} per turn {m.DistancePerTurnMm} option {m.Option} limits {m.MinDeg}..{m.MaxDeg}"))
            + " || " + string.Join(" | ", recipes);
    });

    [SkippableFact, Step(17)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(17, "the suite's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        // Assemblies first: they unload their hidden components; then whatever still has a window.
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
