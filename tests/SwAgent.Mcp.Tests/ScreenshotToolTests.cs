using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using SwAgent.Contracts;
using SwAgent.Contracts.Rpc;
using SwAgent.Contracts.Serialization;
using SwAgent.Mcp.Server;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class ScreenshotToolTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "swmcp-shot-tests-" + Guid.NewGuid().ToString("N"));

    public ScreenshotToolTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>An add-in that answers document.screenshot with a picture at <paramref name="path"/>.</summary>
    static FakeAddin Answering(string path) => new FakeAddin(r => r.Method == "document.screenshot"
        ? RpcCodec.Success(r.Id, JsonCodec.ToJson(new DocumentScreenshotResult
        {
            Document = new DocumentInfo { Title = "block.SLDPRT", Type = DocumentType.Part },
            Path = path,
            WidthPx = 64,
            HeightPx = 64,
            Background = "#ffffff",
        }))
        : RpcCodec.Success(r.Id, JsonCodec.ToJson(FakeAddin.SampleStatus())));

    string Png(int bytes)
    {
        string path = Path.Combine(_dir, $"shot-{bytes}.png");
        var data = new byte[bytes];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(data, 0);
        File.WriteAllBytes(path, data);
        return path;
    }

    [Fact]
    public void Screenshot_is_one_tool_that_is_not_read_only()
    {
        var tool = Assert.Single(ToolCatalog.All, t => t.Name == "sw_document_screenshot");
        Assert.False(tool.ReadOnly);
        Assert.Equal("document.screenshot", tool.Operation);
        string d = OperationCatalog.Find("document.screenshot")!.Description;
        Assert.Contains("returns the picture as an image", d);
        Assert.Contains("put back", d);
        Assert.Contains("minimised", d);
        Assert.Contains("not blank", d);
    }

    [Fact]
    public async Task The_picture_comes_back_as_an_image_beside_the_json()
    {
        string path = Png(2048);
        using var addin = Answering(path);
        await using var server = await InProcessServer.StartAsync(addin.Options());
        var result = await server.Client.CallToolAsync("sw_document_screenshot", new Dictionary<string, object?> { ["document"] = "block.SLDPRT" });
        Assert.NotEqual(true, result.IsError);
        Assert.Equal(2, result.Content.Count);
        var text = Assert.IsType<TextContentBlock>(result.Content[0]);
        Assert.Equal(path, ((JsonObject)Json.Parse(text.Text)!)["path"]);
        var image = Assert.IsType<ImageContentBlock>(result.Content[1]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(File.ReadAllBytes(path), image.DecodedData.ToArray());
        Assert.Equal("block.SLDPRT", addin.Next("document.screenshot").Params["document"]);
    }

    [Fact]
    public async Task Inline_false_gives_the_path_only_and_reaches_the_addin()
    {
        using var addin = Answering(Png(100));
        await using var server = await InProcessServer.StartAsync(addin.Options());
        var result = await server.Client.CallToolAsync("sw_document_screenshot", new Dictionary<string, object?> { ["inline"] = false });
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
        Assert.Equal(false, addin.Next("document.screenshot").Params["inline"]);
    }

    [Fact]
    public async Task A_picture_too_large_to_inline_is_named_instead()
    {
        using var addin = Answering(Png((int)ContractTool.MaxInlineBytes + 1));
        await using var server = await InProcessServer.StartAsync(addin.Options());
        var result = await server.Client.CallToolAsync("sw_document_screenshot", new Dictionary<string, object?>());
        Assert.Equal(2, result.Content.Count);
        Assert.Contains("more than the 4194304 returned inline", Assert.IsType<TextContentBlock>(result.Content[1]).Text);
    }

    [Fact]
    public async Task A_picture_that_cannot_be_read_is_named_instead()
    {
        using var addin = Answering(Path.Combine(_dir, "gone.png"));
        await using var server = await InProcessServer.StartAsync(addin.Options());
        var result = await server.Client.CallToolAsync("sw_document_screenshot", new Dictionary<string, object?>());
        Assert.NotEqual(true, result.IsError);
        Assert.Contains("could not be read to return it inline", Assert.IsType<TextContentBlock>(result.Content[1]).Text);
    }

    [Fact]
    public async Task Other_tools_carry_only_their_json()
    {
        using var addin = new FakeAddin(r => RpcCodec.Success(r.Id, JsonCodec.ToJson(new DialogRespondResult { Dialog = "d1-1", Pressed = "OK", ControlId = 1, Outcome = DialogOutcome.NoRequest })));
        await using var server = await InProcessServer.StartAsync(addin.Options());
        var result = await server.Client.CallToolAsync("sw_dialog_respond", new Dictionary<string, object?> { ["dialog"] = "d1-1", ["button"] = "OK" });
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
    }
}
