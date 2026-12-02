using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class SketchImportDxfTests : DocumentTestBase
{
    FakeDocument Plate()
    {
        var doc = Sw.Track(FakeDocument.Part("Plate", PathOf("plate.SLDPRT")));
        doc.MassProperties = new ModelMassResult();
        return doc;
    }

    /// <summary>A 100 x 60 rectangle with a Ø10 hole at (20, 30), in <paramref name="insunits"/> (mm unless scaled).</summary>
    string Dxf(string name, int? insunits, double scale = 1)
    {
        string path = PathOf(name);
        File.WriteAllText(path, DxfText.Plate(insunits, 100 / scale, 60 / scale, 20 / scale, 30 / scale, 5 / scale));
        return path;
    }

    SketchImportDxfResult Import(SketchImportDxfRequest request) => Run(new SketchImportDxfOperation(Services), request);

    [Fact]
    public void A_millimetre_DXF_comes_in_on_front_with_its_counts_extents_and_contours()
    {
        var doc = Plate();
        var result = Import(new SketchImportDxfRequest { Path = Dxf("plate.dxf", 4), On = "front", Name = "Profile" });
        Assert.Equal("Profile", result.Sketch.Name);
        Assert.Equal(DxfUnits.Mm, result.Units);
        Assert.Equal("file", result.UnitsFrom);
        Assert.Equal(4, result.Measured.Lines);
        Assert.Equal(1, result.Measured.Circles);
        Assert.Equal(2, result.ClosedContours);
        Assert.Equal(0, result.OpenEnds);
        Assert.Equal(100, result.MeasuredExtents!.Max.X, 9);
        Assert.Contains("Profile lies on front", result.Checks);
        Assert.Contains("4 lines, 0 arcs and 1 circles, as the DXF has", result.Checks);
        Assert.Equal("Profile", result.Change.Created.Single().Name);
        Assert.Same(doc.StandardPlane(0), doc.DxfInserts.Single().On);
    }

    [Fact]
    public void The_name_is_given_without_opening_the_sketch()
    {
        // 10.B live run, SOLIDWORKS 2027 SP0: EditSketch did not open the sketch InsertDwgOrDxfFile2 made.
        var doc = Plate();
        doc.EditSketchFails = true;
        var result = Import(new SketchImportDxfRequest { Path = Dxf("plate.dxf", 4), On = "front", Name = "PlateMm" });
        Assert.Equal("PlateMm", result.Sketch.Name);
        Assert.Equal("PlateMm", result.Change.Created.Single().Name);
    }

    [Fact]
    public void An_inch_DXF_is_read_in_inches_and_moved_by_origin()
    {
        var doc = Plate();
        var result = Import(new SketchImportDxfRequest { Path = Dxf("plate-in.dxf", 1, scale: 25.4), On = "front", Origin = new Point2(10, -5) });
        Assert.Equal(DxfUnits.In, result.Units);
        Assert.Equal(DxfUnits.In, doc.DxfInserts.Single().Units);
        Assert.Equal(10, result.MeasuredExtents!.Min.X, 9);
        Assert.Equal(110, result.ExpectedExtents!.Max.X, 9);
    }

    [Fact]
    public void Origin_is_applied_even_when_SOLIDWORKS_ignores_the_position()
    {
        // 10.B live run, SOLIDWORKS 2027 SP0: SetPosition was ignored (the inch plate on the face at (5, 5) came in at 0, 0).
        var doc = Plate();
        var result = Import(new SketchImportDxfRequest { Path = Dxf("plate-in.dxf", 1, scale: 25.4), On = "front", Origin = new Point2(5, 5) });
        Assert.Equal(5, result.MeasuredExtents!.Min.X, 9);
        Assert.Equal(5, result.MeasuredExtents.Min.Y, 9);
        Assert.Equal(105, result.MeasuredExtents.Max.X, 9);
        Assert.Equal(65, result.MeasuredExtents.Max.Y, 9);
    }

    [Fact]
    public void A_unitless_DXF_is_refused_without_units_and_read_in_the_units_given()
    {
        Plate();
        string path = Dxf("plate-none.dxf", null);
        var e = Fails(() => Import(new SketchImportDxfRequest { Path = path, On = "front" }));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("units", e.Error.Details!["field"]);
        Assert.Contains("$INSUNITS absent", e.Message);
        var result = Import(new SketchImportDxfRequest { Path = path, On = "front", Units = DxfUnits.Mm });
        Assert.Equal("request", result.UnitsFrom);
    }

    [Fact]
    public void Units_given_over_the_files_are_used_and_said()
    {
        Plate();
        var result = Import(new SketchImportDxfRequest { Path = Dxf("plate-cm.dxf", 5, scale: 25.4), On = "front", Units = DxfUnits.In });
        Assert.Equal("request_over_file", result.UnitsFrom);
        Assert.Equal(100, result.MeasuredExtents!.Max.X, 9);
    }

    [Fact]
    public void Units_SOLIDWORKS_did_not_take_fail_the_extents_and_the_sketch_is_deleted()
    {
        var doc = Plate();
        doc.DxfInsertIgnoresUnits = true;
        var e = Fails(() => Import(new SketchImportDxfRequest { Path = Dxf("plate-in.dxf", 1, scale: 25.4), On = "front" }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("extents", e.Error.Details!["check"]);
        Assert.Empty(doc.Sketches);
    }

    [Fact]
    public void A_dropped_circle_fails_the_counts_and_the_sketch_is_deleted()
    {
        var doc = Plate();
        doc.DxfInsertDropsCircles = true;
        var e = Fails(() => Import(new SketchImportDxfRequest { Path = Dxf("plate.dxf", 4), On = "front" }));
        Assert.Equal("entity_counts", e.Error.Details!["check"]);
        Assert.Empty(doc.Sketches);
    }

    [Fact]
    public void SOLIDWORKS_making_no_sketch_is_operation_failed()
    {
        var doc = Plate();
        doc.DxfInsertMakesNothing = true;
        var e = Fails(() => Import(new SketchImportDxfRequest { Path = Dxf("plate.dxf", 4), On = "front" }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
    }

    [Fact]
    public void Text_only_and_binary_or_DWG_files_are_refused()
    {
        Plate();
        string text = PathOf("note.dxf");
        File.WriteAllText(text, DxfText.Of(4, DxfText.Text("NOTE")));
        Assert.Contains("TEXT × 1", Fails(() => Import(new SketchImportDxfRequest { Path = text, On = "front" })).Message);
        string binary = PathOf("bin.dxf");
        File.WriteAllText(binary, "AutoCAD Binary DXF\r\n");
        Assert.Equal("path", Fails(() => Import(new SketchImportDxfRequest { Path = binary, On = "front" })).Error.Details!["field"]);
        string dwg = PathOf("plate.dwg");
        File.WriteAllText(dwg, "AC1032");
        Assert.Equal("path", Fails(() => Import(new SketchImportDxfRequest { Path = dwg, On = "front" })).Error.Details!["field"]);
    }

    [Fact]
    public void An_assembly_is_the_wrong_document_type()
    {
        Sw.Track(FakeDocument.NewAssembly("Pair", PathOf("pair.SLDASM")));
        var e = Fails(() => Import(new SketchImportDxfRequest { Path = Dxf("plate.dxf", 4), On = "front" }));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
    }

    [Fact]
    public void A_user_editing_a_sketch_makes_it_wait()
    {
        var doc = Plate();
        doc.EditingSketchName = "Sketch9";
        var e = Fails(() => Import(new SketchImportDxfRequest { Path = Dxf("plate.dxf", 4), On = "front" }));
        Assert.Equal(ErrorCode.Busy, e.Code);
        Assert.Empty(doc.DxfInserts);
    }
}
