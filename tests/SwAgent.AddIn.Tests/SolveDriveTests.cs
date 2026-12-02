using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class SolveDriveTests : MechanicalMateTestBase
{
    DriveOutcome Drive(string driver, Vector3 axis, params string[] watched) => SolveDrive.Run(Asm, driver, axis, watched, PlaneOf);

    [Fact]
    public void Gear_1_turns_10_then_back_5_and_gear_2_follows_at_half()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        var o = Drive("gear-1", Z, "gear-2");
        Assert.True(o.Driven, o.Note);
        Assert.Equal(new[] { 10.0, -5.0 }, o.Steps.Select(s => Math.Round(s.DriverTurnDeg, 6)));
        Assert.Equal(new[] { -5.0, 2.5 }, o.Steps.Select(s => Math.Round(s.TurnDeg("gear-2", Z), 6)));
        Assert.Contains("temporary angle mate", o.Note);
    }

    [Fact]
    public void The_angle_mate_is_deleted_and_both_gears_put_back()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        Drive("gear-1", Z, "gear-2");
        Assert.DoesNotContain(Asm.MateItems, m => m.Facts.Type == MateType.Angle);
        Assert.Contains(Asm.Calls, c => c.StartsWith("delete Angle", StringComparison.Ordinal));
        Assert.False(Placement.Rotated(new Transform(), Gear1.Info.Transform));
        Assert.False(Placement.Rotated(new Transform(), Gear2.Info.Transform));
    }

    [Fact]
    public void A_fixed_driver_is_not_driven()
    {
        var o = Drive("bolt-1", Z);
        Assert.False(o.Driven);
        Assert.Contains("fixed", o.Note);
        Assert.DoesNotContain("mate angle", Asm.Calls);
    }

    [Fact]
    public void A_driver_its_mates_hold_is_not_driven_and_nothing_stays()
    {
        var o = Drive("gear-1", Z, "gear-2");
        Assert.False(o.Driven);
        Assert.Contains("its other mates hold it", o.Note);
        Assert.Empty(o.Steps);
        Assert.DoesNotContain(Asm.MateItems, m => m.Facts.Type == MateType.Angle);
    }

    [Fact]
    public void A_first_step_that_turned_is_kept_when_the_second_is_held()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2), turns: 1);
        var o = SolveDrive.Run(Asm, "gear-1", Z, new[] { "gear-2" }, PlaneOf, i => new[] { new MateMeasurement { Condition = $"step{i}" } });
        Assert.True(o.Driven, o.Note);
        Assert.Equal(new[] { 10.0 }, o.Steps.Select(s => Math.Round(s.DriverTurnDeg, 6)));
        Assert.Equal(new[] { -5.0 }, o.Steps.Select(s => Math.Round(s.TurnDeg("gear-2", Z), 6)));
        Assert.Equal(new[] { "step0" }, o.AtSteps.Select(m => m.Condition));
        Assert.StartsWith("driven: gear-1 turned 10 degrees", o.Note);
        Assert.Contains("the second step was held", o.Note);
        Assert.DoesNotContain(Asm.MateItems, m => m.Facts.Type == MateType.Angle);
        Assert.False(Placement.Rotated(new Transform(), Gear1.Info.Transform));
    }

    [Fact]
    public void A_first_step_that_turned_is_kept_when_SOLIDWORKS_refuses_the_second()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        Asm.EditMateRefused = true;
        var o = Drive("gear-1", Z, "gear-2");
        Assert.True(o.Driven, o.Note);
        Assert.Equal(new[] { 10.0 }, o.Steps.Select(s => Math.Round(s.DriverTurnDeg, 6)));
        Assert.Contains("the second step was not taken", o.Note);
        Assert.Contains("refused", o.Note);
    }

    [Fact]
    public void No_standard_plane_containing_the_axis_is_not_driven()
    {
        var o = Drive("gear-1", new Vector3(1, 1, 1), "gear-2");
        Assert.False(o.Driven);
        Assert.Contains("no front, top or right plane", o.Note);
    }

    [Fact]
    public void The_caller_measures_at_each_step()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        var o = SolveDrive.Run(Asm, "gear-1", Z, new[] { "gear-2" }, PlaneOf, i => new[] { new MateMeasurement { Condition = $"step{i}" } });
        Assert.Equal(new[] { "step0", "step1" }, o.AtSteps.Select(m => m.Condition));
    }

    [Fact]
    public void A_component_that_will_not_go_back_fails_the_drive()
    {
        Solve(Gear1, d => Turn(Gear2, -d / 2));
        Asm.PlacementIgnored = true;
        var e = Assert.Throws<SwAgentException>(() => Drive("gear-1", Z, "gear-2"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("drive_put_back", e.Error.Details!["check"]);
    }

    [Fact]
    public void Every_kind_with_motion_is_driven_until_the_pass_says_otherwise()
    {
        Assert.True(MechanicalDrive.Enabled(MateKind.Screw));
        Assert.False(MechanicalDrive.Enabled(MateKind.Gear));
        Assert.Contains("diagnostic pass", MechanicalDrive.Off(MateKind.Gear));
        Assert.Contains("#70", MechanicalDrive.Off(MateKind.Gear));
        Assert.False(MechanicalDrive.Enabled(MateKind.Hinge));
        Assert.Contains("couples no motion", MechanicalDrive.Off(MateKind.Slot));
    }
}
