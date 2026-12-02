using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SwAgent.AddIn.Core;

/// <summary>
/// What an IGES file holds, as file.import checks an import against it (design 1125, Reading the file): the global
/// section's units and model space scale, and how many entities of each type the directory section lists. An IGES file
/// is fixed 80-column records whose column 73 names the section: S (start), G (global), D (directory, two records per
/// entity), P (parameters) and T (terminate). Geometry is never evaluated.
/// </summary>
public sealed class IgesFile
{
    /// <summary>Manifold solid B-rep object: one solid body.</summary>
    public const int SolidType = 186;

    /// <summary>Trimmed (parametric) surface and bounded surface: one face each.</summary>
    public static readonly IReadOnlyList<int> FaceTypes = new[] { 143, 144 };

    /// <summary>Shell: a set of faces, open or closed.</summary>
    public const int ShellType = 514;

    IgesFile()
    {
    }

    /// <summary>Directory entries per entity type number.</summary>
    public SortedDictionary<int, int> Entities { get; } = new SortedDictionary<int, int>();

    /// <summary>Global parameter 14, the units flag: 1 inch, 2 mm, 3 named by parameter 15, 4 foot, 6 metre, 10 cm and so on.</summary>
    public int UnitsFlag { get; private set; }

    /// <summary>Global parameter 15, the units' name (for example MM or IN); empty when not given.</summary>
    public string UnitsName { get; private set; } = "";

    /// <summary>Global parameter 13, the model space scale; 1 when not given.</summary>
    public double ModelScale { get; private set; } = 1;

    /// <summary>Millimetres per model unit for the units flag (or, for flag 3, the name); null when it is not one read here.</summary>
    public double? MmPerUnit { get; private set; }

    /// <summary>Type 186 entities: solid bodies.</summary>
    public int Solids => Count(SolidType);

    /// <summary>Type 143 and 144 entities: faces of surfaces, which SOLIDWORKS knits into solids when they close.</summary>
    public int Faces => FaceTypes.Sum(Count);

    /// <summary>Type 514 entities: shells.</summary>
    public int Shells => Count(ShellType);

    public int Count(int type) => Entities.TryGetValue(type, out int n) ? n : 0;

    public static IgesFile Read(string path) => Parse(File.ReadAllText(path, Encoding.ASCII));

    /// <summary>Reads an IGES file; FormatException saying what is wrong when it is not one that can be read.</summary>
    public static IgesFile Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) throw new FormatException("it is empty, not an IGES file");
        var global = new StringBuilder();
        var directory = new List<string>();
        bool terminated = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Length < 73) throw new FormatException($"record {i + 1} is {line.Length} characters, shorter than IGES' 80-column records");
            char section = line[72];
            switch (section)
            {
                case 'S':
                case 'P':
                    break;
                case 'G':
                    global.Append(line, 0, 72);
                    break;
                case 'D':
                    directory.Add(line);
                    break;
                case 'T':
                    terminated = true;
                    break;
                case 'C':
                case 'B':
                    throw new FormatException($"it is a {(section == 'C' ? "compressed" : "binary")} IGES file, which is not read; SOLIDWORKS reads and writes the ASCII form");
                default:
                    throw new FormatException($"record {i + 1} has '{section}' in column 73, which is not an IGES section (S, G, D, P or T)");
            }
        }
        if (global.Length == 0) throw new FormatException("it has no global (G) section");
        if (!terminated) throw new FormatException("it has no terminate (T) record");
        if (directory.Count % 2 != 0) throw new FormatException($"its directory section has {directory.Count} records, not two per entity");
        var iges = new IgesFile();
        for (int i = 0; i < directory.Count; i += 2)
        {
            string field = directory[i].Substring(0, 8).Trim();
            if (!int.TryParse(field, NumberStyles.Integer, CultureInfo.InvariantCulture, out int type))
                throw new FormatException($"directory entry {i / 2 + 1} has no entity type number ('{field}')");
            iges.Entities[type] = iges.Count(type) + 1;
        }
        iges.Global(global.ToString());
        return iges;
    }

    /// <summary>The global section's parameters 13 to 15.</summary>
    void Global(string text)
    {
        var p = GlobalParameters(text);
        string At(int n) => n <= p.Count ? p[n - 1] : "";
        if (double.TryParse(At(13).Replace('D', 'E'), NumberStyles.Float, CultureInfo.InvariantCulture, out double scale) && scale > 0) ModelScale = scale;
        string flag = At(14);
        if (!int.TryParse(flag, NumberStyles.Integer, CultureInfo.InvariantCulture, out int units))
            throw new FormatException($"its global parameter 14, the units flag, is not a number ('{flag}')");
        UnitsFlag = units;
        UnitsName = At(15);
        MmPerUnit = units switch
        {
            1 => 25.4,
            2 => 1.0,
            3 => Named(UnitsName),
            4 => 304.8,
            5 => 1609344.0,
            6 => 1000.0,
            7 => 1e6,
            8 => 0.0254,
            9 => 0.001,
            10 => 10.0,
            11 => 0.0000254,
            _ => null,
        };
    }

    static double? Named(string name) => name.Trim().ToUpperInvariant() switch
    {
        "MM" => 1.0,
        "CM" => 10.0,
        "M" => 1000.0,
        "IN" or "INCH" => 25.4,
        "FT" => 304.8,
        _ => null,
    };

    /// <summary>
    /// The global section split into parameters: the delimiters are parameters 1 and 2 (comma and semicolon unless they
    /// say otherwise), strings are Hollerith (nHtext), and each value is returned as its text.
    /// </summary>
    internal static List<string> GlobalParameters(string text)
    {
        char delimiter = ',', end = ';';
        var values = new List<string>();
        int i = 0;
        if (text.StartsWith("1H", StringComparison.Ordinal) && text.Length > 3)
        {
            delimiter = text[2];
            values.Add(delimiter.ToString());
            i = text[3] == delimiter ? 4 : 3;
        }
        else if (text.Length > 0 && text[0] == ',')
        {
            values.Add("");
            i = 1;
        }
        var current = new StringBuilder();
        bool held = false;
        while (i < text.Length)
        {
            if (current.Length == 0 && !held && text[i] == ' ')
            {
                i++;
                continue;
            }
            string? hollerith = null;
            int after = current.Length == 0 && !held ? Hollerith(text, i, out hollerith) : i;
            if (after > i)
            {
                current.Append(hollerith);
                held = true;
                i = after;
                continue;
            }
            char c = text[i++];
            if (c != delimiter && c != end)
            {
                current.Append(c);
                continue;
            }
            string value = held ? current.ToString() : current.ToString().Trim();
            values.Add(value);
            if (values.Count == 2 && held && value.Length == 1) end = value[0];
            current.Clear();
            held = false;
            if (c == end) break;
        }
        return values;
    }

    /// <summary>At <paramref name="at"/>, a Hollerith string nHtext: the index after it and its text; <paramref name="at"/> when there is none.</summary>
    static int Hollerith(string text, int at, out string? held)
    {
        held = null;
        int j = at;
        while (j < text.Length && char.IsDigit(text[j])) j++;
        if (j == at || j >= text.Length || text[j] != 'H') return at;
        int n = int.Parse(text.Substring(at, j - at), CultureInfo.InvariantCulture);
        if (j + 1 + n > text.Length) return at;
        held = text.Substring(j + 1, n);
        return j + 1 + n;
    }

    /// <summary>The counts file.import compares, as one line for a result or a message.</summary>
    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "{0} solids (type 186), {1} faces (types 143, 144), {2} shells (type 514), units flag {3}{4}",
            Solids, Faces, Shells, UnitsFlag, UnitsName.Length == 0 ? "" : $" ({UnitsName})");
}
