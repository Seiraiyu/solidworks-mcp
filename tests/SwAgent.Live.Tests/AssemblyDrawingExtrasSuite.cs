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
/// each measured. For 12.C, it checks that component.mirror is not offered (a stated gap, #76 and #77), and it replaces a
/// pin, keeping its mates or putting it back. For 12.D, it packs the mechanisms with their drawing into a new folder, refuses
/// unsaved changes, an existing target and flatten false, and opens the copies with the originals closed. For 12.E, it
/// makes an auxiliary view of a chamfered block's inclined face and measures the face at true size, breaks a bar's view with
/// a dimension across the break and takes the break out again, and checks that crops, label, flip and gap_mm are refused
/// as stated gaps (#91 to #94). For 12.F, it puts a revision table on a sheet and adds revisions A and B, checking
/// each row reads back (the Revision property is reported, not checked: #97), then hole tables of a plate with four Ø6
/// holes, by its face and by two named holes, each row checked against the model, and deletes all three tables. It never ends SOLIDWORKS, stops the run if a document it did not create is open, and closes everything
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

    static ViewExtrasModels? _ve;

    ViewExtrasModels Ve => _ve ??= new ViewExtrasModels(_run);

    static TableModels? _tb;

    TableModels Tb => _tb ??= new TableModels(_run);

    static string? _revisionTable;
    static TableHoleResult? _faceHoles;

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
    public Task Two_gears_turn_at_half() => _run.CaseAsync(10, "gear 20:40 between gear20 and gear40: ratio 2 (b over a, as SOLIDWORKS holds it) reads back; checked statically (#70)", async () =>
    {
        var r = await Call<MateGearRequest, AdvancedMateResult>(new MateGearRequest
        {
            Document = Mech.Assembly, RatioA = 20, RatioB = 40,
            Entities = { new MateEntity { Entity = await Mech.CylinderOf("gear20") }, new MateEntity { Entity = await Mech.CylinderOf("gear40") } },
        });
        Assert.Equal(2, r.Mate.Ratio!.Value, 9);
        DrivenAs(r, "driven_turn_deg", 5, 2);
        return Said(r);
    });

    [SkippableFact, Step(11)]
    public Task A_rack_and_pinion_is_refused_with_its_gap() => _run.CaseAsync(11, "rack and pinion: refused with operation_failed naming #69 (SOLIDWORKS 2027 SP0 refused every selection in 12.B's diagnostic pass); nothing made", async () =>
    {
        var e = await Assert.ThrowsAsync<SwAgentException>(async () => await Call<MateRackPinionRequest, AdvancedMateResult>(new MateRackPinionRequest
        {
            Document = Mech.Assembly, PinionDiameterMm = 20,
            Rack = new MateEntity { Entity = await Mech.EdgeOf("rack", new Point3(0, 90, 10)) }, Pinion = new MateEntity { Entity = await Mech.CylinderOf("pinion") },
        }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#69", e.Message);
        return e.Message;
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
    public Task A_cam_is_refused_with_its_gap() => _run.CaseAsync(13, "cam: refused with operation_failed naming #67 (SOLIDWORKS 2027 SP0 crashed making it in 12.B's diagnostic pass); SOLIDWORKS is not asked", async () =>
    {
        var e = await Assert.ThrowsAsync<SwAgentException>(async () => await Call<MateCamRequest, AdvancedMateResult>(new MateCamRequest
        {
            Document = Mech.Assembly,
            CamFaces = { new MateEntity { Entity = await Mech.CylinderOf("cam", new Point3(20, 300, 5)) } },
            Follower = new MateEntity { Entity = await Mech.FaceOf("follower", new Vector3(0, -1, 0)) },
        }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#67", e.Message);
        return e.Message;
    });
    [SkippableFact, Step(14)]
    public Task A_hinge_is_refused_with_its_gap() => _run.CaseAsync(14, "hinge: refused with operation_failed naming #68 (SOLIDWORKS 2027 SP0 refused every selection in 12.B's diagnostic pass); nothing made", async () =>
    {
        var e = await Assert.ThrowsAsync<SwAgentException>(async () => await Call<MateHingeRequest, AdvancedMateResult>(new MateHingeRequest
        {
            Document = Mech.Assembly,
            Concentric = { new MateEntity { Entity = await Mech.CylinderOf("knuckle") }, new MateEntity { Entity = await Mech.CylinderOf("shaft5") } },
            Coincident = { new MateEntity { Entity = await Mech.FaceOf("knuckle", new Vector3(0, 0, -1)) }, new MateEntity { Entity = "front" } },
        }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#68", e.Message);
        return e.Message;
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
    public Task Every_mechanical_mate_reads_in_full_and_one_suppresses() => _run.CaseAsync(16, "mate.list in mechanisms: gear, screw and slot with their values; mate.edit suppresses and unsuppresses the gear; the selection recipe of each from the add-in log", async () =>
    {
        var list = await Call<MateListRequest, MateListResult>(new MateListRequest { Document = Mech.Assembly });
        foreach (var kind in new[] { MateKind.Gear, MateKind.Screw, MateKind.Slot })
        {
            if (!list.Mates.Any(m => m.Kind == kind))
                throw new Xunit.Sdk.XunitException($"mate.list has no {WireNames.ForEnum(kind)} mate (listed: {string.Join(", ", list.Mates.Select(m => m.Name))})");
        }
        string gear = list.Mates.First(m => m.Kind == MateKind.Gear).Name;
        Assert.True((await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Mech.Assembly, Mate = gear, Suppressed = true })).Mate.Suppressed);
        Assert.False((await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Mech.Assembly, Mate = gear, Suppressed = false })).Mate.Suppressed);
        var recipes = new List<string>();
        foreach (var op in new[] { "mate.gear", "mate.screw", "mate.slot" })
            recipes.Add(await AddinLog.LastLineAsync($"{op}: selection recipe", Started) ?? $"{op}: no recipe line in the add-in log");
        return string.Join("; ", list.Mates.Where(m => m.Kind != null).Select(m => $"{m.Name} {WireNames.ForEnum(m.Kind!.Value)} ratio {m.Ratio} per turn {m.DistancePerTurnMm} option {m.Option} limits {m.MinDeg}..{m.MaxDeg}"))
            + " || " + string.Join(" | ", recipes);
    });

    static MirrorModels? _mirrorModels;

    MirrorModels Mir => _mirrorModels ??= new MirrorModels(_run);

    /// <summary>The pin's original file, read in case 17; a replaced component is found by its file, never by its name.</summary>
    static string _pinFile = "";

    /// <summary>The one component that uses <paramref name="path"/>, with its name as SOLIDWORKS has it now.</summary>
    async Task<ComponentInfo> Using(string path) =>
        Assert.Single((await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = Mir.Assembly })).Components,
            c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));

    async Task<MateListResult> MatesHaveNoError()
    {
        var mates = await Call<MateListRequest, MateListResult>(new MateListRequest { Document = Mir.Assembly });
        Assert.All(mates.Mates, m => Assert.True(m.Error == null, $"{m.Name}: {m.Error}"));
        return mates;
    }

    [SkippableFact, Step(17)]
    public Task The_mirror_models_are_built() => _run.CaseAsync(17, "mir-mirrors.SLDASM: bracket 40 x 20 x 10 at (30, 0, 0), L-bracket at (30, 100, 0), plate fixed at (-30, 270, 0), pin concentric in its hole and on the front plane; longpin and stub saved", async () =>
    {
        await Mir.BuildAsync();
        _pinFile = (await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = Mir.Assembly })).Components.Single(c => c.Name == Mir["pin"]).Path!;
        return string.Join(", ", Mir.Components.Select(c => $"{c.Key} {c.Value}"));
    });

    [SkippableFact, Step(18)]
    public Task Component_mirror_is_not_offered() => _run.CaseAsync(18, "component.mirror is not offered: SOLIDWORKS 2027 SP0 mirrors neither copies nor opposite-hand parts by selection, and the object-array probe failed (#76, #77)", () =>
    {
        Assert.Null(OperationCatalog.Find("component.mirror"));
        return Task.FromResult("component.mirror is not in the catalog (#76, #77)");
    });

    [SkippableFact, Step(19)]
    public Task A_pin_is_replaced_by_a_longer_pin() => _run.CaseAsync(19, "component.replace: the pin by mir-longpin.SLDPRT (same diameter). Either both mates are kept and it uses longpin, or (as 12.C's pass measured) verification_failed names the broken mates and the pin is put back; either way mate.list shows no mate error", async () =>
    {
        try
        {
            var r = await Call<ComponentReplaceRequest, ComponentReplaceResult>(new ComponentReplaceRequest { Document = Mir.Assembly, Components = { (await Using(_pinFile)).Name }, Path = Mir.LongPin });
            var c = Assert.Single(r.Components);
            Assert.Equal(Mir.LongPin, c.Path, ignoreCase: true);
            Assert.Equal(2, r.Mates.Count);
            Assert.All(r.Mates, m => Assert.Equal(ReplacedMateState.Kept, m.State));
            await MatesHaveNoError();
            // Put the pin back, so that the cases after this one start from the same assembly either way.
            var back = await Call<ComponentReplaceRequest, ComponentReplaceResult>(new ComponentReplaceRequest { Document = Mir.Assembly, Components = { c.Name }, Path = _pinFile });
            await MatesHaveNoError();
            return $"kept: {c.Was} -> {c.Name} ({c.Configuration}), moved {c.Moved}; mates {string.Join(", ", r.Mates.Select(m => $"{m.Name} {m.State}"))}; back as {Assert.Single(back.Components).Name}";
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.VerificationFailed)
        {
            Assert.Equal("mates_broken", e.Error.Details!["check"]?.ToString());
            var pin = await Using(_pinFile);
            var mates = await MatesHaveNoError();
            return $"refused and put back: {e.Message}; {pin.Name} uses {Path.GetFileName(pin.Path)} again; {mates.Mates.Count} mates, none in error";
        }
    });

    [SkippableFact, Step(20)]
    public Task A_replacement_that_breaks_a_mate_is_refused_and_put_back() => _run.CaseAsync(20, "component.replace: the pin by mir-stub.SLDPRT (no cylinder): verification_failed naming the broken concentric; put back, the pin uses its own file again and mate.list shows no mate error", async () =>
    {
        var e = await Assert.ThrowsAsync<SwAgentException>(async () => await Call<ComponentReplaceRequest, ComponentReplaceResult>(new ComponentReplaceRequest { Document = Mir.Assembly, Components = { (await Using(_pinFile)).Name }, Path = Mir.Stub }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("Concentric", e.Message);
        var pin = await Using(_pinFile);
        var mates = await MatesHaveNoError();
        return $"{e.Code}: {e.Message}; {pin.Name} uses {Path.GetFileName(pin.Path)} again; {mates.Mates.Count} mates, none in error";
    });

    [SkippableFact, Step(21)]
    public Task Allowed_broken_mates_are_kept_and_listed_then_the_pin_is_put_back() => _run.CaseAsync(21, "component.replace with allow_broken_mates: the pin by mir-stub.SLDPRT is kept, the concentric listed broken with its error; then replaced back by its own file, and mate.list shows no mate error", async () =>
    {
        var r = await Call<ComponentReplaceRequest, ComponentReplaceResult>(new ComponentReplaceRequest { Document = Mir.Assembly, Components = { (await Using(_pinFile)).Name }, Path = Mir.Stub, AllowBrokenMates = true });
        var c = Assert.Single(r.Components);
        Assert.Equal(Mir.Stub, c.Path, ignoreCase: true);
        Assert.Contains(r.Mates, m => m.Name.StartsWith("Concentric", StringComparison.Ordinal) && m.State == ReplacedMateState.Broken && m.Error != null);
        var back = await Call<ComponentReplaceRequest, ComponentReplaceResult>(new ComponentReplaceRequest { Document = Mir.Assembly, Components = { c.Name }, Path = _pinFile, AllowBrokenMates = true });
        var mates = await MatesHaveNoError();
        return $"{c.Was} -> {c.Name}; mates {string.Join(", ", r.Mates.Select(m => $"{m.Name} {m.State} {m.Error}"))}; back as {Assert.Single(back.Components).Name}, mates {string.Join(", ", back.Mates.Select(m => $"{m.Name} {m.State}"))}; {mates.Mates.Count} mates, none in error";
    });

    /// <summary>The mechanisms' drawing, made in case 22.</summary>
    static string _mechDrawing = "";

    string PackFolder(string name) => PackFixtures.Folder(_run, name);

    [SkippableFact, Step(22)]
    public Task The_mechanisms_are_saved_with_a_drawing() => _run.CaseAsync(22, "mech-mechanisms.SLDASM saved, and mech-mechanisms.SLDDRW beside it with a top view, saved", async () =>
    {
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Mech.Assembly });
        // A top view: the mechanisms' front view fails view.create's 0.01 mm extents check by 0.011 mm on SOLIDWORKS 2027 SP0
        // (measured (50, -114.989)..(250, 415) for (50, -115)..(250, 415); live run 20261202-143026-874 and probe
        // 20261202-143521-919), and its rolled-back view left Pack and Go listing nothing for the assembly.
        _mechDrawing = await PackFixtures.DrawingOfAsync(_run, Mech.Assembly, "top");
        return $"{Mech.Assembly}; {_mechDrawing}";
    });

    [SkippableFact, Step(23)]
    public Task Pack_and_go_refuses_unsaved_changes_and_an_existing_target() => _run.CaseAsync(23, "document.pack_and_go refuses mech-mechanisms.SLDASM with unsaved changes (invalid_argument naming it, nothing written), and, once saved, flatten false (invalid_argument: the full source path gap, nothing written) and a folder already holding mech-gear20.SLDPRT (invalid_argument naming it; the file untouched, nothing else written)", async () =>
    {
        string gearMate = (await Call<MateListRequest, MateListResult>(new MateListRequest { Document = Mech.Assembly })).Mates.First(m => m.Kind == MateKind.Gear).Name;
        await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Mech.Assembly, Mate = gearMate, Suppressed = true });
        await Call<MateEditRequest, MateEditResult>(new MateEditRequest { Document = Mech.Assembly, Mate = gearMate, Suppressed = false });
        var dirty = await Assert.ThrowsAsync<SwAgentException>(() => Call<DocumentPackAndGoRequest, DocumentPackAndGoResult>(new DocumentPackAndGoRequest { Document = Mech.Assembly, Folder = PackFolder("pack-dirty") }));
        Assert.Equal(ErrorCode.InvalidArgument, dirty.Code);
        Assert.Contains("unsaved changes", dirty.Message);
        Assert.False(Directory.Exists(PackFolder("pack-dirty")));
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Mech.Assembly });
        var tree = await Assert.ThrowsAsync<SwAgentException>(() => Call<DocumentPackAndGoRequest, DocumentPackAndGoResult>(new DocumentPackAndGoRequest { Document = Mech.Assembly, Folder = PackFolder("pack-tree"), Flatten = false }));
        Assert.Equal(ErrorCode.InvalidArgument, tree.Code);
        Assert.Contains("full source path", tree.Message);
        Assert.False(Directory.Exists(PackFolder("pack-tree")));
        string exists = PackFolder("pack-exists");
        Directory.CreateDirectory(exists);
        string squatter = Path.Combine(exists, "mech-gear20.SLDPRT");
        File.WriteAllText(squatter, "not a part");
        _run.Guard.Created(squatter);
        var there = await Assert.ThrowsAsync<SwAgentException>(() => Call<DocumentPackAndGoRequest, DocumentPackAndGoResult>(new DocumentPackAndGoRequest { Document = Mech.Assembly, Folder = exists }));
        Assert.Equal(ErrorCode.InvalidArgument, there.Code);
        Assert.Contains("mech-gear20.SLDPRT", there.Message);
        Assert.Equal("not a part", File.ReadAllText(squatter));
        Assert.Single(Directory.GetFiles(exists, "*", SearchOption.AllDirectories));
        return $"dirty: {dirty.Message} || flatten false: {tree.Message} || existing: {there.Message}";
    });

    [SkippableFact, Step(24)]
    public Task The_mechanisms_pack_flat_with_their_drawing() => _run.CaseAsync(24, "document.pack_and_go: mech-mechanisms.SLDASM with include_drawings, flattened into pack-mech: the assembly, its drawing and every part copied there and not empty; every stored reference found in pack-mech; nothing kept outside; the originals' sizes and times unchanged", async () =>
    {
        string folder = PackFolder("pack-mech");
        string scratch = Path.GetDirectoryName(Mech.Assembly)!;
        var originals = Directory.GetFiles(scratch, "mech-*").ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));
        var r = await Call<DocumentPackAndGoRequest, DocumentPackAndGoResult>(new DocumentPackAndGoRequest { Document = Mech.Assembly, Folder = folder, IncludeDrawings = true });
        PackFixtures.Own(_run, folder);
        Assert.Contains(r.Copies, c => string.Equals(Path.GetFileName(c.Copy), "mech-mechanisms.SLDASM", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(r.Copies, c => string.Equals(Path.GetFileName(c.Copy), "mech-mechanisms.SLDDRW", StringComparison.OrdinalIgnoreCase));
        Assert.All(r.Copies, c => Assert.True(string.Equals(folder, Path.GetDirectoryName(c.Copy), StringComparison.OrdinalIgnoreCase) && c.Bytes > 0, $"{c.Copy}: {c.Bytes} bytes"));
        Assert.Empty(r.KeptOutside);
        Assert.NotEmpty(r.References);
        Assert.All(r.References, x => Assert.StartsWith(folder + Path.DirectorySeparatorChar, x.FoundAt, StringComparison.OrdinalIgnoreCase));
        foreach (var o in originals)
            Assert.True(new FileInfo(o.Key).Length == o.Value.Item1 && File.GetLastWriteTimeUtc(o.Key) == o.Value.Item2, $"{o.Key} changed");
        return $"{r.Copies.Count} copies in {r.Seconds} s; {r.References.Count} references in pack-mech; {originals.Count} originals unchanged; marked dirty [{string.Join(", ", r.MarkedDirty)}]";
    });

    [SkippableFact, Step(25)]
    public Task The_copies_open_on_their_own() => _run.CaseAsync(25, "with the mechanisms' drawing and assembly closed, the copied assembly and drawing open from pack-mech: nothing missing, anything substituted loaded from pack-mech, and every component's file in pack-mech", async () =>
    {
        string folder = PackFolder("pack-mech");
        // Discarding loses nothing: both were saved before the pack, which only marked them (Deviation 2).
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = _mechDrawing, Discard = true });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = Mech.Assembly, Discard = true });
        var said = new List<string>();
        foreach (var name in new[] { "mech-mechanisms.SLDASM", "mech-mechanisms.SLDDRW" })
        {
            var opened = await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = Path.Combine(folder, name) });
            Assert.Empty(opened.Missing);
            Assert.All(opened.Substituted, s => Assert.StartsWith(folder + Path.DirectorySeparatorChar, s.Loaded, StringComparison.OrdinalIgnoreCase));
            string line = $"{name}: {opened.Substituted.Count} substituted from pack-mech";
            if (opened.Document.Type == DocumentType.Assembly)
            {
                var components = (await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = opened.Document.Path, Recursive = true })).Components;
                Assert.All(components, c => Assert.True(string.Equals(folder, Path.GetDirectoryName(c.Path), StringComparison.OrdinalIgnoreCase), $"{c.Name} uses {c.Path}"));
                line += $", {components.Count} components all from pack-mech";
            }
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = opened.Document.Path, Discard = true });
            said.Add(line);
        }
        return string.Join("; ", said);
    });

    /// <summary>How far apart two parallel drawn lines are, sheet mm.</summary>
    static double Apart(ViewEntityInfo a, ViewEntityInfo b)
    {
        double dx = b.End!.X - b.Start!.X, dy = b.End.Y - b.Start.Y, length = Math.Sqrt(dx * dx + dy * dy);
        return Math.Abs((a.Start!.X - b.Start.X) * dy - (a.Start.Y - b.Start.Y) * dx) / length;
    }

    static double Length(ViewEntityInfo e) => Math.Sqrt(Math.Pow(e.End!.X - e.Start!.X, 2) + Math.Pow(e.End.Y - e.Start.Y, 2));

    async Task<List<ViewEntityInfo>> Lines(string view) =>
        (await Call<ViewEntitiesRequest, ViewEntitiesResult>(new ViewEntitiesRequest { Document = Ve.Drawing, View = view, Kinds = new List<ViewEntityKind> { ViewEntityKind.Edge } }))
            .Entities.Where(e => e.Shape == DrawnShape.Line && e.Start != null && e.End != null).ToList();

    [SkippableFact, Step(26)]
    public Task The_view_models_are_built() => _run.CaseAsync(26, "ve-incline (60 x 40 x 20, its edge at (60, 40) chamfered 10 mm at 30°), ve-bar (200 x 20 x 20) and ve-views.SLDDRW (Letter): the incline's front at (60, 70), the bar's front at (210, 40) at 1:2, the incline's front at (220, 170)", async () =>
    {
        await Ve.BuildAsync();
        return $"{Ve.Parent}, {Ve.BarView}, {Ve.CropView}; the chamfer's edge drawn {Ve.EdgeStart}..{Ve.EdgeEnd}, {Ve.EdgeLengthMm:0.####} mm long";
    });

    [SkippableFact, Step(27)]
    public Task An_auxiliary_view_shows_the_inclined_face_at_true_size() => _run.CaseAsync(27, "view.auxiliary of the incline's front square to the chamfer's front edge: an auxiliary view facing square to the edge in the front's plane (its facing's z 0); the inclined face's two long edges drawn at the chamfer's true length and 20 mm apart at 1:1; label and flip are refused (#91, #92)", async () =>
    {
        var r = await Call<ViewAuxiliaryRequest, ViewAuxiliaryResult>(new ViewAuxiliaryRequest { Document = Ve.Drawing, Parent = Ve.Parent, Edge = new ViewEntity { View = Ve.Parent, Reference = Ve.Edge } });
        Assert.Equal(ViewType.Auxiliary, r.View.Type);
        Assert.Equal(Ve.Parent, r.View.Parent);
        Assert.True(Math.Abs(r.Facing.Z) < 1e-6, $"facing {r.Facing}");
        var lines = await Lines(r.View.Name);
        var full = lines.Where(l => Math.Abs(Length(l) - Ve.EdgeLengthMm) <= 0.01).ToList();
        Assert.True(full.Count >= 2, $"lines of the chamfer's length {Ve.EdgeLengthMm:0.###} mm: {full.Count} of {lines.Count}");
        double apart = full.SelectMany(a => full.Select(b => Apart(a, b))).Max();
        Assert.True(Math.Abs(apart - 20) <= 0.01, $"the face's long edges are drawn {apart:0.###} mm apart");
        var label = await Assert.ThrowsAsync<SwAgentException>(() => Call<ViewAuxiliaryRequest, ViewAuxiliaryResult>(new ViewAuxiliaryRequest { Document = Ve.Drawing, Parent = Ve.Parent, Edge = new ViewEntity { View = Ve.Parent, Reference = Ve.Edge }, Label = "C" }));
        Assert.Equal(ErrorCode.InvalidArgument, label.Code);
        Assert.Contains("#91", label.Message);
        var flip = await Assert.ThrowsAsync<SwAgentException>(() => Call<ViewAuxiliaryRequest, ViewAuxiliaryResult>(new ViewAuxiliaryRequest { Document = Ve.Drawing, Parent = Ve.Parent, Edge = new ViewEntity { View = Ve.Parent, Reference = Ve.Edge }, Flip = true }));
        Assert.Equal(ErrorCode.InvalidArgument, flip.Code);
        Assert.Contains("#92", flip.Message);
        return $"{r.View.Name} facing {r.Facing}, label {r.Label ?? "not read"}, at {r.View.Position}; {full.Count} lines {Ve.EdgeLengthMm:0.###} mm long, {apart:0.###} mm apart; label and flip refused";
    });

    [SkippableFact, Step(28)]
    public Task A_bar_broken_from_50_to_150_keeps_its_200_dimension() => _run.CaseAsync(28, "annotation.dimension of the bar's ends (200) in its 1:2 view; view.break horizontally from 50 to 150 mm, zigzag: broken, its line read back as 50..150 mm, zigzag; the dimension still reads 200; gap_mm is refused (#93)", async () =>
    {
        var upright = (await Lines(Ve.BarView)).Where(l => Math.Abs(l.Start!.X - l.End!.X) < 0.01 && l.Reference != null).OrderBy(l => l.Start!.X).ToList();
        var dim = await Call<AnnotationDimensionRequest, AnnotationDimensionResult>(new AnnotationDimensionRequest
        {
            Document = Ve.Drawing, Kind = DimensionKind.Horizontal, At = new SheetPoint(210, 60),
            Entities = { new ViewEntity { View = Ve.BarView, Reference = upright.First().Reference }, new ViewEntity { View = Ve.BarView, Reference = upright.Last().Reference } },
        });
        Assert.True(Math.Abs(dim.Value - 200) <= 0.001, $"the bar's dimension reads {dim.Value}");
        var gap = await Assert.ThrowsAsync<SwAgentException>(() => Call<ViewBreakRequest, ViewBreakResult>(new ViewBreakRequest { Document = Ve.Drawing, View = Ve.BarView, Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150, GapMm = 10 }));
        Assert.Equal(ErrorCode.InvalidArgument, gap.Code);
        Assert.Contains("#93", gap.Message);
        var r = await Call<ViewBreakRequest, ViewBreakResult>(new ViewBreakRequest { Document = Ve.Drawing, View = Ve.BarView, Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150, Style = BreakStyle.Zigzag });
        Assert.True(r.View.Broken);
        Assert.True(Math.Abs(r.FromMm - 50) <= 0.01 && Math.Abs(r.ToMm - 150) <= 0.01, $"read back {r.FromMm}..{r.ToMm}");
        Assert.Equal(BreakStyle.Zigzag, r.Style);
        var listed = await Call<AnnotationListRequest, AnnotationListResult>(new AnnotationListRequest { Document = Ve.Drawing, View = Ve.BarView });
        double still = listed.Annotations.Single(a => a.Name == dim.Annotation.Name).Value!.Value;
        Assert.True(Math.Abs(still - 200) <= 0.001, $"after the break it reads {still}");
        return FormattableString.Invariant($"{dim.Annotation.Name} {dim.Value:0.###}; broken {r.FromMm:0.###}..{r.ToMm:0.###} mm, {WireNames.ForEnum(r.Style)}, gap {r.GapMm:0.###} (its own); {r.LengthBeforeMm:0.###} mm long before, should draw {r.LengthAfterMm:0.###}; still {still:0.###}; gap_mm refused");
    });

    [SkippableFact, Step(29)]
    public Task The_break_is_taken_out() => _run.CaseAsync(29, "view.set broken false on the bar's view: not broken, drawn 100 x 10 again", async () =>
    {
        var r = await Call<ViewSetRequest, ViewResult>(new ViewSetRequest { Document = Ve.Drawing, View = Ve.BarView, Broken = false });
        Assert.False(r.View.Broken);
        var e = r.View.Extents!;
        Assert.True(Math.Abs(e.Max.X - e.Min.X - 100) <= 0.01 && Math.Abs(e.Max.Y - e.Min.Y - 10) <= 0.01, $"draws {e}");
        return $"draws {e}";
    });

    [SkippableFact, Step(30)]
    public Task A_crop_is_refused_as_a_stated_gap() => _run.CaseAsync(30, "view.crop of the incline's second front to a 10 mm radius circle about (30, 20, 20): operation_failed naming #94 (no call takes a crop off on 2027, so a failed crop could not be rolled back); the view is not cropped", async () =>
    {
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Call<ViewCropRequest, ViewCropResult>(new ViewCropRequest { Document = Ve.Drawing, View = Ve.CropView, Circle = new CropCircle { Centre = new ModelPlace { Point = new Point3(30, 20, 20) }, RadiusMm = 10 } }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#94", e.Message);
        var read = await Call<DrawingReadRequest, DrawingReadResult>(new DrawingReadRequest { Document = Ve.Drawing });
        var view = read.Sheets.SelectMany(s => s.Views).Single(v => v.Name == Ve.CropView);
        Assert.False(view.Cropped);
        return $"{e.Code}: {e.Message}";
    });

    [SkippableFact, Step(31)]
    public Task A_rectangle_crop_is_refused_too() => _run.CaseAsync(31, "view.crop of the same view to the rectangle (10, 10, 20)..(50, 30, 20): operation_failed naming #94; nothing drawn on the sheet", async () =>
    {
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Call<ViewCropRequest, ViewCropResult>(new ViewCropRequest
        {
            Document = Ve.Drawing, View = Ve.CropView,
            Rectangle = new CropRectangle { CornerA = new ModelPlace { Point = new Point3(10, 10, 20) }, CornerB = new ModelPlace { Point = new Point3(50, 30, 20) } },
        }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#94", e.Message);
        return $"{e.Code}: {e.Message}";
    });

    [SkippableFact, Step(33)]
    public Task The_table_models_are_built() => _run.CaseAsync(33, "tb-plate (80 x 60 x 10, four Ø6 holes on a 40 x 30 pattern from (20, 15)) and tb-tables.SLDDRW (Letter): the plate's front at (90, 120)", async () =>
    {
        await Tb.BuildAsync();
        return $"{Tb.Front}; corner {Tb.Corner}; face {Tb.Face}; {Tb.HoleEdges.Count} holes";
    });

    [SkippableFact, Step(34)]
    public Task A_sheet_gets_one_revision_table() => _run.CaseAsync(34, "table.revision on Sheet1: a revision table with no rows, the sheet's one; a second refused (invalid_argument, one per sheet)", async () =>
    {
        var r = await Call<TableRevisionRequest, TableResult>(new TableRevisionRequest { Document = Tb.Drawing });
        Assert.Equal(TableKind.Revision, r.Table.Kind);
        Assert.Empty(r.Table.Rows);
        _revisionTable = r.Table.Reference ?? r.Table.Name;
        var again = await Assert.ThrowsAsync<SwAgentException>(() => Call<TableRevisionRequest, TableResult>(new TableRevisionRequest { Document = Tb.Drawing }));
        Assert.Equal(ErrorCode.InvalidArgument, again.Code);
        return $"{r.Table.Name} at {r.Table.Position}, columns {string.Join(", ", r.Table.Columns)}; second: {again.Message}";
    });

    [SkippableFact, Step(35)]
    public Task Revisions_A_and_B_are_added_and_read_back() => _run.CaseAsync(35, "table.add_revision A 'First issue' 2026-12-02 SL, then the next with no revision given: B 'Holes added'; the table reads two rows, A then B, with their cells as written; the drawing's Revision property and the table's current revision are reported, not checked (SOLIDWORKS 2027 SP0 does not update the property, #97)", async () =>
    {
        var a = await Call<TableAddRevisionRequest, TableAddRevisionResult>(new TableAddRevisionRequest { Document = Tb.Drawing, Table = _revisionTable!, Revision = "A", Description = "First issue", Date = "2026-12-02", Approved = "SL" });
        Assert.Equal("A", a.Revision);
        var b = await Call<TableAddRevisionRequest, TableAddRevisionResult>(new TableAddRevisionRequest { Document = Tb.Drawing, Table = _revisionTable!, Description = "Holes added" });
        Assert.Equal("B", b.Revision);
        Assert.Equal(2, b.Table.Rows.Count);
        var read = await Call<TableReadRequest, TableReadResult>(new TableReadRequest { Document = Tb.Drawing, Table = _revisionTable });
        var rows = Assert.Single(read.Tables).Rows;
        Assert.Equal(2, rows.Count);
        Assert.Contains("A", rows[0].Cells);
        Assert.Contains("First issue", rows[0].Cells);
        Assert.Contains("2026-12-02", rows[0].Cells);
        Assert.Contains("SL", rows[0].Cells);
        Assert.Contains("B", rows[1].Cells);
        Assert.Contains("Holes added", rows[1].Cells);
        return $"rows {string.Join(" // ", rows.Select(r => string.Join(" | ", r.Cells)))}; current revision {read.Tables[0].CurrentRevision ?? "none"}; {b.Property} = {b.PropertyValue ?? "none"} (reported only, #97)";
    });

    [SkippableFact, Step(36)]
    public Task A_hole_table_of_the_front_face_lists_each_hole() => _run.CaseAsync(36, "table.hole of the plate's front, origin the corner (0, 0, 10), the front face: four rows, tags unique, X and Y (20, 15), (60, 15), (20, 45), (60, 45) and size Ø6 each, to the precision their cells show", async () =>
    {
        var r = await Call<TableHoleRequest, TableHoleResult>(new TableHoleRequest { Document = Tb.Drawing, View = Tb.Front, Origin = Tb.On(Tb.Corner), Face = Tb.On(Tb.Face), At = new SheetPoint(150, 150) });
        _faceHoles = r;
        Assert.Equal(TableKind.Hole, r.Table.Kind);
        Assert.Equal(4, r.Holes.Count);
        Assert.Equal(4, r.Holes.Select(h => h.Tag).Distinct().Count());
        foreach (var (x, y) in TableModels.Centres)
        {
            var h = r.Holes.SingleOrDefault(row => Math.Abs(row.ExpectedXMm - x) < 1e-6 && Math.Abs(row.ExpectedYMm - y) < 1e-6);
            Assert.True(h != null, $"no row for the hole at ({x}, {y})");
            Assert.Equal(6, h!.ExpectedDiameterMm, 6);
        }
        return $"{r.Table.Name} in {r.Units}: " + string.Join("; ", r.Holes.Select(h => $"{h.Tag} ({h.XMm}, {h.YMm}) Ø{h.DiameterMm}"));
    });

    [SkippableFact, Step(37)]
    public Task A_hole_table_of_two_named_holes_then_the_tables_deleted() => _run.CaseAsync(37, "table.hole of the holes at (20, 15) and (60, 45) named by their circles: two rows; then table.delete of both hole tables and the revision table: table.read lists none", async () =>
    {
        var two = await Call<TableHoleRequest, TableHoleResult>(new TableHoleRequest
        {
            Document = Tb.Drawing, View = Tb.Front, Origin = Tb.On(Tb.Corner), Holes = new List<ViewEntity> { Tb.On(Tb.HoleEdges[0]), Tb.On(Tb.HoleEdges[3]) }, At = new SheetPoint(150, 70),
        });
        Assert.Equal(2, two.Holes.Count);
        var tables = new List<string> { two.Table.Reference ?? two.Table.Name, _revisionTable! };
        if (_faceHoles != null) tables.Add(_faceHoles.Table.Reference ?? _faceHoles.Table.Name);
        var deleted = await Call<TableDeleteRequest, TableDeleteResult>(new TableDeleteRequest { Document = Tb.Drawing, Tables = tables });
        var left = await Call<TableReadRequest, TableReadResult>(new TableReadRequest { Document = Tb.Drawing });
        Assert.Empty(left.Tables);
        return $"{two.Table.Name}: " + string.Join("; ", two.Holes.Select(h => $"{h.Tag} ({h.XMm}, {h.YMm})")) + $"; deleted {string.Join(", ", deleted.Deleted)}";
    });

    [SkippableFact, Step(38)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(38, "the suite's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        // Assemblies first: they unload their hidden components; then drawings; then whatever still has a window.
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Assembly ? 0 : d.Type == DocumentType.Drawing ? 1 : 2))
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
