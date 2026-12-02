using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

/// <summary>Plan 12.C, Task 10. Mirroring is a stated gap on SOLIDWORKS 2027 SP0 (#76, #77), so only replace has contracts.</summary>
public class ComponentReplaceContractTests
{
    [Fact]
    public void A_replace_request_and_result_name_mates_kept_and_broken()
    {
        string request = JsonCodec.Serialize(new ComponentReplaceRequest { Components = { "pin-1" }, Path = @"C:\a\longpin.SLDPRT", AllInstances = true, AllowBrokenMates = false });
        Assert.Contains("\"all_instances\":true", request);
        Assert.Contains("\"allow_broken_mates\":false", request);
        var result = new ComponentReplaceResult
        {
            Components = { new ReplacedComponent { Was = "pin-1", Name = "longpin-1", Path = @"C:\a\longpin.SLDPRT", Configuration = "Default" } },
            Mates = { new ReplacedMate { Name = "Concentric1", State = ReplacedMateState.Broken, Error = "swMateErrorEntityMissing" } },
        };
        Assert.Contains("\"state\":\"broken\"", JsonCodec.Serialize(result));
    }

    [Fact]
    public void The_description_says_plainly_that_a_replace_usually_breaks_mates_on_2027() =>
        Assert.Contains("usually breaks", OperationCatalog.Find("component.replace")!.Description);
}
