using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class DiagComponentTests : MirrorTestBase
{
    AddInServices Diagnostics(bool on = true) =>
        new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 1, NullLog.Instance, diagnosticsEnabled: on));

    string PlaneRef => Services.References.Describe(Doc, Right).Reference!;

    DiagMirrorResult Mirror(ComponentMirrorKind kind, int recipe = 0, bool on = true) =>
        Run(new DiagMirrorComponentsOperation(Diagnostics(on)), new DiagMirrorRequest
        {
            Document = "stand.SLDASM", Components = { "base-1" }, Plane = PlaneRef, Kind = kind, Recipe = recipe,
        });

    [Fact]
    public void A_copy_is_made_with_the_recipe_asked_measured_raw_and_undone()
    {
        var r = Mirror(ComponentMirrorKind.Copy, recipe: 2);
        Assert.Equal(2, Assert.Single(Asm.MirrorRecipesAsked));
        Assert.True(r.Made);
        Assert.StartsWith("recipe 2:", r.Recipe);
        Assert.Equal("MirrorComponent1", r.Feature);
        var copy = Assert.Single(r.Copies);
        Assert.Equal("x_flipped", copy.Orientation);
        Assert.Equal(0, copy.OffsetMm!.Value, 9);
        Assert.Equal(r.ComponentsBefore + 1, r.ComponentsAfter);
        Assert.Empty(Asm.MirrorItems);
        Assert.Equal(2, Asm.Items.Count);
        Assert.Contains("deleted MirrorComponent1", r.Undone);
    }

    [Fact]
    public void An_opposite_hand_part_reports_its_file_and_the_file_is_deleted_after()
    {
        var r = Mirror(ComponentMirrorKind.OppositeHand);
        var file = Assert.Single(r.Files);
        Assert.Equal(PathOf("base-mirror.SLDPRT"), file.Path);
        Assert.True(file.Exists);
        Assert.Equal(0, Assert.Single(r.Copies).OffsetMm!.Value, 9);
        Assert.False(File.Exists(PathOf("base-mirror.SLDPRT")));
        Assert.Contains("deleted 1 file", r.Undone);
    }

    [Fact]
    public void The_array_probe_is_never_asked_again_once_its_kind_is_a_gap()
    {
        // The copy probe failed at mirror 1 (run 20261202-122451-274), and opposite hand was not probed: both are gaps (#76, #77).
        foreach (var kind in new[] { ComponentMirrorKind.Copy, ComponentMirrorKind.OppositeHand })
        {
            var e = Fails(() => Mirror(kind, recipe: ComponentRecipes.ArraysRecipe));
            Assert.Equal(ErrorCode.InvalidArgument, e.Code);
            Assert.Contains("never asked again", e.Message);
        }
        Assert.Empty(Asm.MirrorRecipesAsked);
    }

    [Fact]
    public void A_put_back_that_takes_a_new_instance_number_still_leaves_the_assembly_as_found()
    {
        // SOLIDWORKS 2027 put mir-pin-1 back as mir-pin-2 (12.C's pass): the check compares files and counts, not names.
        Asm.ReplaceRenumbers = true;
        var r = Run(new DiagReplaceComponentOperation(Diagnostics()), new DiagReplaceRequest
        {
            Document = "stand.SLDASM", Component = "pin-1", Path = PathOf("longpin.SLDPRT"), Recipe = 0,
        });
        Assert.True(r.Replaced);
        Assert.Equal("longpin-1", r.After!.Name);
        Assert.StartsWith("True", r.PutBack);
        Assert.Equal("pin-2", Pin.Info.Name);
        Assert.Equal(PathOf("pin.SLDPRT"), Pin.Info.Path);
    }

    [Fact]
    public void An_existing_target_file_is_refused_before_SOLIDWORKS_is_asked()
    {
        File.WriteAllText(PathOf("base-mirror.SLDPRT"), "theirs");
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Mirror(ComponentMirrorKind.OppositeHand)).Code);
        Assert.Equal("theirs", File.ReadAllText(PathOf("base-mirror.SLDPRT")));
        Assert.Empty(Asm.MirrorRecipesAsked);
    }

    [Fact]
    public void Replace_reports_before_and_after_with_the_mates_and_puts_it_back()
    {
        Asm.BreaksMates[PathOf("stub.SLDPRT")] = new System.Collections.Generic.HashSet<string> { "Concentric1" };
        var r = Run(new DiagReplaceComponentOperation(Diagnostics()), new DiagReplaceRequest
        {
            Document = "stand.SLDASM", Component = "pin-1", Path = PathOf("stub.SLDPRT"), Recipe = 0,
        });
        Assert.True(r.Replaced);
        Assert.Equal("pin-1", r.Before.Name);
        Assert.Equal("stub-1", r.After!.Name);
        Assert.True(r.SameObject);
        Assert.Contains("Concentric1: swMateErrorEntityMissing", r.After.Mates);
        Assert.Contains("Concentric1: ok", r.Before.Mates);
        Assert.StartsWith("True", r.PutBack);
        Assert.Equal("pin-1", Pin.Info.Name);
        Assert.Equal(PathOf("pin.SLDPRT"), Pin.Info.Path);
    }

    [Fact]
    public void Both_are_refused_unless_diagnostics_are_on() =>
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Mirror(ComponentMirrorKind.Copy, on: false)).Code);
}
