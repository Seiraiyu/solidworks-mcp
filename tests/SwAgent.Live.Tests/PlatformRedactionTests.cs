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

    /// <summary>
    /// SOLIDWORKS keeps platform files under a folder named for the tenant and the signed-in account; it is masked even
    /// when platform.status could not read the work folder (no bridge), and so is a tenant id anywhere else.
    /// </summary>
    [Fact]
    public void The_platform_cache_folder_and_tenant_ids_are_masked_without_being_named()
    {
        Assert.Equal(@"path C:\Users\u\AppData\Local\DassaultSystemes\3DEXPERIENCE\<platform folder>\swmcp-part.SLDPRT, read-only True",
            Redact.Text(@"path C:\Users\u\AppData\Local\DassaultSystemes\3DEXPERIENCE\R1000000000001(some.one)\swmcp-part.SLDPRT, read-only True", new (string, string)[0]));
        Assert.Equal("prd-<tenant>-00000002", Redact.Text("prd-R1000000000001-00000002", new (string, string)[0]));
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
