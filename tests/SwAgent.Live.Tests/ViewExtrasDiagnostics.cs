using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

public sealed class ViewExtrasDiagnosticsRun : LiveRun
{
    public ViewExtrasDiagnosticsRun()
        : base("view-extras-diagnostics")
    {
    }
}

/// <summary>
/// Plan 12.E's diagnostic pass (Task 7). It builds ViewExtrasModels, then asks diag.view_extras one recipe at a time.
/// For an auxiliary view it asks which selection makes one, which way it faces, and whether its label, flip and
/// alignment read back. For a break it asks which frame the positions are in, which lines shorten which axis, the gap's
/// unit and each style. For a crop it asks which call crops, and which of three ways takes a crop off. A recipe the
/// add-in lists as crashed is never asked. A case fails only when a call fails. Its report is the evidence Task 8 pins
/// from. Run by hand, after asking; skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class ViewExtrasDiagnostics : IClassFixture<ViewExtrasDiagnosticsRun>
{
    static ViewExtrasModels? _m;
    static int? _auxiliary;
    static int? _frame;
    static int? _crop;
    static int? _uncrop;
    readonly LiveRun _run;

    public ViewExtrasDiagnostics(ViewExtrasDiagnosticsRun run)
    {
        _run = run;
    }

    ViewExtrasModels M => _m ??= new ViewExtrasModels(_run);

    static readonly string[] Frames = { "sheet", "sketch", "model" };

    Task<DiagViewExtrasResult> Ask(DiagViewExtrasRequest request)
    {
        request.Document = M.Drawing;
        return _run.Supervisor.CallAsync<DiagViewExtrasRequest, DiagViewExtrasResult>(request, TimeSpan.FromSeconds(120));
    }

    static string Said(DiagViewExtrasResult r) =>
        $"{r.Recipe}: made {r.Made}; view {r.View} type {r.Type} parent {r.Parent}; facing {r.Facing}; position {r.Position}; transform {r.Transform}; "
        + $"extents {r.ExtentsBefore} -> {r.ExtentsAfter}; broken {r.Broken}; cropped {r.Cropped}; crop answer {r.CropAnswer}; gap {r.GapRaw}; "
        + $"label {r.Label ?? "none"}; flipped {r.Flipped}; alignment {r.Alignment}; "
        + "lines [" + string.Join("; ", r.BreakLines.Select(l => $"orientation {l.Orientation} style {l.Style} raw {l.Raw1}..{l.Raw2} = {l.AsModelMm}")) + "]; "
        + $"views {r.ViewsBefore} -> {r.ViewsAfter}; notes [{string.Join("; ", r.Notes)}]; undone: {r.Undone}";

    /// <summary>How much an auxiliary view faces the side it was put on (1 toward, -1 away), and how far it leans out of the front's plane and off square to the edge.</summary>
    string Sight(DiagViewExtrasResult r, SheetPoint at)
    {
        if (r.Facing == null) return "no facing";
        var (nx, ny) = M.Off(ViewExtrasModels.ParentAt);
        double side = (at.X - (M.EdgeStart.X + M.EdgeEnd.X) / 2) * nx + (at.Y - (M.EdgeStart.Y + M.EdgeEnd.Y) / 2) * ny > 0 ? 1 : -1;
        double ex = M.EdgeEnd.X - M.EdgeStart.X, ey = M.EdgeEnd.Y - M.EdgeStart.Y, length = Math.Sqrt(ex * ex + ey * ey);
        return FormattableString.Invariant($"faces the side it was put on: {(r.Facing.X * nx + r.Facing.Y * ny) * side:0.######}; out of the front's plane: {r.Facing.Z:0.######}; off square to the edge: {(r.Facing.X * ex + r.Facing.Y * ey) / length:0.######}");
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
    public Task The_models_are_built() => _run.CaseAsync(2, "ve-incline (60 x 40 x 20, its edge at (60, 40) chamfered 10 mm at 30°), ve-bar (200 x 20 x 20) and ve-views.SLDDRW: the incline's front at (60, 70), the bar's front at (210, 40) at 1:2, the incline's front at (220, 170); the chamfer's front edge found in the first", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await M.BuildAsync();
        return $"{M.Parent}, {M.BarView}, {M.CropView}; the chamfer's edge drawn {M.EdgeStart}..{M.EdgeEnd}, {M.EdgeLengthMm:0.####} mm long";
    });

    [SkippableFact, Step(3)]
    public Task An_auxiliary_view_with_each_selection() => _run.CaseAsync(3, "auxiliary: the parent square to the chamfer's edge, 60 mm off it away from the view, aligned, label A; each selection recipe in turn until one makes an auxiliary view", async () =>
    {
        var said = new List<string>();
        var at = M.Beside(60, ViewExtrasModels.ParentAt);
        for (int recipe = 0; recipe < 4; recipe++)
        {
            DiagViewExtrasResult r;
            try
            {
                r = await Ask(new DiagViewExtrasRequest { View = M.Parent, Kind = ViewExtraKind.Auxiliary, Recipe = recipe, Edge = new ViewEntity { View = M.Parent, Reference = M.Edge }, At = at, Label = "A" });
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument && e.Message.Contains("crashed"))
            {
                said.Add($"recipe {recipe}: not asked: {e.Message}");
                continue;
            }
            said.Add($"{Said(r)}; asked at {at}; {Sight(r, at)}");
            if (r.Made && r.Type == "auxiliary")
            {
                _auxiliary = recipe;
                break;
            }
        }
        return string.Join(" ## ", said);
    });

    [SkippableFact, Step(4)]
    public Task An_auxiliary_view_flipped_and_not_aligned() => _run.CaseAsync(4, "auxiliary with case 3's recipe: aligned, label B, 60 mm off the edge (does a label other than A read back?); then not aligned, flipped, label C, 80 mm off the edge; then recipe 3 (CreateAuxiliaryViewAt); whether each reads back and which command each leaves open", async () =>
    {
        if (_auxiliary is not int recipe) return "not asked: no recipe made an auxiliary view in case 3";
        var near = M.Beside(60, ViewExtrasModels.ParentAt);
        var b = await Ask(new DiagViewExtrasRequest { View = M.Parent, Kind = ViewExtraKind.Auxiliary, Recipe = recipe, Edge = new ViewEntity { View = M.Parent, Reference = M.Edge }, At = near, Label = "B" });
        var at = M.Beside(80, ViewExtrasModels.ParentAt);
        var r = await Ask(new DiagViewExtrasRequest { View = M.Parent, Kind = ViewExtraKind.Auxiliary, Recipe = recipe, Edge = new ViewEntity { View = M.Parent, Reference = M.Edge }, At = at, Aligned = false, Flip = true, Label = "C" });
        var three = await Ask(new DiagViewExtrasRequest { View = M.Parent, Kind = ViewExtraKind.Auxiliary, Recipe = 3, Edge = new ViewEntity { View = M.Parent, Reference = M.Edge }, At = near });
        return $"{Said(b)}; asked at {near}; {Sight(b, near)} ## {Said(r)}; asked at {at}; {Sight(r, at)} ## {Said(three)}; asked at {near}";
    });

    [SkippableFact, Step(5)]
    public Task A_break_in_each_frame() => _run.CaseAsync(5, "break the bar's view horizontally from 50 to 150 mm with the gap 10 (0.010 given): frame 0 straight, frame 1 zigzag, frame 2 curve; each read back and taken out", async () =>
    {
        var said = new List<string>();
        var styles = new[] { BreakStyle.Straight, BreakStyle.Zigzag, BreakStyle.Curve };
        for (int frame = 0; frame < 3; frame++)
        {
            DiagViewExtrasResult r;
            try
            {
                r = await Ask(new DiagViewExtrasRequest { View = M.BarView, Kind = ViewExtraKind.Break, Recipe = frame, Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150, GapMm = 10, Style = styles[frame] });
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument && e.Message.Contains("crashed"))
            {
                said.Add($"frame {frame}: not asked: {e.Message}");
                continue;
            }
            double before = r.ExtentsBefore == null ? 0 : r.ExtentsBefore.Max.X - r.ExtentsBefore.Min.X;
            double after = r.ExtentsAfter == null ? 0 : r.ExtentsAfter.Max.X - r.ExtentsAfter.Min.X;
            bool lands = r.BreakLines.Count == 1 && r.BreakLines[0].AsModelMm.Contains($"{Frames[frame]} frame 50..150");
            if (lands && _frame == null) _frame = frame;
            said.Add(FormattableString.Invariant($"{Said(r)}; drawn width {before:0.###} -> {after:0.###}, so the drawn gap is {after - (before - 50):0.###} mm; read back in its own frame as 50..150: {lands}"));
        }
        return string.Join(" ## ", said);
    });

    [SkippableFact, Step(6)]
    public Task A_vertical_break() => _run.CaseAsync(6, "break the bar's view vertically from 5 to 15 mm, small zigzag, in the frame case 5 read back; read back and taken out", async () =>
    {
        if (_frame is not int frame) return "not asked: no frame read back 50..150 in case 5";
        var r = await Ask(new DiagViewExtrasRequest { View = M.BarView, Kind = ViewExtraKind.Break, Recipe = frame, Orientation = BreakOrientation.Vertical, FromMm = 5, ToMm = 15, Style = BreakStyle.SmallZigzag });
        double before = r.ExtentsBefore == null ? 0 : r.ExtentsBefore.Max.Y - r.ExtentsBefore.Min.Y;
        double after = r.ExtentsAfter == null ? 0 : r.ExtentsAfter.Max.Y - r.ExtentsAfter.Min.Y;
        return FormattableString.Invariant($"{Said(r)}; drawn height {before:0.###} -> {after:0.###}");
    });

    [SkippableFact, Step(7)]
    public Task A_circle_crop_with_each_recipe() => _run.CaseAsync(7, "crop the second front to a 10 mm radius circle about (30, 20, 20), each crop recipe in turn until one crops, each undone with uncrop recipe 2 (EditUndo2(1) straight after; uncrop 0 did not take a crop off in run 20261202-153905-188)", async () =>
    {
        var said = new List<string>();
        for (int recipe = 0; recipe < 2; recipe++)
        {
            DiagViewExtrasResult r;
            try
            {
                r = await Ask(new DiagViewExtrasRequest { View = M.CropView, Kind = ViewExtraKind.Crop, Recipe = recipe, UndoRecipe = 2, Circle = Circle });
            }
            catch (SwAgentException e) when (e.Code == ErrorCode.InvalidArgument && e.Message.Contains("crashed"))
            {
                said.Add($"recipe {recipe}: not asked: {e.Message}");
                continue;
            }
            said.Add(Said(r));
            if (r.Made)
            {
                _crop = recipe;
                if (r.Undone.Contains("cropped now False")) _uncrop = 2;
                break;
            }
        }
        return string.Join(" ## ", said);
    });

    static CropCircle Circle => new CropCircle { Centre = new ModelPlace { Point = new Point3(30, 20, 20) }, RadiusMm = 10 };

    [SkippableFact, Step(8)]
    public Task A_crop_taken_off_by_cropping_again() => _run.CaseAsync(8, "not asked: uncrop recipe 1 (IView.Crop with nothing selected) opened the interactive Crop View command in run 20261202-153905-188 and is refused; uncrop recipe 0 did not take a crop off there", () =>
        Task.FromResult("not asked: uncrop recipe 1 is refused (it opened the Crop View command)"));

    [SkippableFact, Step(9)]
    public Task A_crop_taken_off_by_undo() => _run.CaseAsync(9, "crop again with case 7's recipe and keep it; uncrop recipe 2 (EditUndo2(1)) straight after; if still cropped, the uncrop that worked in case 7 or 8", async () =>
    {
        if (_crop is not int recipe) return "not asked: nothing cropped in case 7";
        var kept = await Ask(new DiagViewExtrasRequest { View = M.CropView, Kind = ViewExtraKind.Crop, Recipe = recipe, Keep = true, Circle = Circle });
        var said = new List<string> { Said(kept) };
        var undo = await Ask(new DiagViewExtrasRequest { View = M.CropView, Kind = ViewExtraKind.Uncrop, Recipe = 2 });
        said.Add(Said(undo));
        if (!undo.Made && _uncrop is int other && other != 2) said.Add(Said(await Ask(new DiagViewExtrasRequest { View = M.CropView, Kind = ViewExtraKind.Uncrop, Recipe = other })));
        return string.Join(" ## ", said);
    });

    [SkippableFact, Step(10)]
    public Task A_rectangle_crop() => _run.CaseAsync(10, "crop the second front to the rectangle (10, 10, 20)..(50, 30, 20) with case 7's recipe, undone with the uncrop that worked", async () =>
    {
        if (_crop is not int recipe) return "not asked: nothing cropped in case 7";
        var r = await Ask(new DiagViewExtrasRequest
        {
            View = M.CropView, Kind = ViewExtraKind.Crop, Recipe = recipe, UndoRecipe = _uncrop ?? 2,
            Rectangle = new CropRectangle { CornerA = new ModelPlace { Point = new Point3(10, 10, 20) }, CornerB = new ModelPlace { Point = new Point3(50, 30, 20) } },
        });
        return Said(r);
    });

    [SkippableFact, Step(11)]
    public Task Everything_the_pass_made_is_closed() => _run.CaseAsync(11, "the pass's documents closed", async () =>
    {
        var state = await _run.RequireOnlyOwnDocumentsAsync();
        int closed = 0;
        foreach (var d in state.Documents.Where(d => d.Path != null && d.Visible).OrderBy(d => d.Type == DocumentType.Drawing ? 0 : 1))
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
