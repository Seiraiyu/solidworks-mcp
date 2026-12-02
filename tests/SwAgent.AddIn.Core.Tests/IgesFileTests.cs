using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class IgesFileTests
{
    /// <summary>
    /// An IGES file as SOLIDWORKS writes one: 80-column records, the global section from <paramref name="global"/>, and
    /// two directory records per entity type given.
    /// </summary>
    internal static string Iges(string global, params int[] types)
    {
        var text = new StringBuilder();
        void Record(string body, char section, int sequence) =>
            text.Append(body.PadRight(72).Substring(0, 72)).Append(section).Append(sequence.ToString(CultureInfo.InvariantCulture).PadLeft(7)).Append("\r\n");
        Record("SOLIDWORKS IGES file", 'S', 1);
        int g = 0;
        for (int at = 0; at < global.Length; at += 72) Record(global.Substring(at, Math.Min(72, global.Length - at)), 'G', ++g);
        int d = 0;
        foreach (int type in types)
        {
            Record(string.Format(CultureInfo.InvariantCulture, "{0,8}{1,8}{2,8}{3,8}{4,8}{5,8}{6,8}{7,8}{8,8}", type, d / 2 + 1, 0, 0, 0, 0, 0, 0, "00000000"), 'D', ++d);
            Record(string.Format(CultureInfo.InvariantCulture, "{0,8}{1,8}{2,8}{3,8}{4,8}", type, 0, 0, 1, 0), 'D', ++d);
        }
        Record(string.Join(",", types.Select(t => t.ToString(CultureInfo.InvariantCulture))) + ";", 'P', 1);
        Record(string.Format(CultureInfo.InvariantCulture, "S{0,7}G{1,7}D{2,7}P{3,7}", 1, g, d, 1), 'T', 1);
        return text.ToString();
    }

    /// <summary>A global section as SOLIDWORKS writes it, with the units flag and name given.</summary>
    internal static string Global(int unitsFlag, string unitsName, double scale = 1) =>
        "1H,,1H;,9Hblock.IGS,25HC:\\scratch\\block\\block.IGS,15HSolidWorks 2027,15HSolidWorks 2027,32,308,15,308,15,9Hblock.IGS," +
        string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}H{3},", scale, unitsFlag, unitsName.Length, unitsName) +
        "50,0.125,13H261202.120000,1E-08,1000.,7Hswmcp  ,,11,0,13H261202.120000;";

    [Fact]
    public void A_solid_in_millimetres_reads_its_counts_and_units()
    {
        var iges = IgesFile.Parse(Iges(Global(2, "MM"), 186, 514, 144, 144, 144, 128, 128, 128));
        Assert.Equal(1, iges.Solids);
        Assert.Equal(3, iges.Faces);
        Assert.Equal(1, iges.Shells);
        Assert.Equal(3, iges.Count(128));
        Assert.Equal(2, iges.UnitsFlag);
        Assert.Equal("MM", iges.UnitsName);
        Assert.Equal(1.0, iges.MmPerUnit);
        Assert.Equal(1.0, iges.ModelScale);
        Assert.Equal("1 solids (type 186), 3 faces (types 143, 144), 1 shells (type 514), units flag 2 (MM)", iges.ToString());
    }

    [Theory]
    [InlineData(1, "IN", 25.4)]
    [InlineData(6, "M", 1000.0)]
    [InlineData(10, "CM", 10.0)]
    [InlineData(3, "MM", 1.0)]
    [InlineData(3, "FURLONG", null)]
    public void The_units_flag_gives_millimetres_per_unit(int flag, string name, double? mm)
    {
        var iges = IgesFile.Parse(Iges(Global(flag, name), 144));
        Assert.Equal(flag, iges.UnitsFlag);
        Assert.Equal(mm, iges.MmPerUnit);
    }

    [Fact]
    public void Surfaces_alone_have_no_solid()
    {
        var iges = IgesFile.Parse(Iges(Global(2, "MM", scale: 2), 144, 144, 143));
        Assert.Equal(0, iges.Solids);
        Assert.Equal(3, iges.Faces);
        Assert.Equal(2.0, iges.ModelScale);
    }

    [Fact]
    public void Default_delimiters_are_read_too()
    {
        var p = IgesFile.GlobalParameters(",,4HPART,8Hpart.igs,,,,,,,,,1.,2,2HMM,;");
        Assert.Equal("", p[0]);
        Assert.Equal("PART", p[2]);
        Assert.Equal("2", p[13]);
        Assert.Equal("MM", p[14]);
    }

    [Fact]
    public void Other_delimiters_are_read_from_the_first_two_parameters()
    {
        var p = IgesFile.GlobalParameters("1H//1H#/4HA,B;#");
        Assert.Equal(new[] { "/", "#", "A,B;" }, p.Take(3).ToArray());
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("ISO-10303-21;\r\n", "shorter than IGES' 80-column records")]
    public void What_is_not_IGES_is_refused(string text, string why)
    {
        var e = Assert.Throws<FormatException>(() => IgesFile.Parse(text));
        Assert.Contains(why, e.Message);
    }

    [Fact]
    public void A_record_outside_the_sections_or_a_missing_terminate_is_refused()
    {
        string good = Iges(Global(2, "MM"), 186);
        Assert.Contains("column 73", Assert.Throws<FormatException>(() => IgesFile.Parse(good.Replace("G      1", "X      1"))).Message);
        string noEnd = string.Join("\r\n", good.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Where(l => l[72] != 'T'));
        Assert.Contains("terminate", Assert.Throws<FormatException>(() => IgesFile.Parse(noEnd)).Message);
        string compressed = good.Replace("G      1", "C      1");
        Assert.Contains("compressed", Assert.Throws<FormatException>(() => IgesFile.Parse(compressed)).Message);
    }

    [Fact]
    public void It_reads_a_file_from_disk()
    {
        string path = Path.Combine(TempDir.Create(), "block.igs");
        File.WriteAllText(path, Iges(Global(1, "IN"), 186, 186));
        var iges = IgesFile.Read(path);
        Assert.Equal(2, iges.Solids);
        Assert.Equal(25.4, iges.MmPerUnit);
    }
}
