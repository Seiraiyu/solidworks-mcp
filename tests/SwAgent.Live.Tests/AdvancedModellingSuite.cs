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
/// The advanced-modelling live suite (design 1135, Testing; plan 11.A covers bodies, cases 1 to 12, and the closing case
/// 100; plans 11.B to 11.F add their cases between them). Every case drives seiraiyu2's SOLIDWORKS through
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
        await Undo(cut.Feature.Name!);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _cubes, Features = new List<string> { hole.Sketch.Name } });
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

    [SkippableFact, Step(8)]
    public Task A_plane_at_half_height_splits_both_cubes() => _run.CaseAsync(8, "body.split by a plane 10 mm from front: four bodies of 4000 mm³", async () =>
    {
        Skip.If(_cubes == null, "case 2 made no part");
        var plane = await Call<RefgeomPlaneRequest, FeatureResult>(new RefgeomPlaneRequest { Document = _cubes, Mode = PlaneMode.Offset, From = "front", DistanceMm = 10 });
        var r = await Call<BodySplitRequest, BodyChangeResult>(new BodySplitRequest { Document = _cubes, Tools = new List<string> { plane.Feature.Reference ?? plane.Feature.Name! } });
        Assert.Equal(4, r.Bodies.Count);
        Assert.All(r.Bodies, b => Near(4000, b.VolumeMm3!.Value, b.Name));
        await Undo(r.Feature.Name!);
        await Call<FeatureDeleteRequest, FeatureDeleteResult>(new FeatureDeleteRequest { Document = _cubes, Features = new List<string> { plane.Feature.Name! } });
        return $"{r.Feature.Name}: {string.Join(", ", r.Bodies.Select(b => b.Name))}; {string.Join("; ", r.Checks)}";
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

    [SkippableFact, Step(100)]
    public Task Everything_the_suite_made_is_closed() => _run.CaseAsync(100, "the suite's documents closed", async () =>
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
