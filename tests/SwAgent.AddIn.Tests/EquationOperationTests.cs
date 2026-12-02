using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// A block part with configurations Default (active) and Long, a boss whose depth D1@Boss-Extrude1 (40 mm) and draft
/// D2@Boss-Extrude1 (3°) are dimensions, and three equations: the global variable Width = 40mm, D1 driven by it, and the
/// boss's suppression state.
/// </summary>
public class EquationOperationTests : DocumentTestBase
{
    readonly FakeDocument _part;

    public EquationOperationTests()
    {
        _part = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        _part.Configurations.Add("Long");
        _part.Bodies = 1;
        _part.MassProperties = new ModelMassResult { VolumeMm3 = 8000, MassG = 8 };
        var boss = _part.AddFeature("Boss-Extrude1", "Extrusion");
        _part.AddFeatureDimension(boss, "D1@Boss-Extrude1", 40, angle: false);
        _part.AddFeatureDimension(boss, "D2@Boss-Extrude1", 3, angle: true);
        _part.AddEquationText("\"Width\" = 40mm", global: true);
        _part.AddEquationText("\"D1@Boss-Extrude1\" = \"Width\"");
        _part.AddEquationText("\"Boss-Extrude1\" = \"unsuppressed\"");
        _part.SolveEquations();
        _part.EquationCalls.Clear();
    }

    string Block => _part.Document.Path!;

    double D1 => _part.FeatureDimensions.Single(d => d.FullName == "D1@Boss-Extrude1").Value;

    EquationListResult List(string? document = null) => Run(new EquationListOperation(Services), new EquationListRequest { Document = document ?? Block });

    [Fact]
    public void Lists_every_equation_in_order_with_its_kind_target_and_value()
    {
        var r = List();
        Assert.Equal(new[] { EquationKind.GlobalVariable, EquationKind.Dimension, EquationKind.Suppression }, r.Equations.Select(e => e.Kind));
        Assert.Equal(new[] { "Width", "D1@Boss-Extrude1", "Boss-Extrude1" }, r.Equations.Select(e => e.Target));
        var d = r.Equations[1];
        Assert.Equal((40.0, "mm", "\"Width\""), (d.Value!.Value, d.Unit, d.Expression));
        Assert.Equal((40.0, (string?)null), (r.Equations[0].Value!.Value, r.Equations[0].Unit));
        Assert.Equal("unsuppressed", r.Equations[2].State);
        Assert.Null(r.Equations[2].Value);
        Assert.Equal(("mm", "deg"), (r.LengthUnit, r.AngleUnit));
        Assert.All(r.Equations, e => Assert.True(e.AllConfigurations && !e.Suppressed && e.Error == null));
        Assert.Null(r.LinkedFile);
    }

    [Fact]
    public void An_inch_part_reports_its_unit_and_its_dimensions_still_in_mm()
    {
        _part.LengthUnit = "in";
        _part.SolveEquations();
        var r = List();
        Assert.Equal("in", r.LengthUnit);
        Assert.Equal(40 / 25.4, r.Equations[0].Value!.Value, 9);
        Assert.Equal(40, r.Equations[1].Value!.Value, 9);
    }

    [Fact]
    public void An_assembly_is_listed_and_a_drawing_is_refused()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        asm.AddEquationText("\"Gap\" = 2mm", global: true);
        asm.SolveEquations();
        Assert.Equal("Gap", Assert.Single(List(asm.Document.Path!).Equations).Target);
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        Assert.Equal(ErrorCode.WrongDocumentType, Fails(() => List(drawing.Document.Path!)).Code);
    }

    [Fact]
    public void Equations_linked_to_a_file_are_listed_with_it()
    {
        _part.EquationFile = PathOf("block-equations.txt");
        Assert.Equal(PathOf("block-equations.txt"), List().LinkedFile);
    }

    EquationChangeResult Set(params (string Target, string Expression, string[]? Configurations)[] items) =>
        Run(new EquationSetOperation(Services), new EquationSetRequest
        {
            Document = Block,
            Equations = items.Select(i => new EquationValue { Target = i.Target, Expression = i.Expression, Configurations = i.Configurations?.ToList() }).ToList(),
        });

    [Fact]
    public void Replacing_a_global_variable_drives_its_dimension_and_reports_it_before_and_after()
    {
        var r = Set(("Width", "60mm", null));
        Assert.Equal(60, D1);
        var dim = Assert.Single(r.Dimensions);
        Assert.Equal(("D1@Boss-Extrude1", "mm", 40.0, 60.0), (dim.Name, dim.Unit, dim.Before!.Value, dim.After!.Value));
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal(("Width", "equation", "\"Width\" = 40mm", "\"Width\" = 60mm"), (changed.Name, changed.Property, changed.Before, changed.After));
        Assert.Equal(new[] { "set 0 \"Width\" = 60mm", "solve" }, _part.EquationCalls);
        Assert.Contains(false, _part.Rebuilds);
        Assert.Equal(60, r.Equations[1].Value);
    }

    [Fact]
    public void New_equations_are_added_at_the_end_and_drive_their_dimensions()
    {
        var r = Set(("Height", "20mm", null), ("D2@Boss-Extrude1", "5deg", null));
        Assert.Equal(new[] { "Width", "D1@Boss-Extrude1", "Boss-Extrude1", "Height", "D2@Boss-Extrude1" }, r.Equations.Select(e => e.Target));
        Assert.Equal(EquationKind.GlobalVariable, r.Equations[3].Kind);
        var d2 = r.Dimensions.Single(d => d.Name == "D2@Boss-Extrude1");
        Assert.Equal(("deg", 3.0, 5.0), (d2.Unit, d2.Before!.Value, d2.After!.Value));
        Assert.Equal(new[] { ("Height", ""), ("D2@Boss-Extrude1", "") }, r.Change.Changed.Select(c => (c.Name, c.Before)));
    }

    [Fact]
    public void A_target_is_matched_in_any_case_and_keeps_its_spelling()
    {
        Set(("width", "50mm", null));
        Assert.Equal("set 0 \"Width\" = 50mm", _part.EquationCalls[0]);
        Assert.Equal(50, D1);
    }

    [Fact]
    public void Bad_requests_are_refused_before_anything_is_written()
    {
        _part.AddFeature("Fillet1", "Fillet");
        Assert.Equal("equations", Fails(() => Run(new EquationSetOperation(Services), new EquationSetRequest { Document = Block })).Error.Details!["field"]);
        Assert.Equal("/equations/0/target", Fails(() => Set(("\"Width\"", "1mm", null))).Error.Details!["field"]);
        Assert.Equal("/equations/0/expression", Fails(() => Set(("Width", " ", null))).Error.Details!["field"]);
        Assert.Equal("/equations/1/target", Fails(() => Set(("Width", "1mm", null), ("WIDTH", "2mm", null))).Error.Details!["field"]);
        var dim = Fails(() => Set(("D9@Nope", "1mm", null)));
        Assert.Equal("D9@Nope", dim.Error.Details!["dimension"]);
        Assert.Contains("model.dimensions", dim.Error.Message);
        Assert.Contains("is a feature", Fails(() => Set(("Fillet1", "\"suppressed\"", null))).Error.Message);
        Assert.Empty(_part.EquationCalls);
    }

    [Fact]
    public void Equations_linked_to_a_file_are_not_changed()
    {
        _part.EquationFile = PathOf("block-equations.txt");
        var e = Fails(() => Set(("Width", "60mm", null)));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(PathOf("block-equations.txt"), e.Error.Details!["linked_file"]);
        Assert.Empty(_part.EquationCalls);
    }

    [Fact]
    public void A_refused_equation_rolls_back_what_was_written_before_it()
    {
        _part.EquationRefused = "Nope";
        var e = Fails(() => Set(("Width", "60mm", null), ("Depth", "\"Nope\"", null)));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("Width", (List<object?>)e.Error.Details!["rolled_back"]!);
        Assert.Equal("\"Width\" = 40mm", _part.EquationList[0].Text);
        Assert.Equal(3, _part.EquationList.Count);
        Assert.Equal(40, D1);
    }

    [Fact]
    public void An_equation_that_does_not_solve_is_rolled_back()
    {
        var e = Fails(() => Set(("Depth", "\"Unknown\" * 2", null)));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Contains("Unknown", e.Error.Message);
        Assert.Equal(3, _part.EquationList.Count);
    }

    [Fact]
    public void A_write_SOLIDWORKS_ignores_fails_its_check_and_is_rolled_back()
    {
        _part.EquationsIgnored = true;
        var e = Fails(() => Set(("Width", "60mm", null)));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("equation_text", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_dimension_that_does_not_follow_its_equation_fails_the_check_and_is_rolled_back()
    {
        _part.EquationsDriveNothing = true;
        var e = Fails(() => Set(("Width", "60mm", null)));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("driven_dimension", e.Error.Details!["check"]);
        Assert.Equal("\"Width\" = 40mm", _part.EquationList[0].Text);
    }

    [Fact]
    public void Nothing_is_written_while_the_user_edits_a_sketch()
    {
        _part.EditingSketchName = "Sketch1";
        Assert.Equal(ErrorCode.Busy, Fails(() => Set(("Width", "60mm", null))).Code);
        Assert.Empty(_part.EquationCalls);
    }

    [Fact]
    public void An_assembly_takes_equations_and_a_drawing_is_refused()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        var r = Run(new EquationSetOperation(Services), new EquationSetRequest
        {
            Document = asm.Document.Path,
            Equations = new List<EquationValue> { new EquationValue { Target = "Gap", Expression = "2mm" } },
        });
        Assert.Equal("Gap", Assert.Single(r.Equations).Target);
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        Assert.Equal(ErrorCode.WrongDocumentType, Fails(() => Run(new EquationSetOperation(Services), new EquationSetRequest
        {
            Document = drawing.Document.Path,
            Equations = new List<EquationValue> { new EquationValue { Target = "Gap", Expression = "2mm" } },
        })).Code);
    }

    [Fact]
    public void A_value_for_one_configuration_is_written_while_it_is_active_and_leaves_the_others()
    {
        _part.Active = "Long";
        var r = Set(("Width", "80mm", new[] { "Long" }));
        Assert.Equal("set 0 \"Width\" = 80mm [Long]", _part.EquationCalls[0]);
        Assert.Equal(80, D1);
        Assert.Equal("Long", _part.Active);
        var width = r.Equations[0];
        Assert.Equal(("\"Width\" = 80mm", false), (width.Text, width.AllConfigurations));
        Assert.Equal("\"Width\" = 80mm (in Long)", Assert.Single(r.Change.Changed).After);
        Assert.Equal("\"Width\" = 40mm", _part.EquationList[0].TextIn("Default"));
    }

    [Fact]
    public void A_list_of_configurations_without_the_active_one_is_refused_and_nothing_is_written()
    {
        var e = Fails(() => Set(("Width", "80mm", new[] { "Long" })));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/equations/0/configurations", e.Error.Details!["field"]);
        Assert.Equal("Default", e.Error.Details!["active"]);
        Assert.Contains("configuration.activate", e.Error.Message);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Set(("Depth", "5mm", new[] { "Long" }))).Code);
        Assert.Empty(_part.EquationCalls);
        Assert.Equal(40, D1);
    }

    [Fact]
    public void Naming_every_configuration_is_every_configuration()
    {
        Set(("Width", "50mm", new[] { "Long", "Default" }));
        Assert.Equal("set 0 \"Width\" = 50mm", _part.EquationCalls[0]);
        Assert.Equal(50, D1);
    }

    [Fact]
    public void An_unknown_configuration_is_refused_with_those_there_and_nothing_is_written()
    {
        var e = Fails(() => Set(("Width", "50mm", new[] { "Short" })));
        Assert.Equal("/equations/0/configurations/0", e.Error.Details!["field"]);
        Assert.Contains("Default, Long", e.Error.Message);
        Assert.Equal("/equations/0/configurations", Fails(() => Set(("Width", "50mm", new string[0]))).Error.Details!["field"]);
        Assert.Equal("/equations/0/configurations/1", Fails(() => Set(("Width", "50mm", new[] { "Long", "Long" }))).Error.Details!["field"]);
        Assert.Empty(_part.EquationCalls);
    }

    [Fact]
    public void An_equation_of_some_configurations_changes_only_in_the_active_one()
    {
        _part.EquationList[0].In["Long"] = "\"Width\" = 80mm";
        var e = Fails(() => Set(("Width", "50mm", null)));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("configuration.activate", e.Error.Message);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Set(("Width", "50mm", new[] { "Long" }))).Code);
        Assert.Empty(_part.EquationCalls);
        Set(("Width", "50mm", new[] { "Default" }));
        Assert.Equal("set 0 \"Width\" = 50mm [Default]", _part.EquationCalls[0]);
        Assert.Equal(50, D1);
        Assert.Equal("\"Width\" = 80mm", _part.EquationList[0].TextIn("Long"));
    }

    [Fact]
    public void Its_rollback_puts_back_the_active_configurations_text_alone()
    {
        _part.EquationList[0].In["Long"] = "\"Width\" = 80mm";
        _part.EquationRefused = "Nope";
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Set(("Width", "50mm", new[] { "Default" }), ("Depth", "\"Nope\"", null))).Code);
        Assert.Contains("set 0 \"Width\" = 40mm [Default]", _part.EquationCalls);
        Assert.Equal("\"Width\" = 40mm", _part.EquationList[0].TextIn("Default"));
        Assert.Equal("\"Width\" = 80mm", _part.EquationList[0].TextIn("Long"));
        Assert.Equal(40, D1);
    }

    [Fact]
    public void A_new_equation_for_the_active_configuration_alone_does_not_apply_in_another()
    {
        var r = Set(("Depth", "5mm", new[] { "Default" }));
        Assert.Equal("add -1 \"Depth\" = 5mm [Default]", _part.EquationCalls[0]);
        var depth = r.Equations.Single(e => e.Target == "Depth");
        Assert.False(depth.Suppressed);
        Assert.False(depth.AllConfigurations);
        _part.Active = "Long";
        Assert.True(List().Equations.Single(e => e.Target == "Depth").Suppressed);
    }

    EquationChangeResult Delete(params string[] targets) =>
        Run(new EquationDeleteOperation(Services), new EquationDeleteRequest { Document = Block, Targets = targets.ToList() });

    [Fact]
    public void Deleting_a_dimension_equation_leaves_the_dimension_at_its_value()
    {
        var r = Delete("d1@boss-extrude1");
        Assert.Equal(new[] { "Width", "Boss-Extrude1" }, r.Equations.Select(e => e.Target));
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal(("D1@Boss-Extrude1", "\"D1@Boss-Extrude1\" = \"Width\"", "deleted"), (changed.Name, changed.Before, changed.After));
        var dim = Assert.Single(r.Dimensions);
        Assert.Equal((40.0, 40.0), (dim.Before!.Value, dim.After!.Value));
        Assert.Equal(40, D1);
    }

    [Fact]
    public void A_global_variable_in_use_is_refused_with_its_users()
    {
        var e = Fails(() => Delete("Width"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal(new object?[] { "\"D1@Boss-Extrude1\" = \"Width\"" }, (List<object?>)e.Error.Details!["used_by"]!);
        Assert.Empty(_part.EquationCalls);
    }

    [Fact]
    public void A_global_variable_and_its_users_go_together_the_last_first()
    {
        var r = Delete("Width", "D1@Boss-Extrude1");
        Assert.Equal(new[] { "delete 1", "delete 0" }, _part.EquationCalls.Take(2));
        Assert.Equal("Boss-Extrude1", Assert.Single(r.Equations).Target);
    }

    [Fact]
    public void An_unknown_target_is_refused_with_those_there()
    {
        var e = Fails(() => Delete("Depth"));
        Assert.Equal("/targets/0", e.Error.Details!["field"]);
        Assert.Contains("Width, D1@Boss-Extrude1, Boss-Extrude1", e.Error.Message);
        Assert.Equal("targets", Fails(() => Delete()).Error.Details!["field"]);
        Assert.Equal("/targets/1", Fails(() => Delete("D1@Boss-Extrude1", "D1@BOSS-EXTRUDE1")).Error.Details!["field"]);
    }

    [Fact]
    public void A_delete_SOLIDWORKS_ignores_fails_and_adds_nothing_back()
    {
        _part.EquationsIgnored = true;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Delete("D1@Boss-Extrude1")).Code);
        Assert.DoesNotContain(_part.EquationCalls, c => c.StartsWith("add"));
        Assert.Equal(3, _part.EquationList.Count);
    }

    [Fact]
    public void A_failed_rebuild_adds_each_back_at_its_old_index()
    {
        _part.RebuildSucceeds = false;
        Assert.Equal(ErrorCode.OperationFailed, Fails(() => Delete("Width", "D1@Boss-Extrude1")).Code);
        Assert.Equal(new[] { "\"Width\" = 40mm", "\"D1@Boss-Extrude1\" = \"Width\"", "\"Boss-Extrude1\" = \"unsuppressed\"" }, _part.EquationList.Select(e => e.Text));
        Assert.Contains("add 0 \"Width\" = 40mm", _part.EquationCalls);
    }

    [Fact]
    public void An_equation_of_some_configurations_is_not_deleted()
    {
        _part.EquationList[1].In["Long"] = "\"D1@Boss-Extrude1\" = 70mm";
        var e = Fails(() => Delete("D1@Boss-Extrude1"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("some configurations only", e.Error.Message);
        Assert.Empty(_part.EquationCalls);
    }
}
