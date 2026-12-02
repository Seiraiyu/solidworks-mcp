using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class PlatformContractTests
{
    [Fact]
    public void A_platform_document_says_so_on_the_wire_and_a_local_one_does_not()
    {
        string json = JsonCodec.Serialize(new DocumentInfo
        {
            Title = "p",
            Platform = new DocumentPlatform { PlmId = "AB12", ModelType = PlatformModelType.ThreeDExperience },
        });
        Assert.Contains("\"platform\":{", json);
        Assert.Contains("\"plm_id\":\"AB12\"", json);
        Assert.Contains("\"model_type\":\"three_d_experience\"", json);
        Assert.DoesNotContain("platform", JsonCodec.Serialize(new DocumentInfo { Title = "p" }));
    }

    [Fact]
    public void Export_requests_and_results_round_trip_with_their_wire_names()
    {
        var request = JsonCodec.Deserialize<PlatformExportRequest>("{\"plm_ids\":[\"0123456789ABCDEF0123456789ABCDEF\"],\"target\":\"D:\\\\backup\"}");
        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", Assert.Single(request.PlmIds!));
        Assert.Null(request.IncludeDrawings);
        var result = new PlatformExportResult
        {
            Target = @"D:\backup",
            Complete = false,
            Items = { new PlatformItemOutcome { Item = "x", Outcome = PlatformExportStatus.NotStarted, Reason = "deadline" } },
            Files = { new PlatformExportFile { Path = @"D:\backup\a\a.SLDPRT", Type = DocumentType.Part, Item = "x", Bytes = 3 } },
        };
        string json = JsonCodec.Serialize(result);
        Assert.Contains("\"outcome\":\"not_started\"", json);
        Assert.Contains("\"complete\":false", json);
        Assert.Equal(PlatformExportStatus.NotStarted, JsonCodec.Deserialize<PlatformExportResult>(json).Items[0].Outcome);
    }

    [Fact]
    public void The_platform_operations_are_tools_and_the_reads_are_read_only()
    {
        Assert.True(OperationCatalog.Find("platform.item")!.ReadOnly);
        Assert.True(OperationCatalog.Find("platform.bookmarks")!.ReadOnly);
        Assert.False(OperationCatalog.Find("platform.export")!.ReadOnly);
        Assert.False(OperationCatalog.Find("platform.export")!.Internal);
    }

    [Fact]
    public void Optional_request_flags_may_be_left_out()
    {
        Assert.Null(JsonCodec.Deserialize<DiagPlatformRoutesRequest>("{}").Construct);
        Assert.Null(JsonCodec.Deserialize<PlatformExportRequest>("{\"plm_ids\":[\"0123456789ABCDEF0123456789ABCDEF\"],\"target\":\"D:\\backup\"}").IncludeDrawings);
    }

    [Fact]
    public void Document_open_takes_a_path_or_a_plm_id()
    {
        var byId = JsonCodec.Deserialize<DocumentOpenRequest>("{\"plm_id\":\"0123456789ABCDEF0123456789ABCDEF\"}");
        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", byId.PlmId);
        Assert.Null(byId.Path);
        Assert.Null(byId.ReadOnly);
        var byPath = JsonCodec.Deserialize<DocumentOpenRequest>("{\"path\":\"C:\\\\parts\\\\p.SLDPRT\"}");
        Assert.Equal(@"C:\parts\p.SLDPRT", byPath.Path);
        Assert.Null(byPath.PlmId);
        Assert.Contains("\"plm_id\":\"AB\"", JsonCodec.Serialize(new DocumentOpenRequest { PlmId = "AB" }));
    }

    [Fact]
    public void This_protocol_speaks_open_by_plm_id()
    {
        Assert.True(Protocol.Version >= 27, $"protocol {Protocol.Version} speaks document.open plm_id from 27 on");
    }
}
