using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>A block part with configurations Default and Long, a file property PartNo and Long's Description; an assembly and a drawing beside it.</summary>
public class PropertyOperationTests : DocumentTestBase
{
    readonly FakeDocument _part;

    public PropertyOperationTests()
    {
        _part = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        _part.Configurations.Add("Long");
        _part.MassProperties = new ModelMassResult { MassG = 63.2 };
        _part.AddCustom("", "PartNo", "BLK-001");
        _part.AddCustom("", "Revision", "3", CustomPropertyType.Number);
        _part.AddCustom("Long", "Description", "long block");
    }

    string Block => _part.Document.Path!;

    PropertyListResult List(string? configuration = null, bool? all = null, string? document = null) =>
        Run(new PropertyListOperation(Services), new PropertyListRequest { Document = document ?? Block, Configuration = configuration, AllConfigurations = all });

    [Fact]
    public void The_files_own_properties_are_listed_typed_and_resolved()
    {
        var r = List();
        var scope = Assert.Single(r.Scopes);
        Assert.Null(scope.Configuration);
        Assert.Equal(new[] { "PartNo", "Revision" }, scope.Properties.Select(p => p.Name));
        Assert.Equal(CustomPropertyType.Number, scope.Properties[1].Type);
        Assert.Equal("BLK-001", scope.Properties[0].Resolved);
        Assert.False(scope.Properties[0].Linked);
        Assert.Equal("block.SLDPRT", r.Document.Title);
    }

    [Fact]
    public void One_configuration_or_every_scope_is_listed()
    {
        Assert.Equal("long block", Assert.Single(Assert.Single(List("Long").Scopes).Properties).Value);
        var all = List(all: true);
        Assert.Equal(new string?[] { null, "Default", "Long" }, all.Scopes.Select(s => s.Configuration));
        Assert.Empty(all.Scopes[1].Properties);
    }

    [Fact]
    public void An_unknown_configuration_is_refused_with_those_it_has()
    {
        var e = Fails(() => List("Short"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("configuration", e.Error.Details!["field"]);
        Assert.Contains("Default, Long", e.Error.Message);
    }

    [Fact]
    public void A_configuration_and_all_together_are_refused()
    {
        Assert.Equal("all_configurations", Fails(() => List("Long", all: true)).Error.Details!["field"]);
    }

    [Fact]
    public void A_drawing_lists_its_own_and_has_no_configurations()
    {
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        drawing.AddCustom("", "Title", "BLOCK");
        Assert.Equal("BLOCK", Assert.Single(Assert.Single(List(document: drawing.Document.Path).Scopes).Properties).Value);
        Assert.Single(List(all: true, document: drawing.Document.Path).Scopes);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => List("Default", document: drawing.Document.Path)).Code);
    }

    PropertyChangeResult Set(string? configuration, params (string Name, string Value, CustomPropertyType? Type)[] properties) =>
        Set(Block, configuration, properties);

    PropertyChangeResult Set(string document, string? configuration, params (string Name, string Value, CustomPropertyType? Type)[] properties) =>
        Run(new PropertySetOperation(Services), new PropertySetRequest
        {
            Document = document,
            Configuration = configuration,
            Properties = properties.Select(p => new CustomPropertyValue { Name = p.Name, Value = p.Value, Type = p.Type }).ToList(),
        });

    [Fact]
    public void Typed_properties_are_written_to_a_configuration_and_the_file_is_untouched()
    {
        var r = Set("Long", ("Material code", "6082", null), ("Length", "12.5", CustomPropertyType.Number), ("Released", "2026-12-02", CustomPropertyType.Date), ("Purchased", "NO", CustomPropertyType.YesNo));
        Assert.Equal("Long", r.Scope.Configuration);
        Assert.Equal(new[] { "Description", "Material code", "Length", "Released", "Purchased" }, r.Scope.Properties.Select(p => p.Name));
        Assert.Equal("No", r.Scope.Properties.Single(p => p.Name == "Purchased").Value);
        Assert.Equal(CustomPropertyType.Date, r.Scope.Properties.Single(p => p.Name == "Released").Type);
        var length = r.Change.Changed.Single(c => c.Name == "Length (Long)");
        Assert.Equal(("property", "", "12.5 (number)"), (length.Property, length.Before, length.After));
        Assert.Equal(new[] { "PartNo", "Revision" }, _part.CustomProps[""].Select(p => p.Name));
        Assert.Equal("Default", _part.Active);
    }

    [Fact]
    public void A_name_in_another_case_overwrites_and_keeps_its_spelling_and_a_new_type_is_recorded()
    {
        var r = Set(null, ("revision", "B", null));
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal(("Revision", "3 (number)", "B (text)"), (changed.Name, changed.Before, changed.After));
        Assert.Equal(CustomPropertyType.Text, _part.CustomProps[""].Single(p => p.Name == "Revision").Type);
    }

    [Fact]
    public void Links_read_back_resolved()
    {
        var r = Set(null, ("Title", "$PRP:\"PartNo\" block", null), ("Weight", "\"SW-Mass@block.SLDPRT\"", null));
        Assert.Equal("BLK-001 block", r.Scope.Properties.Single(p => p.Name == "Title").Resolved);
        var weight = r.Scope.Properties.Single(p => p.Name == "Weight");
        Assert.Equal("63.20", weight.Resolved);
        Assert.True(weight.Linked);
    }

    [Theory]
    [InlineData("12,5", CustomPropertyType.Number)]
    [InlineData("02/12/2026", CustomPropertyType.Date)]
    [InlineData("maybe", CustomPropertyType.YesNo)]
    public void A_value_not_of_its_type_is_refused_before_anything_is_written(string value, CustomPropertyType type)
    {
        var e = Fails(() => Set(null, ("PartNo", "BLK-002", null), ("X", value, type)));
        Assert.Equal("/properties/1/value", e.Error.Details!["field"]);
        Assert.Empty(_part.CustomCalls);
    }

    [Fact]
    public void Names_that_are_empty_or_repeated_and_an_empty_list_are_refused()
    {
        Assert.Equal("/properties/0/name", Fails(() => Set(null, (" ", "X", null))).Error.Details!["field"]);
        Assert.Equal("/properties/1/name", Fails(() => Set(null, ("A", "1", null), ("a", "2", null))).Error.Details!["field"]);
        Assert.Equal("properties", Fails(() => Set(null)).Error.Details!["field"]);
        Assert.Empty(_part.CustomCalls);
    }

    [Fact]
    public void A_write_SOLIDWORKS_refuses_puts_old_values_back_and_deletes_new_ones()
    {
        _part.CustomWriteRefused = "Weight";
        var e = Fails(() => Set(null, ("PartNo", "BLK-002", null), ("Finish", "anodised", null), ("Weight", "1", null)));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Equal("swCustomInfoAddResult_GenericFail", e.Error.Details!["result"]);
        Assert.Equal("BLK-001", _part.CustomProps[""].Single(p => p.Name == "PartNo").Value);
        Assert.DoesNotContain(_part.CustomProps[""], p => p.Name == "Finish");
    }

    [Fact]
    public void A_value_that_does_not_read_back_is_refused()
    {
        _part.CustomIgnored = true;
        var e = Fails(() => Set(null, ("PartNo", "BLK-002", null)));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("value", e.Error.Details!["check"]);
    }

    [Fact]
    public void A_link_that_resolves_to_nothing_is_rolled_back()
    {
        var e = Fails(() => Set(null, ("Title", "$PRP:\"NoSuch\"", null)));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("resolved", e.Error.Details!["check"]);
        Assert.DoesNotContain(_part.CustomProps[""], p => p.Name == "Title");
    }

    [Fact]
    public void A_write_that_marks_another_document_as_changed_is_rolled_back()
    {
        var other = Sw.Track(FakeDocument.Part("other.SLDPRT", PathOf("other.SLDPRT")));
        _part.OnCustomWrite = () => other.Document.Dirty = true;
        var e = Fails(() => Set(null, ("PartNo", "BLK-002", null)));
        Assert.Equal("other_documents", e.Error.Details!["check"]);
        Assert.Equal("BLK-001", _part.CustomProps[""].Single(p => p.Name == "PartNo").Value);
    }

    [Fact]
    public void Nothing_is_written_while_the_user_edits_a_sketch()
    {
        _part.EditingSketchName = "Sketch1";
        var e = Fails(() => Set(null, ("PartNo", "BLK-002", null)));
        Assert.Equal(ErrorCode.Busy, e.Code);
        Assert.Empty(_part.CustomCalls);
    }

    [Fact]
    public void An_assembly_and_a_drawing_take_properties_too()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        Assert.Equal("Default", Set(asm.Document.Path!, "Default", ("PartNo", "STD-001", null)).Scope.Configuration);
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        Assert.Null(Set(drawing.Document.Path!, null, ("Title", "BLOCK", null)).Scope.Configuration);
        Assert.Equal(ErrorCode.InvalidArgument, Fails(() => Set(drawing.Document.Path!, "Default", ("Title", "X", null))).Code);
    }

    PropertyChangeResult Delete(string? configuration, params string[] names) =>
        Run(new PropertyDeleteOperation(Services), new PropertyDeleteRequest { Document = Block, Configuration = configuration, Names = names.ToList() });

    [Fact]
    public void Deleted_properties_are_gone_and_recorded_and_the_others_stay()
    {
        var r = Delete(null, "revision");
        Assert.Equal(new[] { "PartNo" }, r.Scope.Properties.Select(p => p.Name));
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal(("Revision", "3 (number)", "deleted"), (changed.Name, changed.Before, changed.After));
        Assert.Equal("long block", _part.CustomProps["Long"].Single().Value);
    }

    [Fact]
    public void A_name_the_scope_does_not_have_is_refused_with_those_it_has_and_nothing_is_deleted()
    {
        var e = Fails(() => Delete(null, "PartNo", "Finish"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("/names/1", e.Error.Details!["field"]);
        Assert.Contains("PartNo, Revision", e.Error.Message);
        Assert.Empty(_part.CustomCalls);
    }

    [Fact]
    public void A_delete_SOLIDWORKS_refuses_adds_back_those_already_deleted()
    {
        _part.CustomDeleteRefused = "Revision";
        var e = Fails(() => Delete(null, "PartNo", "Revision"));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Equal("BLK-001", _part.CustomProps[""].Single(p => p.Name == "PartNo").Value);
    }

    [Fact]
    public void A_delete_that_does_not_take_is_refused()
    {
        _part.CustomIgnored = true;
        var e = Fails(() => Delete("Long", "Description"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("deleted", e.Error.Details!["check"]);
    }

    [Fact]
    public void An_empty_or_repeated_name_is_refused()
    {
        Assert.Equal("names", Fails(() => Delete(null)).Error.Details!["field"]);
        Assert.Equal("/names/1", Fails(() => Delete(null, "PartNo", "partno")).Error.Details!["field"]);
    }
}
