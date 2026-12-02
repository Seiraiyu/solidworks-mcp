using System;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class ImportContractTests
{
    [Fact]
    public void Protocol_24_and_later_speak_imports()
    {
        Assert.True(Protocol.Version >= 29, $"protocol {Protocol.Version} speaks imports from 29 on");
    }

    [Fact]
    public void File_import_is_the_file_family_and_an_MCP_tool_that_is_not_read_only()
    {
        var op = OperationCatalog.Find("file.import")!;
        Assert.Equal("file", op.Family);
        Assert.Equal(typeof(FileImportRequest), op.RequestType);
        Assert.Equal(typeof(FileImportResult), op.ResultType);
        Assert.False(op.ReadOnly);
        Assert.False(op.Internal);
        Assert.Equal("sw_file_import", op.ToolName);
        Assert.Equal(TimeSpan.FromSeconds(120), OperationFamilies.DefaultFor("file.import", TimeSpan.Zero));
        Assert.Equal(new[] { "path" }, SheetMetalBendContractTests.Required(typeof(FileImportRequest)));
    }

    [Fact]
    public void Sketch_import_dxf_is_a_sketch_operation_returning_the_evidence_block()
    {
        var op = OperationCatalog.Find("sketch.import_dxf")!;
        Assert.Equal("sketch", op.Family);
        Assert.False(op.ReadOnly);
        Assert.Equal("sw_sketch_import_dxf", op.ToolName);
        Assert.True(typeof(IModelChangeResult).IsAssignableFrom(op.ResultType));
        Assert.Equal(TimeSpan.FromSeconds(30), OperationFamilies.DefaultFor("sketch.import_dxf", TimeSpan.Zero));
        Assert.Equal(new[] { "path", "on" }, SheetMetalBendContractTests.Required(typeof(SketchImportDxfRequest)));
    }

    [Theory]
    [InlineData(DxfUnits.Mm, "mm")]
    [InlineData(DxfUnits.Cm, "cm")]
    [InlineData(DxfUnits.M, "m")]
    [InlineData(DxfUnits.In, "in")]
    [InlineData(DxfUnits.Ft, "ft")]
    public void Dxf_units_have_their_short_wire_names(DxfUnits units, string wire)
    {
        Assert.Equal(wire, WireNames.ForEnum(units));
    }

    [Fact]
    public void Requests_round_trip_with_their_snake_case_fields()
    {
        string import = JsonCodec.Serialize(new FileImportRequest { Path = @"C:\in\pair.step", Format = ImportFormat.Step, SaveAs = @"C:\out\pair.SLDASM", Folder = @"C:\out\parts" });
        Assert.Contains("\"format\":\"step\"", import);
        Assert.Contains("\"save_as\":", import);
        Assert.Contains("\"folder\":", import);
        string dxf = JsonCodec.Serialize(new SketchImportDxfRequest { Path = @"C:\in\plate.dxf", On = "front", Units = DxfUnits.In, Origin = new Point2(10, -5) });
        Assert.Contains("\"units\":\"in\"", dxf);
        Assert.Contains("\"origin\":{\"x\":10,\"y\":-5}", dxf);
        var back = JsonCodec.Deserialize<SketchImportDxfRequest>("{\"path\":\"p.dxf\",\"on\":\"top\"}")!;
        Assert.Null(back.Units);
        Assert.Null(back.Origin);
    }

    [Fact]
    public void Results_carry_their_lists_even_when_empty()
    {
        string import = JsonCodec.Serialize(new FileImportResult { Format = ImportFormat.Iges, SolidBodies = 1 });
        Assert.Contains("\"format\":\"iges\"", import);
        Assert.Contains("\"saved\":[]", import);
        Assert.Contains("\"warnings\":[]", import);
        string dxf = JsonCodec.Serialize(new SketchImportDxfResult { UnitsFrom = "file", ClosedContours = 3 });
        Assert.Contains("\"units_from\":\"file\"", dxf);
        Assert.Contains("\"closed_contours\":3", dxf);
        Assert.Contains("\"skipped\":[]", dxf);
        Assert.Equal("4 lines, 2 arcs, 1 circles, 0 splines, 0 ellipses", new ProfileCounts { Lines = 4, Arcs = 2, Circles = 1 }.ToString());
    }
}
