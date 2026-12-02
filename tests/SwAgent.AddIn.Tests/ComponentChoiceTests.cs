using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>An assembly change that only adds a rebuild error, to test which errors Verify tolerates.</summary>
sealed class ProblemOperation : AssemblyChangeOperation<ComponentDeleteRequest, ComponentDeleteResult>
{
    readonly Action _change;
    readonly string[] _tolerated;

    public ProblemOperation(AddInServices services, Action change, params string[] tolerated)
        : base(services)
    {
        _change = change;
        _tolerated = tolerated;
    }

    protected override string? DocumentOf(ComponentDeleteRequest request) => request.Document;

    protected override ComponentDeleteResult Change(ISwDocument doc, ISwAssembly asm, ComponentDeleteRequest request, ModelTransaction tx, IOperationContext context)
    {
        _change();
        return new ComponentDeleteResult();
    }

    protected override void Check(ISwDocument doc, ISwAssembly asm, ComponentDeleteRequest request, ComponentDeleteResult result)
    {
    }

    protected override IEnumerable<string> ToleratedErrors(ComponentDeleteRequest request, ComponentDeleteResult result) => _tolerated;
}

public class ComponentChoiceTests : MirrorTestBase
{
    List<(object Component, ComponentInfo Info)> Choose(params string[] names) =>
        ComponentChoice.TopLevel(Services.References, Doc, Asm, names, "mirrored");

    [Fact]
    public void Top_level_resolved_components_are_chosen_once_each()
    {
        var chosen = Choose("base-1", "pin-1", "base-1");
        Assert.Equal(new[] { "base-1", "pin-1" }, chosen.Select(c => c.Info.Name));
    }

    [Fact]
    public void A_component_inside_a_subassembly_is_refused_naming_it()
    {
        Asm.AddComponent("sub-1", PathOf("sub.SLDASM"));
        Asm.AddComponent("sub-1/pin-1", PathOf("pin.SLDPRT"), parent: "sub-1");
        var e = Fails(() => Choose("sub-1/pin-1"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("sub-1's own document", e.Message);
    }

    [Fact]
    public void A_pattern_instance_is_refused_naming_its_pattern()
    {
        Asm.LinearPattern(new ComponentLinearSpec { Seeds = new object[] { Bracket.Entity }, Direction = Right, SpacingMm = 50, Count = 2 }, out _);
        var instance = Asm.PatternItems.Single().Instances.Single().Info.Name;
        var e = Fails(() => Choose(instance));
        Assert.Contains("LocalLPattern1", e.Message);
        Assert.Contains("seed", e.Message);
    }

    [Fact]
    public void A_suppressed_component_is_refused()
    {
        Pin.Info.State = ComponentState.Suppressed;
        Assert.Contains("cannot be mirrored", Fails(() => Choose("pin-1")).Message);
    }

    [Fact]
    public void Nothing_named_is_refused() =>
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Choose()).Code);

    [Fact]
    public void A_new_rebuild_error_fails_the_change_unless_it_is_tolerated()
    {
        void Break() => Doc.Problems.Add(new RebuildItem { Feature = "Concentric1", Code = "swMateErrorEntityMissing" });
        var e = Fails(() => Run(new ProblemOperation(Services, Break), new ComponentDeleteRequest { Document = "stand.SLDASM" }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Doc.Problems.Clear();
        Run(new ProblemOperation(Services, Break, "Concentric1"), new ComponentDeleteRequest { Document = "stand.SLDASM" });
    }
}
