using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// document.screenshot (design 1125, Screenshots): SOLIDWORKS' own picture of a part, an assembly or a drawing sheet
/// (IModelDoc2.SaveBMP), written as PNG and checked on disk not to be blank. Everything changed for the picture (the
/// active document, the view's camera and display mode, the sheet shown, the selection, and for a zoomed picture the
/// FeatureManager tree) is recorded first and put back
/// afterwards, however the picture ends, and read back to prove it. Nothing is saved.
/// </summary>
public sealed class DocumentScreenshotOperation : Operation<DocumentScreenshotRequest, DocumentScreenshotResult>
{
    public const int MinPixels = 64;
    public const int MaxPixels = 4096;
    public const int DefaultWidth = 1280;
    public const int DefaultHeight = 960;
    public const string Current = "current";

    /// <summary>The standard orientations, by their wire names, and their swStandardViews_e ids.</summary>
    public static readonly IReadOnlyDictionary<string, int> StandardViews = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["front"] = 1, ["back"] = 2, ["left"] = 3, ["right"] = 4, ["top"] = 5, ["bottom"] = 6, ["isometric"] = 7, ["trimetric"] = 8, ["dimetric"] = 9,
    };

    /// <summary>Each display style's swViewDisplayMode_e.</summary>
    public static int ModeOf(ImageDisplay display) => display switch
    {
        ImageDisplay.Wireframe => 1,
        ImageDisplay.HiddenLinesRemoved => 2,
        ImageDisplay.HiddenLinesVisible => 3,
        ImageDisplay.Shaded => 4,
        _ => 5,
    };

    /// <summary>The display style a swViewDisplayMode_e is, or null for one that is none of them.</summary>
    public static ImageDisplay? DisplayOf(int mode) => mode switch
    {
        1 => ImageDisplay.Wireframe,
        2 => ImageDisplay.HiddenLinesRemoved,
        3 => ImageDisplay.HiddenLinesVisible,
        4 => ImageDisplay.Shaded,
        5 => ImageDisplay.ShadedWithEdges,
        _ => null,
    };

    /// <summary>A camera put back agrees with the one recorded within this (its values are unit vectors and scales).</summary>
    const double CameraTolerance = 1e-6;

    readonly AddInServices _services;

    public DocumentScreenshotOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DocumentScreenshotResult Run(DocumentScreenshotRequest request, IOperationContext context)
    {
        var sw = _services.SolidWorks;
        var doc = DocumentLocator.Find(sw, request.Document);
        var before = doc.Info();
        bool drawing = before.Type == DocumentType.Drawing;
        int width = Pixels(request.WidthPx, DefaultWidth, "width_px");
        int height = Pixels(request.HeightPx, DefaultHeight, "height_px");
        var highlight = request.Highlight ?? new List<string>();
        ISwDrawing? sheets = null;
        string? sheet = null;
        string orientation = (request.Orientation ?? "isometric").Trim();
        if (drawing)
        {
            if (request.Orientation != null) throw Invalid("orientation", $"{before.Title} is a drawing; a sheet is pictured as it is laid out, so orientation is for parts and assemblies");
            if (request.Display != null) throw Invalid("display", $"{before.Title} is a drawing; its views have display styles of their own, so display is for parts and assemblies");
            if (highlight.Count > 0) throw Invalid("highlight", $"{before.Title} is a drawing; highlight names faces, edges, features or components of a part or assembly");
            sheets = doc.Drawing() ?? throw new SwAgentException(ErrorCode.ApiError, $"{before.Title} says it is a drawing, but SOLIDWORKS gives no drawing for it");
            sheet = request.Sheet == null
                ? sheets.ActiveSheet() ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS names no sheet shown in {before.Title}; name the sheet")
                : _services.References.ResolveSheet(doc, sheets, request.Sheet, "sheet");
        }
        else if (request.Sheet != null)
        {
            throw new SwAgentException(ErrorCode.WrongDocumentType, $"sheet is for drawings, and {before.Title} is {(before.Type == DocumentType.Assembly ? "an assembly" : "a part")}",
                new JsonObject { ["field"] = "sheet", ["document"] = DocumentLocator.Label(before), ["type"] = WireNames.ForEnum(before.Type) });
        }
        bool current = !drawing && string.Equals(orientation, Current, StringComparison.OrdinalIgnoreCase);
        bool zoom = request.ZoomToFit ?? !current;
        string? named = null;
        if (!drawing && !current && !StandardViews.ContainsKey(orientation))
        {
            var names = doc.Graphics.NamedViews();
            named = names.FirstOrDefault(n => string.Equals(n, orientation, StringComparison.OrdinalIgnoreCase))
                ?? throw Invalid("orientation", $"{before.Title} has no view named {orientation}: give one of {string.Join(", ", StandardViews.Keys)}, {Current}, or a named view it has ({string.Join(", ", names.Where(n => !n.StartsWith("*", StringComparison.Ordinal)).DefaultIfEmpty("none"))})");
        }
        string path = request.Path != null
            ? PathRules.Writable(request.Path, "path", request.Overwrite == true, ".png")
            : ScreenshotFolder.NewPath(Folder(), before.Title, DateTime.UtcNow);
        if (_services.SolidWorksMinimised())
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                "SOLIDWORKS' window is minimised, and a minimised SOLIDWORKS draws nothing to picture; restore its window (or ask the user to), then try again. Nothing was changed",
                new JsonObject { ["field"] = "document", ["reason"] = "solidworks_minimised" });
        }
        ModelChangeGuard.Require(sw, doc, Name);
        var targets = highlight.Select((text, i) => _services.References.Resolve(doc, text, $"/highlight/{i}").Entity).ToList();

        // What the picture changes, recorded before anything is changed.
        var previous = sw.ActiveDoc();
        var previousInfo = previous?.Info();
        bool switched = previousInfo == null || !DocumentKeys.Same(DocumentKeys.Of(previousInfo), DocumentKeys.Of(before));
        var camera = drawing ? null : doc.Graphics.Camera()
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"{before.Title} has no model view for SOLIDWORKS to draw; open it in a window (sw_document_open) and try again");
        int mode = drawing ? 0 : doc.Graphics.DisplayMode();
        string? shown = sheets?.ActiveSheet();
        var selection = targets.Count > 0 ? doc.Selection(doc.SelectionCount()).ToList() : new List<SelectedObject>();
        var restored = new List<string>();
        var checks = new List<string>();
        int selected = 0;
        (int Dx, int Dy) moved = (0, 0);
        var tree = new TreeState();
        ImageDisplay? display = drawing ? null : current && request.Display == null ? DisplayOf(mode) : request.Display ?? ImageDisplay.ShadedWithEdges;
        string bitmap = Path.Combine(Path.GetTempPath(), "swmcp-screenshot-" + Guid.NewGuid().ToString("N") + ".bmp");
        var started = DateTime.UtcNow;
        try
        {
            if (switched) doc.Activate();
            if (drawing)
            {
                if (!string.Equals(shown, sheet, StringComparison.Ordinal) && !sheets!.ActivateSheet(sheet!))
                    throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS would not show the sheet {sheet} of {before.Title}", new JsonObject { ["field"] = "sheet", ["sheet"] = sheet });
            }
            else
            {
                if (named != null) doc.Graphics.ShowNamedView(named);
                else if (!current) doc.Graphics.ShowStandardView(StandardViews[orientation]);
                if (display is ImageDisplay d && ModeOf(d) != mode) doc.Graphics.SetDisplayMode(ModeOf(d));
            }
            if (zoom)
            {
                // SaveBMP pictures the document window's whole frame, the strip behind the FeatureManager tree included,
                // while zoom to fit fits the graphics area beside it, so wide content came out cut off on the right. With
                // the tree hidden the two agree. HideFeatureManager answers true whatever it did, so whether the tree was
                // shown is read from the graphics area widening.
                var shownBox = doc.Graphics.VisibleBox();
                if (shownBox != null)
                {
                    doc.Graphics.HideFeatureManager(true);
                    tree.Hidden = !SameBox(shownBox, doc.Graphics.VisibleBox());
                }
                doc.Graphics.ZoomToFit();
            }
            for (int i = 0; i < targets.Count; i++) doc.Select(targets[i], append: i > 0);
            selected = targets.Count > 0 ? doc.SelectionCount() : 0;
            bool saved = doc.Graphics.SaveBitmap(bitmap, width, height);
            if (!saved || !File.Exists(bitmap))
            {
                throw new SwAgentException(ErrorCode.OperationFailed,
                    $"SOLIDWORKS did not draw {before.Title} to a picture (SaveBMP answered {saved.ToString().ToLowerInvariant()}{(File.Exists(bitmap) ? "" : " and wrote nothing")})",
                    new JsonObject { ["path"] = path, ["method"] = "SaveBMP", ["answered"] = saved });
            }
            // Only a model is re-centred: on a sheet the place of each view is what the picture shows, and the box of
            // what is drawn there is not the sheet's own outline.
            moved = PictureFile.WritePng(bitmap, path, centre: zoom && !drawing);
        }
        finally
        {
            Restore(doc, previous, previousInfo, switched, camera, mode, sheets, shown, targets.Count > 0 ? selection : null, tree, restored, context);
            try
            {
                if (File.Exists(bitmap)) File.Delete(bitmap);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                context.Log.Error($"document.screenshot: deleting {bitmap} failed", e);
            }
        }
        if (targets.Count > 0 && selected != targets.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"only {selected} of the {targets.Count} entities in highlight were selected when the picture was taken; the picture is at {path}",
                new JsonObject { ["check"] = "highlight", ["expected"] = targets.Count, ["measured"] = selected, ["path"] = path });
        }
        var facts = PictureFile.Check(path, width, height, started, zoom, drawing);
        checks.AddRange(facts.Checks);
        if (moved != (0, 0)) checks.Add($"re-centred: {Offset(moved)}, moved to the middle (SaveBMP pictures the whole window frame, the FeatureManager strip included)");
        if (targets.Count > 0) checks.Add($"{selected} {(selected == 1 ? "entity" : "entities")} of highlight selected when the picture was taken");
        checks.AddRange(Proven(doc, previousInfo, switched, camera, mode, sheets, shown, targets.Count > 0 ? selection.Count : (int?)null, tree, path));
        var after = doc.Info();
        bool markedDirty = !before.Dirty && after.Dirty;
        checks.Add(markedDirty
            ? $"{after.Title} was marked as having unsaved changes by the picture; it was not saved"
            : $"{after.Title}'s unsaved-changes flag is unchanged ({(after.Dirty ? "dirty" : "clean")})");
        if (request.Path == null)
        {
            var pruned = ScreenshotFolder.Prune(Folder());
            if (pruned.Count > 0) checks.Add($"{pruned.Count} older {(pruned.Count == 1 ? "picture" : "pictures")} deleted from {Folder()}, which keeps its newest {ScreenshotFolder.Keep}");
        }
        context.Log.Info($"{Name}: {DocumentKeys.Of(after)} to {path} ({width} x {height}, {facts.Bytes} bytes, {facts.ContentShare:0.###} not background)");
        return new DocumentScreenshotResult
        {
            Document = after,
            Path = path,
            WidthPx = width,
            HeightPx = height,
            Bytes = facts.Bytes,
            Orientation = drawing ? null : current ? Current : named ?? orientation.ToLowerInvariant(),
            Display = display,
            Sheet = sheet,
            ZoomedToFit = zoom,
            Background = facts.Background,
            ContentShare = facts.ContentShare,
            SpanShare = facts.SpanShare,
            Highlighted = highlight.ToList(),
            MarkedDirty = markedDirty,
            Restored = restored,
            Checks = checks,
        };
    }

    protected override void Verify(DocumentScreenshotRequest request, DocumentScreenshotResult result, IOperationContext context)
    {
        if (!File.Exists(result.Path))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{result.Path} is gone after document.screenshot wrote it",
                new JsonObject { ["check"] = "file_written", ["path"] = result.Path });
        }
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentLocator.Label(result.Document));
        if (doc.Info().Dirty != result.Document.Dirty)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{result.Document.Title}'s unsaved-changes flag changed after the picture was taken",
                new JsonObject { ["check"] = "document_unchanged", ["expected"] = result.Document.Dirty, ["measured"] = doc.Info().Dirty });
        }
    }

    string Folder()
    {
        string folder = _services.ScreenshotsFolder;
        Directory.CreateDirectory(folder);
        return folder;
    }

    static bool SameBox(IReadOnlyList<int> a, IReadOnlyList<int>? b) => b != null && a.SequenceEqual(b);

    /// <summary>A visible box's width: it is left, top, right, bottom.</summary>
    static int Width(IReadOnlyList<int> box) => box[2] - box[0];

    static string Box(IReadOnlyList<int>? box) => box == null ? "none" : string.Join(" ", box);

    /// <summary>
    /// Whether a zoomed picture hid the FeatureManager tree, and the visible box read just before and just after showing it
    /// again (IModelView.GetVisibleBox moves with the camera as well as with the tree, so only boxes read at one camera compare).
    /// </summary>
    sealed class TreeState
    {
        public bool Hidden { get; set; }

        public IReadOnlyList<int>? HiddenBox { get; set; }

        public IReadOnlyList<int>? ShownBox { get; set; }
    }

    /// <summary>Where SOLIDWORKS drew the view, from how far it was moved back: "SOLIDWORKS drew the view 150 px right of the middle and 10 px above it".</summary>
    static string Offset((int Dx, int Dy) moved)
    {
        var parts = new List<string>();
        if (moved.Dx != 0) parts.Add($"{Math.Abs(moved.Dx)} px {(moved.Dx < 0 ? "right of" : "left of")} the middle");
        if (moved.Dy != 0) parts.Add($"{Math.Abs(moved.Dy)} px {(moved.Dy < 0 ? "below" : "above")} {(parts.Count > 0 ? "it" : "the middle")}");
        return "SOLIDWORKS drew the view " + string.Join(" and ", parts);
    }

    static int Pixels(int? value, int fallback, string field)
    {
        int pixels = value ?? fallback;
        if (pixels < MinPixels || pixels > MaxPixels) throw Invalid(field, $"{field} must be {MinPixels} to {MaxPixels} pixels, not {pixels}");
        return pixels;
    }

    static SwAgentException Invalid(string field, string message) =>
        new SwAgentException(ErrorCode.InvalidArgument, message, new JsonObject { ["field"] = field });

    /// <summary>
    /// Puts back, in the reverse order they were changed, the selection, the camera and display mode, the sheet shown and
    /// the active document, each on its own so one failing does not keep the others from being put back. What it put
    /// back is listed; a failure is logged, and Proven then reports what is not as it was.
    /// </summary>
    static void Restore(ISwDocument doc, ISwDocument? previous, DocumentInfo? previousInfo, bool switched, ViewCamera? camera, int mode, ISwDrawing? sheets, string? shown,
        IReadOnlyList<SelectedObject>? selection, TreeState tree, List<string> restored, IOperationContext context)
    {
        void Put(string what, Action action)
        {
            try
            {
                action();
                restored.Add(what);
            }
            catch (Exception e)
            {
                context.Log.Error($"document.screenshot: putting back {what} failed", e);
            }
        }

        if (selection != null)
        {
            Put($"the selection ({selection.Count} {(selection.Count == 1 ? "item" : "items")})", () =>
            {
                doc.ClearSelection();
                bool first = true;
                foreach (var s in selection.Where(s => s.Entity != null))
                {
                    doc.Select(s.Entity!, append: !first);
                    first = false;
                }
            });
        }
        if (tree.Hidden)
        {
            Put("the FeatureManager tree (shown)", () =>
            {
                // Read either side of showing it, at one camera: the visible box moves with the camera as well as with the tree.
                tree.HiddenBox = doc.Graphics.VisibleBox();
                doc.Graphics.HideFeatureManager(false);
                tree.ShownBox = doc.Graphics.VisibleBox();
            });
        }
        if (camera != null)
        {
            Put("the display mode", () => { if (doc.Graphics.DisplayMode() != mode) doc.Graphics.SetDisplayMode(mode); });
            Put("the view (orientation, zoom and position)", () => doc.Graphics.SetCamera(camera));
        }
        if (sheets != null && shown != null)
        {
            Put($"the sheet shown ({shown})", () => { if (!string.Equals(sheets.ActiveSheet(), shown, StringComparison.Ordinal)) sheets.ActivateSheet(shown); });
        }
        // Labelled from what was recorded before the picture: asking the previous document now could throw from the finally.
        if (switched && previous != null) Put($"the active document ({previousInfo?.Title ?? "the one active before"})", previous.Activate);
    }

    /// <summary>Reads back what Restore put back; verification_failed naming the first that is not as it was before the picture.</summary>
    IEnumerable<string> Proven(ISwDocument doc, DocumentInfo? previousInfo, bool switched, ViewCamera? camera, int mode, ISwDrawing? sheets, string? shown, int? selection, TreeState tree, string path)
    {
        SwAgentException NotBack(string check, string what, string expected, string measured) =>
            new SwAgentException(ErrorCode.VerificationFailed, $"{what} was not put back after the picture: it was {expected}, and is {measured}. The picture is at {path}",
                new JsonObject { ["check"] = check, ["expected"] = expected, ["measured"] = measured, ["path"] = path });

        var proven = new List<string>();
        if (tree.Hidden)
        {
            // Shown again, the graphics area narrows: the visible box read just after showing it is narrower than the one just before.
            if (tree.HiddenBox == null || tree.ShownBox == null || Width(tree.ShownBox) >= Width(tree.HiddenBox))
                throw NotBack("tree_restored", "the FeatureManager tree", "shown",
                    $"hidden (visible box {Box(tree.HiddenBox)} before showing it and {Box(tree.ShownBox)} after)");
            proven.Add($"the FeatureManager tree is shown again (the visible box narrowed from {Box(tree.HiddenBox)} to {Box(tree.ShownBox)})");
        }
        if (camera != null)
        {
            var now = doc.Graphics.Camera();
            if (now == null || !now.Same(camera, CameraTolerance)) throw NotBack("view_restored", "the view", camera.ToString(), now?.ToString() ?? "no view");
            if (doc.Graphics.DisplayMode() != mode) throw NotBack("display_restored", "the display mode", mode.ToString(), doc.Graphics.DisplayMode().ToString());
            proven.Add("the view's orientation, zoom, position and display mode read back as they were before");
        }
        if (sheets != null && shown != null)
        {
            string? now = sheets.ActiveSheet();
            if (!string.Equals(now, shown, StringComparison.Ordinal)) throw NotBack("sheet_restored", "the sheet shown", shown, now ?? "none");
            proven.Add($"{shown} is the sheet shown again");
        }
        if (selection is int count)
        {
            if (doc.SelectionCount() != count) throw NotBack("selection_restored", "the selection", $"{count} items", $"{doc.SelectionCount()} items");
            proven.Add($"the selection is back to its {count} {(count == 1 ? "item" : "items")}");
        }
        if (switched && previousInfo != null)
        {
            var active = _services.SolidWorks.ActiveDoc()?.Info();
            if (active == null || !DocumentKeys.Same(DocumentKeys.Of(active), DocumentKeys.Of(previousInfo)))
                throw NotBack("active_restored", "the active document", previousInfo.Title, active?.Title ?? "none");
            proven.Add($"{doc.Info().Title} was made active for the picture and {previousInfo.Title} active again afterwards");
        }
        return proven;
    }
}
