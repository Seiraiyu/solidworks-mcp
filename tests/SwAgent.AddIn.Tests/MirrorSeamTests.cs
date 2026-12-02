using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// base-1 (a 40 x 20 x 10 block, 8000 mm³, centre of mass (50, 10, 5)) at (30, 0, 0); pin-1 at (0, 300, 0), held by
/// Concentric1; the assembly's right plane (x = 0). Shared by the seam, diagnostic and operation tests of plan 12.C.
/// </summary>
public abstract class MirrorTestBase : AssemblyTestBase
{
    internal readonly FakeComponent Bracket, Pin;
    internal readonly FakeEntity Right;

    protected MirrorTestBase()
    {
        Bracket = Asm.AddComponent("base-1", PathOf("base.SLDPRT"), new Point3(30, 0, 0));
        Asm.SetMass("base-1", 8000, 8, new Point3(50, 10, 5));
        Pin = Asm.AddComponent("pin-1", PathOf("pin.SLDPRT"), new Point3(0, 300, 0));
        Asm.SetMass("pin-1", 2356.194, 2.356, new Point3(0, 300, 15));
        var hole = Asm.AddEntity("base-1", ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Cylinder, Origin = new Point3(0, 300, 5), Axis = new Vector3(0, 0, 1), RadiusMm = 5 });
        var shank = Asm.AddEntity("pin-1", ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Cylinder, Origin = new Point3(0, 300, 15), Axis = new Vector3(0, 0, 1), RadiusMm = 5 });
        Asm.AddMate(new MateSpec { Type = MateType.Concentric, Entities = new object[] { hole, shank } }, out _);
        Right = Doc.Entities.Single(e => e.Info.Name == "Ebene rechts");
        Right.Info.Origin = new Point3(0, 0, 0);
        File.WriteAllText(PathOf("longpin.SLDPRT"), "file");
        File.WriteAllText(PathOf("stub.SLDPRT"), "file");
    }

    internal string Folder2 => Path.GetDirectoryName(PathOf("x"))!;
}

public class MirrorSeamTests : MirrorTestBase
{
    ComponentMirrorSpec Spec(ComponentMirrorKind kind) =>
        new ComponentMirrorSpec { Seeds = new object[] { Bracket.Entity }, Plane = Right, Kind = kind, Folder = Folder2, Suffix = "-mirror" };

    [Fact]
    public void A_copy_is_another_instance_of_the_seeds_file_at_a_rigid_mirror_placement()
    {
        var mirror = Asm.Mirror(Spec(ComponentMirrorKind.Copy), out string tried);
        Assert.Equal("fake: made MirrorComponent1", tried);
        var facts = Asm.ReadMirror(mirror!);
        Assert.Equal("MirrorComponent1", facts.Name);
        var copy = Asm.Of(Assert.Single(facts.Made));
        Assert.Equal(Bracket.Info.Path, copy.Info.Path);
        Assert.Equal(-70, copy.Info.Transform.Origin.X, 9);
        Assert.Equal(-50, Asm.Mass(copy.Entity, out _)!.CenterOfMass!.X, 9);
        Assert.Same(Bracket.Entity, Assert.Single(facts.Seeds));
    }

    [Fact]
    public void An_opposite_hand_part_is_a_new_file_in_the_folder_and_deleting_the_mirror_leaves_it_for_the_caller()
    {
        var mirror = Asm.Mirror(Spec(ComponentMirrorKind.OppositeHand), out _);
        var made = Asm.Of(Assert.Single(Asm.ReadMirror(mirror!).Made));
        Assert.Equal(PathOf("base-mirror.SLDPRT"), made.Info.Path);
        Assert.True(File.Exists(PathOf("base-mirror.SLDPRT")));
        Asm.DeleteMirrors(new[] { mirror! });
        Assert.Empty(Asm.Mirrors());
        Assert.DoesNotContain(Asm.Items, c => c.Info.Name == made.Info.Name);
        Assert.True(File.Exists(PathOf("base-mirror.SLDPRT")));
    }

    [Fact]
    public void Replace_renames_the_component_after_its_new_file_and_breaks_the_mates_a_test_names()
    {
        Asm.BreaksMates[PathOf("stub.SLDPRT")] = new System.Collections.Generic.HashSet<string> { "Concentric1" };
        var conf = Asm.ConfigurationsOf(PathOf("stub.SLDPRT"));
        Assert.Equal("Default", conf.Active);
        Assert.True(Asm.Replace(new ReplaceSpec { Components = new object[] { Pin.Entity }, Path = PathOf("stub.SLDPRT"), Configuration = "Default" }, out _));
        Assert.Equal("stub-1", Pin.Info.Name);
        Assert.Equal(PathOf("stub.SLDPRT"), Pin.Info.Path);
        Assert.NotNull(Asm.ReadMate(Asm.MateByName("Concentric1")!).Error);
        Assert.True(Asm.Replace(new ReplaceSpec { Components = new object[] { Pin.Entity }, Path = PathOf("pin.SLDPRT"), Configuration = "Default" }, out _));
        Assert.Equal("pin-1", Pin.Info.Name);
        Assert.Null(Asm.ReadMate(Asm.MateByName("Concentric1")!).Error);
        Assert.Empty(Doc.Problems);
    }
}
