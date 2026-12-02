using System;
using SwAgent.AddIn.Core;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class SurfaceEditsTests
{
    [Fact]
    public void A_planar_surface_thickens_to_its_area_times_the_thickness()
    {
        Assert.Equal((3200.0, 3200.0), SurfaceEdits.Thickened(1600, 2, null));
    }

    [Fact]
    public void A_cylinder_bounds_the_thickened_volume_by_Steiner()
    {
        // A half cylinder of radius 10 mm and 20 mm long is 200π mm². Thickened 2 mm outward it is π(12² - 10²)/2 × 20 = 440π mm³;
        // inward π(10² - 8²)/2 × 20 = 360π mm³: exactly the bound's two ends.
        var (low, high) = SurfaceEdits.Thickened(200 * Math.PI, 2, 10);
        Assert.Equal(360 * Math.PI, low, 9);
        Assert.Equal(440 * Math.PI, high, 9);
    }

    [Fact]
    public void Within_widens_each_end_relatively()
    {
        Assert.True(SurfaceEdits.Within(3200.001, 3200, 3200, 1e-6));
        Assert.False(SurfaceEdits.Within(3200.01, 3200, 3200, 1e-6));
        Assert.True(SurfaceEdits.Within(1000, 360, 1100, 1e-6));
        Assert.False(SurfaceEdits.Within(359, 360, 1100, 1e-6));
    }
}
