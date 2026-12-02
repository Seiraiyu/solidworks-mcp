using System;
using SwAgent.AddIn.Core;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class EquationTextTests
{
    [Fact]
    public void Build_quotes_the_target_and_keeps_the_expression_as_written()
    {
        Assert.Equal("\"Width\" = 40mm", EquationText.Build(" Width ", " 40mm "));
        Assert.Equal("\"D1@Boss-Extrude1\" = \"Width\" * 2", EquationText.Build("D1@Boss-Extrude1", "\"Width\" * 2"));
    }

    [Theory]
    [InlineData("\"Width\" = 40mm", "Width", "40mm")]
    [InlineData("  \"D1@Boss-Extrude1\"=\"Width\"*2 ", "D1@Boss-Extrude1", "\"Width\"*2")]
    [InlineData("\"Boss-Extrude1\" = \"suppressed\"", "Boss-Extrude1", "\"suppressed\"")]
    public void A_held_equation_splits_into_target_and_expression(string text, string target, string expression)
    {
        Assert.True(EquationText.TrySplit(text, out string t, out string e));
        Assert.Equal((target, expression), (t, e));
        Assert.Equal(target, EquationText.TargetOf(text));
    }

    [Theory]
    [InlineData("Width = 40")]
    [InlineData("")]
    [InlineData("\"\" = 3")]
    public void Text_that_is_not_an_equation_does_not_split(string text)
    {
        Assert.False(EquationText.TrySplit(text, out _, out _));
        Assert.Equal("", EquationText.TargetOf(text));
    }

    [Fact]
    public void Same_ignores_spacing_outside_quotes_and_case()
    {
        Assert.True(EquationText.Same("\"Width\" = 40mm", "\"width\"=40MM"));
        Assert.False(EquationText.Same("\"Width\" = 40mm", "\"Width\" = 50mm"));
        Assert.False(EquationText.Same("\"Wi dth\" = 1", "\"Width\" = 1"));
    }

    [Fact]
    public void Names_finds_each_quoted_name_once_and_Uses_matches_whole_names()
    {
        Assert.Equal(new[] { "Width", "D1@Sketch1" }, EquationText.Names("\"Width\" * 2 + \"D1@Sketch1\" + \"width\""));
        Assert.True(EquationText.Uses("iif(\"Width\" > 50, 5mm, 3mm)", "WIDTH"));
        Assert.False(EquationText.Uses("\"Widths\" * 2", "Width"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"Width\"")]
    [InlineData("a=b")]
    public void A_target_that_cannot_be_written_has_a_problem(string target)
    {
        Assert.NotNull(EquationText.Problem(target));
    }

    [Fact]
    public void A_plain_name_has_no_problem_and_kinds_are_told_apart()
    {
        Assert.Null(EquationText.Problem(" Width "));
        Assert.True(EquationText.IsDimension("D1@Boss-Extrude1"));
        Assert.False(EquationText.IsDimension("Width"));
        Assert.Equal("suppressed", EquationText.State("\"Suppressed\""));
        Assert.Equal("unsuppressed", EquationText.State(" \"unsuppressed\" "));
        Assert.Null(EquationText.State("40mm"));
    }
}

public class EquationUnitsTests
{
    [Fact]
    public void Lengths_convert_to_mm()
    {
        Assert.Equal(40, EquationUnits.ToMm(40, "mm"));
        Assert.Equal(38.1, EquationUnits.ToMm(1.5, "in"), 9);
        Assert.Equal(1000, EquationUnits.ToMm(1, "m"), 9);
    }

    [Fact]
    public void Angles_convert_to_degrees_and_unknown_units_throw()
    {
        Assert.Equal(180, EquationUnits.ToDeg(Math.PI, "rad"), 9);
        Assert.Equal(5, EquationUnits.ToDeg(5, "deg"));
        Assert.Throws<ArgumentException>(() => EquationUnits.ToMm(1, "furlong"));
        Assert.Throws<ArgumentException>(() => EquationUnits.ToDeg(1, "grad"));
    }
}
