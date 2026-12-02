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

    MaterialGetResult Get(string? document = null) => Run(new MaterialGetOperation(Services), new MaterialGetRequest { Document = document ?? Block });

    [Fact]
    public void Each_configuration_and_each_body_is_read()
    {
        _part.Materials["Default"] = ("solidworks materials", "AISI 1020");
        _part.SolidBodyList[1].Own["Default"] = ("solidworks materials", "Copper");
        var r = Get();
        Assert.Equal(new[] { "Default", "Long" }, r.Configurations.Select(c => c.Configuration));
        var d = r.Configurations[0];
        Assert.Equal(("AISI 1020", "solidworks materials", true), (d.Material, d.Database, d.Active));
        Assert.Equal(new[] { ("Block", "AISI 1020", false, 8000.0), ("Cube", "Copper", true, 1000.0) }, d.Bodies.Select(b => (b.Body, b.Material!, b.Own, b.VolumeMm3)));
        var l = r.Configurations[1];
        Assert.Null(l.Material);
        Assert.False(l.Active);
        Assert.All(l.Bodies, b => Assert.Null(b.Material));
    }

    [Fact]
    public void A_body_whose_own_material_is_its_configurations_is_not_its_own()
    {
        _part.Materials["Default"] = ("solidworks materials", "AISI 1020");
        _part.SolidBodyList[0].Own["Default"] = ("SOLIDWORKS Materials", "aisi 1020");
        Assert.False(Get().Configurations[0].Bodies[0].Own);
    }

    [Fact]
    public void An_assembly_is_refused_with_its_part_files()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        asm.Uses.Add(PathOf("block.SLDPRT"));
        asm.Uses.Add(PathOf("sub.SLDASM"));
        var e = Fails(() => Get(asm.Document.Path));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
        Assert.Equal(new List<object?> { PathOf("block.SLDPRT") }, (List<object?>)e.Error.Details!["parts"]!);
        Assert.Contains("block.SLDPRT", e.Error.Message);
        Assert.Contains("document.open", e.Error.Message);
    }

    [Fact]
    public void A_drawing_is_refused()
    {
        var drawing = Sw.Track(FakeDocument.NewDrawing("block.SLDDRW", PathOf("block.SLDDRW")));
        Assert.Equal(ErrorCode.WrongDocumentType, Fails(() => Get(drawing.Document.Path)).Code);
    }

    MaterialSetResult Set(string material, string? database = null, List<string>? configurations = null, List<string>? bodies = null, string? document = null) =>
        Run(new MaterialSetOperation(Services), new MaterialSetRequest { Document = document ?? Block, Material = material, Database = database, Configurations = configurations, Bodies = bodies });

    [Fact]
    public void Every_configuration_takes_it_and_the_active_ones_mass_is_checked()
    {
        var r = Set("aisi 1020");
        Assert.Equal(("solidworks materials", "AISI 1020"), _part.Materials["Default"]);
        Assert.Equal(("solidworks materials", "AISI 1020"), _part.Materials["Long"]);
        Assert.Equal(new[] { "Default" }, r.MassChecked);
        Assert.Equal(9.0, r.MassBeforeG, 6);
        Assert.Equal(71.1, r.MassAfterG, 6);
        Assert.Equal(7900.0, r.Material!.DensityKgM3);
        var changed = r.Change.Changed.First();
        Assert.Equal(("Default", "material", "", "AISI 1020 (solidworks materials)"), (changed.Name, changed.Property, changed.Before, changed.After));
        Assert.Equal(2, r.Change.Changed.Count);
        Assert.Contains($"part Default={_install}/AISI 1020", _part.MaterialCalls);
        Assert.Equal("Default", _part.Active);
    }

    [Fact]
    public void A_configuration_that_is_not_active_is_written_without_activating_it()
    {
        var r = Set("6061 Alloy", configurations: new List<string> { "Long" });
        Assert.Equal(("solidworks materials", "6061 Alloy"), _part.Materials["Long"]);
        Assert.False(_part.Materials.ContainsKey("Default"));
        Assert.Equal("Default", _part.Active);
        Assert.Empty(r.MassChecked);
        Assert.Equal("Long", Assert.Single(r.Configurations).Configuration);
    }

    [Fact]
    public void A_name_in_no_database_is_refused_before_anything_is_written()
    {
        var e = Fails(() => Set("AISI 102"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("AISI 1020", (List<object?>)e.Error.Details!["nearest"]!);
        Assert.Empty(_part.MaterialCalls);
    }

    [Fact]
    public void A_name_in_two_databases_needs_its_database()
    {
        Assert.Contains("solidworks materials, Custom Materials", Fails(() => Set("Copper")).Error.Message);
        Assert.Equal("solidworks materials", Set("Copper", database: "solidworks materials").Material!.Database);
    }

    [Fact]
    public void An_unknown_or_repeated_configuration_is_refused()
    {
        Assert.Equal("/configurations/0", Fails(() => Set("AISI 1020", configurations: new List<string> { "Short" })).Error.Details!["field"]);
        Assert.Equal("/configurations/1", Fails(() => Set("AISI 1020", configurations: new List<string> { "Long", "Long" })).Error.Details!["field"]);
        Assert.Equal("configurations", Fails(() => Set("AISI 1020", configurations: new List<string>())).Error.Details!["field"]);
        Assert.Empty(_part.MaterialCalls);
    }

    [Fact]
    public void An_empty_material_removes_it()
    {
        _part.Materials["Default"] = ("solidworks materials", "AISI 1020");
        var r = Set("", configurations: new List<string> { "Default" });
        Assert.False(_part.Materials.ContainsKey("Default"));
        Assert.Null(r.Material);
        Assert.Empty(r.MassChecked);
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal(("AISI 1020 (solidworks materials)", ""), (changed.Before, changed.After));
    }

    [Fact]
    public void A_mass_that_is_not_density_times_volume_rolls_every_configuration_back()
    {
        _part.Materials["Long"] = ("solidworks materials", "6061 Alloy");
        _part.MassFactor = 1.01;
        var e = Fails(() => Set("AISI 1020"));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("mass", e.Error.Details!["check"]);
        Assert.False(_part.Materials.ContainsKey("Default"));
        Assert.Equal(("solidworks materials", "6061 Alloy"), _part.Materials["Long"]);
        Assert.Contains($"part Long={_install}/6061 Alloy", _part.MaterialCalls);
    }

    [Fact]
    public void A_write_SOLIDWORKS_ignores_fails_the_material_check()
    {
        _part.MaterialIgnored = true;
        var e = Fails(() => Set("AISI 1020", configurations: new List<string> { "Long" }));
        Assert.Equal(ErrorCode.VerificationFailed, e.Code);
        Assert.Equal("material", e.Error.Details!["check"]);
        Assert.Equal("Long", e.Error.Details!["configuration"]);
    }

    [Fact]
    public void The_user_editing_a_sketch_makes_it_wait_with_nothing_written()
    {
        _part.EditingSketchName = "Sketch1";
        Assert.Equal(ErrorCode.Busy, Fails(() => Set("AISI 1020")).Code);
        Assert.Empty(_part.MaterialCalls);
    }

    [Fact]
    public void An_assembly_is_refused_for_set_too()
    {
        var asm = Sw.Track(FakeDocument.NewAssembly("stand.SLDASM", PathOf("stand.SLDASM")));
        asm.Uses.Add(PathOf("block.SLDPRT"));
        var e = Fails(() => Set("AISI 1020", document: asm.Document.Path));
        Assert.Equal(ErrorCode.WrongDocumentType, e.Code);
        Assert.Contains("block.SLDPRT", e.Error.Message);
    }

    [Fact]
    public void A_body_takes_its_own_material_and_the_mass_counts_it()
    {
        _part.Materials["Default"] = ("solidworks materials", "AISI 1020");
        _part.Materials["Long"] = ("solidworks materials", "AISI 1020");
        var r = Set("Copper", database: "solidworks materials", bodies: new List<string> { "cube" });
        Assert.Equal(("solidworks materials", "Copper"), _part.SolidBodyList[1].Own["Default"]);
        Assert.Equal(("solidworks materials", "Copper"), _part.SolidBodyList[1].Own["Long"]);
        Assert.Empty(_part.SolidBodyList[0].Own);
        Assert.Equal(72.1, r.MassAfterG, 6);
        Assert.Equal(new[] { "Default" }, r.MassChecked);
        Assert.True(r.Configurations[0].Bodies.Single(b => b.Body == "Cube").Own);
        var changed = r.Change.Changed.First();
        Assert.Equal(("Cube (Default)", "body_material", "", "Copper (solidworks materials)"), (changed.Name, changed.Property, changed.Before, changed.After));
        Assert.Equal(("solidworks materials", "AISI 1020"), _part.Materials["Default"]);
    }

    [Fact]
    public void An_unknown_or_repeated_body_is_refused_with_those_it_has()
    {
        var e = Fails(() => Set("Copper", database: "solidworks materials", bodies: new List<string> { "Sphere" }));
        Assert.Equal("/bodies/0", e.Error.Details!["field"]);
        Assert.Contains("Block, Cube", e.Error.Message);
        Assert.Equal("/bodies/1", Fails(() => Set("Copper", database: "solidworks materials", bodies: new List<string> { "Cube", "cube" })).Error.Details!["field"]);
        Assert.Empty(_part.MaterialCalls);
    }

    [Fact]
    public void A_body_SOLIDWORKS_refuses_rolls_back_the_bodies_before_it()
    {
        _part.BodyMaterialRefused = "Cube";
        var e = Fails(() => Set("Copper", database: "solidworks materials", bodies: new List<string> { "Block", "Cube" }));
        Assert.Equal(ErrorCode.OperationFailed, e.Code);
        Assert.Equal("swBodyMaterialApplicationError_ReadOnly", e.Error.Details!["result"]);
        Assert.Contains("Block (Default)", (List<object?>)e.Error.Details!["rolled_back"]!);
        Assert.Empty(_part.SolidBodyList[0].Own);
    }

    [Fact]
    public void An_empty_material_gives_a_body_its_configurations_again()
    {
        _part.Materials["Default"] = ("solidworks materials", "AISI 1020");
        _part.SolidBodyList[1].Own["Default"] = ("solidworks materials", "Copper");
        var r = Set("", bodies: new List<string> { "Cube" }, configurations: new List<string> { "Default" });
        Assert.Empty(_part.SolidBodyList[1].Own);
        var changed = Assert.Single(r.Change.Changed);
        Assert.Equal(("Copper (solidworks materials)", ""), (changed.Before, changed.After));
        Assert.Equal(71.1, r.MassAfterG, 6);
    }

    [Fact]
    public void A_body_write_SOLIDWORKS_ignores_fails_the_material_check_naming_the_body()
    {
        _part.MaterialIgnored = true;
        var e = Fails(() => Set("Copper", database: "solidworks materials", bodies: new List<string> { "Cube" }));
        Assert.Equal("material", e.Error.Details!["check"]);
        Assert.Equal("Cube", e.Error.Details!["body"]);
    }
}
