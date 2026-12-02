using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 11.C, Task 12: cosmetic thread sizes spelt as SOLIDWORKS 2027's Hole Wizard reads them back.</summary>
public class ThreadSizeSpellingTests
{
    [Theory]
    [InlineData(HoleStandard.Iso, "M8x1.25", "M8")]
    [InlineData(HoleStandard.Iso, "M8", "M8")]
    [InlineData(HoleStandard.Iso, "M8x1", "M8x1.0")]
    [InlineData(HoleStandard.Iso, "M10x1.25", "M10x1.25")]
    [InlineData(HoleStandard.AnsiMetric, "M8", "M8x1.25")]
    [InlineData(HoleStandard.AnsiMetric, "M8x1.25", "M8x1.25")]
    [InlineData(HoleStandard.AnsiMetric, "M6x1", "M6x1.0")]
    public void Iso_drops_a_coarse_pitch_and_ansi_metric_always_writes_it(HoleStandard standard, string size, string spelt) =>
        Assert.Equal(spelt, SolidWorksDocument.SizeFor(standard, size));

    [Fact]
    public void A_thread_without_a_standard_passes_no_size() => Assert.Equal("", SolidWorksDocument.SizeFor(null, null));
}
