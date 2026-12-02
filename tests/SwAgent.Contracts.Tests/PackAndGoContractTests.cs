using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

/// <summary>Plan 12.D, Task 7.</summary>
public class PackAndGoContractTests
{
    [Fact]
    public void A_pack_and_go_request_and_result_use_wire_names()
    {
        string request = JsonCodec.Serialize(new DocumentPackAndGoRequest { Folder = @"C:\out", IncludeDrawings = true, Flatten = false, Prefix = "p-" });
        Assert.Contains("\"include_drawings\":true", request);
        Assert.Contains("\"flatten\":false", request);
        string result = JsonCodec.Serialize(new DocumentPackAndGoResult
        {
            Folder = @"C:\out",
            Copies = { new PackedCopy { Source = @"C:\a\gear.SLDPRT", Copy = @"C:\out\gear.SLDPRT", Bytes = 10 } },
            KeptOutside = { @"C:\toolbox\bolt.SLDPRT" },
            References = { new PackedReference { Copy = @"C:\out\a.SLDASM", Reference = @"C:\a\gear.SLDPRT", FoundAt = @"C:\out\gear.SLDPRT" } },
            MarkedDirty = { "a.SLDASM" },
        });
        Assert.Contains("\"kept_outside\":", result);
        Assert.Contains("\"found_at\":", result);
        Assert.Contains("\"marked_dirty\":", result);
    }

    [Fact]
    public void It_is_a_document_operation_that_says_how_it_is_checked()
    {
        var op = OperationCatalog.Find("document.pack_and_go")!;
        Assert.Equal("document", op.Family);
        Assert.Contains("Checked on disk", op.Description);
        Assert.Contains("unsaved changes", op.Description);
        Assert.Contains("kept_outside", op.Description);
        Assert.Contains("deletes every file", op.Description);
    }
}
