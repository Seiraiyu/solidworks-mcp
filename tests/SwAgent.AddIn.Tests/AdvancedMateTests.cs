using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class AdvancedMateSeamTests : MateTestBase
{
    [Fact]
    public void The_fake_makes_an_advanced_mate_with_every_entity_and_its_kind()
    {
        var spec = new AdvancedMateSpec { Kind = MateKind.Symmetric, Groups = new[] { new object[] { BlockLeft, PinSide }, new object[] { PlateLeft } } };
        var made = Asm.AddAdvancedMate(spec, out string? error, out string recipe);
        Assert.NotNull(made);
        Assert.Null(error);
        Assert.Equal("fake", recipe);
        var m = Asm.MateItems.Single();
        Assert.Equal(MateKind.Symmetric, m.Facts.Kind);
        Assert.Equal(3, m.Sides.Count);
        Assert.Contains("mate symmetric", Asm.Calls);
    }
}

public class AdvancedMateBaseTests
{
    [Fact]
    public void The_base_is_an_assembly_change() =>
        Assert.True(typeof(AssemblyChangeOperation<MateSymmetricRequest, AdvancedMateResult>).IsAssignableFrom(typeof(AdvancedMateOperation<MateSymmetricRequest>)));
}

public class MateSymmetricTests : MateTestBase
{
    // The assembly's right plane (x = 0). plate-1's left face is moved to x = -20 so that the block's face, at x = 0 with
    // normal +x, mirrors it after a solve that moves the block +20 mm.
    internal readonly FakeEntity Right;

    public MateSymmetricTests()
    {
        Right = Doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "Right Plane", Geometry = GeometryType.Plane, Origin = new Point3(0, 0, 0), Normal = new Vector3(1, 0, 0) });
        PlateLeft.Info.Origin = new Point3(-20, 10, 5);
        BlockLeft.Info.Normal = new Vector3(1, 0, 0);
    }

    AdvancedMateResult Symmetric(FakeEntity a, FakeEntity b) =>
        Run(new MateSymmetricOperation(Services), new MateSymmetricRequest { Document = "stand.SLDASM", Entities = { Side(Ref(a)), Side(Ref(b)) }, Plane = Side(Ref(Right)) });

    [Fact]
    public void A_face_moved_to_plus_20_mirrors_one_at_minus_20_about_the_right_plane()
    {
        Asm.OnMate = (_, _) => Move(Block, 20, 0, 0);
        var r = Symmetric(PlateLeft, BlockLeft);
        Assert.Equal(MateKind.Symmetric, r.Mate.Kind);
        Assert.Null(MateGeometry.Failing(r.Measured));
        Assert.Equal(new[] { "plane_offsets_mm", "mirror_angle_deg" }, r.Measured.Select(m => m.Condition));
        Assert.Contains("mate symmetric", Asm.Calls);
    }

    [Fact]
    public void A_symmetric_mate_that_does_not_hold_is_deleted_and_the_block_put_back()
    {
        Asm.OnMate = (_, _) => Move(Block, 21, 0, 0);
        var e = Fails(() => Symmetric(PlateLeft, BlockLeft));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("plane_offsets_mm", e.Error.Details!["check"]);
        Assert.Empty(Asm.MateItems);
        Assert.Equal(0, Block.Info.Transform.Origin.X, 9);
    }

    [Fact]
    public void A_vertex_and_a_face_are_refused_before_SOLIDWORKS_is_asked()
    {
        var corner = Asm.AddEntity("block-1", ReferenceKind.Vertex, new EntityInfo { Geometry = GeometryType.Point, Origin = new Point3(0, 40, 0) });
        var e = Fails(() => Symmetric(PlateLeft, corner));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("mate"));
    }

    [Fact]
    public void Two_entities_exactly()
    {
        var e = Fails(() => Run(new MateSymmetricOperation(Services), new MateSymmetricRequest { Document = "stand.SLDASM", Entities = { Side(Ref(PlateLeft)) }, Plane = Side(Ref(Right)) }));
        Assert.Equal("/entities", e.Error.Details!["field"]);
    }
}

public class MateWidthTests : MateTestBase
{
    // A 30 mm gap between wall-1's right face (x = 10) and wall-2's left face (x = 40); tab-1 is 10 mm thick, at x = 12 to 22.
    internal readonly FakeComponent Tab;
    internal readonly FakeEntity WallRight, WallLeft, TabLeft, TabRight;

    public MateWidthTests()
    {
        Asm.AddComponent("wall-1", PathOf("base.SLDPRT"), fix: true);
        Asm.AddComponent("wall-2", PathOf("base.SLDPRT"), new Point3(40, 0, 0), fix: true);
        Tab = Asm.AddComponent("tab-1", PathOf("pin.SLDPRT"), new Point3(12, 0, 0));
        WallRight = Plane("wall-1", 10, 1);
        WallLeft = Plane("wall-2", 40, -1);
        TabLeft = Plane("tab-1", 12, -1);
        TabRight = Plane("tab-1", 22, 1);
    }

    FakeEntity Plane(string component, double x, double nx) =>
        Asm.AddEntity(component, ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, Origin = new Point3(x, 0, 5), Normal = new Vector3(nx, 0, 0), AreaMm2 = 100 });

    AdvancedMateResult Width(WidthOption? option = null, double? distance = null, double? percent = null) =>
        Run(new MateWidthOperation(Services), new MateWidthRequest
        {
            Document = "stand.SLDASM", Width = { Side(Ref(WallRight)), Side(Ref(WallLeft)) }, Tab = { Side(Ref(TabLeft)), Side(Ref(TabRight)) },
            Option = option, DistanceMm = distance, Percent = percent,
        });

    [Fact]
    public void A_centred_tab_moves_to_the_middle_and_measures_zero()
    {
        Asm.OnMate = (_, _) => Move(Tab, 8, 0, 0);
        var r = Width();
        Assert.Equal(MateKind.Width, r.Mate.Kind);
        Assert.Equal(WidthOption.Centred, r.Mate.Option);
        Assert.Equal(0, r.Measured.Single().Measured, 9);
    }

    [Fact]
    public void A_distance_tab_sits_its_distance_from_the_first_face()
    {
        Asm.OnMate = (_, _) => Move(Tab, 2, 0, 0);
        var r = Width(WidthOption.Distance, distance: 4);
        Assert.Equal(4, r.Measured.Single().Measured, 9);
    }

    [Theory]
    [InlineData(WidthOption.Distance, null, null, "/distance_mm")]
    [InlineData(WidthOption.Centred, 4.0, null, "/distance_mm")]
    [InlineData(WidthOption.Percent, null, 120.0, "/percent")]
    [InlineData(WidthOption.Free, null, 50.0, "/percent")]
    public void Values_belong_to_their_options(WidthOption option, double? distance, double? percent, string field)
    {
        var e = Fails(() => Width(option, distance, percent));
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("mate"));
    }

    [Fact]
    public void Width_faces_that_are_not_parallel_are_refused()
    {
        WallLeft.Info.Normal = new Vector3(0, 1, 0);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Width()).Code);
    }

    [Fact]
    public void A_tab_that_is_not_parallel_is_refused_at_the_tab()
    {
        TabLeft.Info.Normal = new Vector3(0, 1, 0);
        Assert.Equal("/tab/0", Fails(() => Width()).Error.Details!["field"]);
    }
}

public class MateProfileCenterTests : MateTestBase
{
    AdvancedMateResult Centre(double? offset = null, bool? lockRotation = null) =>
        Run(new MateProfileCenterOperation(Services), new MateProfileCenterRequest
        {
            Document = "stand.SLDASM", Entities = { Side(Ref(PlateTop)), Side(Ref(BlockBottom)) }, OffsetMm = offset, LockRotation = lockRotation,
        });

    [Fact]
    public void The_block_comes_down_centred_on_the_plate_top()
    {
        // plate-1's top centre (20, 10, 10); block-1's bottom centre (20, 50, 0): the solve brings it to (20, 10, 10).
        Asm.OnMate = (_, _) => Move(Block, 0, -40, 10);
        var r = Centre();
        Assert.Equal(MateKind.ProfileCenter, r.Mate.Kind);
        Assert.Null(MateGeometry.Failing(r.Measured));
    }

    [Fact]
    public void An_offset_reads_along_the_normal()
    {
        Asm.OnMate = (_, _) => Move(Block, 0, -40, 13);
        var r = Centre(offset: 3, lockRotation: true);
        Assert.Equal(3, r.Measured.Single(m => m.Condition == "profile_offset_mm").Measured, 9);
        Assert.True(r.Mate.LockRotation);
    }

    [Fact]
    public void A_block_left_off_centre_fails_and_is_put_back()
    {
        Asm.OnMate = (_, _) => Move(Block, 1, -40, 10);
        var e = Fails(() => Centre());
        Assert.Equal("centre_offset_mm", e.Error.Details!["check"]);
        Assert.Equal(40, Block.Info.Transform.Origin.Y, 9);
    }

    [Fact]
    public void A_negative_offset_is_refused() =>
        Assert.Equal("/offset_mm", Fails(() => Centre(offset: -1)).Error.Details!["field"]);
}
