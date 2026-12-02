using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class MaterialContractTests
{
    [Fact]
    public void Protocol_20_and_later_speak_materials()
    {
        Assert.True(Protocol.Version >= 20, $"protocol {Protocol.Version} speaks materials from 20 on");
    }

    [Fact]
    public void The_material_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), OperationFamilies.DefaultDeadline("material"));
    }

    [Fact]
    public void An_entry_round_trips_with_its_density_in_kg_per_cubic_metre()
    {
        var entry = new MaterialEntry { Database = "solidworks materials", Classification = "Steel", Name = "AISI 1020", DensityKgM3 = 7900 };
        string json = JsonCodec.Serialize(entry);
        Assert.Contains("\"database\":\"solidworks materials\"", json);
        Assert.Contains("\"density_kg_m3\":7900", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<MaterialEntry>(json)));
    }

    [Fact]
    public void A_set_request_without_configurations_or_bodies_leaves_them_out()
    {
        string json = JsonCodec.Serialize(new MaterialSetRequest { Material = "AISI 1020" });
        Assert.DoesNotContain("\"configurations\"", json);
        Assert.DoesNotContain("\"bodies\"", json);
        Assert.Contains("\"material\":\"AISI 1020\"", json);
    }

    [Fact]
    public void A_configurations_material_round_trips_with_its_bodies()
    {
        var c = new ConfigurationMaterial
        {
            Configuration = "Default", Material = "AISI 1020", Database = "solidworks materials", Active = true,
            Bodies = new List<BodyMaterial> { new BodyMaterial { Body = "Cube", Material = "Copper", Database = "solidworks materials", Own = true, VolumeMm3 = 1000 } },
        };
        string json = JsonCodec.Serialize(c);
        Assert.Contains("\"own\":true", json);
        Assert.Contains("\"volume_mm3\":1000", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<ConfigurationMaterial>(json)));
    }

    [Fact]
    public void Material_set_answers_a_model_change()
    {
        Assert.IsAssignableFrom<IModelChangeResult>(new MaterialSetResult());
        Assert.False(OperationCatalog.Find("material.set")!.ReadOnly);
        Assert.True(OperationCatalog.Find("material.list")!.ReadOnly);
        Assert.True(OperationCatalog.Find("material.get")!.ReadOnly);
    }
}
