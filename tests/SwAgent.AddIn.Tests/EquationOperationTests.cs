using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// A block part with configurations Default (active) and Long, a boss whose depth D1@Boss-Extrude1 (40 mm) and draft
/// D2@Boss-Extrude1 (3°) are dimensions, and three equations: the global variable Width = 40mm, D1 driven by it, and the
/// boss's suppression state.
/// </summary>
public class EquationOperationTests : DocumentTestBase
{
    readonly FakeDocument _part;

    public EquationOperationTests()
    {
        _part = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        _part.Configurations.Add("Long");
        _part.Bodies = 1;
        _part.MassProperties = new ModelMassResult { VolumeMm3 = 8000, MassG = 8 };
        var boss = _part.AddFeature("Boss-Extrude1", "Extrusion");
        _part.AddFeatureDimension(boss, "D1@Boss-Extrude1", 40, angle: false);
        _part.AddFeatureDimension(boss, "D2@Boss-Extrude1", 3, angle: true);
        _part.AddEquationText("\"Width\" = 40mm", global: true);
        _part.AddEquationText("\"D1@Boss-Extrude1\" = \"Width\"");
        _part.AddEquationText("\"Boss-Extrude1\" = \"unsuppressed\"");
        _part.SolveEquations();
        _part.EquationCalls.Clear();
    }

    string Block => _part.Document.Path!;

    double D1 => _part.FeatureDimensions.Single(d => d.FullName == "D1@Boss-Extrude1").Value;

    EquationListResult List(string? document = null) => Run(new EquationListOperation(Services), new EquationListRequest { Document = document ?? Block });

    [Fact]
    public void Lists_every_equation_in_order_with_its_kind_target_and_value()
    {
        var r = List();
        Assert.Equal(new[] { EquationKind.GlobalVariable, EquationKind.Dimension, EquationKind.Suppression }, r.Equations.Select(e => e.Kind));
        Assert.Equal(new[] { "Width", "D1@Boss-Extrude1", "Boss-Extrude1" }, r.Equations.Select(e => e.Target));
        var d = r.Equations[1];
        Assert.Equal((40.0, "mm", "\"Width\""), (d.Value!.Value, d.Unit, d.Expression));
        Assert.Equal((40.0, (string?)null), (r.Equations[0].Value!.Value, r.Equations[0].Unit));
        Assert.Equal("unsuppressed", r.Equations[2].State);
        Assert.Null(r.Equations[2].Value);
        Assert.Equal(("mm", "deg"), (r.LengthUnit, r.AngleUnit));
        Assert.All(r.Equations, e => Assert.True(e.AllConfigurations && !e.Suppressed && e.Error == null));
        Assert.Null(r.LinkedFile);
    }

    [Fact]
    public void An_inch_part_reports_its_unit_and_its_dimensions_still_in_mm()
    {
        _part.LengthUnit = "in";
        _part.SolveEquations();
        var r = List();
        Assert.Equal("in", r.LengthUnit);
        Assert.Equal(40 / 25.4, r.Equations[0].Value!.Value, 9);
        Assert.Equal(40, r.Equations[1].Value!.Value, 9);
    }

    [Fact]
    public void An_assembly_is_listed_and_a_drawing_is_refused()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        asm.AddEquationText("\"Gap\" = 2mm", global: true);
        asm.SolveEquations();
        Assert.Equal("Gap", Assert.Single(List(asm.Document.Path!).Equations).Target);
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        Assert.Equal(ErrorCode.WrongDocumentType, Fails(() => List(drawing.Document.Path!)).Code);
    }

    [Fact]
    public void Equations_linked_to_a_file_are_listed_with_it()
    {
        _part.EquationFile = PathOf("block-equations.txt");
        Assert.Equal(PathOf("block-equations.txt"), List().LinkedFile);
    }
}
