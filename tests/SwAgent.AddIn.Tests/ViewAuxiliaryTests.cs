using System;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Plan 12.E, Task 10: auxiliary views of the block's front view, square to the 45° chamfer's front edge (drawn from (120, 170) to (130, 160), its middle at (125, 165)).</summary>
public class ViewAuxiliaryTests : ViewExtrasTestBase
{
    static readonly double A = 1 / Math.Sqrt(2);

    /// <summary>Which way an unflipped view faces its side, as 12.E's pass pinned it (the fake follows it).</summary>
    static int Sign => ViewExtraRecipes.AuxiliaryFacesSide == 0 ? 1 : ViewExtraRecipes.AuxiliaryFacesSide;

    ViewAuxiliaryResult Aux(ViewEntity? edge = null, SheetPoint? at = null, string? label = null, bool? flip = null, bool? aligned = null) =>
        Run(new ViewAuxiliaryOperation(Services), new ViewAuxiliaryRequest { Parent = Front.Facts.Name, Edge = edge ?? On(Chamfer), At = at, Label = label, Flip = flip, Aligned = aligned });

    [Fact]
    public void An_auxiliary_view_of_the_chamfer_goes_off_it_away_from_the_parent()
    {
        var r = Aux();
        Assert.Equal(ViewType.Auxiliary, r.View.Type);
        Assert.Equal(Front.Facts.Name, r.View.Parent);
        Assert.Equal(A * Sign, r.Facing.X, 6);
        Assert.Equal(A * Sign, r.Facing.Y, 6);
        Assert.Equal(0, r.Facing.Z, 9);
        Assert.True(r.Aligned);
        Assert.False(r.Flipped);
        if (ViewExtraRecipes.LabelReadsBack) Assert.Equal("A", r.Label);
        else Assert.Null(r.Label);
        Assert.Equal(new[] { $"auxiliary {ViewExtraRecipes.Use(ViewExtraKind.Auxiliary)}" }, Drw.Recipes);
        // The corner (130, 170) reaches 5·√2 along the sight, then the 20 mm gap, then half the block's 20 mm depth.
        var made = Drw.ReadView(r.View.Name)!;
        Assert.Equal(5 * Math.Sqrt(2) + 30, ((made.Position.X - 125) + (made.Position.Y - 165)) * A, 6);
        Assert.Equal(r.View.Name, Assert.Single(r.Change.Created).Name);
    }

    [Fact]
    public void At_names_the_side_the_view_goes_on()
    {
        var r = Aux(at: new SheetPoint(40, 110));
        Assert.Equal(-A * Sign, r.Facing.X, 6);
        Assert.Equal(-A * Sign, r.Facing.Y, 6);
    }

    [Fact]
    public void A_flipped_view_looks_from_the_other_side()
    {
        if (ViewExtraRecipes.OptionGap("flip") != null) return;
        var r = Aux(flip: true);
        Assert.True(r.Flipped);
        Assert.Equal(-A * Sign, r.Facing.X, 6);
    }

    [Fact]
    public void Labels_are_shared_with_sections_and_details()
    {
        Run(new ViewSectionOperation(Services), new ViewSectionRequest { Parent = Front.Facts.Name, Cut = new SectionCut { Through = new ModelPlace { Point = new Point3(20, 20, 10) } } });
        Aux();
        Assert.Contains($"auxiliary {Front.Facts.Name} B", Drw.Calls);
    }

    [Theory]
    [InlineData("hole", "/edge")]
    [InlineData("end on", "/edge")]
    [InlineData("on the line", "/at")]
    [InlineData("off the sheet", "/at")]
    [InlineData("another view's edge", "/edge/view")]
    public void Each_bad_request_is_refused_naming_its_field_before_anything_is_made(string what, string field)
    {
        var endOn = Block.Add(ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Line, Origin = new Point3(0, 0, 10), Axis = new Vector3(0, 0, 1), LengthMm = 20 });
        Front.Visible.Add(new VisibleEntity(endOn, false, false));
        var second = Drw.AddView("Sheet1", Block, "front", new SheetPoint(300, 150));
        second.Visible.Add(new VisibleEntity(Chamfer, false, false));
        var e = Fails(() => _ = what switch
        {
            "hole" => Aux(edge: On(Hole)),
            "end on" => Aux(edge: On(endOn)),
            "on the line" => Aux(at: new SheetPoint(135, 155)),
            "off the sheet" => Aux(at: new SheetPoint(500, 500)),
            _ => Aux(edge: On(Chamfer, second.Facts.Name)),
        });
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.Empty(Drw.Recipes);
    }

    [Fact]
    public void A_view_SOLIDWORKS_turns_out_of_the_parents_plane_is_deleted_again()
    {
        Drw.AuxiliaryTilts = true;
        var e = Fails(() => Aux());
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("sight", e.Error.Details!["check"]);
        Assert.Equal(2, DrawingReader.ViewCount(Drw));
    }

    [Fact]
    public void A_label_that_does_not_read_back_fails_the_check()
    {
        if (!ViewExtraRecipes.LabelReadsBack) return;
        Drw.AuxiliaryLosesLabel = true;
        Assert.Equal("label", Fails(() => Aux()).Error.Details!["check"]);
        Assert.Equal(2, DrawingReader.ViewCount(Drw));
    }

    [Fact]
    public void Nothing_made_is_operation_failed_and_leaves_nothing()
    {
        Drw.AuxiliaryFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Aux()).Code);
        Assert.Equal(2, DrawingReader.ViewCount(Drw));
    }

    [Theory]
    [InlineData("label", "/label", "#91")]
    [InlineData("flip", "/flip", "#92")]
    public void Options_2027_cannot_read_back_are_refused_naming_their_issue(string option, string field, string issue)
    {
        if (ViewExtraRecipes.OptionGap(option) == null) return;
        var e = Fails(() => _ = option == "label" ? Aux(label: "C") : Aux(flip: true));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(field, e.Error.Details!["field"]);
        Assert.Contains(issue, e.Message);
        Assert.Empty(Drw.Recipes);
    }

    [Fact]
    public void A_view_not_aligned_is_centred_where_asked()
    {
        var at = new SheetPoint(170, 210);
        var r = Aux(at: at, aligned: false);
        Assert.False(r.Aligned);
        Assert.True(ViewGeometry.Near(Drw.ReadView(r.View.Name)!.Position, at));
    }

    [Fact]
    public void The_command_SOLIDWORKS_leaves_open_is_ended()
    {
        Drw.AuxiliaryLeavesCommand = "Auxiliary View";
        Drw.EndCommandCloses = 0;
        Aux();
        Assert.Null(Sw.OpenCommand());
        Assert.Equal(new[] { 0 }, Drw.EndCommands);
    }

    [Fact]
    public void Nothing_made_with_the_command_left_open_ends_it_and_is_operation_failed()
    {
        Drw.AuxiliaryFails = true;
        Drw.AuxiliaryLeavesCommand = "Auxiliary View";
        Drw.EndCommandCloses = 0;
        var e = Fails(() => Aux());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Null(Sw.OpenCommandTitle);
        Assert.Equal(new[] { 0 }, Drw.EndCommands);
        Assert.False(e.Error.Details!.ContainsKey("command_open"));
        Assert.Equal(2, DrawingReader.ViewCount(Drw));
    }

    [Fact]
    public void Nothing_made_with_a_command_that_will_not_end_names_it_in_the_failure()
    {
        Drw.AuxiliaryFails = true;
        Drw.AuxiliaryLeavesCommand = "Auxiliary View";
        Drw.EndCommandCloses = 99;
        var e = Fails(() => Aux());
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("Auxiliary View", (string)e.Error.Details!["command_open"]!);
    }

    [Fact]
    public void A_command_that_will_not_end_fails_the_check_and_the_view_is_deleted()
    {
        Drw.AuxiliaryLeavesCommand = "Auxiliary View";
        Drw.EndCommandCloses = 99;
        var e = Fails(() => Aux());
        Assert.Equal("command", e.Error.Details!["check"]);
        Assert.Equal(2, DrawingReader.ViewCount(Drw));
    }
}
