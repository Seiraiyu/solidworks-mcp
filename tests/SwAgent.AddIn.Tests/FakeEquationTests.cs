using System.Linq;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeEquationTests
{
    [Fact]
    public void A_global_variable_drives_a_dimension_when_solved()
    {
        var doc = FakeDocument.Part("block.SLDPRT");
        var boss = doc.AddFeature("Boss-Extrude1", "Extrusion");
        doc.AddFeatureDimension(boss, "D1@Boss-Extrude1", 10, angle: false);
        doc.AddEquationText("\"Width\" = 40mm", global: true);
        doc.AddEquationText("\"D1@Boss-Extrude1\" = \"Width\" * 2");
        Assert.Equal(1, doc.SolveEquations());
        var t = doc.Equations();
        Assert.Equal(new double?[] { 40, 80 }, t.Equations.Select(e => e.Value));
        Assert.Equal(80, doc.DimensionNamed("d1@boss-extrude1", null)!.Value);
        Assert.True(t.Equations.All(e => e.AllConfigurations && e.Error == null && !e.Suppressed));
    }

    [Fact]
    public void An_inch_document_reports_values_in_inches()
    {
        var doc = FakeDocument.Part("block.SLDPRT");
        doc.LengthUnit = "in";
        doc.AddEquationText("\"Width\" = 2", global: true);
        doc.AddEquationText("\"Depth\" = 25.4mm", global: true);
        doc.SolveEquations();
        Assert.Equal(new double?[] { 2, 1 }, doc.Equations().Equations.Select(e => e.Value));
    }

    [Fact]
    public void An_unknown_global_variable_is_an_error_and_an_equation_of_another_configuration_is_suppressed()
    {
        var doc = FakeDocument.Part("block.SLDPRT");
        doc.Configurations.Add("Long");
        Assert.Equal(0, doc.AddEquation(-1, "\"Width\" = \"Nope\" * 2", null));
        Assert.Equal(-1, doc.AddEquation(-1, "\"Depth\" = 5mm", new[] { "Long" }));
        Assert.Single(doc.EquationList);
        doc.AddEquationText("\"Depth\" = 5mm", only: new[] { "Long" });
        doc.SolveEquations();
        var t = doc.Equations().Equations;
        Assert.Contains("Nope", t[0].Error);
        Assert.True(t[1].Suppressed);
        Assert.False(t[1].AllConfigurations);
        Assert.Equal("\"Depth\" = 5mm", t[1].Text);
    }
}
