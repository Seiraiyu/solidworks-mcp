using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("How document.screenshot draws a part or an assembly.")]
public enum ImageDisplay
{
    [Description("Shaded faces, no edges.")]
    Shaded,

    [Description("Shaded faces with their edges drawn.")]
    ShadedWithEdges,

    [Description("Visible edges only, hidden ones removed.")]
    HiddenLinesRemoved,

    [Description("Visible edges, hidden ones drawn grey.")]
    HiddenLinesVisible,

    [Description("Every edge, hidden or not.")]
    Wireframe,
}

[Operation("document.screenshot", typeof(DocumentScreenshotResult))]
[Description("Takes a PNG picture of a part, an assembly or a drawing sheet as SOLIDWORKS draws it, so you can see what you built; the MCP tool returns the picture as an image beside this result unless inline is false. A part or an assembly is shown from orientation (default isometric) in display (default shaded_with_edges), zoomed to fit unless zoom_to_fit is false; orientation current keeps the view the user has, and then only display and zoom_to_fit, when given, are changed. A drawing shows sheet (default the sheet shown), zoomed to fit; orientation and display are refused for a drawing. highlight selects the faces, edges, features or components named, by reference or name, for the picture, so they show in SOLIDWORKS' selection colour. The document is made active for the picture; afterwards the view (orientation, zoom, position), the display style, the sheet shown, the selection and the active document are put back as they were. Nothing is saved. A minimised SOLIDWORKS window is refused (it draws nothing): restore it first. Written to path, or to %LOCALAPPDATA%\\solidworks-mcp\\screenshots\\<title>-<utc time>.png, a folder that keeps its newest 200 pictures. Checked on the file read back: a PNG of the asked size written by this call, not blank (enough pixels differ from the background, read down the left edge so a gradient counts, and when zoomed to fit they span enough of the picture), the view and selection read back as before, and the unsaved-changes flag unchanged (marked_dirty if SOLIDWORKS set it; the document is not saved behind you). Otherwise verification_failed naming the check, and the file is left for you to look at.")]
public sealed class DocumentScreenshotRequest
{
    [Description("The part, assembly or drawing: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Description("A drawing only: the sheet to picture, by reference (r1.sheet.…) or name (Sheet1). The sheet shown when absent.")]
    public string? Sheet { get; set; }

    [Description("A part or assembly only: front, back, left, right, top, bottom, isometric, dimetric, trimetric, a named view the model has, or current for the user's view as it is. Default isometric.")]
    public string? Orientation { get; set; }

    [Description("A part or assembly only: shaded, shaded_with_edges, hidden_lines_removed, hidden_lines_visible or wireframe. Default shaded_with_edges, or the user's own with orientation current.")]
    public ImageDisplay? Display { get; set; }

    [Description("Zoom so the whole model (or sheet) fills the picture. Default true, or false with orientation current.")]
    public bool? ZoomToFit { get; set; }

    [Description("The picture's width in pixels, 64 to 4096. Default 1280.")]
    public int? WidthPx { get; set; }

    [Description("The picture's height in pixels, 64 to 4096. Default 960.")]
    public int? HeightPx { get; set; }

    [Description("Faces, edges, features or components to show selected, each a reference exactly as a result gave it or a feature's or component's name. None when absent.")]
    public List<string>? Highlight { get; set; }

    [Description("Full path of the .png to write, in an existing folder. The screenshots folder when absent.")]
    public string? Path { get; set; }

    [Description("Replace the file at path if it exists. Default false.")]
    public bool? Overwrite { get; set; }

    [Description("Return the picture as an image in the tool's result. Default true; false gives the path only, for a picture meant for a report.")]
    public bool? Inline { get; set; }
}

[Description("The picture document.screenshot wrote, as read back from disk.")]
public sealed class DocumentScreenshotResult
{
    [Required]
    [Description("The document pictured, as it is afterwards: same path; its unsaved-changes flag the same unless marked_dirty.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [InlineImage]
    [Description("The PNG written.")]
    public string Path { get; set; } = "";

    [Description("Its width in pixels.")]
    public int WidthPx { get; set; }

    [Description("Its height in pixels.")]
    public int HeightPx { get; set; }

    [Description("Its size in bytes.")]
    public long Bytes { get; set; }

    [Description("A part or assembly: the orientation pictured (front … trimetric, a named view, or current). Absent for a drawing.")]
    public string? Orientation { get; set; }

    [Description("A part or assembly: the display style pictured. Absent for a drawing, and for current when the user's style is not one of these.")]
    public ImageDisplay? Display { get; set; }

    [Description("A drawing: the sheet pictured.")]
    public string? Sheet { get; set; }

    [Description("True when the picture was zoomed to fit.")]
    public bool ZoomedToFit { get; set; }

    [Required]
    [Description("The background the check compared against, read down the left edge: #rrggbb, or #rrggbb-#rrggbb from top to bottom for a gradient.")]
    public string Background { get; set; } = "";

    [Description("The share of the picture's pixels that differ from the background, 0 to 1.")]
    public double ContentShare { get; set; }

    [Description("The larger of the width and height shares of the box those pixels fill, 0 to 1.")]
    public double SpanShare { get; set; }

    [Required]
    [Description("The references shown selected, as given.")]
    public List<string> Highlighted { get; set; } = new List<string>();

    [Description("True when taking the picture marked a document that had no unsaved changes as having them. It was not saved to clear it.")]
    public bool MarkedDirty { get; set; }

    [Required]
    [Description("What was changed for the picture and put back afterwards (view, display, sheet, selection, active document).")]
    public List<string> Restored { get; set; } = new List<string>();

    [Required]
    [Description("Each check made on the file and the document, and what it found.")]
    public List<string> Checks { get; set; } = new List<string>();
}
