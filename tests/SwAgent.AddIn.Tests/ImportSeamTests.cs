using System.IO;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>The fakes behind file.import and sketch.import_dxf answer as SOLIDWORKS does (design 1125).</summary>
public class ImportSeamTests
{
    [Fact]
    public void An_import_is_a_new_active_never_saved_document()
    {
        var sw = new FakeSolidWorks();
        var outcome = sw.Import(@"C:\in\block.step");
        var doc = Assert.IsType<FakeDocument>(outcome.Document);
        Assert.Same(doc, sw.ActiveDoc());
        Assert.Null(doc.Info().Path);
        Assert.Equal("block", doc.Info().Title);
        Assert.True(doc.Info().Dirty);
        Assert.Equal(1, doc.SolidBodyCount());
        Assert.Single(doc.Features(), f => f.Type == "BaseBody");
        Assert.Equal(@"C:\in\block.step", sw.Imported.Single().Path);
    }

    [Fact]
    public void Bodies_report_solid_or_surface_and_their_faults()
    {
        var doc = Imports.Part("skin", solids: 1, surfaces: 2);
        Assert.Equal(new[] { true, false, false }, doc.BodyChecks().Select(b => b.Solid).ToArray());
        doc.BodyCheckList[0] = new BodyCheck("Imported1", true, 3);
        Assert.Equal(3, doc.BodyChecks()[0].Faults);
        var plain = FakeDocument.Part("plain");
        plain.Bodies = 2;
        Assert.Equal(2, plain.BodyChecks().Count(b => b.Solid));
    }

    [Fact]
    public void An_imported_assembly_holds_its_never_saved_parts()
    {
        var asm = Imports.Assembly("pair", components: 2);
        var components = asm.Asm!.Components(false);
        Assert.Equal(2, components.Count);
        var part = asm.Asm.ModelOf(components[0])!;
        Assert.Null(part.Info().Path);
        Assert.Equal(1, part.SolidBodyCount());
    }

    [Fact]
    public void A_DXF_comes_in_as_a_sketch_in_millimetres_at_its_origin()
    {
        string path = Path.Combine(Path.GetTempPath(), "swagent-tests", "seam-plate.dxf");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, DxfText.Of(1, DxfText.Line(0, 0, 1, 0), DxfText.Circle(0.5, 0.5, 0.25)));
        var doc = FakeDocument.Part("plate");
        var front = doc.StandardPlane(0)!;
        var sketch = doc.InsertDxf(front, path, DxfUnits.In, new Point2(10, 0))!;
        var c = doc.ReadSketch(sketch);
        var line = c.Segments.Single(s => s.Kind == SketchSegmentKind.Line);
        Assert.Equal(10, line.Start!.X, 9);
        Assert.Equal(35.4, line.End!.X, 9);
        Assert.Equal(6.35, c.Segments.Single(s => s.Kind == SketchSegmentKind.Circle).RadiusMm!.Value, 9);
        Assert.Same(front, doc.Sketches.Single().On);
        doc.DxfInsertMakesNothing = true;
        Assert.Null(doc.InsertDxf(front, path, DxfUnits.In, new Point2(0, 0)));
    }
}
