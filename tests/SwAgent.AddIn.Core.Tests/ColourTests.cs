using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ColourTests
{
    static readonly double[] Grey = { 0.8, 0.8, 0.8, 1, 1, 0.5, 0.4, 0, 0 };

    [Fact]
    public void A_hex_colour_parses_to_channels_from_0_to_1()
    {
        var (r, g, b) = Colour.Parse(" #3366cc ", "colour");
        Assert.Equal((0.2, 0.4, 0.8), (r, g, b));
    }

    [Theory]
    [InlineData("3366CC")]
    [InlineData("#3366C")]
    [InlineData("#3366CG")]
    [InlineData("#+366CC")]
    [InlineData("red")]
    [InlineData("")]
    public void Anything_else_is_refused_naming_the_field(string text)
    {
        var e = Assert.Throws<SwAgentException>(() => Colour.Parse(text, "colour"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("colour", e.Error.Details!["field"]);
        Assert.Contains("#RRGGBB", e.Error.Message);
    }

    [Fact]
    public void Values_format_as_upper_case_hex_rounded_and_clamped()
    {
        Assert.Equal("#3366CC", Colour.Format(new[] { 0.2, 0.4, 0.8, 1, 1, 0.5, 0.4, 0, 0 }));
        Assert.Equal("#FF0000", Colour.Format(new[] { 1.2, -0.1, 0.0019, 1, 1, 0.5, 0.4, 0, 0 }));
    }

    [Fact]
    public void With_replaces_colour_or_transparency_and_keeps_every_other_value()
    {
        var blue = Colour.With(Grey, "#3366CC", null);
        Assert.Equal(new[] { 0.2, 0.4, 0.8, 1, 1, 0.5, 0.4, 0, 0 }, blue);
        var clear = Colour.With(blue, null, 0.25);
        Assert.Equal(new[] { 0.2, 0.4, 0.8, 1, 1, 0.5, 0.4, 0.25, 0 }, clear);
        Assert.Equal(0, Grey[Colour.Transparency]);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void A_transparency_outside_0_to_1_is_refused(double t)
    {
        var e = Assert.Throws<SwAgentException>(() => Colour.CheckTransparency(t, "transparency"));
        Assert.Equal("transparency", e.Error.Details!["field"]);
    }

    [Fact]
    public void A_read_back_within_one_step_per_channel_is_the_same()
    {
        var written = Colour.With(Grey, "#3366CC", 0.25);
        Assert.Null(Colour.Differs(written, new[] { 0.2 + 0.003, 0.4, 0.8, 0.9, 0.9, 0.1, 0.1, 0.25, 0.3 }));
        Assert.Equal("#3366CC, transparency 0.3", Colour.Differs(written, new[] { 0.2, 0.4, 0.8, 1, 1, 0.5, 0.4, 0.3, 0 }));
        Assert.Equal("#3B66CC, transparency 0.25", Colour.Differs(written, new[] { 0.23, 0.4, 0.8, 1, 1, 0.5, 0.4, 0.25, 0 }));
        Assert.Equal("no appearance of its own", Colour.Differs(written, null));
    }

    [Fact]
    public void Describe_names_colour_and_transparency()
    {
        Assert.Equal("#3366CC, transparency 0.25", Colour.Describe(Colour.With(Grey, "#3366CC", 0.25)));
    }
}
