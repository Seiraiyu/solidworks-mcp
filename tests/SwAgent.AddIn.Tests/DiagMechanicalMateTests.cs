using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class DiagMechanicalMateTests : MechanicalMateTestBase
{
    DiagMechanicalMateResult Diag(bool diagnostics = true, bool drive = false)
    {
        var services = new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 1, NullLog.Instance, diagnosticsEnabled: diagnostics));
        return Run(new DiagMechanicalMateOperation(services) { Planes = (_, _, p, c) => PlaneOf(p, c) }, new DiagMechanicalMateRequest
        {
            Document = "stand.SLDASM", Kind = MateKind.Gear, RatioA = 20, RatioB = 40,
            Groups = new List<List<MateEntity>> { new List<MateEntity> { Side(Ref(Gear1Side)) }, new List<MateEntity> { Side(Ref(Gear2Side)) } },
            DriveComponent = drive ? "gear-1" : null, DriveAxis = drive ? Z : null,
        });
    }

    [Fact]
    public void Every_selection_is_tried_read_back_and_undone()
    {
        // Gear has one pinned selection since Task 9.
        var r = Diag();
        Assert.Equal(MateRecipes.For(MateKind.Gear).Count, r.Recipes.Count);
        Assert.True(r.Recipes[0].Made);
        Assert.Equal(2, r.Recipes[0].Mate!.Ratio);
        Assert.Equal("fake", r.Recipes[0].Raw);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void A_refused_selection_is_reported_with_its_error()
    {
        Asm.RefusedRecipes.Add(0);
        var r = Diag();
        Assert.False(r.Recipes[0].Made);
        Assert.Equal("swAddMateError_IncorrectSelections", r.Recipes[0].Error);
        Assert.Equal("not driven: no selection made the mate", Diag(drive: true).DriveNote);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void The_drive_uses_the_first_selection_that_worked_and_reports_every_component()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        var r = Diag(drive: true);
        Assert.StartsWith("driven", r.DriveNote);
        Assert.Equal(2, r.Drive.Count);
        Assert.Equal(-5, r.Drive[0].Components.Single(c => c.Name == "gear-2").TurnDeg, 6);
        Assert.Empty(Asm.MateItems);
    }

    [Fact]
    public void One_selection_only_when_asked_and_a_selection_out_of_range_is_refused()
    {
        var services = new AddInServices(Sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 1, NullLog.Instance, diagnosticsEnabled: true));
        DiagMechanicalMateResult Only(int recipe) => Run(new DiagMechanicalMateOperation(services) { Planes = (_, _, p, c) => PlaneOf(p, c) }, new DiagMechanicalMateRequest
        {
            Document = "stand.SLDASM", Kind = MateKind.Gear, Recipe = recipe,
            Groups = new List<List<MateEntity>> { new List<MateEntity> { Side(Ref(Gear1Side)) }, new List<MateEntity> { Side(Ref(Gear2Side)) } },
        });
        Assert.Equal("fake 0", Assert.Single(Only(0).Recipes).Recipe);
        Assert.Equal("/recipe", Fails(() => Only(MateRecipes.For(MateKind.Gear).Count)).Error.Details!["field"]);
    }

    [Fact]
    public void Refused_unless_diagnostics_are_on() =>
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Diag(diagnostics: false)).Code);
}
