using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using SwAgent.Client;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>The model I/O suite's run: its own id (…-model-io-suite), directory, scratch directory and report.</summary>
public sealed class ModelIoSuiteRun : LiveRun
{
    public ModelIoSuiteRun()
        : base("model-io-suite")
    {
    }
}

/// <summary>
/// The model I/O live suite (design 1125, Testing; plan 10.A covers screenshots in cases 1 to 9, 10.B imports in 10 to 19, 10.C references and where-used in 20 to 27): every case drives
/// seiraiyu2's SOLIDWORKS through SwAgent.Client exactly as swmcp serve does, in [Step] order. It builds its own model
/// first, phase 5's 60 x 40 x 20 mm block with a Ø10 mm hole, an assembly holding it and a drawing of it, pictures each,
/// and reads every PNG back here as well as in the add-in. The shares of non-background pixels it measures are reported,
/// so PictureFile's thresholds are set below the smallest. It never ends SOLIDWORKS, stops the run if a document it did
/// not create is open, and closes everything it made at the end. Skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed partial class ModelIoSuite : IClassFixture<ModelIoSuiteRun>
{
    readonly LiveRun _run;

    /// <summary>Each picture's content and span shares, by case, for the thresholds (case 9).</summary>
    static readonly List<(string Case, double Content, double Span, bool Zoomed, bool Drawing, string Moved)> Shares = new List<(string, double, double, bool, bool, string)>();

    static readonly Dictionary<string, string> Made = new Dictionary<string, string>(StringComparer.Ordinal);

    public ModelIoSuite(ModelIoSuiteRun run)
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

    string Block => Path.Combine(_run.Guard.ScratchDirectory, "block.SLDPRT");

    string Assembly => Path.Combine(_run.Guard.ScratchDirectory, "pair.SLDASM");

    string Drawing => Path.Combine(_run.Guard.ScratchDirectory, "block.SLDDRW");

    /// <summary>A PNG's width and height from its IHDR chunk, read here, not by the add-in.</summary>
    static (int Width, int Height) PngSize(string path)
    {
        var head = new byte[24];
        using (var s = File.OpenRead(path)) Assert.Equal(24, s.Read(head, 0, 24));
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, head.Take(8).ToArray());
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(head, 12, 4));
        int Big(int at) => (head[at] << 24) | (head[at + 1] << 16) | (head[at + 2] << 8) | head[at + 3];
        return (Big(16), Big(20));
    }

    /// <summary>document.screenshot, its file read back here, its shares recorded for case 9.</summary>
    async Task<DocumentScreenshotResult> Shoot(string @case, DocumentScreenshotRequest request)
    {
        var clock = Stopwatch.StartNew();
        var result = await Call<DocumentScreenshotRequest, DocumentScreenshotResult>(request);
        Made[@case + "_ms"] = clock.ElapsedMilliseconds.ToString();
        Assert.True(File.Exists(result.Path), $"{result.Path} is not there");
        Assert.Equal((result.WidthPx, result.HeightPx), PngSize(result.Path));
        Assert.Equal(new FileInfo(result.Path).Length, result.Bytes);
        if (result.ZoomedToFit)
        {
            // Zoomed to fit, nothing may run off the picture: with the FeatureManager tree shown, SaveBMP cut wide content off on the right.
            var (width, height, argb) = PngPixels.Read(result.Path);
            Assert.Equal((result.WidthPx, result.HeightPx), (width, height));
            var cut = PngPixels.RowsCutAtTheSides(width, height, argb);
            Assert.True(cut.Count == 0, $"{Path.GetFileName(result.Path)} is cut off at a side in {cut.Count} rows (from row {cut.FirstOrDefault()}), although zoomed to fit");
        }
        Shares.Add((@case, result.ContentShare, result.SpanShare, result.ZoomedToFit, result.Sheet != null, result.Checks.FirstOrDefault(c => c.StartsWith("re-centred", StringComparison.Ordinal)) ?? ""));
        Assert.Null((await _run.AddinStateAsync()).Dialog);
        return result;
    }

    static string Said(DocumentScreenshotResult r) =>
        $"{Path.GetFileName(r.Path)} {r.WidthPx} x {r.HeightPx}, {r.Bytes} bytes; {r.ContentShare:P1} not background {r.Background}, span {r.SpanShare:P0}; restored {string.Join(", ", r.Restored)}; {string.Join("; ", r.Checks)}";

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
    public Task The_block_an_assembly_and_a_drawing_are_made_and_saved() => _run.CaseAsync(2, "the 60 x 40 x 20 mm block with a Ø10 mm hole, an assembly holding it, and an A3 drawing with its front view, all saved and left open", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("block", ".SLDPRT"), XMm = 60, YMm = 40, ZMm = 20 });
        var sketch = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = block.Path, On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "hole", Center = new Point2(20, 20), RadiusMm = 5 } },
        });
        var cut = await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = block.Path, Sketch = sketch.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
        Made["cut"] = cut.Feature.Name ?? "Cut-Extrude1";
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = block.Path });
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New("pair", ".SLDASM") });
        await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = Assembly, Path = Block });
        await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = Assembly, Path = Block, At = new Point3(100, 0, 0) });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Assembly });
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest
        {
            Type = DocumentType.Drawing, Path = New("block", ".SLDDRW"),
            Sheet = new SheetSetup { Size = SheetSize.A3, Orientation = SheetOrientation.Landscape, Scale = new ScaleRatio(1, 1), Projection = Projection.ThirdAngle },
        });
        await Call<ViewCreateRequest, ViewResult>(new ViewCreateRequest { Document = Drawing, Model = Block, Orientation = "front", At = new SheetPoint(150, 150), Scale = new ScaleRatio(2, 1) });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Drawing });
        return $"{Path.GetFileName(Block)} with {cut.Feature.Name}, {Path.GetFileName(Assembly)} with two blocks 100 mm apart, {Path.GetFileName(Drawing)} with the front view at 2:1";
    });

    [SkippableFact, Step(3)]
    public Task The_block_is_pictured_isometric_shaded_with_edges_into_the_screenshots_folder() => _run.CaseAsync(3, "document.screenshot of the block with no options: 1280 x 960, isometric, shaded with edges, zoomed to fit, in %LOCALAPPDATA%\\solidworks-mcp\\screenshots; read back here; not blank; view and active document put back; no dialog", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var result = await Shoot("block_isometric", new DocumentScreenshotRequest { Document = Block });
        Assert.Equal((1280, 960), (result.WidthPx, result.HeightPx));
        Assert.Equal("isometric", result.Orientation);
        Assert.Equal(ImageDisplay.ShadedWithEdges, result.Display);
        Assert.True(result.ZoomedToFit);
        Assert.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "solidworks-mcp", "screenshots"), result.Path, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(result.Restored, r => r.StartsWith("the view"));
        Assert.Contains(result.Checks, c => c.Contains("read back as they were before"));
        Assert.False(result.Document.Dirty, "the saved block has unsaved changes after the picture");
        Made["block_png"] = result.Path;
        return Said(result) + $"; {Made["block_isometric_ms"]} ms";
    });

    [SkippableFact, Step(4)]
    public Task A_front_wireframe_picture_is_the_size_asked_at_the_path_asked() => _run.CaseAsync(4, "document.screenshot of the block front, wireframe, 400 x 300, to a scratch path; read back here; the same path again refused without overwrite and taken with it", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string path = _run.Guard.NewScratchPath("block-front", ".png");
        var result = await Shoot("block_front", new DocumentScreenshotRequest { Document = Block, Orientation = "front", Display = ImageDisplay.Wireframe, WidthPx = 400, HeightPx = 300, Path = path });
        Assert.Equal(path, result.Path);
        Assert.Equal((400, 300), (result.WidthPx, result.HeightPx));
        Assert.Equal(ImageDisplay.Wireframe, result.Display);
        var refused = await Refused(() => Call<DocumentScreenshotRequest, DocumentScreenshotResult>(new DocumentScreenshotRequest { Document = Block, Orientation = "front", Path = path }));
        Assert.Equal(ErrorCode.InvalidArgument, refused.Code);
        await Shoot("block_front_again", new DocumentScreenshotRequest { Document = Block, Orientation = "front", Path = path, Overwrite = true });
        return Said(result);
    });

    [SkippableFact, Step(5)]
    public Task Current_pictures_the_users_view_without_zooming() => _run.CaseAsync(5, "document.screenshot of the block with orientation current: not zoomed, the user's display style reported, the view put back", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var result = await Shoot("block_current", new DocumentScreenshotRequest { Document = Block, Orientation = "current" });
        Assert.Equal("current", result.Orientation);
        Assert.False(result.ZoomedToFit);
        return Said(result) + $"; the user's display {result.Display?.ToString() ?? "not one of the five"}";
    });

    [SkippableFact, Step(6)]
    public Task The_hole_is_highlighted_and_the_selection_comes_back() => _run.CaseAsync(6, "document.screenshot of the block with highlight [the cut feature]: one entity selected when the picture was taken, the selection put back to what it was (empty)", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        var result = await Shoot("block_highlight", new DocumentScreenshotRequest { Document = Block, Highlight = new List<string> { Made["cut"] } });
        Assert.Equal(new[] { Made["cut"] }, result.Highlighted);
        Assert.Contains(result.Checks, c => c.StartsWith("1 entity of highlight selected"));
        Assert.Contains(result.Checks, c => c.Contains("the selection is back to its 0 items"));
        var selection = await Call<SelectionGetRequest, SelectionResult>(new SelectionGetRequest { Document = Block });
        Assert.Empty(selection.Items);
        return Said(result);
    });

    [SkippableFact, Step(7)]
    public Task The_assembly_and_the_drawing_sheet_are_pictured() => _run.CaseAsync(7, "document.screenshot of the assembly (isometric) and of the drawing's Sheet1 while the block is active: each not blank, the block active again afterwards; orientation for the drawing refused", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await Call<DocumentOpenRequest, DocumentOpenResult>(new DocumentOpenRequest { Path = Block });
        var assembly = await Shoot("assembly", new DocumentScreenshotRequest { Document = Assembly });
        var sheet = await Shoot("sheet", new DocumentScreenshotRequest { Document = Drawing });
        Assert.Equal("Sheet1", sheet.Sheet);
        Assert.DoesNotContain(sheet.Checks, c => c.StartsWith("re-centred", StringComparison.Ordinal)); // a sheet keeps its layout
        Assert.Contains(sheet.Checks, c => c.Contains("active again afterwards"));
        var status = await Call<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest());
        Assert.Equal(Block, status.ActiveDocument?.Path, StringComparer.OrdinalIgnoreCase);
        var refused = await Refused(() => Call<DocumentScreenshotRequest, DocumentScreenshotResult>(new DocumentScreenshotRequest { Document = Drawing, Orientation = "front" }));
        Assert.Equal(ErrorCode.InvalidArgument, refused.Code);
        return $"assembly: {Said(assembly)} | sheet: {Said(sheet)}";
    });

    [SkippableFact, Step(8)]
    public Task The_MCP_tool_returns_the_picture_as_an_image() => _run.CaseAsync(8, "sw_document_screenshot through the MCP server: a text block with the result and an image/png block holding the file's bytes; inline false gives the text alone", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        await using var mcp = await McpSession.StartAsync(Sw);
        var (isError, body, blocks) = await mcp.CallWithBlocksAsync("sw_document_screenshot", new JsonObject { ["document"] = Block, ["width_px"] = 640L, ["height_px"] = 480L });
        Assert.False(isError, Json.Write(body));
        var image = Assert.IsType<ImageContentBlock>(blocks.Last());
        Assert.Equal("image/png", image.MimeType);
        string path = (string)body["path"]!;
        Assert.Equal(File.ReadAllBytes(path), image.DecodedData.ToArray());
        var (_, _, plain) = await mcp.CallWithBlocksAsync("sw_document_screenshot", new JsonObject { ["document"] = Block, ["inline"] = false });
        Assert.IsType<TextContentBlock>(Assert.Single(plain));
        return $"{blocks.Count} blocks: text and {image.MimeType} of {image.DecodedData.Length} bytes ({Path.GetFileName(path)}); inline false: 1 text block";
    });

    [SkippableFact, Step(9)]
    public Task The_shares_measured_set_the_blank_thresholds() => _run.CaseAsync(9, "every picture's content and span shares against PictureFile's thresholds: the smallest content share and the smallest zoomed span share of the models (MinContentShare, MinSpanShare) and of the drawing sheet (MinDrawingContentShare, MinDrawingSpanShare) are reported for setting the thresholds below them, with each re-centring", () =>
    {
        Assert.Contains(Shares, s => !s.Drawing);
        Assert.Contains(Shares, s => s.Drawing);
        string Smallest(bool drawing, string what)
        {
            var content = Shares.Where(s => s.Drawing == drawing).OrderBy(s => s.Content).First();
            var span = Shares.Where(s => s.Drawing == drawing && s.Zoomed).OrderBy(s => s.Span).First();
            return $"{what}: smallest content share {content.Content:0.000000} ({content.Case}), smallest zoomed span share {span.Span:0.000000} ({span.Case})";
        }
        return Task.FromResult(
            Smallest(false, "models") + "; " + Smallest(true, "drawing sheet") + "; " +
            string.Join("; ", Shares.Select(s => $"{s.Case} {s.Content:0.0000}/{s.Span:0.0000}{(s.Zoomed ? "" : " (not zoomed)")}{(s.Moved.Length > 0 ? " " + s.Moved : "")}")) +
            "; times " + string.Join(", ", Made.Where(m => m.Key.EndsWith("_ms", StringComparison.Ordinal)).Select(m => $"{m.Key.Substring(0, m.Key.Length - 3)} {m.Value} ms")));
    });
}
