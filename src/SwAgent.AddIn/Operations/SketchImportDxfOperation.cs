using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// sketch.import_dxf (design 1125, DXF into a sketch): a DXF read by swmcp (<see cref="DxfFile"/>, INSERTs expanded),
/// brought into a new sketch by SOLIDWORKS, and the sketch read back and checked against that reading
/// (<see cref="DxfSketchCheck"/>). A model change: any failure deletes the new sketch and leaves the part as it was.
/// </summary>
public sealed class SketchImportDxfOperation : ModelChangeOperation<SketchImportDxfRequest, SketchImportDxfResult>
{
    public SketchImportDxfOperation(AddInServices services)
        : base(services)
    {
    }

    /// <summary>What the DXF holds and how it was placed, for Check (one request runs at a time).</summary>
    DxfFile? _dxf;
    double _mmPerUnit;
    Point2 _origin = new Point2();

    protected override string? DocumentOf(SketchImportDxfRequest request) => request.Document;

    protected override SketchImportDxfResult Change(ISwDocument doc, SketchImportDxfRequest request, ModelTransaction tx, IOperationContext context)
    {
        string path = PathRules.Existing(request.Path, "path", ".dxf");
        DxfFile dxf;
        try
        {
            dxf = DxfFile.Read(path, expandInserts: true);
        }
        catch (FormatException e)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument, $"path: {path} cannot be read as an ASCII DXF: {e.Message}", new JsonObject { ["field"] = "path" });
        }
        if (dxf.Lines + dxf.Arcs + dxf.Circles + dxf.Splines + dxf.Ellipses == 0)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"path: {path} has no lines, arcs, circles, splines or ellipses to bring in{(dxf.Skipped.Count == 0 ? "" : $" (only {string.Join(", ", DxfSketchCheck.Skipped(dxf))})")}",
                new JsonObject { ["field"] = "path" });
        }
        var (units, from) = UnitsOf(dxf, request.Units);
        if (request.Name != null) Sketches.CheckNewName(doc, request.Name, "name");
        var (on, kind) = Services.References.Resolve(doc, request.On, "on", ReferenceKind.Plane, ReferenceKind.Face);
        if (kind == ReferenceKind.Face && doc.Describe(on).Geometry != GeometryType.Plane)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument, $"on: a sketch needs a plane or a planar face, and this is a {WireNames.ForEnum(doc.Describe(on).Geometry)} face",
                new JsonObject { ["field"] = "on" });
        }
        _dxf = dxf;
        _mmPerUnit = MmPer(units);
        _origin = request.Origin ?? new Point2(0, 0);

        var sketch = InsertAtOrigin(doc, on, path, units)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS made no sketch from {path}", new JsonObject { ["path"] = path });
        var made = new CreatedItem { Name = doc.ReadSketch(sketch).Name, Kind = ReferenceKind.Sketch };
        tx.Made(made, () =>
        {
            doc.DeleteFeature(sketch);
            doc.Rebuild(false);
        });
        if (request.Name != null) doc.RenameSketch(sketch, request.Name);
        var contents = doc.ReadSketch(sketch);
        made.Name = contents.Name;
        var measured = DxfSketchCheck.Measure(Segments(contents));
        var result = new SketchImportDxfResult
        {
            Sketch = Sketches.Summary(Services.References, doc, contents),
            Units = units,
            UnitsFrom = from,
            Expected = DxfSketchCheck.Counts(dxf),
            Measured = measured.Counts,
            ExpectedExtents = DxfSketchCheck.Box(DxfSketchCheck.Expected(dxf, _mmPerUnit, _origin)),
            MeasuredExtents = DxfSketchCheck.Box(measured.Extents),
            ClosedContours = measured.ClosedContours,
            OpenEnds = measured.OpenEnds,
            Skipped = DxfSketchCheck.Skipped(dxf),
        };
        made.Reference = result.Sketch.Reference;
        context.Log.Info($"sketch.import_dxf: {path} in {WireNames.ForEnum(units)} ({from}) as {contents.Name}: {measured.Counts}");
        return result;
    }

    /// <summary>
    /// The DXF brought in with its origin at the request's origin. SOLIDWORKS 2027 SP0 ignored the position asked of it
    /// (10.B live run: the inch plate asked at (5, 5) came in at 0, 0), so for an origin a copy of the DXF moved by it (in
    /// the DXF's units) is brought in instead, then deleted; the extents check proves where it landed. The file's bytes
    /// are kept as they are (ISO-8859-1 both ways), apart from the moved coordinates.
    /// </summary>
    object? InsertAtOrigin(ISwDocument doc, object on, string path, DxfUnits units)
    {
        if (_origin.X == 0 && _origin.Y == 0) return doc.InsertDxf(on, path, units);
        var bytes = System.Text.Encoding.GetEncoding(28591);
        string moved = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"swmcp-dxf-{Guid.NewGuid():N}.dxf");
        System.IO.File.WriteAllText(moved, DxfShift.Translate(System.IO.File.ReadAllText(path, bytes), _origin.X / _mmPerUnit, _origin.Y / _mmPerUnit), bytes);
        try
        {
            return doc.InsertDxf(on, moved, units);
        }
        finally
        {
            try { System.IO.File.Delete(moved); } catch (System.IO.IOException) { }
        }
    }

    /// <summary>The sketch is on the plane or face asked, solved, and holds the DXF's lines, arcs and circles where the DXF has them.</summary>
    protected override void Check(ISwDocument doc, SketchImportDxfRequest request, SketchImportDxfResult result)
    {
        var dxf = _dxf ?? throw new InvalidOperationException("sketch.import_dxf was checked without being run");
        var sketch = doc.FeatureByName(result.Sketch.Name)
            ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"the sketch {result.Sketch.Name} is not in the part after the import", new JsonObject { ["check"] = "sketch" });
        var contents = doc.ReadSketch(sketch);
        var (on, _) = Services.References.Resolve(doc, request.On, "on", ReferenceKind.Plane, ReferenceKind.Face);
        var normal = doc.Describe(on).Normal;
        if (normal != null)
        {
            double dot = Math.Abs(normal.X * contents.Normal.X + normal.Y * contents.Normal.Y + normal.Z * contents.Normal.Z);
            if (dot < 0.9999)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed, $"{contents.Name} is not on {request.On}: its normal is {contents.Normal}, the plane's {normal}",
                    new JsonObject { ["check"] = "plane", ["expected"] = normal.ToString(), ["measured"] = contents.Normal.ToString() });
            }
            result.Checks.Add($"{contents.Name} lies on {request.On}");
        }
        Sketches.CheckSolved(contents);
        var measured = DxfSketchCheck.Measure(Segments(contents));
        result.Checks.AddRange(DxfSketchCheck.Compare(dxf, _mmPerUnit, _origin, measured, contents.Name));
        result.Checks.Add($"{measured.ClosedContours} closed contours, {measured.OpenEnds} open ends");
    }

    static System.Collections.Generic.List<ProfileSegment> Segments(SketchContents c) =>
        c.Segments.Where(s => !s.Construction).Select(s => new ProfileSegment(s.Kind, s.Start, s.End, s.Center, s.RadiusMm, s.LengthMm)).ToList();

    /// <summary>The units the DXF is read in, and where they came from; invalid_argument for a DXF without units and none given.</summary>
    static (DxfUnits Units, string From) UnitsOf(DxfFile dxf, DxfUnits? asked)
    {
        DxfUnits? own = dxf.Units switch
        {
            1 => DxfUnits.In,
            2 => DxfUnits.Ft,
            4 => DxfUnits.Mm,
            5 => DxfUnits.Cm,
            6 => DxfUnits.M,
            _ => null,
        };
        if (asked != null) return (asked.Value, own == null ? "request" : own == asked ? "file" : "request_over_file");
        if (own != null) return (own.Value, "file");
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"units: the DXF has no units ($INSUNITS {(dxf.Units == null ? "absent" : dxf.Units.Value.ToString())}{(dxf.Units is int u && u != 0 ? ", which swmcp does not read" : "")}), so its size is unknown; give units (mm, cm, m, in or ft) for what it was drawn in",
            new JsonObject { ["field"] = "units", ["insunits"] = dxf.Units });
    }

    static double MmPer(DxfUnits units) => units switch
    {
        DxfUnits.Cm => 10,
        DxfUnits.M => 1000,
        DxfUnits.In => 25.4,
        DxfUnits.Ft => 304.8,
        _ => 1,
    };
}
