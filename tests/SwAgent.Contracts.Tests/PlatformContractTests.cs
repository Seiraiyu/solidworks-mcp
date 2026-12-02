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
}
