using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>
/// The model I/O suite's import cases (design 1125, Testing; plan 10.B, cases 10 to 19). The STEP and IGES files are
/// written from case 2's block and assembly by export.part, export.assembly and (IGES) api.call's SaveAs4, so their
/// geometry is known exactly; the inch STEP is the block's STEP with its length unit made INCH, so it must come in 25.4
/// times bigger. The DXFs are written here. Every import that is not saved is closed again, discarded, in its own case.
/// </summary>
public sealed partial class ModelIoSuite
{
    /// <summary>The preferences file.import sets for the call, by id: toggles, then integers.</summary>
    static readonly long[] ImportToggles = { 691, 111, 291, 639, 686 };

    static readonly long[] ImportIntegers = { 577, 579, 205, 580 };

    string Scratch(string name) => Path.Combine(_run.Guard.ScratchDirectory, name);

    async Task<string> Preferences()
    {
        var values = new List<string>();
        foreach (long id in ImportToggles)
            values.Add($"t{id}={(await Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "app", Member = "GetUserPreferenceToggle", Args = new List<object?> { id } })).Result}");
        foreach (long id in ImportIntegers)
            values.Add($"i{id}={(await Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest { Target = "app", Member = "GetUserPreferenceIntegerValue", Args = new List<object?> { id } })).Result}");
        return string.Join(" ", values);
    }

    /// <summary>file.import, timed, with the import preferences read before and after (they must be the user's again) and no dialog left.</summary>
    async Task<FileImportResult> Import(string @case, FileImportRequest request)
    {
        string before = await Preferences();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await Call<FileImportRequest, FileImportResult>(request);
        Made[@case + "_ms"] = clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(before, await Preferences());
        Assert.Null((await _run.AddinStateAsync()).Dialog);
        return result;
    }

    async Task Discard(string document)
    {
        var closed = await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = document, Discard = true });
        Assert.True(closed.Discarded || !closed.Closed.Dirty);
    }

    /// <summary>
    /// Runs an import case's body, then, pass or fail, closes without saving every document the case left open that it
    /// made: one never saved (an import) or saved in the run's scratch folder. In the 10.B live run a failed case 10 left
    /// its import open, and every later case stopped on it. A document the user opened meanwhile is left alone.
    /// </summary>
    async Task<string> ClosingImports(Func<Task<string>> body)
    {
        var before = new HashSet<string>((await _run.AddinStateAsync()).Documents.Select(d => d.Path ?? d.Title), StringComparer.OrdinalIgnoreCase);
        try
        {
            return await body();
        }
        finally
        {
            foreach (var d in (await _run.AddinStateAsync()).Documents)
            {
                if (before.Contains(d.Path ?? d.Title)) continue;
                bool ours = string.IsNullOrEmpty(d.Path)
                    || d.Path!.StartsWith(_run.Guard.ScratchDirectory.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                if (!ours) continue;
                try
                {
                    await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = d.Path ?? d.Title, Discard = true, UsersDocument = true });
                    _run.Say($"closed the case's own {d.Title} unsaved");
                }
                catch (Exception e)
                {
                    _run.Say($"could not close the case's own {d.Title}: {e.Message}");
                }
            }
        }
    }

    async Task<double> Volume(string document) => (await Call<ModelMassRequest, ModelMassResult>(new ModelMassRequest { Document = document })).VolumeMm3;

    async Task<Box3> Box(string document) => (await Call<ModelBoundingBoxRequest, ModelBoundingBoxResult>(new ModelBoundingBoxRequest { Document = document, Precise = true })).Box!;

    static void Near(Box3 expected, Box3 measured, double tolerance, double scale = 1)
    {
        Assert.Equal(expected.Min.X * scale, measured.Min.X, tolerance);
        Assert.Equal(expected.Min.Y * scale, measured.Min.Y, tolerance);
        Assert.Equal(expected.Min.Z * scale, measured.Min.Z, tolerance);
        Assert.Equal(expected.Max.X * scale, measured.Max.X, tolerance);
        Assert.Equal(expected.Max.Y * scale, measured.Max.Y, tolerance);
        Assert.Equal(expected.Max.Z * scale, measured.Max.Z, tolerance);
    }

    static string Said(FileImportResult r) =>
        $"{r.Document.Title} ({WireNames.ForEnum(r.Document.Type)}): file {r.File.Solids} solids, {r.File.Surfaces} surfaces, {r.File.Occurrences} occurrences, unit {r.File.Unit ?? "none"}; " +
        $"{r.SolidBodies} solid and {r.SurfaceBodies} surface bodies, {r.ImportedFeatures} Imported features, {r.Components} components, {r.VolumeMm3:0.###} mm³; warnings [{string.Join("; ", r.Warnings)}]; {string.Join("; ", r.Checks)}";

    [SkippableFact, Step(10)]
    public Task The_blocks_STEP_comes_back_as_the_block() => _run.CaseAsync(10, "export.part of the block to STEP AP214, file.import of it: a part with one solid and an Imported feature, its volume and precise box the block's within 0.001 mm³ and 0.001 mm, the import preferences the user's again, no dialog; closed, discarded", () => ClosingImports(async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string step = Scratch("block-export.step");
        await Call<ExportPartRequest, ExportPartResult>(new ExportPartRequest { Document = Block, Path = step, Format = ExportFormat.Step, Overwrite = true });
        var result = await Import("import_step", new FileImportRequest { Path = step });
        Assert.Equal(DocumentType.Part, result.Document.Type);
        Assert.Equal(1, result.File.Solids);
        Assert.Equal("mm", result.File.Unit);
        Assert.Equal(1, result.SolidBodies);
        Assert.True(result.ImportedFeatures >= 1);
        Assert.Equal(await Volume(Block), await Volume(result.Document.Title), 3);
        Near(await Box(Block), await Box(result.Document.Title), 0.001);
        await Discard(result.Document.Title);
        return Said(result) + $"; {Made["import_step_ms"]} ms";
    }));

    [SkippableFact, Step(11)]
    public Task The_blocks_IGES_comes_back_as_one_solid() => _run.CaseAsync(11, "the block written as IGES through api.call (SaveAs4, a copy), file.import of it: one solid knitted from the file's surfaces, the block's volume within 1e-5 of it (IGES surfaces are not exact); closed, discarded", () => ClosingImports(async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string iges = Scratch("block-export.igs");
        if (File.Exists(iges)) File.Delete(iges);
        // swSaveAsCurrentVersion 0; swSaveAsOptions_Silent 1 | swSaveAsOptions_Copy 2. IModelDoc2.SaveAs4, not
        // Extension.SaveAs3: SaveAs3's ExportData and AdvancedSaveAsOptions are typed object, so api.call passes null
        // as an empty VARIANT, which SOLIDWORKS 2027 SP0 refused with DISP_E_TYPEMISMATCH (10.B live run).
        await Call<ApiCallRequest, ApiCallResult>(new ApiCallRequest
        {
            Target = "document", Document = Block, Member = "SaveAs4", Rebuild = false,
            Args = new List<object?> { iges, 0L, 3L, 0L, 0L },
        });
        Assert.True(File.Exists(iges), $"SaveAs4 wrote no {iges}");
        var result = await Import("import_iges", new FileImportRequest { Path = iges });
        Assert.Equal(ImportFormat.Iges, result.Format);
        Assert.Equal(1, result.SolidBodies);
        // 10.B live run, SOLIDWORKS 2027 SP0: 46429.335 mm³ for the block's 46429.204 (2.8e-6), the hole's cylinder refitted
        // through IGES; the STEP of case 10 is exact. 1e-5 of the volume is well above that and far below a lost feature.
        double block = await Volume(Block);
        Assert.True(Math.Abs(result.VolumeMm3 - block) <= 1e-5 * block, $"the IGES import's volume {result.VolumeMm3:0.###} mm³ is not within 1e-5 of the block's {block:0.###} mm³");
        Made["iges_volume_error"] = ((result.VolumeMm3 - block) / block).ToString("0.0e0", CultureInfo.InvariantCulture);
        await Discard(result.Document.Title);
        return Said(result) + $"; volume {result.VolumeMm3 - block:+0.###;-0.###} mm³ from the block's ({Made["iges_volume_error"]})";
    }));

    [SkippableFact, Step(12)]
    public Task An_inch_STEP_comes_in_25_4_times_bigger() => _run.CaseAsync(12, "case 10's STEP with its length unit made INCH (CONVERSION_BASED_UNIT 25.4 mm), file.import of it: unit INCH, the precise box 25.4 times the block's within 0.01 mm; closed, discarded", () => ClosingImports(async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string mm = File.ReadAllText(Scratch("block-export.step"));
        var unit = new Regex(@"#(\d+)\s*=\s*\(\s*LENGTH_UNIT\s*\(\s*\)\s*NAMED_UNIT\s*\(\s*\*\s*\)\s*SI_UNIT\s*\(\s*\.MILLI\.\s*,\s*\.METRE\.\s*\)\s*\)\s*;");
        var m = unit.Match(mm);
        Assert.True(m.Success, "case 10's STEP has no millimetre length unit to change");
        // Every millimetre LENGTH_UNIT becomes INCH: SOLIDWORKS 2027 writes two representation contexts, each with its own,
        // in either order (10.B live run), so changing only the first sometimes left the solid's context in mm.
        int n = 0;
        string inch = unit.Replace(mm, u =>
        {
            int k = 990000 + 10 * n++;
            return $"#{u.Groups[1].Value} = ( CONVERSION_BASED_UNIT ( 'INCH', #{k + 1} ) LENGTH_UNIT ( ) NAMED_UNIT ( #{k + 2} ) );\r\n" +
                $"#{k + 1} = LENGTH_MEASURE_WITH_UNIT ( LENGTH_MEASURE ( 25.4 ), #{k + 3} ) ;\r\n" +
                $"#{k + 2} = DIMENSIONAL_EXPONENTS ( 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 ) ;\r\n" +
                $"#{k + 3} = ( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .MILLI., .METRE. ) );";
        });
        Made["inch_units_changed"] = n.ToString(CultureInfo.InvariantCulture);
        string path = Scratch("block-inch.step");
        File.WriteAllText(path, inch);
        var result = await Import("import_inch", new FileImportRequest { Path = path });
        Assert.Equal("INCH", result.File.Unit);
        Assert.Equal(25.4, result.File.MmPerUnit);
        Near(await Box(Block), await Box(result.Document.Title), 0.01, scale: 25.4);
        await Discard(result.Document.Title);
        return Said(result) + $"; {n} length units made INCH";
    }));

    [SkippableFact, Step(13)]
    public Task The_assemblys_STEP_comes_back_as_an_assembly_of_two() => _run.CaseAsync(13, "export.assembly of the pair to STEP; file.import of it refused while the suite's block.SLDPRT is open (the file names its part block); with the drawing, pair and block closed, file.import of it: an assembly of 2 components, each with a body, the file's one solid counted once (both components use one part, as the file places one B-rep twice); document.save_as of it refused naming its never-saved parts; closed, discarded, its parts unloaded", () => ClosingImports(async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string step = Scratch("pair-export.step");
        await Call<ExportAssemblyRequest, ExportAssemblyResult>(new ExportAssemblyRequest { Document = Assembly, Path = step, Format = ExportFormat.Step, Overwrite = true });
        // 10.B live run: with block.SLDPRT open, SOLIDWORKS bound both of the file's "block" components to it. file.import now
        // refuses that before importing; then the suite closes its own documents so the file's part is made.
        var clash = await Refused(() => Call<FileImportRequest, FileImportResult>(new FileImportRequest { Path = step }));
        Assert.Equal(ErrorCode.InvalidArgument, clash.Code);
        Assert.Contains("block", clash.Message);
        foreach (string own in new[] { Drawing, Assembly, Block })
            await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = own });
        var result = await Import("import_assembly", new FileImportRequest { Path = step });
        Assert.Equal(DocumentType.Assembly, result.Document.Type);
        Assert.Equal(2, result.File.Occurrences);
        Assert.Equal(2, result.Components);
        Assert.Equal(1, result.File.Solids);
        Assert.Equal(1, result.SolidBodies);
        Assert.Contains("document.save_as", result.Advice);
        var refused = await Refused(() => Call<DocumentSaveAsRequest, DocumentSaveResult>(new DocumentSaveAsRequest { Document = result.Document.Title, Path = Scratch("never.SLDASM") }));
        Assert.Equal(ErrorCode.InvalidArgument, refused.Code);
        Assert.False(File.Exists(Scratch("never.SLDASM")));
        Assert.Null((await _run.AddinStateAsync()).Dialog);
        await Discard(result.Document.Title);
        return $"with block open: {clash.Message}; then " + Said(result) + $"; save_as refused: {refused.Message}";
    }));

    [SkippableFact, Step(14)]
    public Task An_imported_part_is_saved_where_asked() => _run.CaseAsync(14, "file.import of case 10's STEP with save_as: the part saved there with no unsaved changes; closed", () => ClosingImports(async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string saveAs = New("block-imported", ".SLDPRT");
        var result = await Import("import_save_part", new FileImportRequest { Path = Scratch("block-export.step"), SaveAs = saveAs });
        Assert.Equal(saveAs, result.Document.Path, StringComparer.OrdinalIgnoreCase);
        Assert.False(result.Document.Dirty);
        Assert.True(File.Exists(saveAs));
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = saveAs });
        return Said(result);
    }));

    [SkippableFact, Step(15)]
    public Task An_imported_assembly_is_saved_with_its_parts() => _run.CaseAsync(15, "file.import of case 13's STEP with save_as and folder: each part saved in the folder before the assembly; a second import into the same folder refused before importing (its parts would be overwritten); closed", () => ClosingImports(async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string folder = Scratch("imported-parts");
        Directory.CreateDirectory(folder);
        string saveAs = New("pair-imported", ".SLDASM");
        var result = await Import("import_save_assembly", new FileImportRequest { Path = Scratch("pair-export.step"), SaveAs = saveAs, Folder = folder });
        foreach (var saved in result.Saved) _run.Guard.Created(saved.Path);
        Assert.Equal(saveAs, result.Saved.Last().Path, StringComparer.OrdinalIgnoreCase);
        Assert.All(result.Saved.Take(result.Saved.Count - 1), s => Assert.Equal(folder, Path.GetDirectoryName(s.Path), StringComparer.OrdinalIgnoreCase));
        Assert.True(result.Saved.Count >= 2, "no part was saved before the assembly");
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = saveAs });
        var refused = await Refused(() => Call<FileImportRequest, FileImportResult>(new FileImportRequest { Path = Scratch("pair-export.step"), SaveAs = Scratch("pair-again.SLDASM"), Folder = folder }));
        Assert.Equal(ErrorCode.InvalidArgument, refused.Code);
        Assert.Equal("folder", (string?)refused.Error.Details!["field"]);
        return Said(result) + $"; saved {string.Join(", ", result.Saved.Select(s => Path.GetFileName(s.Path)))}; again: {refused.Message}";
    }));

    /// <summary>
    /// The plate's DXF: a 100 x 60 rectangle from the origin, a Ø10 hole at (20, 30), and a slot of width 10 from (60, 30)
    /// to (80, 30), drawn in <paramref name="perMm"/> units per mm; $INSUNITS left out when null.
    /// </summary>
    static string PlateDxf(int? insunits, double perMm)
    {
        string N(double mm) => (mm * perMm).ToString("R", CultureInfo.InvariantCulture);
        string Line(double x1, double y1, double x2, double y2) => $"0\r\nLINE\r\n8\r\n0\r\n10\r\n{N(x1)}\r\n20\r\n{N(y1)}\r\n30\r\n0\r\n11\r\n{N(x2)}\r\n21\r\n{N(y2)}\r\n31\r\n0\r\n";
        string Arc(double cx, double cy, double r, int from, int to) => $"0\r\nARC\r\n8\r\n0\r\n10\r\n{N(cx)}\r\n20\r\n{N(cy)}\r\n30\r\n0\r\n40\r\n{N(r)}\r\n50\r\n{from}\r\n51\r\n{to}\r\n";
        var text = new StringBuilder("0\r\nSECTION\r\n2\r\nHEADER\r\n");
        if (insunits != null) text.Append($"9\r\n$INSUNITS\r\n70\r\n{insunits}\r\n");
        text.Append("0\r\nENDSEC\r\n0\r\nSECTION\r\n2\r\nENTITIES\r\n");
        text.Append(Line(0, 0, 100, 0)).Append(Line(100, 0, 100, 60)).Append(Line(100, 60, 0, 60)).Append(Line(0, 60, 0, 0));
        text.Append($"0\r\nCIRCLE\r\n8\r\n0\r\n10\r\n{N(20)}\r\n20\r\n{N(30)}\r\n30\r\n0\r\n40\r\n{N(5)}\r\n");
        text.Append(Line(60, 25, 80, 25)).Append(Line(80, 35, 60, 35)).Append(Arc(80, 30, 5, 270, 90)).Append(Arc(60, 30, 5, 90, 270));
        text.Append("0\r\nENDSEC\r\n0\r\nEOF\r\n");
        return text.ToString();
    }

    /// <summary>The plate extruded 5 mm: (100 x 60 - the hole - the slot) x 5 mm³.</summary>
    static readonly double PlateVolume = (100 * 60 - Math.PI * 25 - (20 * 10 + Math.PI * 25)) * 5;

    string Plate => Path.Combine(_run.Guard.ScratchDirectory, "dxf-plate.SLDPRT");

    [SkippableFact, Step(16)]
    public Task A_millimetre_DXF_comes_in_on_front_and_extrudes_to_the_plate() => _run.CaseAsync(16, "sketch.import_dxf of the plate's mm DXF onto Front of a new part: 6 lines, 2 arcs and 1 circle, extents (0, 0) to (100, 60) within 0.01 mm, 3 closed contours; extruded 5 mm to the plate's volume within 0.01 mm³; no dialog", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string dxf = Scratch("plate-mm.dxf");
        File.WriteAllText(dxf, PlateDxf(4, 1));
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Path = New("dxf-plate", ".SLDPRT") });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await Call<SketchImportDxfRequest, SketchImportDxfResult>(new SketchImportDxfRequest { Document = Plate, Path = dxf, On = "front", Name = "PlateMm" });
        Made["dxf_ms"] = clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture);
        Assert.Equal((6, 2, 1), (result.Measured.Lines, result.Measured.Arcs, result.Measured.Circles));
        Assert.Equal(3, result.ClosedContours);
        Assert.Equal(0, result.OpenEnds);
        Assert.Equal(100, result.MeasuredExtents!.Max.X, 2);
        Assert.Null((await _run.AddinStateAsync()).Dialog);
        var boss = await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = Plate, Sketch = result.Sketch.Name, DepthMm = 5 });
        Made["plate_top"] = boss.Faces.First(f => f.Normal != null && f.Normal.Z > 0.999).Reference!;
        Assert.Equal(PlateVolume, await Volume(Plate), 2);
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Plate });
        return $"{result.Sketch.Name}: {result.Measured}; extents {result.MeasuredExtents.Min} to {result.MeasuredExtents.Max}; {result.ClosedContours} closed contours; {string.Join("; ", result.Checks)}; extruded {PlateVolume:0.###} mm³; {Made["dxf_ms"]} ms";
    });

    [SkippableFact, Step(17)]
    public Task An_inch_DXF_and_a_unitless_one_with_units_come_in_on_the_plates_face() => _run.CaseAsync(17, "sketch.import_dxf onto the plate's top face: the inch DXF ($INSUNITS 1) at origin (5, 5), extents (5, 5) to (105, 65); a unitless DXF refused without units (nothing made) and taken with units mm", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string inch = Scratch("plate-in.dxf");
        File.WriteAllText(inch, PlateDxf(1, 1 / 25.4));
        var result = await Call<SketchImportDxfRequest, SketchImportDxfResult>(new SketchImportDxfRequest { Document = Plate, Path = inch, On = Made["plate_top"], Origin = new Point2(5, 5) });
        Assert.Equal(DxfUnits.In, result.Units);
        Assert.Equal(5, result.MeasuredExtents!.Min.X, 2);
        Assert.Equal(105, result.MeasuredExtents.Max.X, 2);
        string none = Scratch("plate-none.dxf");
        File.WriteAllText(none, PlateDxf(null, 1));
        var tree = await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = Plate });
        var refused = await Refused(() => Call<SketchImportDxfRequest, SketchImportDxfResult>(new SketchImportDxfRequest { Document = Plate, Path = none, On = "top" }));
        Assert.Equal(ErrorCode.InvalidArgument, refused.Code);
        Assert.Equal("units", (string?)refused.Error.Details!["field"]);
        Assert.Equal(tree.Features.Count, (await Call<ModelTreeRequest, ModelTreeResult>(new ModelTreeRequest { Document = Plate })).Features.Count);
        var given = await Call<SketchImportDxfRequest, SketchImportDxfResult>(new SketchImportDxfRequest { Document = Plate, Path = none, On = "top", Units = DxfUnits.Mm });
        Assert.Equal("request", given.UnitsFrom);
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Plate });
        return $"inch on the face: {result.Measured}, extents {result.MeasuredExtents.Min} to {result.MeasuredExtents.Max}; unitless refused: {refused.Message}; with mm: {given.Measured} on {given.Sketch.Name}";
    });

    [SkippableFact, Step(18)]
    public Task The_imports_left_nothing_behind() => _run.CaseAsync(18, "after the import cases: no dialog, no document but the suite's own open, the scoped preference journal gone", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        Assert.Null((await _run.AddinStateAsync()).Dialog);
        string journal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "solidworks-mcp", "export-preferences-journal.json");
        Assert.False(File.Exists(journal), $"{journal} is still there after the imports");
        return "nothing left";
    });

    [SkippableFact, Step(19)]
    public Task The_import_times_are_reported() => _run.CaseAsync(19, "each import's and the DXF's time, for the deadlines (file 120 s, sketch 30 s)", () =>
        Task.FromResult(string.Join(", ", Made.Where(m => m.Key.StartsWith("import_", StringComparison.Ordinal) || m.Key == "dxf_ms").Select(m => $"{m.Key.Substring(0, m.Key.Length - 3)} {m.Value} ms"))));
}
