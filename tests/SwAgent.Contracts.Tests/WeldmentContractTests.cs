using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class WeldmentContractTests
{
    [Theory]
    [InlineData("weldment.structural_member", "sw_weldment_structural_member")]
    [InlineData("weldment.trim_extend", "sw_weldment_trim_extend")]
    [InlineData("weldment.end_cap", "sw_weldment_end_cap")]
    [InlineData("weldment.gusset", "sw_weldment_gusset")]
    public void Each_weldment_change_answers_a_weldment_result(string name, string tool)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("weldment", op.Family);
        Assert.False(op.ReadOnly);
        Assert.Equal(typeof(WeldmentResult), op.ResultType);
        Assert.Equal(tool, op.ToolName);
    }

    [Theory]
    [InlineData("weldment.profiles", typeof(WeldmentProfilesResult))]
    [InlineData("weldment.cut_list", typeof(WeldmentCutListResult))]
    public void The_profiles_and_the_cut_list_are_read_only(string name, Type result)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.True(op.ReadOnly);
        Assert.Equal(result, op.ResultType);
    }

    [Fact]
    public void The_weldment_family_has_two_minutes() =>
        Assert.Equal(TimeSpan.FromSeconds(120), OperationFamilies.DefaultDeadline("weldment"));

    [Fact]
    public void A_structural_member_round_trips()
    {
        string json = JsonCodec.Serialize(new WeldmentStructuralMemberRequest
        {
            Standard = "iso", Type = "square tube", Size = "40 x 40 x 4",
            Groups = new List<StructuralMemberGroup> { new StructuralMemberGroup { Segments = new List<string> { "r1.sketch_entity.AQ" } } },
            Corner = CornerTreatment.EndButt1, GapMm = 1.5, RotationDeg = 90, MirrorProfile = ProfileAxis.Vertical,
            Alignment = new ProfileAlignment { To = "Line1", Axis = ProfileAxis.Horizontal },
        });
        Assert.Contains("\"groups\":[{\"segments\":[\"r1.sketch_entity.AQ\"]}]", json);
        Assert.Contains("\"corner\":\"end_butt1\"", json);
        Assert.Contains("\"gap_mm\":1.5", json);
        Assert.Contains("\"rotation_deg\":90", json);
        Assert.Contains("\"mirror_profile\":\"vertical\"", json);
        Assert.Contains("\"alignment\":{\"to\":\"Line1\",\"axis\":\"horizontal\"}", json);
    }

    [Fact]
    public void Trim_cap_gusset_and_cut_list_round_trip()
    {
        string trim = JsonCodec.Serialize(new WeldmentTrimExtendRequest { Members = new List<string> { "m" }, Boundary = new List<string> { "cut" }, Type = MemberTrim.EndTrim, GapMm = 0 });
        Assert.Contains("\"type\":\"end_trim\"", trim);
        string cap = JsonCodec.Serialize(new WeldmentEndCapRequest { Faces = new List<string> { "r1.face.AQ" }, ThicknessMm = 5, InsetMm = 2, ChamferMm = 1 });
        Assert.Contains("\"thickness_mm\":5", cap);
        Assert.Contains("\"inset_mm\":2", cap);
        string gusset = JsonCodec.Serialize(new WeldmentGussetRequest
        {
            Faces = new List<string> { "a", "b" }, ThicknessMm = 5, Location = GussetLocation.Middle,
            Profile = new GussetProfile { Shape = GussetShape.Polygonal, D1Mm = 50, D2Mm = 50, D3Mm = 10, ChamferMm = 5 },
        });
        Assert.Contains("\"profile\":{\"shape\":\"polygonal\",\"d1_mm\":50,\"d2_mm\":50,\"d3_mm\":10,\"chamfer_mm\":5}", gusset);
        Assert.Contains("\"location\":\"middle\"", gusset);
        var back = JsonCodec.Deserialize<WeldmentCutListRequest>("{\"document\":\"frame\",\"update\":false}");
        Assert.Equal(("frame", false), (back!.Document, back.Update!.Value));
    }

    [Fact]
    public void Property_scopes_take_a_cut_list_item()
    {
        string set = JsonCodec.Serialize(new PropertySetRequest { CutListItem = "Cut-List-Item1", Properties = new List<CustomPropertyValue> { new CustomPropertyValue { Name = "PartNo", Value = "FR-001" } } });
        Assert.Contains("\"cut_list_item\":\"Cut-List-Item1\"", set);
        Assert.DoesNotContain("cut_list_item", JsonCodec.Serialize(new PropertyListRequest()));
        Assert.Contains("\"cut_list_item\":\"Cut-List-Item1\"", JsonCodec.Serialize(new CustomPropertyScope { CutListItem = "Cut-List-Item1" }));
        Assert.Equal("Cut-List-Item2", JsonCodec.Deserialize<PropertyDeleteRequest>("{\"names\":[\"PartNo\"],\"cut_list_item\":\"Cut-List-Item2\"}")!.CutListItem);
    }
}
