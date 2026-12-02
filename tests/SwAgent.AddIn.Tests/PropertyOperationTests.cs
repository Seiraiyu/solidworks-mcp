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
}
