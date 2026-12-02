using System;
using System.IO;
using System.Linq;
using System.Text;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class MaterialDatabaseTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "swmcp-mat-" + Guid.NewGuid().ToString("N"));

    public MaterialDatabaseTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    /// <summary>A database file as SOLIDWORKS 2027 writes one: UTF-16 with a BOM, root mstns:materials.</summary>
    string Write(string name, string body)
    {
        string path = Path.Combine(_folder, name + ".sldmat");
        File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"utf-16\"?>\r\n<mstns:materials xmlns:mstns=\"http://www.solidworks.com/sldmaterials\" version=\"2008.03\">"
            + body + "</mstns:materials>", Encoding.Unicode);
        return path;
    }

    static string Material(string name, string? density) =>
        $"<material name=\"{name}\"><physicalproperties>{(density == null ? "" : $"<DENS displayname=\"Density\" value=\"{density}\" />")}</physicalproperties></material>";

    string Install() => Write("solidworks materials",
        "<classification name=\"Steel\">" + Material("AISI 1020", "0.79E+04") + Material("AISI 1020 Steel, Cold Rolled", "0.787E+04") + "</classification>" +
        "<classification name=\"Copper Alloys\">" + Material("Copper", "0.89E+04") + "</classification>");

    string Custom() => Write("Custom Materials",
        "<classification name=\"Plastic\">" + Material("Custom Plastic", "0.102E+04") + Material("Copper", "8960") + Material("Foam", null) + "</classification>");

    static SwAgentException Throws(Action action) => Assert.Throws<SwAgentException>(action);

    [Fact]
    public void Read_gives_each_material_with_its_database_classification_and_density()
    {
        var list = MaterialDatabase.Read(Install());
        Assert.Equal(new[] { "AISI 1020", "AISI 1020 Steel, Cold Rolled", "Copper" }, list.Select(m => m.Name));
        Assert.Equal(("solidworks materials", "Steel", 7900.0), (list[0].Database, list[0].Classification, list[0].DensityKgM3!.Value));
        Assert.Equal("Copper Alloys", list[2].Classification);
    }

    [Fact]
    public void A_material_without_a_density_has_none()
    {
        Assert.Null(MaterialDatabase.Read(Custom()).Single(m => m.Name == "Foam").DensityKgM3);
    }

    [Theory]
    [InlineData(@"C:\Program Files\SOLIDWORKS\lang\english\sldmaterials\solidworks materials.sldmat", "solidworks materials")]
    [InlineData("Custom Materials.sldmat", "Custom Materials")]
    [InlineData("SOLIDWORKS Materials", "SOLIDWORKS Materials")]
    [InlineData(" solidworks materials ", "solidworks materials")]
    public void A_database_is_named_by_its_file_name(string given, string name)
    {
        Assert.Equal(name, MaterialDatabase.NameOf(given));
    }

    [Fact]
    public void The_library_keeps_SOLIDWORKS_order_and_lists_an_unreadable_database_with_why()
    {
        string missing = Path.Combine(_folder, "gone.sldmat");
        string broken = Path.Combine(_folder, "broken.sldmat");
        File.WriteAllText(broken, "<materials><classification");
        var library = MaterialLibrary.Load(new[] { Install(), missing, broken, Custom() });
        Assert.Equal(new[] { "solidworks materials", "Custom Materials" }, library.Names);
        Assert.Equal(6, library.Materials.Count);
        Assert.Equal(new[] { missing, broken }, library.Unreadable.Select(u => u.Path));
        Assert.All(library.Unreadable, u => Assert.False(string.IsNullOrWhiteSpace(u.Reason)));
    }

    [Fact]
    public void A_file_that_is_not_a_material_database_is_unreadable()
    {
        string other = Path.Combine(_folder, "other.sldmat");
        File.WriteAllText(other, "<colors />");
        Assert.Contains("not materials", Assert.Single(MaterialLibrary.Load(new[] { other }).Unreadable).Reason);
    }

    /// <summary>
    /// 9.B live run: SOLIDWORKS 2027 lists its own Custom Materials.sldmat beside 2026's. Both are read, so neither's
    /// materials are hidden; only the same path twice is read once.
    /// </summary>
    [Fact]
    public void A_second_database_of_the_same_name_is_read_too()
    {
        string first = Install();
        string sub = Path.Combine(_folder, "sub");
        Directory.CreateDirectory(sub);
        string second = Path.Combine(sub, "solidworks materials.sldmat");
        File.WriteAllText(second, "<?xml version=\"1.0\" encoding=\"utf-16\"?>\r\n<mstns:materials xmlns:mstns=\"http://www.solidworks.com/sldmaterials\" version=\"2008.03\">"
            + "<classification name=\"Steel\">" + Material("Tool Steel X", "0.78E+04") + Material("AISI 1020", "0.70E+04") + "</classification></mstns:materials>", Encoding.Unicode);
        var library = MaterialLibrary.Load(new[] { first, second, first.ToUpperInvariant() });
        Assert.Equal(new[] { first, second }, library.Paths);
        Assert.Equal(new[] { "solidworks materials" }, library.Names);
        Assert.Empty(library.Unreadable);
        var tool = library.Find("Tool Steel X", null, "material");
        Assert.Equal(("solidworks materials", 7800.0), (tool.Database, tool.DensityKgM3!.Value));
        Assert.Equal(second, library.PathOf("solidworks materials", "Tool Steel X"));
        // A name in both files is the first's, in SOLIDWORKS' order, and listed once.
        Assert.Equal(7900.0, library.Find("AISI 1020", null, "material").DensityKgM3);
        Assert.Single(library.Materials, m => m.Name == "AISI 1020");
        Assert.Equal(first, library.PathOf("solidworks materials", "aisi 1020"));
        Assert.Equal(first, library.PathOf("solidworks materials"));
    }

    [Fact]
    public void Filter_by_database_classification_and_part_of_the_name()
    {
        var library = MaterialLibrary.Load(new[] { Install(), Custom() });
        Assert.Equal(new[] { "AISI 1020", "AISI 1020 Steel, Cold Rolled" }, library.Filter(null, null, "1020").Select(m => m.Name));
        Assert.Equal(new[] { "Copper" }, library.Filter("SOLIDWORKS MATERIALS", null, "copp").Select(m => m.Name));
        Assert.Equal(3, library.Filter(null, "plastic", null).Count);
        Assert.Equal(6, library.Filter(" ", "", null).Count);
    }

    [Fact]
    public void Find_takes_a_name_in_one_database_in_any_case()
    {
        var library = MaterialLibrary.Load(new[] { Install(), Custom() });
        var e = library.Find("aisi 1020", null, "material");
        Assert.Equal(("AISI 1020", "solidworks materials", 7900.0), (e.Name, e.Database, e.DensityKgM3!.Value));
        Assert.Equal(Install(), library.PathOf("SOLIDWORKS Materials"));
        Assert.Null(library.PathOf("DIN"));
    }

    [Fact]
    public void A_name_in_two_databases_needs_one_named()
    {
        var library = MaterialLibrary.Load(new[] { Install(), Custom() });
        var e = Throws(() => library.Find("Copper", null, "material"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("material", e.Error.Details!["field"]);
        Assert.Contains("solidworks materials, Custom Materials", e.Error.Message);
        Assert.Equal(8960.0, library.Find("Copper", "custom materials", "material").DensityKgM3);
    }

    [Fact]
    public void A_name_in_no_database_is_refused_with_the_nearest()
    {
        var library = MaterialLibrary.Load(new[] { Install(), Custom() });
        var e = Throws(() => library.Find("AISI 102", null, "material"));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains("the nearest are AISI 1020, AISI 1020 Steel, Cold Rolled", e.Error.Message);
        Assert.Equal("Copper", library.Nearest("Coper")[0]);
        Assert.Equal(5, library.Nearest("x").Count);
    }

    [Fact]
    public void An_unknown_database_is_refused_with_those_read()
    {
        var library = MaterialLibrary.Load(new[] { Install(), Custom() });
        var e = Throws(() => library.Find("Copper", "DIN", "material"));
        Assert.Equal("database", e.Error.Details!["field"]);
        Assert.Contains("it uses solidworks materials, Custom Materials", e.Error.Message);
    }
}
