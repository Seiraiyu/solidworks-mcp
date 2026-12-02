using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Plan 12.E, Task 12. On SOLIDWORKS 2027 SP0 nothing takes a crop off again (12.E's diagnostic pass, #94), so a failed
/// crop could not be rolled back and view.crop is a stated gap (design 1142 Q-A, Q1606): refused before anything is drawn.
/// </summary>
public class ViewCropTests : ViewExtrasTestBase
{
    ViewCropResult Crop(CropCircle? circle = null, CropRectangle? rectangle = null) =>
        Run(new ViewCropOperation(Services), new ViewCropRequest { View = Front.Facts.Name, Circle = circle, Rectangle = rectangle });

    [Fact]
    public void Crops_are_a_stated_gap()
    {
        Assert.NotNull(ViewExtraRecipes.Gap(ViewExtraKind.Crop));
        var e = Fails(() => Crop(new CropCircle { Centre = new ModelPlace { Point = new Point3(30, 20, 20) }, RadiusMm = 10 }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("#94", e.Message);
        Assert.Equal("crop", e.Error.Details!["gap"]);
        Assert.Empty(Drw.Recipes);
        Assert.Empty(Drw.Sketched);
        Assert.False(Drw.ReadView(Front.Facts.Name)!.Cropped);
    }
}
