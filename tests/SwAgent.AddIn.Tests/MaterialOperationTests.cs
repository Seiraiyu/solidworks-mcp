using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Two databases, the install's (AISI 1020, 6061 Alloy, Copper) and a custom one (Copper again, Custom Plastic); a block
/// part with configurations Default (active) and Long and two bodies, Block (8000 mm³) and Cube (1000 mm³).
/// </summary>
public class MaterialOperationTests : DocumentTestBase
{
    readonly FakeDocument _part;
    readonly string _install;
    readonly string _custom;

    public MaterialOperationTests()
    {
        _install = Database("solidworks materials",
            "<classification name=\"Steel\">" + Material("AISI 1020", "0.79E+04") + "</classification>" +
            "<classification name=\"Aluminium Alloys\">" + Material("6061 Alloy", "0.27E+04") + "</classification>" +
            "<classification name=\"Copper Alloys\">" + Material("Copper", "0.89E+04") + "</classification>");
        _custom = Database("Custom Materials", "<classification name=\"Plastic\">" + Material("Copper", "8960") + Material("Custom Plastic", "0.102E+04") + "</classification>");
        Sw.MaterialDatabasePaths.Add(_install);
        Sw.MaterialDatabasePaths.Add(_custom);
        _part = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        _part.Configurations.Add("Long");
        _part.SolidBodyList.Add(new FakeBody { Name = "Block", VolumeMm3 = 8000 });
        _part.SolidBodyList.Add(new FakeBody { Name = "Cube", VolumeMm3 = 1000 });
        _part.Densities["AISI 1020"] = 7900;
        _part.Densities["6061 Alloy"] = 2700;
        _part.Densities["Copper"] = 8900;
    }

    string Database(string name, string body)
    {
        string path = PathOf(name + ".sldmat");
        File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"utf-16\"?>\r\n<mstns:materials xmlns:mstns=\"http://www.solidworks.com/sldmaterials\" version=\"2008.03\">" + body + "</mstns:materials>", Encoding.Unicode);
        return path;
    }

    static string Material(string name, string density) =>
        $"<material name=\"{name}\"><physicalproperties><DENS displayname=\"Density\" value=\"{density}\" /></physicalproperties></material>";

    string Block => _part.Document.Path!;

    MaterialListResult List(string? database = null, string? classification = null, string? match = null) =>
        Run(new MaterialListOperation(Services), new MaterialListRequest { Database = database, Classification = classification, Match = match });

    [Fact]
    public void Every_database_is_listed_in_SOLIDWORKS_order()
    {
        var r = List();
        Assert.Equal(new[] { _install, _custom }, r.Databases);
        Assert.Equal(5, r.Materials.Count);
        Assert.Empty(r.Unreadable);
        var first = r.Materials[0];
        Assert.Equal(("solidworks materials", "Steel", "AISI 1020", 7900.0), (first.Database, first.Classification, first.Name, first.DensityKgM3!.Value));
    }

    [Fact]
    public void Materials_are_filtered_by_database_classification_and_name()
    {
        Assert.Equal(new[] { "solidworks materials", "Custom Materials" }, List(match: "copp").Materials.Select(m => m.Database));
        Assert.Equal(2, List(database: "custom materials").Materials.Count);
        Assert.Equal("6061 Alloy", Assert.Single(List(classification: "aluminium alloys").Materials).Name);
    }

    [Fact]
    public void A_database_that_cannot_be_read_is_listed_and_the_others_still_are()
    {
        Sw.MaterialDatabasePaths.Insert(1, PathOf("gone.sldmat"));
        var r = List();
        Assert.Equal(PathOf("gone.sldmat"), Assert.Single(r.Unreadable).Path);
        Assert.Equal(5, r.Materials.Count);
    }

    [Fact]
    public void An_unknown_database_is_refused_with_those_it_uses()
    {
        var e = Fails(() => List(database: "DIN"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("database", e.Error.Details!["field"]);
        Assert.Contains("solidworks materials, Custom Materials", e.Error.Message);
    }
}
