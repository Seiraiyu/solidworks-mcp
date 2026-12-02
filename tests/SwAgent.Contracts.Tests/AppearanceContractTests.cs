using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class AppearanceContractTests
{
    [Fact]
    public void Protocol_24_and_later_speak_appearances()
    {
        Assert.True(Protocol.Version >= 24, $"protocol {Protocol.Version} speaks appearances from 24 on");
    }

    [Fact]
    public void The_appearance_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), OperationFamilies.DefaultDeadline("appearance"));
    }

    [Fact]
    public void An_entry_round_trips_with_its_kind_and_source_in_snake_case()
    {
        var e = new AppearanceEntry
        {
            Target = new AppearanceTarget { Kind = AppearanceTargetKind.Face, Feature = "Boss-Extrude1", Reference = "r1.face.x" },
            Configuration = "Default", Colour = "#3366CC", Transparency = 0.25, Source = AppearanceSource.Own,
        };
        string json = JsonCodec.Serialize(e);
        Assert.Contains("\"kind\":\"face\"", json);
        Assert.Contains("\"feature\":\"Boss-Extrude1\"", json);
        Assert.Contains("\"colour\":\"#3366CC\"", json);
        Assert.Contains("\"transparency\":0.25", json);
        Assert.Contains("\"source\":\"own\"", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<AppearanceEntry>(json)));
    }

    [Fact]
    public void A_set_request_without_target_or_configurations_leaves_them_out()
    {
        string json = JsonCodec.Serialize(new AppearanceSetRequest { Colour = "#3366CC" });
        Assert.DoesNotContain("\"target\"", json);
        Assert.DoesNotContain("\"configurations\"", json);
        Assert.DoesNotContain("\"transparency\"", json);
        Assert.Contains("\"colour\":\"#3366CC\"", json);
    }

    [Fact]
    public void Set_and_clear_answer_a_model_change_and_list_is_read_only()
    {
        Assert.IsAssignableFrom<IModelChangeResult>(new AppearanceChangeResult());
        Assert.False(OperationCatalog.Find("appearance.set")!.ReadOnly);
        Assert.False(OperationCatalog.Find("appearance.clear")!.ReadOnly);
        Assert.True(OperationCatalog.Find("appearance.list")!.ReadOnly);
        Assert.Equal(typeof(AppearanceChangeResult), OperationCatalog.Find("appearance.clear")!.ResultType);
    }
}
