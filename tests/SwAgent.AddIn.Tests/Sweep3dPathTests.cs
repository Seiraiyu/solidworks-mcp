using System.Collections.Generic;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class Sweep3dPathTests : FeatureTestBase
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    SketchCreateResult Path(Point3 end) => Run(new SketchCreate3dOperation(Services), new SketchCreate3dRequest
    {
        Lines = new List<Sketch3dLine> { new Sketch3dLine { Id = "path", Start = Q(0, 0, 0), End = end } },
    });

    FeatureResult Sweep(FeatureSweepRequest request) => Run(new FeatureSweepOperation(Services), request);

    [Fact]
    public void A_boss_along_a_3d_line_is_area_times_its_length_along_the_profiles_normal()
    {
        Part();
        Path(Q(0, 0, 30));
        var made = Sweep(new FeatureSweepRequest { Profile = "Sketch1", Path = "3DSketch1" });
        Assert.Equal(24000, made.Change.VolumeAfterMm3, 6);
        Assert.Contains(made.Checks, c => c.Contains("800 mm² × 30 mm"));
    }

    [Fact]
    public void A_slanted_3d_path_is_checked_along_the_normal_not_its_length()
    {
        Part();
        Path(Q(30, 0, 40));
        // The fake sweeps area × the path's 50 mm; a prism along that path holds area × its 40 mm along the normal.
        var e = Fails(() => Sweep(new FeatureSweepRequest { Profile = "Sketch1", Path = "3DSketch1" }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("800 mm² × 40 mm", e.Message);
    }

    [Fact]
    public void A_3d_sketch_is_no_profile()
    {
        Part();
        Path(Q(0, 0, 30));
        Assert.Equal("profile", Fails(() => Sweep(new FeatureSweepRequest { Profile = "3DSketch1", Path = "Sketch1" })).Error.Details!["field"]);
        Assert.Equal("sketch", Fails(() => Run(new FeatureExtrudeOperation(Services), new FeatureExtrudeRequest { Sketch = "3DSketch1", DepthMm = 5 })).Error.Details!["field"]);
    }
}
