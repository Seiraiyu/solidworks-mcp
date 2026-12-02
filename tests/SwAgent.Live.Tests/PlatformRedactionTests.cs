using Xunit;

namespace SwAgent.Live.Tests;

public class PlatformRedactionTests
{
    [Fact]
    public void Text_loses_every_secret()
    {
        Assert.Equal("opened <id> from <work folder>\\x", Redact.Text(@"opened ABC from C:\work\t1\x", new[] { ("ABC", "<id>"), (@"C:\work\t1", "<work folder>") }));
        Assert.Equal("null", Redact.Text(null, new (string, string)[0]));
    }

    [Fact]
    public void Shape_keeps_only_structure()
    {
        Assert.Equal("JSON array of 2 {id, title}", Redact.Shape("[{\"id\":\"BK1\",\"title\":\"x\"},{\"id\":\"BK2\",\"title\":\"y\"}]"));
        Assert.Equal("JSON object {revisions}", Redact.Shape("{\"revisions\":[\"A.1\"]}"));
        Assert.Equal("text, 5 chars", Redact.Shape("A.1.2"));
        Assert.Equal("null", Redact.Shape(null));
    }
}
