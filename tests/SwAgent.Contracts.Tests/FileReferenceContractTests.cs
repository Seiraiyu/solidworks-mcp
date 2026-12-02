using System;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class FileReferenceContractTests
{
    [Fact]
    public void Protocol_36_and_later_speak_references_and_where_used()
    {
        Assert.True(Protocol.Version >= 36, $"protocol {Protocol.Version} speaks file.references and file.where_used from 36 on");
    }

    [Theory]
    [InlineData("file.references", typeof(FileReferencesRequest), typeof(FileReferencesResult), "sw_file_references")]
    [InlineData("file.where_used", typeof(FileWhereUsedRequest), typeof(FileWhereUsedResult), "sw_file_where_used")]
    public void Both_are_read_only_file_operations_and_MCP_tools(string name, Type request, Type result, string tool)
    {
        var op = OperationCatalog.Find(name)!;
        Assert.Equal("file", op.Family);
        Assert.Equal(request, op.RequestType);
        Assert.Equal(result, op.ResultType);
        Assert.True(op.ReadOnly);
        Assert.False(op.Internal);
        Assert.Equal(tool, op.ToolName);
        Assert.Equal(TimeSpan.FromSeconds(120), OperationFamilies.DefaultFor(name, TimeSpan.Zero));
    }

    [Fact]
    public void Where_used_needs_a_path_and_references_needs_nothing()
    {
        Assert.Equal(new[] { "path" }, SheetMetalBendContractTests.Required(typeof(FileWhereUsedRequest)));
        Assert.Empty(SheetMetalBendContractTests.Required(typeof(FileReferencesRequest)));
    }

    [Theory]
    [InlineData(FileReferenceKind.Component, "component")]
    [InlineData(FileReferenceKind.DrawingModel, "drawing_model")]
    [InlineData(FileReferenceKind.External, "external")]
    public void Reference_kinds_have_their_wire_names(FileReferenceKind kind, string wire)
    {
        Assert.Equal(wire, WireNames.ForEnum(kind));
    }

    [Theory]
    [InlineData(FileReferenceState.Found, "found")]
    [InlineData(FileReferenceState.Substituted, "substituted")]
    [InlineData(FileReferenceState.Missing, "missing")]
    [InlineData(FileReferenceState.Unsaved, "unsaved")]
    public void Reference_states_have_their_wire_names(FileReferenceState state, string wire)
    {
        Assert.Equal(wire, WireNames.ForEnum(state));
    }

    [Fact]
    public void Requests_round_trip_with_their_snake_case_fields()
    {
        string refs = JsonCodec.Serialize(new FileReferencesRequest { Path = @"C:\w\pair.SLDASM", Nested = false });
        Assert.Contains("\"nested\":false", refs);
        string used = JsonCodec.Serialize(new FileWhereUsedRequest { Path = @"C:\w\block.SLDPRT", Folders = new() { @"C:\w" }, Recursive = true, MaxFiles = 50 });
        Assert.Contains("\"max_files\":50", used);
        Assert.Contains("\"recursive\":true", used);
        var back = JsonCodec.Deserialize<FileWhereUsedRequest>("{\"path\":\"C:\\\\w\\\\block.SLDPRT\"}")!;
        Assert.Null(back.Folders);
        Assert.Null(back.MaxFiles);
    }

    [Fact]
    public void Results_carry_their_lists_even_when_empty_and_enums_by_wire_name()
    {
        string refs = JsonCodec.Serialize(new FileReferencesResult
        {
            Open = true,
            References = { new FileReference { Kind = FileReferenceKind.DrawingModel, Stored = @"C:\w\block.SLDPRT", State = FileReferenceState.Substituted, Level = 1, UsedBy = @"C:\w\block.SLDDRW" } },
        });
        Assert.Contains("\"kind\":\"drawing_model\"", refs);
        Assert.Contains("\"state\":\"substituted\"", refs);
        Assert.Contains("\"used_by\":", refs);
        Assert.Contains("\"checks\":[]", refs);
        string used = JsonCodec.Serialize(new FileWhereUsedResult
        {
            Path = @"C:\w\block.SLDPRT",
            Users = { new WhereUsedEntry { File = @"C:\w\top.SLDASM", Stored = @"C:\w\sub.SLDASM", Match = WhereUsedMatch.SameName, Via = WhereUsedVia.Through } },
        });
        Assert.Contains("\"match\":\"same_name\"", used);
        Assert.Contains("\"via\":\"through\"", used);
        Assert.Contains("\"unreadable\":[]", used);
        Assert.Contains("\"files_not_reached\":0", used);
    }
}
