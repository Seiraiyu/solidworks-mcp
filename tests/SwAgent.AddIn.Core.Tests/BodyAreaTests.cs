using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class BodyAreaTests
{
    [Fact]
    public void A_solid_bodys_area_is_its_mass_properties_area()
    {
        Assert.Equal(2800, BodyArea.Mm2(BodyKind.Solid, 0.0028, new[] { 0.0008, 0.0004 }), 9);
    }

    [Fact]
    public void A_surface_bodys_area_is_its_faces_not_its_mass_properties_boundary_length()
    {
        // 11.D's diagnostic pass: GetMassProperties[4] of a 30 × 20 mm surface read 0.1, its boundary's 100 mm in metres.
        Assert.Equal(600, BodyArea.Mm2(BodyKind.Surface, 0.1, new[] { 0.0006 }), 9);
        Assert.Equal(2000, BodyArea.Mm2(BodyKind.Surface, 0.12, new[] { 0.0008, 0.0006, 0.0006 }), 9);
        Assert.Equal(0, BodyArea.Mm2(BodyKind.Surface, 0.1, new double[0]), 9);
    }
}
