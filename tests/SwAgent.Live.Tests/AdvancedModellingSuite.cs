using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Client;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>The advanced-modelling suite's run: its own id (…-advanced-modelling-suite), directory, scratch directory and report.</summary>
public sealed class AdvancedModellingSuiteRun : LiveRun
{
    public AdvancedModellingSuiteRun()
        : base("advanced-modelling-suite")
    {
    }
}

/// <summary>
/// The advanced-modelling live suite (design 1135, Testing; plan 11.A covers bodies, cases 1 to 12 without 8 (body.split, deferred), and the closing case
/// 100; plan 11.B 3D sketches, converts and offsets, cases 13 to 19; plan 11.C curves and cosmetic threads, cases 20 to 28 without 25 (curve.split_line, out: #73); plan 11.D surfaces from sketches, cases 29 to 36 without 31 (cap_ends, out: #78); plan 11.E surface editing, cases 37 to 43 without 40 (surface.trim, out: #81); plan 11.F weldments, cases 44 to 50). Every case drives seiraiyu2's SOLIDWORKS through
/// SwAgent.Client exactly as swmcp serve does, in [Step] order, and checks values exactly. Its part has two 20 mm cubes
/// overlapping by 10 mm: A from x 0 to 20 (the scratch block), B from x 10 to 30. Every change a case makes is deleted
/// again before the next, so each starts from the two cubes. Skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class AdvancedModellingSuite : IClassFixture<AdvancedModellingSuiteRun>
{
    readonly LiveRun _run;

    public AdvancedModellingSuite(AdvancedModellingSuiteRun run)
    {
        _run = run;
    }

    Supervisor Sw => _run.Supervisor;

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        Sw.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    static async Task<SwAgentException> Refused(Func<Task> call) => await Assert.ThrowsAsync<SwAgentException>(call);

    string New(string name, string extension)
    {
        string path = _run.Guard.NewScratchPath(name, extension);
        _run.Guard.Created(path);
        return path;
    }

    static void Near(double expected, double actual, string what, double tolerance = 1e-6) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance * Math.Max(1, Math.Abs(expected)), $"{what}: expected {expected}, measured {actual}");

    /// <summary>The part with the two cubes, made by case 2.</summary>
    static string? _cubes;

    Task<BodyListResult> Bodies() => Call<BodyListRequest, BodyListResult>(new BodyListRequest { Document = _cubes });

    async Task<string> Ref(string name) => (await Bodies()).Bodies.Single(b => b.Name == name).Reference!;

    /// <summary>Deletes a feature a case made and checks the two cubes are back.</summary>
    async Task Undo(string feature)
    {
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _cubes, Features = new List<string> { feature } });
        var back = await Bodies();
        Assert.Equal(2, back.Bodies.Count);
        Assert.All(back.Bodies, b => Near(8000, b.VolumeMm3!.Value, $"{b.Name} after deleting {feature}"));
    }

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_nothing_of_the_owners_open() => _run.CaseAsync(1, "SOLIDWORKS ready, only the suite's documents open, diagnostics on", async () =>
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
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        try
        {
            await Call<DiagSleepRequest, DiagSleepResult>(new DiagSleepRequest { Ms = 1 });
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument)
        {
            throw _run.Stop("diagnostic operations are off in this add-in load, although addin.state said they were on; rerun, and report it: " + e.Message);
        }
        _run.SwRevision = status.SwRevision;
        _run.AddinVersion = status.AddinVersion;
        Assert.Equal(Protocol.Version, status.ProtocolVersion);
        Assert.True(state.PreferencesApplied, "the automation preferences are not applied");
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}, protocol {status.ProtocolVersion}";
    });

    [SkippableFact, Step(2)]
    public Task Two_overlapping_cubes_are_two_bodies() => _run.CaseAsync(2, "a second cube extruded without merging: two bodies of 8000 mm³ each, references, no surfaces", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("cubes", ".SLDPRT"), XMm = 20, YMm = 20, ZMm = 20 });
        _cubes = block.Path!;
        var sketch = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _cubes, On = "front",
            Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "b", Corner1 = new Point2(10, 0), Corner2 = new Point2(30, 20) } },
        });
        var boss = await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = _cubes, Sketch = sketch.Sketch.Name, DepthMm = 20, Merge = false });
        Assert.Equal((1, 2), (boss.Change.BodiesBefore, boss.Change.BodiesAfter));
        Assert.Equal((0, 0), (boss.Change.SurfaceBodiesBefore, boss.Change.SurfaceBodiesAfter));
        var list = await Bodies();
        Assert.Equal(2, list.Bodies.Count);
        Assert.All(list.Bodies, b => Near(8000, b.VolumeMm3!.Value, b.Name));
        Assert.All(list.Bodies, b => Assert.StartsWith("r1.body.", b.Reference));
        var a = list.Bodies.OrderBy(b => b.Centroid.X).First();
        Near(10, a.Centroid.X, "A's centre x", 1e-4);
        string names = string.Join(", ", list.Bodies.Select(b => b.Name));
        string kind = list.Bodies[0].Reference!.Length > 200 ? "persistent ids" : "names";
        return $"bodies {names}; centres x {string.Join(", ", list.Bodies.Select(b => b.Centroid.X.ToString("0.####")))}; references hold {kind} ({list.Bodies[0].Reference!.Length} characters)";
    });

    [SkippableFact, Step(3)]
    public Task Body_references_survive_a_rebuild() => _run.CaseAsync(3, "body references resolve after a forced rebuild; model.find by body", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var before = await Bodies();
        await Call<DocumentRebuildRequest, RebuildResult>(new DocumentRebuildRequest { Document = _cubes, Force = true });
        foreach (var b in before.Bodies)
        {
            var faces = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = _cubes, Kind = TopologyKind.Face, Body = b.Reference });
            Assert.Equal(6, faces.Total);
        }
        return "both references resolved after a forced rebuild, 6 faces each";
    });

    [SkippableFact, Step(4)]
    public Task A_cut_scoped_to_one_body_leaves_the_other() => _run.CaseAsync(4, "a 3 mm hole through all where the cubes overlap, scoped to A: A loses 565.487 mm³, B keeps 8000", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var list = await Bodies();
        var a = list.Bodies.OrderBy(b => b.Centroid.X).First();
        var b = list.Bodies.OrderBy(b => b.Centroid.X).Last();
        var hole = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _cubes, On = "front",
            Circles = new List<SketchCircle> { new SketchCircle { Id = "hole", Center = new Point2(15, 10), RadiusMm = 3 } },
        });
        var cut = await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest
        {
            Document = _cubes, Sketch = hole.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll, Bodies = new List<string> { a.Reference! },
        });
        var after = await Bodies();
        Near(8000 - Math.PI * 9 * 20, after.Bodies.Single(x => Math.Abs(x.Centroid.X - b.Centroid.X) > 1).VolumeMm3!.Value, "A after the scoped cut");
        Near(8000, after.Bodies.Single(x => Math.Abs(x.Centroid.X - b.Centroid.X) < 1e-3).VolumeMm3!.Value, "B after the scoped cut", 1e-9);
        // Deleting the cut deletes the sketch it absorbed too (11.A's live run), so the hole's sketch is gone with it.
        await Undo(cut.Feature.Name!);
        return string.Join("; ", cut.Checks);
    });

    async Task<BodyChangeResult> Combine(BodyBoolean op, string? main, params string[] bodies) =>
        await Call<BodyCombineRequest, BodyChangeResult>(new BodyCombineRequest { Document = _cubes, Operation = op, Main = main, Bodies = bodies.ToList() });

    [SkippableFact, Step(5)]
    public Task Adding_the_cubes_gives_12000() => _run.CaseAsync(5, "body.combine add: one body of 12000 mm³", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var refs = (await Bodies()).Bodies.Select(b => b.Reference!).ToArray();
        var r = await Combine(BodyBoolean.Add, null, refs);
        Near(12000, Assert.Single(r.Bodies).VolumeMm3!.Value, "the added body");
        await Undo(r.Feature.Name!);
        return string.Join("; ", r.Checks);
    });

    [SkippableFact, Step(6)]
    public Task Subtracting_B_from_A_leaves_4000() => _run.CaseAsync(6, "body.combine subtract B from A: 4000 mm³", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var list = (await Bodies()).Bodies.OrderBy(b => b.Centroid.X).ToList();
        var r = await Combine(BodyBoolean.Subtract, list[0].Reference, list[1].Reference!);
        var left = Assert.Single(r.Bodies);
        Near(4000, left.VolumeMm3!.Value, "A less B");
        Near(5, left.Centroid.X, "its centre x", 1e-4);
        await Undo(r.Feature.Name!);
        return string.Join("; ", r.Checks);
    });

    [SkippableFact, Step(7)]
    public Task What_the_cubes_share_is_4000() => _run.CaseAsync(7, "body.combine common: 4000 mm³ centred at x 15", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var refs = (await Bodies()).Bodies.Select(b => b.Reference!).ToArray();
        var r = await Combine(BodyBoolean.Common, null, refs);
        var common = Assert.Single(r.Bodies);
        Near(4000, common.VolumeMm3!.Value, "the common body");
        Near(15, common.Centroid.X, "its centre x", 1e-4);
        await Undo(r.Feature.Name!);
        return string.Join("; ", r.Checks);
    });

    [SkippableFact, Step(9)]
    public Task A_copy_of_B_moved_50_mm_is_50_mm_along() => _run.CaseAsync(9, "body.move_copy copies B by (50, 0, 0): its centre at x 70, its box from x 60", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var b = (await Bodies()).Bodies.OrderBy(x => x.Centroid.X).Last();
        var r = await Call<BodyMoveCopyRequest, BodyChangeResult>(new BodyMoveCopyRequest { Document = _cubes, Bodies = new List<string> { b.Reference! }, Copy = true, TranslateMm = new Vector3(50, 0, 0) });
        Assert.Equal((2, 3), (r.Change.BodiesBefore, r.Change.BodiesAfter));
        var copy = r.Bodies.Single(x => x.Centroid.X > 50);
        Near(70, copy.Centroid.X, "the copy's centre x", 1e-4);
        Near(60, copy.Box!.Min.X, "the copy's box", 1e-4);
        await Undo(r.Feature.Name!);
        return string.Join("; ", r.Checks);
    });

    [SkippableFact, Step(10)]
    public Task A_turned_a_quarter_about_z_is_centred_at_minus_10() => _run.CaseAsync(10, "body.move_copy turns A 90° about z through the origin: its centre at (-10, 10, 10)", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var a = (await Bodies()).Bodies.OrderBy(x => x.Centroid.X).First();
        var r = await Call<BodyMoveCopyRequest, BodyChangeResult>(new BodyMoveCopyRequest { Document = _cubes, Bodies = new List<string> { a.Reference! }, Rotate = new BodyRotation { Axis = BodyAxis.Z, AngleDeg = 90 } });
        var moved = Assert.Single(r.Bodies);
        Near(-10, moved.Centroid.X, "x", 1e-4);
        Near(10, moved.Centroid.Y, "y", 1e-4);
        await Undo(r.Feature.Name!);
        return string.Join("; ", r.Checks);
    });

    [SkippableFact, Step(11)]
    public Task Deleting_and_keeping_bodies_leaves_what_was_asked() => _run.CaseAsync(11, "body.delete B leaves A; keep B leaves B", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var list = (await Bodies()).Bodies.OrderBy(x => x.Centroid.X).ToList();
        var gone = await Call<BodyDeleteRequest, BodyChangeResult>(new BodyDeleteRequest { Document = _cubes, Bodies = new List<string> { list[1].Reference! } });
        Near(10, Assert.Single(gone.Bodies).Centroid.X, "A remains", 1e-4);
        await Undo(gone.Feature.Name!);
        list = (await Bodies()).Bodies.OrderBy(x => x.Centroid.X).ToList();
        var kept = await Call<BodyDeleteRequest, BodyChangeResult>(new BodyDeleteRequest { Document = _cubes, Bodies = new List<string> { list[1].Reference! }, Keep = true });
        Near(20, Assert.Single(kept.Bodies).Centroid.X, "B remains", 1e-4);
        await Undo(kept.Feature.Name!);
        return $"{gone.Feature.Name} and {kept.Feature.Name}; {string.Join("; ", kept.Checks)}";
    });

    [SkippableFact, Step(12)]
    public Task Wrong_requests_change_nothing() => _run.CaseAsync(12, "refusals: main in bodies, an unknown body, add with main; the two cubes untouched", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var list = (await Bodies()).Bodies.ToList();
        var same = await Refused(() => Combine(BodyBoolean.Subtract, list[0].Reference, list[0].Reference!));
        Assert.Equal(ErrorCode.InvalidArgument, same.Code);
        var unknown = await Refused(() => Call<BodyDeleteRequest, BodyChangeResult>(new BodyDeleteRequest { Document = _cubes, Bodies = new List<string> { "No such body" } }));
        Assert.Equal(ErrorCode.InvalidArgument, unknown.Code);
        var main = await Refused(() => Combine(BodyBoolean.Add, list[0].Reference, list[1].Reference!));
        Assert.Equal(ErrorCode.InvalidArgument, main.Code);
        var after = await Bodies();
        Assert.Equal(list.Select(b => b.Name), after.Bodies.Select(b => b.Name));
        return $"refused: {same.Message} | {unknown.Message} | {main.Message}";
    });

    /// <summary>The part with the 40 x 20 x 10 block the sketch cases use, made by case 13.</summary>
    static string? _block;

    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    /// <summary>The twelve edges of a 100 x 60 x 40 box from the origin: x1 … x4, y1 … y4, z1 … z4.</summary>
    static SketchCreate3dRequest Box(string document)
    {
        var lines = new List<Sketch3dLine>();
        void Line(string id, Point3 a, Point3 b) => lines.Add(new Sketch3dLine { Id = id, Start = a, End = b });
        Line("x1", Q(0, 0, 0), Q(100, 0, 0)); Line("x2", Q(0, 60, 0), Q(100, 60, 0)); Line("x3", Q(0, 0, 40), Q(100, 0, 40)); Line("x4", Q(0, 60, 40), Q(100, 60, 40));
        Line("y1", Q(0, 0, 0), Q(0, 60, 0)); Line("y2", Q(100, 0, 0), Q(100, 60, 0)); Line("y3", Q(0, 0, 40), Q(0, 60, 40)); Line("y4", Q(100, 0, 40), Q(100, 60, 40));
        Line("z1", Q(0, 0, 0), Q(0, 0, 40)); Line("z2", Q(100, 0, 0), Q(100, 0, 40)); Line("z3", Q(0, 60, 0), Q(0, 60, 40)); Line("z4", Q(100, 60, 0), Q(100, 60, 40));
        var relations = new List<SketchRelationItem>();
        void Relate(SketchRelationType type, params string[] entities) => relations.Add(new SketchRelationItem { Type = type, Entities = entities.ToList() });
        foreach (var x in new[] { "x1", "x2", "x3", "x4" }) Relate(SketchRelationType.AlongX, x);
        foreach (var y in new[] { "y1", "y2", "y3", "y4" }) Relate(SketchRelationType.AlongY, y);
        foreach (var z in new[] { "z1", "z2", "z3", "z4" }) Relate(SketchRelationType.AlongZ, z);
        Relate(SketchRelationType.Coincident, "x1.start", "origin");
        // Each corner's other line ends on its first one.
        foreach (var (a, b) in new[]
        {
            ("x1.start", "y1.start"), ("x1.start", "z1.start"), ("x1.end", "y2.start"), ("x1.end", "z2.start"),
            ("y1.end", "x2.start"), ("y1.end", "z3.start"), ("x2.end", "y2.end"), ("x2.end", "z4.start"),
            ("z1.end", "x3.start"), ("z1.end", "y3.start"), ("z2.end", "x3.end"), ("z2.end", "y4.start"),
            ("z3.end", "y3.end"), ("z3.end", "x4.start"), ("z4.end", "x4.end"), ("z4.end", "y4.end"),
        })
        {
            Relate(SketchRelationType.Coincident, a, b);
        }
        return new SketchCreate3dRequest
        {
            Document = document,
            Name = "box_edges",
            Lines = lines,
            Relations = relations,
            Dimensions = new List<SketchDimensionItem>
            {
                new SketchDimensionItem { Name = "length", Entities = new List<string> { "x1" }, Value = 100 },
                new SketchDimensionItem { Name = "width", Entities = new List<string> { "y1" }, Value = 60 },
                new SketchDimensionItem { Name = "height", Entities = new List<string> { "z1" }, Value = 40 },
            },
        };
    }

    [SkippableFact, Step(13)]
    public Task A_3d_sketch_of_a_boxs_edges_is_fully_defined() => _run.CaseAsync(13, "a 3D sketch of a 100 × 60 × 40 box's twelve edges, fully defined by along-x/y/z relations and three dimensions", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("sketch-extras", ".SLDPRT"), XMm = 40, YMm = 20, ZMm = 10 });
        _block = block.Path!;
        var box = await Call<SketchCreate3dRequest, SketchCreateResult>(Box(_block));
        Assert.True(box.Sketch.ThreeD);
        Assert.Equal(SolveState.FullyDefined, box.Sketch.Solve);
        Assert.Equal(new[] { 100.0, 60, 40 }, box.Dimensions.Select(d => Math.Round(d.Value, 9)));
        return $"{box.Sketch.Name}: {box.Ids.Count} lines, {box.Sketch.Solve}, dimensions {string.Join(", ", box.Dimensions.Select(d => $"{d.Name} {d.Value}"))}";
    });

    [SkippableFact, Step(14)]
    public Task The_box_reads_back_in_the_parts_coordinates() => _run.CaseAsync(14, "sketch.read of the box: three_d, every end in the part, 800 mm of edges", async () =>
    {
        Skip.If(_block == null, "case 13 made no part");
        var read = await Call<SketchReadRequest, SketchReadResult>(new SketchReadRequest { Document = _block, Sketch = "box_edges" });
        Assert.True(read.Sketch.ThreeD);
        Assert.Equal(12, read.Segments.Count);
        Assert.All(read.Segments, s => Assert.NotNull(s.Start3));
        Assert.All(read.Segments, s => Assert.Null(s.Start));
        Near(800, read.Segments.Sum(s => s.LengthMm), "the edges' total length");
        Assert.Contains(read.Segments, s => Math.Abs(s.End3!.X - 100) < 1e-6 && Math.Abs(s.End3.Y - 60) < 1e-6 && Math.Abs(s.End3.Z - 40) < 1e-6);
        return $"{read.Segments.Count} segments, {read.Segments.Sum(s => s.LengthMm):0.###} mm; relations {string.Join(", ", read.Relations.Select(r => r.Type).Distinct())}";
    });

    async Task<string> TopFace()
    {
        var faces = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = _block, Kind = TopologyKind.Face, Direction = new Vector3(0, 0, 1) });
        // The 40 x 20 x 10 block has one face facing +z: its top, at z 10.
        return faces.Entities.Single().Reference!;
    }

    [SkippableFact, Step(15)]
    public Task The_blocks_top_face_converted_is_120_mm() => _run.CaseAsync(15, "a convert of the 40 × 20 block's top face into a sketch on front: 120 mm of segments", async () =>
    {
        Skip.If(_block == null, "case 13 made no part");
        var made = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _block, On = "front", Name = "outline",
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { await TopFace() } } },
        });
        Assert.Equal(4, made.Ids.Single().References.Count);
        Assert.Contains(made.Checks!, c => c.StartsWith("c: 4 segments, 120 mm"));
        return string.Join("; ", made.Checks!);
    });

    [SkippableFact, Step(16)]
    public Task The_loop_offset_5_mm_out_is_50_by_30() => _run.CaseAsync(16, "an offset of that loop by 5 mm outward: a 50 × 30 mm loop, each middle 5 mm out", async () =>
    {
        Skip.If(_block == null, "case 13 made no part");
        var before = await Call<SketchReadRequest, SketchReadResult>(new SketchReadRequest { Document = _block, Sketch = "outline" });
        var changed = await Call<SketchModifyRequest, SketchCreateResult>(new SketchModifyRequest
        {
            Document = _block, Sketch = "outline",
            Add = new SketchGeometry { Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = before.Segments.Select(s => s.Reference!).ToList(), DistanceMm = 5 } } },
        });
        var after = await Call<SketchReadRequest, SketchReadResult>(new SketchReadRequest { Document = _block, Sketch = "outline" });
        var loop = after.Segments.Where(s => changed.Ids.Single().References.Contains(s.Reference!)).ToList();
        Assert.Equal(4, loop.Count);
        Near(160, loop.Sum(s => s.LengthMm), "the offset loop's length");
        Near(-5, loop.Min(s => Math.Min(s.Start!.X, s.End!.X)), "the loop's left side");
        Near(25, loop.Max(s => Math.Max(s.Start!.Y, s.End!.Y)), "the loop's top side");
        return string.Join("; ", changed.Checks!);
    });

    [SkippableFact, Step(17)]
    public Task A_circle_swept_along_a_3d_line_is_its_area_times_the_length() => _run.CaseAsync(17, "a 2 mm circle swept along a 50 mm 3D-sketch line: π × 50 mm³", async () =>
    {
        Skip.If(_block == null, "case 13 made no part");
        // The path starts 20 mm below the block (z -20) and runs along -x, away from it; the profile is on the right plane there.
        var path = await Call<SketchCreate3dRequest, SketchCreateResult>(new SketchCreate3dRequest
        {
            Document = _block, Name = "rod_path",
            Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "p", Start = Q(0, 0, -20), End = Q(-50, 0, -20) } },
        });
        // On the right plane the sketch's x runs along -z: (20, 0) in the sketch is z -20 in the part.
        var profile = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _block, On = "right", Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = new Point2(20, 0), RadiusMm = 1 } },
        });
        var rod = await Call<FeatureSweepRequest, FeatureResult>(new FeatureSweepRequest { Document = _block, Profile = profile.Sketch.Name, Path = path.Sketch.Name, Merge = false });
        Near(Math.PI * 50, rod.Change.VolumeAfterMm3 - rod.Change.VolumeBeforeMm3, "the rod's volume");
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _block, Features = new List<string> { rod.Feature.Name! } });
        return string.Join("; ", rod.Checks);
    });

    [SkippableFact, Step(18)]
    public Task Wrong_sketch_requests_change_nothing() => _run.CaseAsync(18, "refusals: a 2D line in the 3D sketch, an offset in it, horizontal in it; the box untouched", async () =>
    {
        Skip.If(_block == null, "case 13 made no part");
        var flat = await Refused(() => Call<SketchModifyRequest, SketchCreateResult>(new SketchModifyRequest
        {
            Document = _block, Sketch = "box_edges",
            Add = new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = new Point2(0, 0), End = new Point2(1, 0) } } },
        }));
        var offset = await Refused(() => Call<SketchModifyRequest, SketchCreateResult>(new SketchModifyRequest
        {
            Document = _block, Sketch = "box_edges",
            Add = new SketchGeometry { Offsets = new List<SketchOffset> { new SketchOffset { Id = "o", Entities = new List<string> { "r1.edge.AQ" }, DistanceMm = 1 } } },
        }));
        var horizontal = await Refused(() => Call<SketchCreate3dRequest, SketchCreateResult>(new SketchCreate3dRequest
        {
            Document = _block,
            Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "l", Start = Q(0, 0, 0), End = Q(1, 0, 0) } },
            Relations = new List<SketchRelationItem> { new SketchRelationItem { Type = SketchRelationType.Horizontal, Entities = new List<string> { "l" } } },
        }));
        Assert.All(new[] { flat, offset, horizontal }, e => Assert.Equal(ErrorCode.InvalidArgument, e.Code));
        var read = await Call<SketchReadRequest, SketchReadResult>(new SketchReadRequest { Document = _block, Sketch = "box_edges" });
        Assert.Equal(12, read.Segments.Count);
        return $"refused: {flat.Message} | {offset.Message} | {horizontal.Message}";
    });

    [SkippableFact, Step(19)]
    public Task Another_sketchs_line_converted_is_as_long() => _run.CaseAsync(19, "a convert of another sketch's line (outline's first segment) into a new sketch on front: as long as it", async () =>
    {
        Skip.If(_block == null, "case 13 made no part");
        var outline = await Call<SketchReadRequest, SketchReadResult>(new SketchReadRequest { Document = _block, Sketch = "outline" });
        var source = outline.Segments.First(s => s.Kind == SketchSegmentKind.Line && !s.Construction);
        var made = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _block, On = "front", Name = "copied",
            Converts = new List<SketchConvert> { new SketchConvert { Id = "c", Entities = new List<string> { source.Reference! } } },
        });
        Assert.Single(made.Ids.Single().References);
        Assert.Contains(made.Checks!, c => c.StartsWith(FormattableString.Invariant($"c: 1 segments, {source.LengthMm:0.######} mm")));
        var read = await Call<SketchReadRequest, SketchReadResult>(new SketchReadRequest { Document = _block, Sketch = "copied" });
        return $"{source.Name} ({source.LengthMm:0.###} mm) -> {string.Join("; ", made.Checks!)}; relations {string.Join(", ", read.Relations.Select(r => r.Type))}";
    });

    /// <summary>The part for the curve and thread cases (20 on): a 40 × 20 × 10 block; and its helix.</summary>
    static string? _curves;
    static string? _helix;

    async Task<string> FindOne(TopologyKind kind, Point3 near, GeometryType? geometry = null)
    {
        var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = _curves, Kind = kind, Near = near, MaxDistanceMm = 0.01, Geometry = geometry, Limit = 1 });
        return found.Entities.Single().Reference!;
    }

    async Task<int> TreeCount() => (await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = _curves })).Features.Count;

    [SkippableFact, Step(20)]
    public Task A_helix_is_as_long_as_its_turns() => _run.CaseAsync(20, "a helix on a 10 mm circle, pitch 5 mm, 4 revolutions: 4 × √((20π)² + 25) mm long", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("curves", ".SLDPRT"), XMm = 40, YMm = 20, ZMm = 10 });
        _curves = block.Path!;
        var coil = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _curves, On = "front", Name = "coil",
            Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = new Point2(-30, 10), RadiusMm = 10 } },
        });
        var helix = await Call<CurveHelixRequest, FeatureResult>(new CurveHelixRequest { Document = _curves, Sketch = coil.Sketch.Name, PitchMm = 5, Revolutions = 4 });
        double expected = 4 * Math.Sqrt(Math.Pow(20 * Math.PI, 2) + 25);
        Assert.Contains(helix.Checks, c => c.EndsWith(FormattableString.Invariant($"= {expected:0.######} mm")));
        Assert.Equal(helix.Change.VolumeBeforeMm3, helix.Change.VolumeAfterMm3);
        _helix = helix.Feature.Name;
        return $"{helix.Feature.Name}: {string.Join("; ", helix.Checks)}";
    });

    [SkippableFact, Step(21)]
    public Task A_circle_swept_along_the_helix_is_a_spring() => _run.CaseAsync(21, "a 1 mm circle swept along the helix: a spring of π × 0.5² × 2π × 10 × 4 mm³", async () =>
    {
        Skip.If(_helix == null, "case 20 made no helix");
        // The helix starts at (-20, 10, 0), as plan 11.C's diagnostic pass measured; its profile goes on the plane through its axis and start,
        // 10 mm from top, where the sketch's x is x and its y is -z.
        var plane = await Call<RefgeomPlaneRequest, FeatureResult>(new RefgeomPlaneRequest { Document = _curves, Mode = PlaneMode.Offset, From = "top", DistanceMm = 10 });
        var wire = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _curves, On = plane.Feature.Name!, Name = "wire",
            Circles = new List<SketchCircle> { new SketchCircle { Id = "w", Center = new Point2(-20, 0), RadiusMm = 0.5 } },
        });
        var spring = await Call<FeatureSweepRequest, FeatureResult>(new FeatureSweepRequest { Document = _curves, Profile = wire.Sketch.Name, Path = _helix, Merge = false });
        // A profile in a plane through the axis, carried along a helix, sweeps its area × the circle its centroid turns on, per turn.
        double expected = Math.PI * 0.25 * 2 * Math.PI * 10 * 4;
        double grew = spring.Change.VolumeAfterMm3 - spring.Change.VolumeBeforeMm3;
        Near(expected, grew, "the spring's volume", 1e-3);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _curves, Features = new List<string> { spring.Feature.Name! } });
        return FormattableString.Invariant($"{spring.Feature.Name} grew the part by {grew:0.######} mm³; π × 0.5² × 2π × 10 × 4 = {expected:0.######}");
    });

    [SkippableFact, Step(22)]
    public Task A_curve_through_five_points_passes_through_each() => _run.CaseAsync(22, "a curve through five points passes through each and ends at the first and last", async () =>
    {
        Skip.If(_curves == null, "case 20 made no part");
        var points = new List<Point3> { Q(0, 0, 30), Q(10, 5, 35), Q(20, 0, 40), Q(30, -5, 35), Q(40, 0, 30) };
        var curve = await Call<CurveThroughPointsRequest, FeatureResult>(new CurveThroughPointsRequest { Document = _curves, Points = points });
        Assert.Contains("all 5 points lie on it, to 1e-6 mm", curve.Checks);
        Assert.Contains("it runs from (0, 0, 30) to (40, 0, 30), to 1e-6 mm", curve.Checks);
        return $"{curve.Feature.Name}: {string.Join("; ", curve.Checks)}";
    });

    [SkippableFact, Step(23)]
    public Task A_sketch_projected_onto_the_top_lies_on_it() => _run.CaseAsync(23, "a line on front projected onto the block's top face lies on it", async () =>
    {
        Skip.If(_curves == null, "case 20 made no part");
        var shadow = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _curves, On = "front", Name = "shadow",
            Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = new Point2(5, 5), End = new Point2(35, 15) } },
        });
        string top = await FindOne(TopologyKind.Face, Q(20, 10, 10));
        var curve = await Call<CurveProjectedRequest, FeatureResult>(new CurveProjectedRequest { Document = _curves, Sketch = shadow.Sketch.Name, OntoFaces = new List<string> { top } });
        Assert.Contains(curve.Checks, c => c.Contains("lie on the faces, to 1e-6 mm"));
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _curves, Features = new List<string> { curve.Feature.Name! } });
        return string.Join("; ", curve.Checks);
    });

    [SkippableFact, Step(24)]
    public Task Two_top_edges_joined_are_60_mm() => _run.CaseAsync(24, "the block's front-top and left-top edges joined into one composite curve of 60 mm", async () =>
    {
        Skip.If(_curves == null, "case 20 made no part");
        string front = await FindOne(TopologyKind.Edge, Q(20, 0, 10)), left = await FindOne(TopologyKind.Edge, Q(0, 10, 10));
        var curve = await Call<CurveCompositeRequest, FeatureResult>(new CurveCompositeRequest { Document = _curves, Entities = new List<string> { front, left } });
        Assert.Contains("it is one chain 60 mm long, as long as its 2 entities together", curve.Checks);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _curves, Features = new List<string> { curve.Feature.Name! } });
        return string.Join("; ", curve.Checks);
    });

    [SkippableFact, Step(26)]
    public Task An_M8_thread_on_its_tap_drill_reads_back() => _run.CaseAsync(26, "an M8 × 1.25 cosmetic thread on a 6.8 mm hole reads back, the volume unchanged", async () =>
    {
        Skip.If(_curves == null, "case 20 made no part");
        var tap = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _curves, On = "front", Name = "tap",
            Circles = new List<SketchCircle> { new SketchCircle { Id = "h", Center = new Point2(10, 10), RadiusMm = 3.4 } },
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = _curves, Sketch = tap.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
        string edge = await FindOne(TopologyKind.Edge, Q(13.4, 10, 10), GeometryType.Circle);
        var thread = await Call<FeatureCosmeticThreadRequest, FeatureResult>(new FeatureCosmeticThreadRequest { Document = _curves, Edge = edge, Size = "M8x1.25", DepthMm = 8 });
        Assert.Contains("it reads back as iso M8x1.25, blind 8 mm", thread.Checks);
        Near(thread.Change.VolumeBeforeMm3, thread.Change.VolumeAfterMm3, "the volume", 1e-9);
        return $"{thread.Feature.Name}: {string.Join("; ", thread.Checks)}";
    });

    [SkippableFact, Step(27)]
    public Task An_M8_thread_on_a_10_mm_hole_is_refused() => _run.CaseAsync(27, "an M8 × 1.25 thread on a 10 mm hole is refused, naming the nearest size; nothing made", async () =>
    {
        Skip.If(_curves == null, "case 20 made no part");
        var bore = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _curves, On = "front", Name = "bore",
            Circles = new List<SketchCircle> { new SketchCircle { Id = "b", Center = new Point2(30, 10), RadiusMm = 5 } },
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = _curves, Sketch = bore.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
        string edge = await FindOne(TopologyKind.Edge, Q(35, 10, 10), GeometryType.Circle);
        int features = await TreeCount();
        var e = await Refused(() => Call<FeatureCosmeticThreadRequest, FeatureResult>(new FeatureCosmeticThreadRequest { Document = _curves, Edge = edge, Size = "M8x1.25", DepthMm = 8 }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("the nearest is M12x1.75", e.Message);
        Assert.Equal(features, await TreeCount());
        return $"refused: {e.Message}";
    });

    [SkippableFact, Step(28)]
    public Task Wrong_curve_requests_change_nothing() => _run.CaseAsync(28, "refusals: a helix on a line, a composite of edges that do not meet, a curve through one point; nothing made", async () =>
    {
        Skip.If(_curves == null, "case 20 made no part");
        // Its own line: case 23's shadow sketch goes with the projected curve that absorbed it.
        var straight = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _curves, On = "front", Name = "straight",
            Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = new Point2(5, 5), End = new Point2(35, 15) } },
        });
        int features = await TreeCount();
        var helix = await Refused(() => Call<CurveHelixRequest, FeatureResult>(new CurveHelixRequest { Document = _curves, Sketch = straight.Sketch.Name, PitchMm = 5, Revolutions = 4 }));
        Assert.Contains("exactly one circle", helix.Message);
        string front = await FindOne(TopologyKind.Edge, Q(20, 0, 10)), back = await FindOne(TopologyKind.Edge, Q(20, 20, 0));
        var apart = await Refused(() => Call<CurveCompositeRequest, FeatureResult>(new CurveCompositeRequest { Document = _curves, Entities = new List<string> { front, back } }));
        var one = await Refused(() => Call<CurveThroughPointsRequest, FeatureResult>(new CurveThroughPointsRequest { Document = _curves, Points = new List<Point3> { Q(0, 0, 50) } }));
        Assert.All(new[] { helix, apart, one }, e => Assert.Equal(ErrorCode.InvalidArgument, e.Code));
        Assert.Equal(features, await TreeCount());
        return $"refused: {helix.Message} | {apart.Message} | {one.Message}";
    });

    /// <summary>The part for the surface cases (29 on): a 40 × 20 × 10 block; every surface is drawn clear of it, at x 60 and beyond.</summary>
    static string? _surfaces;

    /// <summary>SurfaceFacts.AreaTolerance (Task 10 keeps the two the same).</summary>
    const double AreaTolerance = 1e-6;

    Task<SketchCreateResult> SketchOn(string on, string name, SketchGeometry g) => Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
    {
        Document = _surfaces, On = on, Name = name, Lines = g.Lines, CenterLines = g.CenterLines, Arcs = g.Arcs, Rectangles = g.Rectangles,
    });

    static SketchGeometry OneLine(double x0, double y0, double x1, double y1) =>
        new SketchGeometry { Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = new Point2(x0, y0), End = new Point2(x1, y1) } } };

    /// <summary>The surface made exactly one surface body and left the solid alone; the part's surface area after it (its own: each case deletes its surface again).</summary>
    static double OneSurface(FeatureResult made)
    {
        Assert.Equal(1, made.Change.SurfaceBodiesAfter - made.Change.SurfaceBodiesBefore);
        Assert.Equal(made.Change.BodiesBefore, made.Change.BodiesAfter);
        Near(made.Change.VolumeBeforeMm3, made.Change.VolumeAfterMm3, "the solid's volume", 1e-9);
        return made.Change.SurfaceAreaAfterMm2;
    }

    /// <summary>Deletes a surface (and the sketches it absorbed) and checks no surface body is left.</summary>
    async Task Drop(params string[] features)
    {
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _surfaces, Features = features.ToList() });
        var left = await Call<BodyListRequest, BodyListResult>(new BodyListRequest { Document = _surfaces, Kind = BodyKind.Surface });
        Assert.Empty(left.Bodies);
    }

    /// <summary>The surfaces part's features once case 29 made its block: what Tidy leaves.</summary>
    static HashSet<string>? _baseline;

    /// <summary>
    /// Deletes every top-level feature an earlier surface case left (one that failed before it cleaned up), newest
    /// first, so one case's failure cannot fail the next (plan 11.E's live run 20261202-134125-465).
    /// </summary>
    async Task Tidy()
    {
        if (_surfaces == null || _baseline == null) return;
        for (int i = 0; i < 100; i++)
        {
            var left = (await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = _surfaces })).Features
                .LastOrDefault(f => f.Parent == null && !_baseline.Contains(f.Name) && !f.Type.EndsWith("BodyFolder", StringComparison.Ordinal));
            if (left == null) return;
            _run.Say($"tidy: deleting {left.Name}, left by an earlier case");
            await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _surfaces, Features = new List<string> { left.Name }, Children = DeleteChildren.Delete });
        }
    }

    async Task<int> SurfaceFeatures() => (await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = _surfaces })).Features.Count;

    [SkippableFact, Step(29)]
    public Task An_open_line_extruded_is_its_length_times_the_depth() => _run.CaseAsync(29, "an open 30 mm line extruded 20 mm: a surface of 600 mm² bounded by the line", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("surfaces", ".SLDPRT"), XMm = 40, YMm = 20, ZMm = 10 });
        _surfaces = block.Path!;
        _baseline = new HashSet<string>((await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = _surfaces })).Features.Select(f => f.Name), StringComparer.Ordinal);
        var fence = await SketchOn("front", "fence", OneLine(60, 0, 90, 0));
        var made = await Call<SurfaceExtrudeRequest, FeatureResult>(new SurfaceExtrudeRequest { Document = _surfaces, Sketch = fence.Sketch.Name, DepthMm = 20 });
        Near(600, OneSurface(made), "the surface's area", AreaTolerance);
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", made.Checks);
        await Drop(made.Feature.Name!);
        return $"{made.Feature.Name}: {string.Join("; ", made.Checks)}";
    });

    [SkippableFact, Step(30)]
    public Task A_half_circle_extruded_is_200_pi() => _run.CaseAsync(30, "a half circle of radius 10 mm extruded 20 mm: 200π mm²", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var arch = await SketchOn("front", "arch", new SketchGeometry
        {
            Arcs = new List<SketchArc> { new SketchArc { Id = "a", Center = new Point2(130, 40), Start = new Point2(140, 40), End = new Point2(120, 40) } },
        });
        var made = await Call<SurfaceExtrudeRequest, FeatureResult>(new SurfaceExtrudeRequest { Document = _surfaces, Sketch = arch.Sketch.Name, DepthMm = 20 });
        Near(200 * Math.PI, OneSurface(made), "the surface's area", AreaTolerance);
        await Drop(made.Feature.Name!);
        return string.Join("; ", made.Checks);
    });

    [SkippableFact, Step(32)]
    public Task A_line_revolved_is_Pappus_area() => _run.CaseAsync(32, "a 10 mm line 20 mm from the axis revolved 360°: 400π mm²; a quarter turn: 100π mm², bounded by the line", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        SketchGeometry Wall() => new SketchGeometry
        {
            Lines = new List<SketchLine> { new SketchLine { Id = "l", Start = new Point2(220, 0), End = new Point2(220, 10) } },
            CenterLines = new List<SketchCenterLine> { new SketchCenterLine { Id = "axis", Start = new Point2(200, 0), End = new Point2(200, 40) } },
        };
        var whole = await SketchOn("front", "wall", Wall());
        var full = await Call<SurfaceRevolveRequest, FeatureResult>(new SurfaceRevolveRequest
        {
            Document = _surfaces, Sketch = whole.Sketch.Name, Axis = whole.Ids.Single(i => i.Id == "axis").References[0],
        });
        Near(400 * Math.PI, OneSurface(full), "the full turn's area", AreaTolerance);
        await Drop(full.Feature.Name!);
        var part = await SketchOn("front", "wall_quarter", Wall());
        var quarter = await Call<SurfaceRevolveRequest, FeatureResult>(new SurfaceRevolveRequest
        {
            Document = _surfaces, Sketch = part.Sketch.Name, Axis = part.Ids.Single(i => i.Id == "axis").References[0], AngleDeg = 90,
        });
        Near(100 * Math.PI, OneSurface(quarter), "the quarter turn's area", AreaTolerance);
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", quarter.Checks);
        await Drop(quarter.Feature.Name!);
        return $"{string.Join("; ", full.Checks)} | {string.Join("; ", quarter.Checks)}";
    });

    [SkippableFact, Step(33)]
    public Task A_line_swept_along_its_normal_is_its_length_times_the_path() => _run.CaseAsync(33, "a 10 mm line swept 50 mm along its normal: 500 mm², bounded by the line", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var rung = await SketchOn("front", "rung", OneLine(100, 0, 110, 0));
        // On top, the sketch's y runs along -z: (100, -50) is (100, 0, 50) in the part.
        var rail = await SketchOn("top", "rail", OneLine(100, 0, 100, -50));
        var made = await Call<SurfaceSweepRequest, FeatureResult>(new SurfaceSweepRequest { Document = _surfaces, Profile = rung.Sketch.Name, Path = rail.Sketch.Name });
        Near(500, OneSurface(made), "the surface's area", AreaTolerance);
        Assert.Contains("the profile lies on its open edges, to 1e-6 mm", made.Checks);
        await Drop(made.Feature.Name!);
        return string.Join("; ", made.Checks);
    });

    [SkippableFact, Step(34)]
    public Task A_loft_between_two_lines_is_bounded_by_both() => _run.CaseAsync(34, "a loft between two 30 mm lines 30 mm apart: bounded by both", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var plane = await Call<RefgeomPlaneRequest, FeatureResult>(new RefgeomPlaneRequest { Document = _surfaces, Mode = PlaneMode.Offset, From = "front", DistanceMm = 30 });
        var low = await SketchOn("front", "low", OneLine(120, 0, 150, 0));
        var high = await SketchOn(plane.Feature.Name!, "high", OneLine(120, 10, 150, 10));
        var made = await Call<SurfaceLoftRequest, FeatureResult>(new SurfaceLoftRequest { Document = _surfaces, Profiles = new List<string> { low.Sketch.Name, high.Sketch.Name } });
        double area = OneSurface(made);
        Assert.Contains("the first and last profiles lie on its open edges, to 1e-6 mm", made.Checks);
        await Drop(made.Feature.Name!);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _surfaces, Features = new List<string> { plane.Feature.Name! } });
        // Two parallel 30 mm lines 10 mm apart sideways and 30 mm apart in depth loft to a parallelogram of 30 × √1000 mm²; reported, not checked.
        return FormattableString.Invariant($"{area:0.######} mm² (30 × √1000 = {30 * Math.Sqrt(1000):0.######}); {string.Join("; ", made.Checks)}");
    });

    [SkippableFact, Step(35)]
    public Task Planar_surfaces_fill_their_loops() => _run.CaseAsync(35, "a 40 × 40 sketch made a planar surface: 1600 mm²; the block's four top edges: 800 mm²", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var pad = await SketchOn("front", "pad", new SketchGeometry
        {
            Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = new Point2(60, 60), Corner2 = new Point2(100, 100) } },
        });
        var square = await Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Sketch = pad.Sketch.Name });
        Near(1600, OneSurface(square), "the square's area", AreaTolerance);
        Assert.Contains("every face it made is a plane", square.Checks);
        await Drop(square.Feature.Name!);
        var edges = new List<string>();
        foreach (var near in new[] { Q(20, 0, 10), Q(40, 10, 10), Q(20, 20, 10), Q(0, 10, 10) })
        {
            var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = _surfaces, Kind = TopologyKind.Edge, Near = near, MaxDistanceMm = 0.01, Limit = 1 });
            edges.Add(found.Entities.Single().Reference!);
        }
        var lid = await Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Edges = edges });
        Near(800, OneSurface(lid), "the lid's area", AreaTolerance);
        Assert.Contains("its boundary lies on its open edges, to 1e-6 mm", lid.Checks);
        await Drop(lid.Feature.Name!);
        return $"{string.Join("; ", square.Checks)} | {string.Join("; ", lid.Checks)}";
    });

    [SkippableFact, Step(36)]
    public Task Wrong_surface_requests_change_nothing() => _run.CaseAsync(36, "refusals: a through_all surface extrude, a reversed mid_plane one, a planar surface in an open sketch; nothing made", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var open = await SketchOn("front", "open", OneLine(60, 120, 90, 120));
        int features = await SurfaceFeatures();
        var through = await Refused(() => Call<SurfaceExtrudeRequest, FeatureResult>(new SurfaceExtrudeRequest { Document = _surfaces, Sketch = open.Sketch.Name, End = ExtrudeEnd.ThroughAll }));
        var reversed = await Refused(() => Call<SurfaceExtrudeRequest, FeatureResult>(new SurfaceExtrudeRequest { Document = _surfaces, Sketch = open.Sketch.Name, End = ExtrudeEnd.MidPlane, DepthMm = 10, Reverse = true }));
        var flat = await Refused(() => Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Sketch = open.Sketch.Name }));
        Assert.All(new[] { through, reversed, flat }, e => Assert.Equal(ErrorCode.InvalidArgument, e.Code));
        Assert.Equal(features, await SurfaceFeatures());
        return $"refused: {through.Message} | {reversed.Message} | {flat.Message}";
    });

    /// <summary>A face or edge of the surfaces part at a point, by model.find.</summary>
    async Task<string> FindOn(TopologyKind kind, Point3 near)
    {
        var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = _surfaces, Kind = kind, Near = near, MaxDistanceMm = 0.01, Limit = 1 });
        return found.Entities.Single().Reference!;
    }

    async Task<List<string>> EdgesAt(params Point3[] near)
    {
        var edges = new List<string>();
        foreach (var p in near) edges.Add(await FindOn(TopologyKind.Edge, p));
        return edges;
    }

    static SketchGeometry Box(double x0, double y0, double x1, double y1) => new SketchGeometry
    {
        Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "r", Corner1 = new Point2(x0, y0), Corner2 = new Point2(x1, y1) } },
    };

    async Task<List<BodyInfo>> SurfaceBodies() => (await Call<BodyListRequest, BodyListResult>(new BodyListRequest { Document = _surfaces, Kind = BodyKind.Surface })).Bodies;

    /// <summary>The 20 mm cube's walls, floor and lid (cases 38 and 39): their features, lid first.</summary>
    static List<string>? _cube;

    [SkippableFact, Step(37)]
    public Task Faces_offset_keep_their_area_and_distance() => _run.CaseAsync(37, "the block's top face offset 5 mm: 800 mm², its boundary 5 mm off; the top and a side copied: 1200 mm²", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        string top = await FindOn(TopologyKind.Face, Q(20, 10, 10));
        var up = await Call<SurfaceOffsetRequest, FeatureResult>(new SurfaceOffsetRequest { Document = _surfaces, Faces = new List<string> { top }, DistanceMm = 5 });
        Near(800, OneSurface(up), "the offset's area", AreaTolerance);
        Assert.Contains("its boundary lies 5 mm from the faces it offset, to 1e-6 mm", up.Checks);
        await Drop(up.Feature.Name!);
        string side = await FindOn(TopologyKind.Face, Q(20, 0, 5));
        var copy = await Call<SurfaceOffsetRequest, FeatureResult>(new SurfaceOffsetRequest { Document = _surfaces, Faces = new List<string> { top, side }, DistanceMm = 0 });
        Near(1200, OneSurface(copy), "the copy's area", AreaTolerance);
        Assert.Contains("its boundary lies 0 mm from the faces it offset, to 1e-6 mm", copy.Checks);
        await Drop(copy.Feature.Name!);
        return $"{string.Join("; ", up.Checks)} | {string.Join("; ", copy.Checks)}";
    });

    [SkippableFact, Step(38)]
    public Task Walls_and_floor_knit_into_one() => _run.CaseAsync(38, "a 20 mm cube's walls and floor knitted: one surface body of 2000 mm²", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var walls = await Call<SurfaceExtrudeRequest, FeatureResult>(new SurfaceExtrudeRequest
        {
            Document = _surfaces, Sketch = (await SketchOn("front", "cube_walls", Box(200, 0, 220, 20))).Sketch.Name, DepthMm = 20,
        });
        var floor = await Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Sketch = (await SketchOn("front", "cube_floor", Box(200, 0, 220, 20))).Sketch.Name });
        var lid = await Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Edges = await EdgesAt(Q(210, 0, 20), Q(220, 10, 20), Q(210, 20, 20), Q(200, 10, 20)) });
        _cube = new List<string> { lid.Feature.Name!, floor.Feature.Name!, walls.Feature.Name! };
        // 11.D's live run: each surface's body is named after its feature.
        var knit = await Call<SurfaceKnitRequest, FeatureResult>(new SurfaceKnitRequest { Document = _surfaces, Bodies = new List<string> { walls.Feature.Name!, floor.Feature.Name! } });
        Assert.Equal((3, 2), (knit.Change.SurfaceBodiesBefore, knit.Change.SurfaceBodiesAfter));
        Assert.Contains(knit.Checks, c => c.StartsWith("its area is 2000 mm²"));
        Assert.Equal(knit.Change.BodiesBefore, knit.Change.BodiesAfter);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _surfaces, Features = new List<string> { knit.Feature.Name! } });
        Assert.Equal(3, (await SurfaceBodies()).Count);
        return string.Join("; ", knit.Checks);
    });

    [SkippableFact, Step(39)]
    public Task A_closed_cube_knits_into_a_solid() => _run.CaseAsync(39, "the cube's walls, floor and lid knitted with form_solid: a solid of 8000 mm³", async () =>
    {
        Skip.If(_cube == null, "case 38 made no cube");
        var bodies = (await SurfaceBodies()).Select(b => b.Name).ToList();
        var knit = await Call<SurfaceKnitRequest, FeatureResult>(new SurfaceKnitRequest { Document = _surfaces, Bodies = bodies, FormSolid = true });
        Assert.Equal((knit.Change.BodiesBefore + 1, 0), (knit.Change.BodiesAfter, knit.Change.SurfaceBodiesAfter));
        Near(8000, knit.Change.VolumeAfterMm3 - knit.Change.VolumeBeforeMm3, "the solid's volume");
        Assert.Contains(knit.Checks, c => c.StartsWith("its area is 2400 mm²"));
        await Drop(new[] { knit.Feature.Name! }.Concat(_cube!).ToArray());
        return string.Join("; ", knit.Checks);
    });

    [SkippableFact, Step(41)]
    public Task A_fill_closes_a_tube() => _run.CaseAsync(41, "a 40 × 20 tube's top filled: a surface bounded by its 120 mm; merged, the tube's open edges fall from 240 to 120 mm", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var tube = await Call<SurfaceExtrudeRequest, FeatureResult>(new SurfaceExtrudeRequest
        {
            Document = _surfaces, Sketch = (await SketchOn("front", "tube", Box(140, 60, 180, 80))).Sketch.Name, DepthMm = 10,
        });
        var top = await EdgesAt(Q(160, 60, 10), Q(180, 70, 10), Q(160, 80, 10), Q(140, 70, 10));
        var patch = await Call<SurfaceFillRequest, FeatureResult>(new SurfaceFillRequest { Document = _surfaces, Edges = top });
        Assert.Equal(1, patch.Change.SurfaceBodiesAfter - patch.Change.SurfaceBodiesBefore);
        Assert.Contains("its open edges are the boundary's 120 mm, no more", patch.Checks);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _surfaces, Features = new List<string> { patch.Feature.Name! } });
        var merged = await Call<SurfaceFillRequest, FeatureResult>(new SurfaceFillRequest { Document = _surfaces, Edges = top, Merge = true });
        Assert.Contains("merged, it closed the boundary off: the surfaces' open edges went from 240 to 120 mm", merged.Checks);
        await Drop(merged.Feature.Name!, tube.Feature.Name!);
        return $"{string.Join("; ", patch.Checks)} | {string.Join("; ", merged.Checks)}";
    });

    [SkippableFact, Step(42)]
    public Task A_planar_surface_thickens_to_its_area_times_the_thickness() => _run.CaseAsync(42, "a 40 × 40 planar surface thickened 2 mm: a solid of 3200 mm³", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var pad = await Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Sketch = (await SketchOn("front", "thick_pad", Box(60, 60, 100, 100))).Sketch.Name });
        string body = (await SurfaceBodies()).Single().Name;
        var thick = await Call<SurfaceThickenRequest, FeatureResult>(new SurfaceThickenRequest { Document = _surfaces, Body = body, ThicknessMm = 2 });
        Near(3200, thick.Change.VolumeAfterMm3 - thick.Change.VolumeBeforeMm3, "the thickened volume", AreaTolerance);
        Assert.Equal(thick.Change.BodiesBefore + 1, thick.Change.BodiesAfter);
        await Drop(thick.Feature.Name!, pad.Feature.Name!);
        var solids = await Call<BodyListRequest, BodyListResult>(new BodyListRequest { Document = _surfaces, Kind = BodyKind.Solid });
        Assert.Single(solids.Bodies);
        return string.Join("; ", thick.Checks);
    });

    [SkippableFact, Step(43)]
    public Task Wrong_surface_edits_change_nothing() => _run.CaseAsync(43, "refusals: a knit of one body, a thicken of the block, a negative offset; nothing made", async () =>
    {
        Skip.If(_surfaces == null, "case 29 made no part");
        await Tidy();
        var pad = await Call<SurfacePlanarRequest, FeatureResult>(new SurfacePlanarRequest { Document = _surfaces, Sketch = (await SketchOn("front", "refused_pad", Box(60, 200, 100, 240))).Sketch.Name });
        string body = (await SurfaceBodies()).Single().Name;
        string block = (await Call<BodyListRequest, BodyListResult>(new BodyListRequest { Document = _surfaces, Kind = BodyKind.Solid })).Bodies.Single().Name;
        string top = await FindOn(TopologyKind.Face, Q(20, 10, 10));
        int features = await SurfaceFeatures();
        var one = await Refused(() => Call<SurfaceKnitRequest, FeatureResult>(new SurfaceKnitRequest { Document = _surfaces, Bodies = new List<string> { body } }));
        var solid = await Refused(() => Call<SurfaceThickenRequest, FeatureResult>(new SurfaceThickenRequest { Document = _surfaces, Body = block, ThicknessMm = 2 }));
        var negative = await Refused(() => Call<SurfaceOffsetRequest, FeatureResult>(new SurfaceOffsetRequest { Document = _surfaces, Faces = new List<string> { top }, DistanceMm = -1 }));
        Assert.All(new[] { one, solid, negative }, e => Assert.Equal(ErrorCode.InvalidArgument, e.Code));
        Assert.Equal(features, await SurfaceFeatures());
        await Drop(pad.Feature.Name!);
        return $"refused: {one.Message} | {solid.Message} | {negative.Message}";
    });

    /// <summary>The part for the weldment cases (44 on): empty, then a 400 × 300 frame of ISO square tube 40 x 40 x 4 in a 3D sketch at z 0, mitred.</summary>
    static string? _weld;

    /// <summary>The frame's segments (bottom, right, top, left) and its member feature, made by case 45.</summary>
    static List<string>? _frame;
    static string? _frameMember;

    /// <summary>ISO square tube 40 x 40 x 4's area, mm², as SOLIDWORKS' weldment_profiles_data.json gives it.</summary>
    const double TubeMm2 = 534.796;

    static WeldmentStructuralMemberRequest Tube(IEnumerable<string> segments, CornerTreatment? corner = null) => new WeldmentStructuralMemberRequest
    {
        Document = _weld, Standard = "iso", Type = "square tube", Size = "40 x 40 x 4", Corner = corner,
        Groups = new List<StructuralMemberGroup> { new StructuralMemberGroup { Segments = segments.ToList() } },
    };

    async Task<string> WeldFace(double x, double y, double z)
    {
        var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = _weld, Kind = TopologyKind.Face, Near = new Point3(x, y, z), MaxDistanceMm = 0.01, Limit = 1 });
        return found.Entities.Single().Reference!;
    }

    async Task<int> WeldFeatures() => (await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = _weld })).Features.Count;

    async Task WeldDrop(params string[] features) =>
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _weld, Features = features.ToList() });

    [SkippableFact, Step(44)]
    public Task The_profile_library_holds_iso_square_tube() => _run.CaseAsync(44, "weldment.profiles: ISO square tube 40 x 40 x 4 is 534.796 mm²; the folders read, missing and fallen back to", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var all = await Call<WeldmentProfilesRequest, WeldmentProfilesResult>(new WeldmentProfilesRequest());
        Assert.Contains("iso", all.Standards, StringComparer.OrdinalIgnoreCase);
        var tube = await Call<WeldmentProfilesRequest, WeldmentProfilesResult>(new WeldmentProfilesRequest { Standard = "iso", Type = "square tube" });
        var size = tube.Types.Single().Sizes!.Single(s => s.Size == "40 x 40 x 4");
        Near(TubeMm2, size.AreaMm2!.Value, "40 x 40 x 4's area", 1e-9);
        Near(40, size.WidthMm!.Value, "its width", 1e-9);
        return $"folders {string.Join("; ", all.Folders)}; missing {(all.Missing.Count == 0 ? "none" : string.Join("; ", all.Missing))}; fallback {all.Fallback ?? "none"}; {all.Standards.Count} standards, {all.Types.Count} types; 40 x 40 x 4 is {size.AreaMm2} mm²";
    });

    [SkippableFact, Step(45)]
    public Task A_mitred_frame_is_its_area_times_its_lengths() => _run.CaseAsync(45, "a 400 × 300 3D-sketch frame of ISO square tube 40 x 40 x 4, mitred: four members of 534.796 mm² × their lengths, two cut-list items of two", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string path = New("weldment", ".SLDPRT");
        _weld = (await Call<DiagScratchPartRequest, DocumentInfo>(new DiagScratchPartRequest { Path = path })).Path!;
        var frame = await Call<SketchCreate3dRequest, SketchCreateResult>(new SketchCreate3dRequest
        {
            Document = _weld, Name = "frame",
            Lines = new List<Sketch3dLine>
            {
                new Sketch3dLine { Id = "a", Start = Q(0, 0, 0), End = Q(400, 0, 0) },
                new Sketch3dLine { Id = "b", Start = Q(400, 0, 0), End = Q(400, 300, 0) },
                new Sketch3dLine { Id = "c", Start = Q(400, 300, 0), End = Q(0, 300, 0) },
                new Sketch3dLine { Id = "d", Start = Q(0, 300, 0), End = Q(0, 0, 0) },
            },
        });
        _frame = new[] { "a", "b", "c", "d" }.Select(id => frame.Ids.Single(i => i.Id == id).References.Single()).ToList();
        var made = await Call<WeldmentStructuralMemberRequest, WeldmentResult>(Tube(_frame, CornerTreatment.EndMiter));
        _frameMember = made.Feature.Name;
        Assert.Equal(4, made.Bodies.Count);
        var lengths = new[] { 400.0, 300, 400, 300 };
        for (int i = 0; i < 4; i++) Near(TubeMm2 * lengths[i], made.Bodies[i].VolumeMm3, $"{made.Bodies[i].Name}'s volume", 1e-4);
        Assert.Equal(_frame, made.Bodies.Select(b => b.Segment));
        var items = made.Bodies.GroupBy(b => b.CutListItem).ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, g => Assert.Equal(2, g.Count()));
        Assert.Equal(4, made.Change.BodiesAfter);
        return $"{made.Feature.Name}: {string.Join("; ", made.Checks)}";
    });

    [SkippableFact, Step(46)]
    public Task End_caps_close_a_straight_member() => _run.CaseAsync(46, "a 100 mm member along a line on front, both ends capped 5 mm: each cap its end's outline, corners squared, × 5 mm = 8000 mm³", async () =>
    {
        Skip.If(_weld == null, "case 45 made no part");
        var line = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = _weld, On = "front", Name = "straight",
            Lines = new List<SketchLine> { new SketchLine { Id = "s", Start = new Point2(500, 0), End = new Point2(600, 0) } },
        });
        var member = await Call<WeldmentStructuralMemberRequest, WeldmentResult>(Tube(new[] { line.Ids.Single().References.Single() }));
        Near(TubeMm2 * 100, member.Bodies.Single().VolumeMm3, "the member's volume", 1e-4);
        var caps = await Call<WeldmentEndCapRequest, WeldmentResult>(new WeldmentEndCapRequest
        {
            Document = _weld, Faces = new List<string> { await WeldFace(500, 0, 18), await WeldFace(600, 0, 18) }, ThicknessMm = 5,
        });
        Assert.Equal(2, caps.Bodies.Count);
        await WeldDrop(caps.Feature.Name!);
        // SOLIDWORKS 2027 caps the tube's end with its rounded outer corners made square: 40 × 40 × 5 (Task 13, run 20261202-150754-372).
        foreach (var b in caps.Bodies) Near(8000, b.VolumeMm3, $"{b.Name}'s volume");
        Assert.Equal(2, caps.Checks.Count(c => c.Contains("its face's outline") && c.EndsWith("to 1e-6 relative")));
        return $"{member.Feature.Name}: {member.Checks.First()} | {caps.Feature.Name}: {string.Join("; ", caps.Checks)}";
    });

    [SkippableFact, Step(47)]
    public Task A_member_trimmed_to_a_plane_ends_on_it() => _run.CaseAsync(47, "the 100 mm member trimmed to a plane at x 580: 534.796 mm² × 80 mm, its end on the plane", async () =>
    {
        Skip.If(_weld == null, "case 45 made no part");
        var member = (await Call<BodyListRequest, BodyListResult>(new BodyListRequest { Document = _weld, Kind = BodyKind.Solid })).Bodies
            .Single(b => b.Box != null && b.Box.Min.X > 450 && b.Name.StartsWith("Square tube", StringComparison.Ordinal));
        var plane = await Call<RefgeomPlaneRequest, FeatureResult>(new RefgeomPlaneRequest { Document = _weld, Mode = PlaneMode.Offset, From = "right", DistanceMm = 580 });
        var trim = await Call<WeldmentTrimExtendRequest, WeldmentResult>(new WeldmentTrimExtendRequest
        {
            Document = _weld, Members = new List<string> { member.Reference! }, Boundary = new List<string> { plane.Feature.Name! },
        });
        Near(TubeMm2 * 80, trim.Bodies.Single().VolumeMm3, "the trimmed member's volume", 1e-4);
        Assert.Contains(trim.Checks, c => c.Contains($"lies on {plane.Feature.Name}"));
        await WeldDrop(trim.Feature.Name!, plane.Feature.Name!);
        var straight = (await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = _weld })).Features.Last(f => f.Type == "WeldMemberFeat");
        await WeldDrop(straight.Name);
        return $"{trim.Feature.Name}: {string.Join("; ", trim.Checks)}";
    });

    [SkippableFact, Step(48)]
    public Task A_gusset_in_the_frames_corner() => _run.CaseAsync(48, "a gusset in the frame's corner at the origin, legs 50 mm, 5 mm thick: 6250 mm³; legs 40 and 20 mm at the edge's start: 2000 mm³", async () =>
    {
        Skip.If(_frame == null, "case 45 made no frame");
        var faces = new List<string> { await WeldFace(200, 20, 0), await WeldFace(20, 150, 0) };
        var plain = await Call<WeldmentGussetRequest, WeldmentResult>(new WeldmentGussetRequest
        {
            Document = _weld, Faces = faces, ThicknessMm = 5, Profile = new GussetProfile { D1Mm = 50, D2Mm = 50 },
        });
        Near(6250, plain.Bodies.Single().VolumeMm3, "the gusset's volume");
        await WeldDrop(plain.Feature.Name!);
        var start = await Call<WeldmentGussetRequest, WeldmentResult>(new WeldmentGussetRequest
        {
            Document = _weld, Faces = faces, ThicknessMm = 5, Profile = new GussetProfile { D1Mm = 40, D2Mm = 20 }, Location = GussetLocation.Start,
        });
        Near(2000, start.Bodies.Single().VolumeMm3, "the second gusset's volume");
        await WeldDrop(start.Feature.Name!);
        return $"{string.Join("; ", plain.Checks)} | {string.Join("; ", start.Checks)}";
    });

    [SkippableFact, Step(49)]
    public Task The_cut_list_is_read_and_an_items_property_written() => _run.CaseAsync(49, "the frame's cut list: two items of two; PartNo written on the first reads back, lists, and is deleted", async () =>
    {
        Skip.If(_frame == null, "case 45 made no frame");
        var cut = await Call<WeldmentCutListRequest, WeldmentCutListResult>(new WeldmentCutListRequest { Document = _weld });
        Assert.Equal(new[] { 2, 2 }, cut.Items.Select(i => i.Quantity));
        var first = cut.Items[0];
        var set = await Call<PropertySetRequest, PropertyChangeResult>(new PropertySetRequest
        {
            Document = _weld, CutListItem = first.Reference, Properties = new List<CustomPropertyValue> { new CustomPropertyValue { Name = "PartNo", Value = "FR-001" } },
        });
        Assert.Equal(first.Name, set.Scope.CutListItem);
        Assert.Equal("FR-001", set.Scope.Properties.Single(p => p.Name == "PartNo").Resolved);
        var list = await Call<PropertyListRequest, PropertyListResult>(new PropertyListRequest { Document = _weld, CutListItem = first.Name });
        Assert.Contains(list.Scopes.Single().Properties, p => p.Name == "PartNo" && p.Value == "FR-001");
        var file = await Call<PropertyListRequest, PropertyListResult>(new PropertyListRequest { Document = _weld });
        Assert.DoesNotContain(file.Scopes.Single().Properties, p => p.Name == "PartNo");
        await Call<PropertyDeleteRequest, PropertyChangeResult>(new PropertyDeleteRequest { Document = _weld, CutListItem = first.Name, Names = new List<string> { "PartNo" } });
        string props = string.Join(", ", first.Properties.Select(p => $"{p.Name} = {p.Resolved}"));
        return $"{string.Join("; ", cut.Items.Select(i => $"{i.Name} ×{i.Quantity}"))}; {first.Name}: {props}";
    });

    [SkippableFact, Step(50)]
    public Task Wrong_weldment_requests_change_nothing() => _run.CaseAsync(50, "refusals: a size the library lacks (naming the nearest), a cap of no thickness, a cut-list item on a part without a cut list; nothing made", async () =>
    {
        Skip.If(_frame == null, "case 45 made no frame");
        int features = await WeldFeatures();
        var request = Tube(_frame);
        request.Size = "40 x 40 x 5";
        var size = await Refused(() => Call<WeldmentStructuralMemberRequest, WeldmentResult>(request));
        Assert.Contains("40 x 40 x 4", size.Message);
        string face = await WeldFace(200, 20, 0);
        var thin = await Refused(() => Call<WeldmentEndCapRequest, WeldmentResult>(new WeldmentEndCapRequest { Document = _weld, Faces = new List<string> { face }, ThicknessMm = 0 }));
        Skip.If(_cubes == null, "case 2 made no cubes");
        var none = await Refused(() => Call<PropertySetRequest, PropertyChangeResult>(new PropertySetRequest
        {
            Document = _cubes, CutListItem = "Cut-List-Item1", Properties = new List<CustomPropertyValue> { new CustomPropertyValue { Name = "PartNo", Value = "X" } },
        }));
        Assert.All(new[] { size, thin, none }, e => Assert.Equal(ErrorCode.InvalidArgument, e.Code));
        Assert.Equal(features, await WeldFeatures());
        return $"refused: {size.Message} | {thin.Message} | {none.Message}";
    });

    [SkippableFact, Step(100)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(100, "the suite's documents closed", async () =>
    {
        // A weldment part keeps its profile's library feature (…\weldment profiles\iso\square tube.sldlfp) open in
        // SOLIDWORKS, unseen, until the part closes (11.F's live run 20261202-152811-746): close the part first.
        int closed = 0;
        if (_weld != null && (await _run.AddinStateAsync()).Documents.Any(o => o.Path == _weld))
        {
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = _weld, Discard = true, UsersDocument = true });
            closed++;
        }
        var state = await _run.RequireOnlyOwnDocumentsAsync();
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
