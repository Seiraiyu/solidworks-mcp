using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class PropertyContractTests
{
    [Fact]
    public void Protocol_19_and_later_speak_custom_properties()
    {
        Assert.True(Protocol.Version >= 19, $"protocol {Protocol.Version} speaks custom properties from 19 on");
    }

    [Theory]
    [InlineData(CustomPropertyType.Text, "text")]
    [InlineData(CustomPropertyType.Number, "number")]
    [InlineData(CustomPropertyType.Date, "date")]
    [InlineData(CustomPropertyType.YesNo, "yes_no")]
    public void Property_types_have_snake_case_wire_names(CustomPropertyType type, string wire)
    {
        Assert.Equal(wire, WireNames.ForEnum(type));
    }

    [Fact]
    public void The_property_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), OperationFamilies.DefaultDeadline("property"));
    }

    [Fact]
    public void A_scope_round_trips_with_its_configuration_and_typed_properties()
    {
        var scope = new CustomPropertyScope
        {
            Configuration = "Long",
            Properties = new List<CustomProperty>
            {
                new CustomProperty { Name = "Weight", Type = CustomPropertyType.Text, Value = "\"SW-Mass@block.SLDPRT\"", Resolved = "63.20", Linked = true },
                new CustomProperty { Name = "Purchased", Type = CustomPropertyType.YesNo, Value = "No", Resolved = "No" },
            },
        };
        string json = JsonCodec.Serialize(scope);
        Assert.Contains("\"configuration\":\"Long\"", json);
        Assert.Contains("\"type\":\"yes_no\"", json);
        Assert.Contains("\"linked\":true", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<CustomPropertyScope>(json)));
    }

    [Fact]
    public void A_value_without_a_type_leaves_it_out()
    {
        string json = JsonCodec.Serialize(new CustomPropertyValue { Name = "PartNo", Value = "BLK-001" });
        Assert.DoesNotContain("\"type\"", json);
    }

    [Fact]
    public void Drawing_properties_says_it_is_deprecated_and_points_at_the_property_tools()
    {
        string description = OperationCatalog.Find("drawing.properties")!.Description;
        Assert.StartsWith("Deprecated: use property.list and property.set", description);
        Assert.Contains("removed in a later release", description);
    }
}
