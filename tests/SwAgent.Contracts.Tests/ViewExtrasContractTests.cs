using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

/// <summary>Plan 12.E, Task 9.</summary>
public class ViewExtrasContractTests
{
    [Fact]
    public void Requests_and_results_use_wire_names()
    {
        string request = JsonCodec.Serialize(new ViewBreakRequest { View = "Drawing View2", Orientation = BreakOrientation.Horizontal, FromMm = 50, ToMm = 150, GapMm = 10, Style = BreakStyle.SmallZigzag });
        Assert.Contains("\"from_mm\":50", request);
        Assert.Contains("\"gap_mm\":10", request);
        Assert.Contains("\"small_zigzag\"", request);
        string crop = JsonCodec.Serialize(new ViewCropRequest { View = "v", Rectangle = new CropRectangle { CornerA = new ModelPlace { Point = new Point3(1, 2, 3) } } });
        Assert.Contains("\"corner_a\":", crop);
        Assert.Contains("\"broken\":false", JsonCodec.Serialize(new ViewSetRequest { View = "v", Broken = false }));
        Assert.Contains("\"facing\":", JsonCodec.Serialize(new ViewAuxiliaryResult { Facing = new Vector3(1, 0, 0) }));
    }

    [Theory]
    [InlineData("view.auxiliary")]
    [InlineData("view.break")]
    [InlineData("view.crop")]
    public void Each_is_a_view_operation_that_says_how_it_is_checked(string name)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("view", op.Family);
        Assert.Contains("Checked by measuring", op.Description);
        Assert.Contains("rolled back", op.Description);
    }

    [Fact]
    public void View_set_takes_a_break_or_a_crop_out() =>
        Assert.Contains("broken: false", OperationCatalog.Find("view.set")!.Description);
}
