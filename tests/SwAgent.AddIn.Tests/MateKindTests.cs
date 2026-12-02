using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class MateKindTests
{
    [Theory]
    [InlineData("MateCoincident", ReferenceKind.Mate)]
    [InlineData("MateDistanceDim", ReferenceKind.Mate)]
    [InlineData("MatePlanarAngleDim", ReferenceKind.Mate)]
    [InlineData("MateLock", ReferenceKind.Mate)]
    [InlineData("MateGroup", ReferenceKind.Feature)]
    [InlineData("RefPlane", ReferenceKind.Plane)]
    public void Mate_features_are_named_as_mates(string typeName, ReferenceKind kind) =>
        Assert.Equal(kind, SolidWorksDocument.FeatureKind(typeName));

    [Theory]
    [InlineData(MateType.Coincident, 0)]
    [InlineData(MateType.Concentric, 1)]
    [InlineData(MateType.Distance, 5)]
    [InlineData(MateType.Angle, 6)]
    [InlineData(MateType.Lock, 16)]
    public void Mate_types_map_both_ways(MateType type, int sw)
    {
        Assert.Equal(sw, SolidWorksCodes.MateType(type));
        Assert.Equal(type, SolidWorksCodes.MateTypeOf(sw));
    }

    [Fact]
    public void Other_mates_have_no_standard_type_but_keep_their_name()
    {
        Assert.Null(SolidWorksCodes.MateTypeOf(10));
        Assert.Equal("swMateGEAR", SolidWorksCodes.MateTypeName(10));
    }

    [Fact]
    public void Add_mate_errors_and_alignments_are_named()
    {
        Assert.Equal("swAddMateError_OverDefinedAssembly", SolidWorksCodes.AddMateError(5));
        Assert.Equal(1, SolidWorksCodes.Align(MateAlignment.AntiAligned));
        Assert.Equal(MateAlignment.Closest, SolidWorksCodes.AlignmentOf(2));
    }

    [Theory]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateSYMMETRIC, MateKind.Symmetric)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateWIDTH, MateKind.Width)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMatePROFILECENTER, MateKind.ProfileCenter)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateGEAR, MateKind.Gear)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateRACKPINION, MateKind.RackPinion)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateSCREW, MateKind.Screw)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateCAMFOLLOWER, MateKind.Cam)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateHINGE, MateKind.Hinge)]
    [InlineData(SolidWorks.Interop.swconst.swMateType_e.swMateSLOT, MateKind.Slot)]
    public void Each_advanced_and_mechanical_type_has_its_kind_and_back(SolidWorks.Interop.swconst.swMateType_e type, MateKind kind)
    {
        Assert.Equal(kind, SolidWorksCodes.MateKindOf((int)type));
        Assert.Equal((int)type, SolidWorksCodes.MateType(kind));
        Assert.Null(SolidWorksCodes.MateKindOf((int)SolidWorks.Interop.swconst.swMateType_e.swMateDISTANCE));
    }

    [Theory]
    [InlineData(WidthOption.Centred)]
    [InlineData(WidthOption.Free)]
    [InlineData(WidthOption.Distance)]
    [InlineData(WidthOption.Percent)]
    public void Width_options_go_to_SOLIDWORKS_and_back(WidthOption option) =>
        Assert.Equal(option, SolidWorksCodes.WidthOptionOf(SolidWorksCodes.WidthOption(option)));
}
