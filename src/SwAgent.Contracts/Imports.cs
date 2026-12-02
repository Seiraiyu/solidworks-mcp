using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("The neutral format file.import reads.")]
public enum ImportFormat
{
    [Description("STEP (.step, .stp).")]
    Step,

    [Description("IGES (.igs, .iges).")]
    Iges,
}

[Description("A length unit a DXF is drawn in.")]
public enum DxfUnits
{
    [Description("Millimetres.")]
    Mm,

    [Description("Centimetres.")]
    Cm,

    [Description("Metres.")]
    M,

    [Description("Inches.")]
    In,

    [Description("Feet.")]
    Ft,
}

[Operation("file.import", typeof(FileImportResult))]
[Description("Imports a STEP or IGES file as a new SOLIDWORKS part or assembly, made active; the agent owns it, so document.close may close it. The file is read first: a STEP file with assembly structure (NEXT_ASSEMBLY_USAGE_OCCURRENCE) becomes an assembly whose components are new parts, anything else a part (multi-body when the file has several bodies). For the call, 3D Interconnect is off (the result is a native document with Imported features, not a link to the file), the default templates are used without asking, import diagnostics are not run or offered, and surfaces are knitted into solids where they close; those preferences are put back afterwards. save_as saves the new document at once (an assembly's components first, each as <component>.SLDPRT in folder, default save_as's folder; refused before anything is imported if one of those files exists). Without save_as nothing is saved: save an imported assembly's components with document.save_as before the assembly. Checked against the file: the document is of the type the file implies with no rebuild errors; its solid bodies equal the file's (STEP MANIFOLD_SOLID_BREP and BREP_WITH_VOIDS, IGES type 186; an IGES of surfaces only must give at least one body); an assembly's components, nested ones included, equal the file's occurrences, each part with a body. Surface bodies, body faults (IBody2.Check3) and bodies left as surfaces are warnings, since the geometry is the file's. The result gives the bounding box (mm) and volume (mm³), and the file's own units. A count that does not match is verification_failed, and the new document is closed without saving. The file is never written. A file that is not the format its extension says is invalid_argument before SOLIDWORKS is called.")]
public sealed class FileImportRequest
{
    [Required]
    [Description("Full path of the .step, .stp, .igs or .iges file to import.")]
    public string Path { get; set; } = "";

    [Description("step or iges. Default: what the extension says.")]
    public ImportFormat? Format { get; set; }

    [Description("Full path of the .SLDPRT (a part) or .SLDASM (an assembly) to save the new document to, in an existing folder; refused if the file exists. Not saved when absent.")]
    public string? SaveAs { get; set; }

    [Description("An assembly with save_as: the existing folder each component is saved to as <component>.SLDPRT. Default: save_as's folder.")]
    public string? Folder { get; set; }
}

[Description("What file.import counted in the file before importing it.")]
public sealed class ImportFileFacts
{
    [Description("STEP: the FILE_SCHEMA. Absent for IGES.")]
    public string? Schema { get; set; }

    [Description("Solid bodies the file holds: STEP MANIFOLD_SOLID_BREP and BREP_WITH_VOIDS, IGES type 186.")]
    public int Solids { get; set; }

    [Description("STEP: SHELL_BASED_SURFACE_MODEL entities. IGES: trimmed and bounded surfaces (types 143, 144), each one face.")]
    public int Surfaces { get; set; }

    [Description("STEP: NEXT_ASSEMBLY_USAGE_OCCURRENCE entities, one per component placed, nested ones included. 0 for IGES.")]
    public int Occurrences { get; set; }

    [Description("The file's length unit as it names it (STEP: mm, m, INCH…; IGES: its units flag's name). Absent when it names none.")]
    public string? Unit { get; set; }

    [Description("Millimetres per that unit; absent when it is not one swmcp reads. The imported geometry is always reported in mm.")]
    public double? MmPerUnit { get; set; }
}

[Description("The document file.import made, checked against the file.")]
public sealed class FileImportResult
{
    [Required]
    [Description("The new document, active. It has no path unless save_as saved it.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Description("The format read.")]
    public ImportFormat Format { get; set; }

    [Required]
    [Description("What the file holds, as read before importing it.")]
    public ImportFileFacts File { get; set; } = new ImportFileFacts();

    [Description("Solid bodies in the new part, or in an assembly's parts, each part once however many components use it (as the file holds them).")]
    public int SolidBodies { get; set; }

    [Description("Surface bodies, likewise; reported, not compared.")]
    public int SurfaceBodies { get; set; }

    [Description("A part: its Imported features (one per body SOLIDWORKS made).")]
    public int ImportedFeatures { get; set; }

    [Description("An assembly: its components, nested ones included.")]
    public int Components { get; set; }

    [Description("The model's bounding box, mm; absent when it has no solid body.")]
    public Box3? Box { get; set; }

    [Description("The model's solid volume, mm³; 0 when it has no solid body.")]
    public double VolumeMm3 { get; set; }

    [Required]
    [Description("What save_as saved, an assembly's components first; empty when nothing was saved.")]
    public List<SavedFile> Saved { get; set; } = new List<SavedFile>();

    [Description("When the new document is unsaved: how to save it.")]
    public string? Advice { get; set; }

    [Required]
    [Description("The preferences set for the import and put back, as name = value.")]
    public List<string> Preferences { get; set; } = new List<string>();

    [Required]
    [Description("What SOLIDWORKS warned about, and each body with faults or left as surfaces where the file had a solid.")]
    public List<string> Warnings { get; set; } = new List<string>();

    [Required]
    [Description("Each check made and what it found.")]
    public List<string> Checks { get; set; } = new List<string>();
}

[Operation("sketch.import_dxf", typeof(SketchImportDxfResult))]
[Description("Brings a DXF's 2D geometry into a new sketch of a part, on a plane or a planar face, ready for feature.extrude. The DXF's units are its $INSUNITS; a DXF without units ($INSUNITS 0 or absent) is refused unless units is given, and units given override the file's (the result says so). origin is where the DXF's own origin lands in the sketch. A model change: refused while you are editing a sketch or have a command open (busy, user_editing), and on any failure the new sketch is deleted and the part is as it was. Checked against swmcp's own reading of the DXF (INSERT blocks expanded through their transforms, polyline bulges as arcs): the sketch is on the plane or face asked with no sketch errors; the extents of its lines, arcs and circles equal the DXF's, converted to mm and moved by origin, within 0.01 mm; its lines, arcs and circles are as many as the DXF's (a polyline counts as its segments); splines and ellipses are counted, not compared, since SOLIDWORKS may refit them; text, dimensions, hatches and points are reported as skipped. The result gives the sketch's closed contours, which is what an extrude needs. A binary DXF and DWG are refused (they cannot be read to check them). An assembly or drawing is wrong_document_type.")]
public sealed class SketchImportDxfRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT, part.SLDDRW), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("Full path of the ASCII .dxf to bring in.")]
    public string Path { get; set; } = "";

    [Required]
    [Description("The plane or planar face to sketch on: front, top, right, a plane's name, or a reference exactly as a result gave it.")]
    public string On { get; set; } = "";

    [Description("The new sketch's name. SOLIDWORKS names it when absent.")]
    public string? Name { get; set; }

    [Description("mm, cm, m, in or ft. Required for a DXF without units; overrides the DXF's $INSUNITS when given.")]
    public DxfUnits? Units { get; set; }

    [Description("Where the DXF's origin lands in the sketch, mm. Default (0, 0).")]
    public Point2? Origin { get; set; }
}

[Description("How many of each kind of curve a DXF or a sketch holds.")]
public sealed class ProfileCounts
{
    [Description("Lines, a polyline's straight segments included.")]
    public int Lines { get; set; }

    [Description("Arcs, a polyline's bulges included.")]
    public int Arcs { get; set; }

    [Description("Circles.")]
    public int Circles { get; set; }

    [Description("Splines; counted, not compared.")]
    public int Splines { get; set; }

    [Description("Ellipses and elliptical arcs; counted, not compared.")]
    public int Ellipses { get; set; }

    public override string ToString() => $"{Lines} lines, {Arcs} arcs, {Circles} circles, {Splines} splines, {Ellipses} ellipses";
}

[Description("A rectangle in a sketch, mm.")]
public sealed class SketchBox
{
    [Required]
    [Description("The corner with the smallest coordinates.")]
    public Point2 Min { get; set; } = new Point2();

    [Required]
    [Description("The corner with the largest coordinates.")]
    public Point2 Max { get; set; } = new Point2();
}

[Description("The sketch sketch.import_dxf made, checked against the DXF.")]
public sealed class SketchImportDxfResult : IModelChangeResult
{
    [Required]
    [Description("The evidence: the sketch made, and the part after it.")]
    public ModelChange Change { get; set; } = new ModelChange();

    [Required]
    [Description("The new sketch.")]
    public SketchSummary Sketch { get; set; } = new SketchSummary();

    [Description("The units the DXF was read in.")]
    public DxfUnits Units { get; set; }

    [Required]
    [Description("Where they came from: file ($INSUNITS), request (the DXF had none), or request_over_file (units given and the DXF's differ).")]
    public string UnitsFrom { get; set; } = "";

    [Required]
    [Description("What the DXF holds, read by swmcp.")]
    public ProfileCounts Expected { get; set; } = new ProfileCounts();

    [Required]
    [Description("What the sketch holds, read back from SOLIDWORKS (construction geometry left out).")]
    public ProfileCounts Measured { get; set; } = new ProfileCounts();

    [Description("The extents of the DXF's lines, arcs and circles in the sketch, mm (converted and moved by origin).")]
    public SketchBox? ExpectedExtents { get; set; }

    [Description("The extents of the sketch's lines, arcs and circles, mm.")]
    public SketchBox? MeasuredExtents { get; set; }

    [Description("Closed contours in the sketch: loops of segments end to end, and circles. An extrude needs at least one.")]
    public int ClosedContours { get; set; }

    [Description("Segment ends no other segment meets: an open contour has two.")]
    public int OpenEnds { get; set; }

    [Required]
    [Description("DXF entities that are not curves (TEXT, MTEXT, DIMENSION, HATCH, POINT…), as type × count; reported, not compared.")]
    public List<string> Skipped { get; set; } = new List<string>();

    [Required]
    [Description("Each check made and what it found.")]
    public List<string> Checks { get; set; } = new List<string>();
}
