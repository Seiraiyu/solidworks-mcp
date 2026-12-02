using SwAgent.AddIn.Core;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>Plan 12.F, Task 1: cells are text in the drawing's unit and precision; checks compare numbers.</summary>
public class TableCellsTests
{
    [Theory]
    [InlineData("25.00", 0, 0, 25, 0.005)]
    [InlineData("25", 0, 2, 25, 0.005)]
    [InlineData("-12.5", 0, 0, -12.5, 0.05)]
    [InlineData("−12.5", 0, 0, -12.5, 0.05)]
    [InlineData("12,5", 0, 0, 12.5, 0.05)]
    [InlineData("0.787", 3, 0, 19.9898, 0.0127)]
    [InlineData("X 1.5", 1, 0, 15, 0.5)]
    public void A_number_reads_in_mm_with_the_tolerance_its_digits_allow(string text, int unit, int precision, double mm, double tolerance)
    {
        var n = TableCells.Read(text, unit, precision)!;
        Assert.Equal(mm, n.Mm, 6);
        Assert.Equal(tolerance, n.ToleranceMm, 9);
    }

    [Theory]
    [InlineData("Ø6 THRU", 0, 6, 0.5)]
    [InlineData("⌀6.00 THRU ALL", 0, 6, 0.005)]
    [InlineData("<MOD-DIAM>10 THRU", 0, 10, 0.5)]
    [InlineData("%%c6.5", 0, 6.5, 0.05)]
    [InlineData("6.0", 0, 6, 0.05)]
    [InlineData("Ø.236 THRU", 3, 5.9944, 0.0127)]
    public void A_size_reads_its_diameter(string text, int unit, double mm, double tolerance)
    {
        var n = TableCells.Diameter(text, unit)!;
        Assert.Equal(mm, n.Mm, 6);
        Assert.Equal(tolerance, n.ToleranceMm, 9);
    }

    [Fact]
    public void Nothing_is_read_from_text_without_a_number_or_in_feet_and_inches()
    {
        Assert.Null(TableCells.Read("THRU", 0));
        Assert.Null(TableCells.Read("", 0));
        Assert.Null(TableCells.Read(null, 0));
        Assert.Null(TableCells.Read("12", 5));
        Assert.Null(TableCells.Diameter(null, 0));
        Assert.Null(TableCells.MmPer(42));
    }

    [Fact]
    public void A_number_matches_what_it_rounds_from()
    {
        var n = TableCells.Read("20.00", 0)!;
        Assert.True(TableCells.Matches(n, 20.004));
        Assert.True(TableCells.Matches(n, 19.995));
        Assert.False(TableCells.Matches(n, 20.006));
    }
}
