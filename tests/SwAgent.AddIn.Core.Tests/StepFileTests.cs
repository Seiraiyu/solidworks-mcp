using System;
using System.IO;
using System.Linq;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class StepFileTests
{
    const string Head =
        "ISO-10303-21;\r\nHEADER;\r\nFILE_DESCRIPTION (( 'STEP AP214' ),\r\n    '1' );\r\nFILE_NAME ('block.STEP', '2026-12-02', ( '' ), ( '' ), 'SwSTEP 2.0', 'SolidWorks 2027', '' );\r\n" +
        "FILE_SCHEMA (( 'AUTOMOTIVE_DESIGN { 1 0 10303 214 3 1 1 }' ));\r\nENDSEC;\r\n\r\nDATA;\r\n";

    const string Tail = "ENDSEC;\r\nEND-ISO-10303-21;\r\n";

    static readonly string MmUnit = "#40 = ( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .MILLI., .METRE. ) );\r\n#41 = ( NAMED_UNIT ( * ) PLANE_ANGLE_UNIT ( ) SI_UNIT ( $, .RADIAN. ) );\r\n";

    /// <summary>A part as SOLIDWORKS writes one: a product, its solid, and millimetres.</summary>
    static string Block(int solids = 1, string unit = "") =>
        Head +
        "#1 = PRODUCT ( 'block', 'block', '', ( #2 ) ) ;\r\n" +
        "#2 = PRODUCT_CONTEXT ( 'NONE', #3, 'mechanical' ) ;\r\n" +
        string.Concat(Enumerable.Range(0, solids).Select(i => $"#{10 + i} = MANIFOLD_SOLID_BREP ( 'Body{i}', #{30 + i} ) ;\r\n")) +
        (unit.Length == 0 ? MmUnit : unit) +
        Tail;

    [Fact]
    public void A_part_reads_its_schema_solids_product_and_millimetres()
    {
        var step = StepFile.Parse(Block());
        Assert.Equal("AUTOMOTIVE_DESIGN { 1 0 10303 214 3 1 1 }", step.Schema);
        Assert.Equal("STEP AP214", step.Description);
        Assert.Equal(1, step.Solids);
        Assert.Equal(0, step.Surfaces);
        Assert.Equal(1, step.Products);
        Assert.Equal(0, step.Occurrences);
        Assert.False(step.IsAssembly);
        Assert.Equal("mm", step.LengthUnit);
        Assert.Equal(1.0, step.MmPerUnit);
        Assert.Equal(2, step.Count("SI_UNIT"));
        Assert.Equal("1 solid B-reps, 0 surface models, 1 products, 0 assembly occurrences, length unit mm", step.ToString());
    }

    [Fact]
    public void Several_solids_and_voids_and_surface_models_are_counted()
    {
        string text = Block(solids: 3).Replace("#2 = PRODUCT_CONTEXT", "#20 = BREP_WITH_VOIDS ( 'Hollow', #21, ( #22 ) ) ;\r\n#23 = SHELL_BASED_SURFACE_MODEL ( 'Skin', ( #24 ) ) ;\r\n#2 = PRODUCT_CONTEXT");
        var step = StepFile.Parse(text);
        Assert.Equal(4, step.Solids);
        Assert.Equal(1, step.Surfaces);
    }

    [Fact]
    public void An_assembly_counts_its_occurrences()
    {
        string text = Block(solids: 2).Replace("#2 = PRODUCT_CONTEXT",
            "#5 = PRODUCT ( 'pair', 'pair', '', ( #2 ) ) ;\r\n" +
            "#6 = NEXT_ASSEMBLY_USAGE_OCCURRENCE ( 'block-1', ' ', 'block', #7, #8, $ ) ;\r\n" +
            "#9 = NEXT_ASSEMBLY_USAGE_OCCURRENCE\r\n ( 'block-2', ' ', 'block', #7, #8, $ ) ;\r\n" +
            "#2 = PRODUCT_CONTEXT");
        var step = StepFile.Parse(text);
        Assert.True(step.IsAssembly);
        Assert.Equal(2, step.Occurrences);
        Assert.Equal(2, step.Products);
        Assert.Equal(new[] { "block", "pair" }, step.ProductNames);
    }

    [Theory]
    [InlineData("( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( $, .METRE. ) )", "m", 1000.0)]
    [InlineData("( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .CENTI., .METRE. ) )", "cm", 10.0)]
    [InlineData("( CONVERSION_BASED_UNIT ( 'INCH', #46 ) LENGTH_UNIT ( ) NAMED_UNIT ( #47 ) )", "INCH", 25.4)]
    [InlineData("( CONVERSION_BASED_UNIT ( 'FOOT', #46 ) LENGTH_UNIT ( ) NAMED_UNIT ( #47 ) )", "FOOT", 304.8)]
    public void The_length_unit_is_read(string unit, string name, double mm)
    {
        var step = StepFile.Parse(Block(unit: $"#45 = {unit};\r\n"));
        Assert.Equal(name, step.LengthUnit);
        Assert.Equal(mm, step.MmPerUnit);
    }

    [Fact]
    public void Comments_strings_with_semicolons_and_line_breaks_do_not_confuse_it()
    {
        string text = Block().Replace("#1 = PRODUCT ( 'block', 'block', ''",
            "/* a comment; with MANIFOLD_SOLID_BREP ( in it */\r\n#1 = PRODUCT ( 'it''s; a MANIFOLD_SOLID_BREP (', 'block',\r\n ''");
        var step = StepFile.Parse(text);
        Assert.Equal(1, step.Solids);
        Assert.Equal(1, step.Products);
    }

    [Fact]
    public void A_file_with_no_unit_says_so()
    {
        var step = StepFile.Parse(Block().Replace(MmUnit, ""));
        Assert.Null(step.LengthUnit);
        Assert.Null(step.MmPerUnit);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("solid block\r\nendsolid\r\n", "does not start ISO-10303-21;")]
    [InlineData("ISO-10303-21;\r\nHEADER;\r\nENDSEC;\r\nEND-ISO-10303-21;\r\n", "no DATA section")]
    public void What_is_not_STEP_is_refused(string text, string why)
    {
        var e = Assert.Throws<FormatException>(() => StepFile.Parse(text));
        Assert.Contains(why, e.Message);
    }

    [Fact]
    public void It_reads_a_file_from_disk()
    {
        string path = Path.Combine(TempDir.Create(), "block.step");
        File.WriteAllText(path, Block(solids: 2));
        Assert.Equal(2, StepFile.Read(path).Solids);
    }

    [Fact]
    public void The_head_gives_the_schema_and_description_as_export_checks_read_them()
    {
        Assert.Equal("AUTOMOTIVE_DESIGN { 1 0 10303 214 3 1 1 }", StepFile.SchemaIn(Head));
        Assert.Equal("STEP AP214", StepFile.DescriptionIn(Head));
        Assert.Equal("", StepFile.SchemaIn("ISO-10303-21;\r\nHEADER;\r\n"));
    }

    /// <summary>
    /// As SOLIDWORKS 2027 SP0 exports a part: two representation contexts, each with its own length unit, only one of them
    /// the solid's; <paramref name="solidsFirst"/> puts the solid's context (and its unit) first in the file. The solid's
    /// unit is <paramref name="solidUnit"/>, the other context's millimetres. Vertices at (0,0,0) and (60,40,20).
    /// </summary>
    static string TwoContexts(string solidUnit, bool solidsFirst)
    {
        string Lines(params string[] statements) => string.Concat(statements.Select(st => st + "\r\n"));
        string head = Lines("ISO-10303-21;", "HEADER;", "FILE_SCHEMA (( 'AUTOMOTIVE_DESIGN' ));", "ENDSEC;", "DATA;");
        string solid = Lines($"#10 = {solidUnit};", "#11 =( GEOMETRIC_REPRESENTATION_CONTEXT ( 3 ) GLOBAL_UNIT_ASSIGNED_CONTEXT ( ( #10, #12 ) ) REPRESENTATION_CONTEXT ( 'NONE', 'WORKASPACE' ) );");
        string other = Lines("#20 =( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .MILLI., .METRE. ) );", "#21 =( GEOMETRIC_REPRESENTATION_CONTEXT ( 3 ) GLOBAL_UNIT_ASSIGNED_CONTEXT ( ( #20, #12 ) ) REPRESENTATION_CONTEXT ( 'NONE', 'WORKASPACE' ) );");
        string body = Lines("#12 =( NAMED_UNIT ( * ) PLANE_ANGLE_UNIT ( ) SI_UNIT ( $, .RADIAN. ) );",
            "#30 = CARTESIAN_POINT ( 'NONE', ( 0.0, 0.0, 0.0 ) ) ;", "#31 = CARTESIAN_POINT ( 'NONE', ( 60.0, 40.0, 20.0 ) ) ;",
            "#32 = CARTESIAN_POINT ( 'NONE', ( -500.0, 900.0, 0.0 ) ) ;",
            "#33 = VERTEX_POINT ( 'NONE', #30 ) ;", "#34 = VERTEX_POINT ( 'NONE', #31 ) ;",
            "#40 = MANIFOLD_SOLID_BREP ( 'Body', #5 ) ;", "#41 = ADVANCED_BREP_SHAPE_REPRESENTATION ( 'block', ( #40 ), #11 ) ;",
            "#42 = SHAPE_REPRESENTATION ( 'block', ( #32 ), #21 ) ;");
        return head + (solidsFirst ? solid + other : other + solid) + body + Lines("ENDSEC;", "END-ISO-10303-21;");
    }

    const string Inch = "( CONVERSION_BASED_UNIT ( 'INCH', #13 ) LENGTH_UNIT ( ) NAMED_UNIT ( #14 ) )";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_length_unit_is_the_solids_context_whatever_comes_first_in_the_file(bool solidsFirst)
    {
        // 10.B live run: SOLIDWORKS 2027 writes two contexts in either order; the first LENGTH_UNIT was not always the solid's.
        var inch = StepFile.Parse(TwoContexts(Inch, solidsFirst));
        Assert.Equal("INCH", inch.LengthUnit);
        Assert.Equal(25.4, inch.MmPerUnit);
        var mm = StepFile.Parse(TwoContexts("( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .MILLI., .METRE. ) )", solidsFirst));
        Assert.Equal("mm", mm.LengthUnit);
    }

    [Fact]
    public void The_vertices_extents_are_read_in_the_files_unit_and_other_points_are_not()
    {
        var step = StepFile.Parse(TwoContexts(Inch, true));
        var box = step.VertexExtents!;
        Assert.Equal((0, 0, 0), (box.Min.X, box.Min.Y, box.Min.Z));
        Assert.Equal((60, 40, 20), (box.Max.X, box.Max.Y, box.Max.Z));
        Assert.Null(StepFile.Parse(Block()).VertexExtents);
    }
}
