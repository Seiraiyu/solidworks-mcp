using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class ComponentReplaceTests : MirrorTestBase
{
    ComponentReplaceResult Replace(string path, string component = "pin-1", bool? all = null, bool? allowBroken = null, string? configuration = null) =>
        Run(new ComponentReplaceOperation(Services), new ComponentReplaceRequest
        {
            Document = "stand.SLDASM", Components = { component }, Path = path, AllInstances = all, AllowBrokenMates = allowBroken, Configuration = configuration,
        });

    void StubBreaksTheConcentric() => Asm.BreaksMates[PathOf("stub.SLDPRT")] = new HashSet<string> { "Concentric1" };

    [Fact]
    public void A_pin_replaced_by_a_longer_pin_keeps_its_mate_and_says_which_became_which()
    {
        var r = Replace(PathOf("longpin.SLDPRT"));
        var c = Assert.Single(r.Components);
        Assert.Equal("pin-1", c.Was);
        Assert.Equal("longpin-1", c.Name);
        Assert.StartsWith("r1.component.", c.Reference);
        Assert.Equal(PathOf("longpin.SLDPRT"), c.Path);
        Assert.Equal("Default", c.Configuration);
        Assert.False(c.Moved);
        var m = Assert.Single(r.Mates);
        Assert.Equal("Concentric1", m.Name);
        Assert.Equal(ReplacedMateState.Kept, m.State);
        Assert.Equal("file", Assert.Single(r.Change.Changed).Property);
        Assert.Contains("configurations of longpin.SLDPRT", Asm.Calls);
    }

    [Fact]
    public void A_replacement_that_breaks_a_mate_is_put_back_with_the_mate_as_it_was()
    {
        StubBreaksTheConcentric();
        var e = Fails(() => Replace(PathOf("stub.SLDPRT")));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("mates_broken", e.Error.Details!["check"]);
        Assert.Contains("Concentric1", e.Message);
        Assert.Equal("pin-1", Pin.Info.Name);
        Assert.Equal(PathOf("pin.SLDPRT"), Pin.Info.Path);
        Assert.Null(Asm.ReadMate(Asm.MateByName("Concentric1")!).Error);
        Assert.Contains("replace stub-1 with pin.SLDPRT", Asm.Calls);
    }

    [Fact]
    public void As_on_2027_a_same_shape_pin_breaking_the_mate_is_put_back_though_the_put_back_renumbers_it()
    {
        // 12.C's live measurement: replacing a pin by a same-diameter pin broke its mates, and a put-back came back as pin-2.
        Asm.BreaksMates[PathOf("longpin.SLDPRT")] = new HashSet<string> { "Concentric1" };
        Asm.ReplaceRenumbers = true;
        var e = Fails(() => Replace(PathOf("longpin.SLDPRT")));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("mates_broken", e.Error.Details!["check"]);
        Assert.Equal("pin-2", Pin.Info.Name);
        Assert.Equal(PathOf("pin.SLDPRT"), Pin.Info.Path);
        Assert.Null(Asm.ReadMate(Asm.MateByName("Concentric1")!).Error);
        Assert.Empty(Doc.Problems);
    }

    [Fact]
    public void Allowed_a_broken_mate_is_kept_and_listed_broken()
    {
        StubBreaksTheConcentric();
        var r = Replace(PathOf("stub.SLDPRT"), allowBroken: true);
        var m = Assert.Single(r.Mates);
        Assert.Equal(ReplacedMateState.Broken, m.State);
        Assert.Equal("swMateErrorEntityMissing", m.Error);
        Assert.Equal("stub-1", Pin.Info.Name);
    }

    [Fact]
    public void Allowed_broken_mates_tolerate_the_mates_folder_only_while_one_is_broken()
    {
        // The mates folder in error with no mate broken is a new rebuild error like any other, allow_broken_mates or not.
        Asm.OnSolve = a => Doc.Problems.Add(new RebuildItem { Feature = "Mates", Code = "swFeatureErrorUnknown" });
        var e = Fails(() => Replace(PathOf("longpin.SLDPRT"), allowBroken: true));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Contains("Mates", e.Message);
    }

    [Fact]
    public void All_instances_replaces_every_top_level_instance_of_the_file()
    {
        Asm.AddComponent("pin-2", PathOf("pin.SLDPRT"), new Point3(50, 300, 0));
        var r = Replace(PathOf("longpin.SLDPRT"), all: true);
        Assert.Equal(new[] { "pin-1", "pin-2" }, r.Components.Select(c => c.Was).OrderBy(n => n));
        Assert.All(r.Components, c => Assert.StartsWith("longpin-", c.Name));
        Assert.Equal(r.Change.ComponentsBefore, r.Change.ComponentsAfter);
    }

    [Fact]
    public void A_configuration_the_file_lacks_is_refused_naming_those_it_has()
    {
        var e = Fails(() => Replace(PathOf("longpin.SLDPRT"), configuration: "Long"));
        Assert.Equal("/configuration", e.Error.Details!["field"]);
        Assert.Contains("Default", e.Message);
        Assert.DoesNotContain(Asm.Calls, c => c.StartsWith("replace"));
    }

    [Fact]
    public void The_components_own_file_and_a_missing_file_are_refused()
    {
        Assert.Equal("/components/0", Fails(() => Replace(PathOf("pin.SLDPRT"))).Error.Details!["field"]);
        Assert.Equal("/path", Fails(() => Replace(PathOf("nope.SLDPRT"))).Error.Details!["field"]);
        Assert.Equal("/path", Fails(() => Replace(PathOf("pin.STEP"))).Error.Details!["field"]);
    }

    [Fact]
    public void SOLIDWORKS_refusing_is_operation_failed_with_nothing_changed()
    {
        Asm.ReplaceRefused = true;
        var e = Fails(() => Replace(PathOf("longpin.SLDPRT")));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Equal("pin-1", Pin.Info.Name);
    }
}
