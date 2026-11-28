using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>Flat-pattern views of phase 6's tab: 100 mm wide with a 25 mm flange, one 90° bend at R 3, 2 mm, K 0.5, so flat 100 × 83.2832.</summary>
public class ViewFlatPatternTests : DrawingTestBase
{
    ViewFlatPatternResult Flat(string model, ScaleRatio? scale = null, bool? bendNotes = null, string? configuration = null) =>
        Run(new ViewFlatPatternOperation(Services), new ViewFlatPatternRequest { Model = model, At = new SheetPoint(200, 150), Scale = scale, BendNotes = bendNotes, Configuration = configuration });

    [Fact]
    public void The_tabs_flat_pattern_draws_its_flat_size_with_one_bend_line_and_bend_notes()
    {
        var tab = Tab();
        var r = Flat(tab.Document.Path!);
        Assert.Equal(ViewType.FlatPattern, r.View.Type);
        Assert.Equal(100, r.Flat.LengthMm, 4);
        Assert.Equal(83.2832, r.Flat.WidthMm, 4);
        Assert.Equal(100, r.View.Extents!.Max.X - r.View.Extents.Min.X, 4);
        Assert.Equal(1, r.BendLines);
        Assert.True(r.BendNotes);
        Assert.Equal(SheetState.Folded, r.State);
        Assert.False(r.Opened);
        Assert.False(r.MarkedDirty);
        Assert.Empty(r.ConfigurationsAdded);
    }

    [Fact]
    public void Its_own_scale_and_no_bend_notes_are_taken()
    {
        var tab = Tab();
        var r = Flat(tab.Document.Title, new ScaleRatio(1, 2), bendNotes: false);
        Assert.Equal(50, r.View.Extents!.Max.X - r.View.Extents.Min.X, 4);
        Assert.Equal(41.6416, r.View.Extents.Max.Y - r.View.Extents.Min.Y, 4);
        Assert.False(r.BendNotes);
        Assert.False(r.View.SheetScale);
    }

    [Fact]
    public void A_part_that_is_not_open_is_opened_and_the_drawing_made_active_again()
    {
        var tab = Tab(open: false);
        var r = Flat(tab.Document.Path!);
        Assert.True(r.Opened);
        Assert.Contains(r.Change.Changed, c => c.Property == "open" && c.Name == "tab.SLDPRT");
        Assert.Same(Doc, Sw.ActiveDoc());
    }

    [Fact]
    public void A_derived_configuration_that_marks_the_part_changed_is_reported_and_measured_unchanged()
    {
        var tab = Tab();
        Drw.FlatPatternChangesPart = true;
        var r = Flat(tab.Document.Path!);
        Assert.Equal(new[] { "DefaultSM-FLAT-PATTERN" }, r.ConfigurationsAdded);
        Assert.True(r.MarkedDirty);
        Assert.Contains(r.Change.Changed, c => c.Property == "configurations");
        Assert.True(r.Change.Models.Single(m => m.Path == tab.Document.Path).DirtyAfter);
    }

    [Fact]
    public void A_part_marked_changed_and_changed_is_refused_and_its_added_configuration_deleted()
    {
        var tab = Tab();
        Drw.FlatPatternChangesPart = true;
        Drw.AfterCreate = _ => tab.FakeBends.Add(new FakeBend { Feature = tab.AddFeature("EdgeBend2", "OneBend", parent: "Edge-Flange2"), Owner = "Edge-Flange2", AngleDeg = 90, RadiusMm = 3 });
        var e = Fails(() => Flat(tab.Document.Path!));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("document_unchanged", e.Error.Details!["check"]);
        Assert.DoesNotContain("DefaultSM-FLAT-PATTERN", tab.Configurations);
        Assert.Empty(Drw.ViewNames("Sheet1"));
    }

    [Fact]
    public void A_part_that_is_not_sheet_metal_is_the_wrong_document_type_and_a_part_opened_for_it_is_closed()
    {
        var plate = FakeDocument.Part("plate.SLDPRT", PathOf("plate.SLDPRT"));
        File.WriteAllText(plate.Document.Path!, "part");
        Sw.OpenWith = _ => new OpenOutcome(plate, 0, 0);
        var e = Fails(() => Flat(plate.Document.Path!));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
        Assert.Equal("sheet_metal", e.Error.Details!["needs"]);
        Assert.Contains("plate.SLDPRT", Sw.ClosedTitles);
    }

    [Fact]
    public void An_assembly_or_a_never_saved_part_or_an_unknown_configuration_is_refused_naming_its_field()
    {
        var tab = Tab();
        string asm = PathOf("pair.SLDASM");
        File.WriteAllText(asm, "assembly");
        Assert.Equal(ErrorCode.WrongDocumentType, Fails(() => Flat(asm)).Code);
        Sw.Track(FakeDocument.Part("Part9"));
        Assert.Equal("/model", Fails(() => Flat("Part9")).Error.Details!["field"]);
        Assert.Equal("/configuration", Fails(() => Flat(tab.Document.Path!, configuration: "Long")).Error.Details!["field"]);
        Assert.Empty(Drw.Calls);
    }

    [Fact]
    public void A_view_with_a_bend_line_missing_is_rolled_back()
    {
        var tab = Tab();
        Drw.BendLinesDrawn = 0;
        var e = Fails(() => Flat(tab.Document.Path!));
        Assert.Equal("bend_lines", e.Error.Details!["check"]);
        Assert.Empty(Drw.ViewNames("Sheet1"));
    }

    /// <summary>A 100 × 80 outline, as the polyline numbers a view's Drawn holds (the #45 run drew 100 × 60 for 100 × 83.28).</summary>
    static List<double> OffTheFlatSize() => new List<double> { 1, 0, 0, 1, 2, 3, 4, 5, 2, -0.05, -0.04, 0, 0.05, 0.04, 0 };

    [Fact]
    public void A_view_drawn_off_the_flat_size_is_rolled_back_after_one_rebuild_and_read_again()
    {
        var tab = Tab();
        Drw.AfterCreate = v => v.Drawn = OffTheFlatSize();
        var e = Fails(() => Flat(tab.Document.Path!));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("extents", e.Error.Details!["check"]);
        Assert.Contains("100 × 80 mm", (string)e.Error.Details["measured"]!);
        Assert.Equal(true, e.Error.Details["rebuilt"]);
        Assert.Contains("after a rebuild", e.Message);
        Assert.Single(Doc.Rebuilds);
        Assert.Empty(Drw.ViewNames("Sheet1"));
    }

    [Fact]
    public void A_view_drawn_off_the_flat_size_that_a_rebuild_redraws_at_it_is_kept()
    {
        // #45 (v0.5.0 e2e, 2027 SP0): a flat-pattern view once read back 100 × 60 for a 100 × 83.28 flat, and drew it
        // right on the next run. One rebuild and a second read before refusing.
        var tab = Tab();
        FakeView? made = null;
        List<double>? right = null;
        Drw.AfterCreate = v => { made = v; right = v.Drawn; v.Drawn = OffTheFlatSize(); };
        Doc.OnRebuild = () => { if (made != null) made.Drawn = right; };
        var r = Flat(tab.Document.Path!);
        Assert.Equal(100, r.View.Extents!.Max.X - r.View.Extents.Min.X, 4);
        Assert.Equal(83.2832, r.View.Extents.Max.Y - r.View.Extents.Min.Y, 4);
        Assert.Single(Doc.Rebuilds);
    }

    [Fact]
    public void A_view_drawn_at_the_flat_size_is_not_rebuilt()
    {
        var tab = Tab();
        Flat(tab.Document.Path!);
        Assert.Empty(Doc.Rebuilds);
    }

    [Fact]
    public void A_part_opened_for_the_view_whose_added_configuration_SOLIDWORKS_keeps_is_closed_without_saving_on_rollback()
    {
        // #45: SOLIDWORKS did not delete the DefaultSM-FLAT-PATTERN it added, and the tab was left changed. A part the
        // operation opened is closed without saving instead, which discards the configuration with it.
        var tab = Tab(open: false);
        Drw.FlatPatternChangesPart = true;
        tab.DeleteConfigurationFails = true;
        Drw.AfterCreate = v => v.Drawn = OffTheFlatSize();
        var e = Fails(() => Flat(tab.Document.Path!));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("extents", e.Error.Details!["check"]);
        Assert.DoesNotContain("rolling it back failed", e.Message);
        Assert.Contains("tab.SLDPRT", Sw.ClosedTitles);
        Assert.Empty(Drw.ViewNames("Sheet1"));
    }

    [Fact]
    public void A_part_that_was_already_open_is_never_closed_when_its_added_configuration_stays()
    {
        var tab = Tab();
        Drw.FlatPatternChangesPart = true;
        tab.DeleteConfigurationFails = true;
        Drw.AfterCreate = v => v.Drawn = OffTheFlatSize();
        var e = Fails(() => Flat(tab.Document.Path!));
        Assert.Contains("rolling it back failed", e.Message);
        Assert.Contains("DefaultSM-FLAT-PATTERN", e.Message);
        Assert.DoesNotContain("tab.SLDPRT", Sw.ClosedTitles);
    }

    [Fact]
    public void A_part_left_flattened_is_rolled_back()
    {
        var tab = Tab();
        // SOLIDWORKS leaving Flat-Pattern1 unsuppressed: the part reads as flattened.
        Drw.AfterCreate = _ =>
        {
            int i = tab.Tree.FindIndex(f => f.Type == SheetMetalParts.FlatPatternType);
            var old = tab.Tree[i];
            tab.Tree[i] = new FeatureRecord(old.Feature, old.Name, old.Type, old.Parent, false, old.ErrorCode, old.Warning);
        };
        Assert.Equal("state", Fails(() => Flat(tab.Document.Path!)).Error.Details!["check"]);
    }

    [Fact]
    public void SOLIDWORKS_making_no_view_is_operation_failed_and_a_part_opened_for_it_is_closed()
    {
        var tab = Tab(open: false);
        Drw.CreateFails = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Flat(tab.Document.Path!)).Code);
        Assert.Contains("tab.SLDPRT", Sw.ClosedTitles);
    }

    [Fact]
    public void A_flat_pattern_view_moves_and_rescales_drawing_what_it_drew()
    {
        var tab = Tab();
        string name = Flat(tab.Document.Path!).View.Name;
        var v = Run(new ViewSetOperation(Services), new ViewSetRequest { View = name, At = new SheetPoint(250, 120), Scale = new ScaleRatio(1, 2) }).View;
        Assert.Equal(50, v.Extents!.Max.X - v.Extents.Min.X, 4);
        Assert.Equal(225, v.Extents.Min.X, 4);
        Assert.Equal(120, Drw.ReadView(name)!.Position.Y, 9);
    }

    [Fact]
    public void A_cut_list_with_no_flat_size_is_operation_failed_before_anything_is_drawn()
    {
        var tab = Tab();
        tab.CutListOverride = new List<KeyValuePair<string, string>>();
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Flat(tab.Document.Path!)).Code);
        Assert.Empty(Drw.Calls);
    }
}
