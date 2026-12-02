using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class BodyContractTests
{
    [Fact]
    public void The_body_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), OperationFamilies.DefaultDeadline("body"));
    }

    [Fact]
    public void Body_is_a_reference_kind_on_the_wire()
    {
        Assert.Equal("body", WireNames.ForEnum(ReferenceKind.Body));
    }

    [Fact]
    public void A_body_round_trips_with_its_kind_volume_and_centroid()
    {
        var body = new BodyInfo
        {
            Name = "Boss-Extrude1", Reference = "r1.body.AQ", Kind = BodyKind.Solid, Faces = 6, VolumeMm3 = 8000, AreaMm2 = 2400,
            Centroid = new Point3(10, 10, 10), Box = new Box3 { Min = new Point3(0, 0, 0), Max = new Point3(20, 20, 20) },
        };
        string json = JsonCodec.Serialize(body);
        Assert.Contains("\"kind\":\"solid\"", json);
        Assert.Contains("\"volume_mm3\":8000", json);
        Assert.Contains("\"centroid\":{", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<BodyInfo>(json)));
    }

    [Fact]
    public void A_move_names_its_translation_and_a_rotation_its_axis()
    {
        string move = JsonCodec.Serialize(new BodyMoveCopyRequest { Bodies = new List<string> { "A" }, TranslateMm = new Vector3(50, 0, 0) });
        Assert.Contains("\"translate_mm\":{", move);
        Assert.DoesNotContain("\"rotate\"", move);
        string turn = JsonCodec.Serialize(new BodyMoveCopyRequest { Bodies = new List<string> { "A" }, Rotate = new BodyRotation { Axis = BodyAxis.Z, AngleDeg = 90 } });
        Assert.Contains("\"axis\":\"z\"", turn);
        Assert.Contains("\"angle_deg\":90", turn);
    }

    [Fact]
    public void A_combine_names_its_boolean()
    {
        string json = JsonCodec.Serialize(new BodyCombineRequest { Operation = BodyBoolean.Subtract, Main = "A", Bodies = new List<string> { "B" } });
        Assert.Contains("\"operation\":\"subtract\"", json);
        Assert.Contains("\"main\":\"A\"", json);
    }

    [Fact]
    public void A_model_change_counts_surface_bodies()
    {
        string json = JsonCodec.Serialize(new ModelChange { SurfaceBodiesBefore = 1, SurfaceBodiesAfter = 2, SurfaceAreaAfterMm2 = 1600 });
        Assert.Contains("\"surface_bodies_before\":1", json);
        Assert.Contains("\"surface_bodies_after\":2", json);
        Assert.Contains("\"surface_area_after_mm2\":1600", json);
    }

    [Fact]
    public void Features_take_bodies_as_their_scope_and_model_find_takes_a_body()
    {
        Assert.Contains("\"bodies\":[\"A\"]", JsonCodec.Serialize(new FeatureExtrudeRequest { Sketch = "Sketch1", Bodies = new List<string> { "A" } }));
        Assert.Contains("\"bodies\":[\"A\"]", JsonCodec.Serialize(new FeatureRevolveRequest { Sketch = "Sketch1", Axis = "Line1", Bodies = new List<string> { "A" } }));
        Assert.Contains("\"bodies\":[\"A\"]", JsonCodec.Serialize(new FeatureSweepRequest { Profile = "Sketch1", Path = "Sketch2", Bodies = new List<string> { "A" } }));
        Assert.Contains("\"bodies\":[\"A\"]", JsonCodec.Serialize(new FeatureLoftRequest { Profiles = new List<string> { "Sketch1", "Sketch2" }, Bodies = new List<string> { "A" } }));
        Assert.Contains("\"body\":\"A\"", JsonCodec.Serialize(new ModelFindRequest { Kind = TopologyKind.Face, Body = "A" }));
        Assert.DoesNotContain("\"bodies\"", JsonCodec.Serialize(new FeatureExtrudeRequest { Sketch = "Sketch1" }));
    }

    [Fact]
    public void Body_changes_answer_a_model_change_and_the_list_is_read_only()
    {
        Assert.IsAssignableFrom<IModelChangeResult>(new BodyChangeResult());
        Assert.True(OperationCatalog.Find("body.list")!.ReadOnly);
        foreach (string name in new[] { "body.combine", "body.split", "body.move_copy", "body.delete" }) Assert.False(OperationCatalog.Find(name)!.ReadOnly, name);
    }
}
