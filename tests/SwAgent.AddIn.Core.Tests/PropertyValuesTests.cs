using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PropertyValuesTests
{
    [Theory]
    [InlineData(CustomPropertyType.Text, " any text ", " any text ")]
    [InlineData(CustomPropertyType.Number, "12.5", "12.5")]
    [InlineData(CustomPropertyType.Number, " -3e2 ", "-3e2")]
    [InlineData(CustomPropertyType.Date, "2026-12-02", "2026-12-02")]
    [InlineData(CustomPropertyType.YesNo, "YES", "Yes")]
    [InlineData(CustomPropertyType.YesNo, "no", "No")]
    public void Values_of_their_type_are_written_as_SOLIDWORKS_should_hold_them(CustomPropertyType type, string given, string written)
    {
        Assert.Equal(written, PropertyValues.Normalise(type, given, out string? why));
        Assert.Null(why);
    }

    [Theory]
    [InlineData(CustomPropertyType.Number, "12,5")]
    [InlineData(CustomPropertyType.Number, "twelve")]
    [InlineData(CustomPropertyType.Number, "NaN")]
    [InlineData(CustomPropertyType.Date, "02/12/2026")]
    [InlineData(CustomPropertyType.Date, "2026-13-01")]
    [InlineData(CustomPropertyType.YesNo, "true")]
    public void Values_not_of_their_type_are_refused_saying_why(CustomPropertyType type, string given)
    {
        Assert.Null(PropertyValues.Normalise(type, given, out string? why));
        Assert.Contains(given, why);
    }

    [Theory]
    [InlineData(CustomPropertyType.Text, "BLK-001", "BLK-001", true)]
    [InlineData(CustomPropertyType.Text, "BLK-001", "blk-001", false)]
    [InlineData(CustomPropertyType.Number, "12.5", "12.50", true)]
    [InlineData(CustomPropertyType.Number, "12.5", "12.6", false)]
    [InlineData(CustomPropertyType.Date, "2026-12-02", "2026-12-02", true)]
    [InlineData(CustomPropertyType.Date, "2026-12-02", "2026-12-03", false)]
    [InlineData(CustomPropertyType.YesNo, "Yes", "yes", true)]
    [InlineData(CustomPropertyType.YesNo, "Yes", "No", false)]
    public void A_value_read_back_is_compared_by_its_type(CustomPropertyType type, string written, string read, bool same)
    {
        Assert.Equal(same, PropertyValues.Same(type, written, read));
    }

    [Theory]
    [InlineData("$PRP:\"PartNo\" block", true)]
    [InlineData("$PRPSHEET:\"Material\"", true)]
    [InlineData("\"SW-Mass@block.SLDPRT\"", true)]
    [InlineData("\"D1@Sketch1@block.SLDPRT\"", true)]
    [InlineData("info@example.com", false)]
    [InlineData("BLK-001", false)]
    public void Links_are_told_from_plain_values(string value, bool linked)
    {
        Assert.Equal(linked, PropertyValues.IsLink(value));
    }
}
