using System;
using System.Linq;
using System.Reflection;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class ScreenshotContractTests
{
    [Fact]
    public void Protocol_20_speaks_screenshots()
    {
        Assert.True(Protocol.Version >= 20, $"protocol {Protocol.Version} speaks screenshots from 20 on");
    }

    [Fact]
    public void The_screenshot_is_a_document_operation_and_an_MCP_tool_that_is_not_read_only()
    {
        var op = OperationCatalog.Find("document.screenshot")!;
        Assert.Equal("document", op.Family);
        Assert.Equal(typeof(DocumentScreenshotRequest), op.RequestType);
        Assert.Equal(typeof(DocumentScreenshotResult), op.ResultType);
        Assert.False(op.ReadOnly);
        Assert.False(op.Internal);
        Assert.Equal("sw_document_screenshot", op.ToolName);
        Assert.Equal(TimeSpan.FromSeconds(60), OperationFamilies.DefaultFor("document.screenshot", TimeSpan.Zero));
    }

    [Fact]
    public void Nothing_in_the_request_is_required()
    {
        Assert.Empty(SheetMetalBendContractTests.Required(typeof(DocumentScreenshotRequest)));
    }

    [Theory]
    [InlineData(ImageDisplay.Shaded, "shaded")]
    [InlineData(ImageDisplay.ShadedWithEdges, "shaded_with_edges")]
    [InlineData(ImageDisplay.HiddenLinesRemoved, "hidden_lines_removed")]
    [InlineData(ImageDisplay.HiddenLinesVisible, "hidden_lines_visible")]
    [InlineData(ImageDisplay.Wireframe, "wireframe")]
    public void Display_styles_have_snake_case_wire_names(ImageDisplay display, string wire)
    {
        Assert.Equal(wire, WireNames.ForEnum(display));
    }

    [Fact]
    public void The_request_round_trips_with_its_sizes_and_highlight()
    {
        string json = JsonCodec.Serialize(new DocumentScreenshotRequest
        {
            Orientation = "front",
            Display = ImageDisplay.Wireframe,
            WidthPx = 400,
            HeightPx = 300,
            Highlight = new System.Collections.Generic.List<string> { "r1.face.x" },
            Inline = false,
        });
        Assert.Contains("\"display\":\"wireframe\"", json);
        Assert.Contains("\"width_px\":400", json);
        Assert.Contains("\"height_px\":300", json);
        Assert.Contains("\"highlight\":[\"r1.face.x\"]", json);
        Assert.Contains("\"inline\":false", json);
        var back = JsonCodec.Deserialize<DocumentScreenshotRequest>("{\"zoom_to_fit\":false}")!;
        Assert.False(back.ZoomToFit);
        Assert.Null(back.Orientation);
        Assert.Null(back.Inline);
    }

    [Fact]
    public void The_result_marks_its_path_as_the_inline_image()
    {
        var marked = typeof(DocumentScreenshotResult).GetProperties().Where(p => p.GetCustomAttribute<InlineImageAttribute>() != null).ToList();
        var path = Assert.Single(marked);
        Assert.Equal(nameof(DocumentScreenshotResult.Path), path.Name);
        Assert.Equal("image/png", path.GetCustomAttribute<InlineImageAttribute>()!.MimeType);
        string json = JsonCodec.Serialize(new DocumentScreenshotResult { Path = @"C:\shots\block.png", WidthPx = 1280, HeightPx = 960, Background = "#ffffff", ContentShare = 0.25, SpanShare = 0.8 });
        Assert.Contains("\"content_share\":0.25", json);
        Assert.Contains("\"span_share\":0.8", json);
        Assert.Contains("\"highlighted\":[]", json);
        Assert.Contains("\"marked_dirty\":false", json);
    }
}
