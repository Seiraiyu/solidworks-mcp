using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwAgent.AddIn.Core;

/// <summary>
/// What a STEP file (ISO 10303-21) holds, as file.import checks an import against it (design 1125, Reading the file):
/// its FILE_SCHEMA and FILE_DESCRIPTION, how many entities of each type its DATA section has, the solid and surface
/// models, the products and assembly occurrences, and its length unit. It reads the file one statement at a time,
/// tolerant of line breaks inside entities and of comments, and never evaluates geometry.
/// </summary>
public sealed class StepFile
{
    /// <summary>The entity types that are one solid body each: STEP's manifold solid B-reps, with or without voids.</summary>
    public static readonly IReadOnlyList<string> SolidTypes = new[] { "MANIFOLD_SOLID_BREP", "BREP_WITH_VOIDS" };

    /// <summary>The entity types that hold surface bodies: shell-based surface models (one or more open shells each).</summary>
    public static readonly IReadOnlyList<string> SurfaceTypes = new[] { "SHELL_BASED_SURFACE_MODEL" };

    public const string Signature = "ISO-10303-21;";

    static readonly Regex FileSchemaPattern = new Regex(@"FILE_SCHEMA\s*\(\s*\(\s*'([^']*)'", RegexOptions.CultureInvariant);

    static readonly Regex FileDescriptionPattern = new Regex(@"FILE_DESCRIPTION\s*\(\s*\(\s*'([^']*)'", RegexOptions.CultureInvariant);

    static readonly Regex Instance = new Regex(@"^#(\d+)\s*=\s*(.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    static readonly Regex Keyword = new Regex(@"^([A-Za-z_][A-Za-z0-9_]*)\s*\(", RegexOptions.CultureInvariant);

    StepFile()
    {
    }

    /// <summary>The first schema FILE_SCHEMA names, for example AUTOMOTIVE_DESIGN { 1 0 10303 214 3 1 1 }; empty when it names none.</summary>
    public string Schema { get; private set; } = "";

    /// <summary>The first string of FILE_DESCRIPTION; empty when there is none.</summary>
    public string Description { get; private set; } = "";

    /// <summary>How many instances of each entity type the DATA section has; a complex instance counts once per type it holds.</summary>
    public SortedDictionary<string, int> Entities { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

    /// <summary>Solid bodies: MANIFOLD_SOLID_BREP and BREP_WITH_VOIDS.</summary>
    public int Solids => SolidTypes.Sum(Count);

    /// <summary>Surface models: SHELL_BASED_SURFACE_MODEL.</summary>
    public int Surfaces => SurfaceTypes.Sum(Count);

    /// <summary>PRODUCT: one per part or assembly the file defines.</summary>
    public int Products => Count("PRODUCT");

    /// <summary>NEXT_ASSEMBLY_USAGE_OCCURRENCE: one per component placed in an assembly, nested ones included.</summary>
    public int Occurrences => Count("NEXT_ASSEMBLY_USAGE_OCCURRENCE");

    /// <summary>True when the file has assembly structure: SOLIDWORKS makes an assembly of it.</summary>
    public bool IsAssembly => Occurrences > 0;

    /// <summary>The first length unit the file defines, for example mm, m or INCH; null when it defines none.</summary>
    public string? LengthUnit { get; private set; }

    /// <summary>The box around the file's VERTEX_POINTs, in its length unit; null when it has none.</summary>
    public SwAgent.Contracts.Box3? VertexExtents { get; private set; }

    /// <summary>Millimetres per <see cref="LengthUnit"/>; null when there is none or it is not one read here.</summary>
    public double? MmPerUnit { get; private set; }

    /// <summary>Each PRODUCT's name (its second string, or its id when that is empty), in file order: SOLIDWORKS names an imported document after it.</summary>
    public IReadOnlyList<string> ProductNames => _productNames;

    readonly List<string> _productNames = new List<string>();

    public int Count(string type) => Entities.TryGetValue(type, out int n) ? n : 0;

    /// <summary>PRODUCT('id', 'name', …): the name, or the id when the name is empty; null when it has no strings.</summary>
    static string? ProductName(string body)
    {
        var strings = Regex.Matches(body, @"'((?:[^']|'')*)'", RegexOptions.CultureInvariant);
        if (strings.Count == 0) return null;
        string id = strings[0].Groups[1].Value.Replace("''", "'");
        string name = strings.Count > 1 ? strings[1].Groups[1].Value.Replace("''", "'") : "";
        return name.Trim().Length > 0 ? name : id;
    }

    /// <summary>Reads a STEP file; FormatException saying what is wrong when it is not one.</summary>
    public static StepFile Read(string path)
    {
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(reader);
    }

    public static StepFile Parse(string text)
    {
        using var reader = new StringReader(text);
        return Parse(reader);
    }

    /// <summary>The FILE_SCHEMA in the head of a STEP file; empty when it names none (export.part's check).</summary>
    public static string SchemaIn(string head)
    {
        var m = FileSchemaPattern.Match(head);
        return m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>The FILE_DESCRIPTION in the head of a STEP file; empty when there is none.</summary>
    public static string DescriptionIn(string head)
    {
        var m = FileDescriptionPattern.Match(head);
        return m.Success ? m.Groups[1].Value : "";
    }

    static StepFile Parse(TextReader reader)
    {
        var step = new StepFile();
        bool first = true, data = false, header = false, sawData = false;
        var lengthUnits = new Dictionary<int, string>();
        var contextUnits = new Dictionary<int, List<int>>();
        var solidContexts = new List<int>();
        var points = new Dictionary<int, double[]>();
        var vertices = new List<int>();
        foreach (string statement in Statements(reader))
        {
            if (first)
            {
                if (statement != "ISO-10303-21")
                    throw new FormatException($"it does not start {Signature} (it starts '{Short(statement)}')");
                first = false;
                continue;
            }
            if (statement == "HEADER")
            {
                header = true;
                continue;
            }
            if (statement == "DATA" || statement.StartsWith("DATA(", StringComparison.Ordinal) || statement.StartsWith("DATA (", StringComparison.Ordinal))
            {
                data = sawData = true;
                header = false;
                continue;
            }
            if (statement == "ENDSEC")
            {
                header = data = false;
                continue;
            }
            if (statement == "END-ISO-10303-21") break;
            if (header)
            {
                if (statement.StartsWith("FILE_SCHEMA", StringComparison.Ordinal) && step.Schema.Length == 0) step.Schema = SchemaIn(statement + ";");
                else if (statement.StartsWith("FILE_DESCRIPTION", StringComparison.Ordinal) && step.Description.Length == 0) step.Description = DescriptionIn(statement + ";");
                continue;
            }
            if (!data) continue;
            var m = Instance.Match(statement);
            if (!m.Success) continue;
            string body = m.Groups[2].Value.Trim();
            var types = TypesOf(body);
            foreach (var type in types) step.Entities[type] = step.Count(type) + 1;
            int id = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (types.Contains("LENGTH_UNIT")) lengthUnits[id] = body;
            if (types.Contains("GLOBAL_UNIT_ASSIGNED_CONTEXT")) contextUnits[id] = AssignedUnits(body);
            if (types.Count == 1 && SolidShapeTypes.Contains(types[0]) && LastReference(body) is int context) solidContexts.Add(context);
            if (types.Count == 1 && types[0] == "CARTESIAN_POINT" && Coordinates(body) is double[] xyz) points[id] = xyz;
            if (types.Count == 1 && types[0] == "VERTEX_POINT" && LastReference(body) is int point) vertices.Add(point);
            if (types.Count == 1 && types[0] == "PRODUCT" && ProductName(body) is string name) step._productNames.Add(name);
        }
        if (first) throw new FormatException($"it is empty, not a STEP file starting {Signature}");
        if (!sawData) throw new FormatException("it has no DATA section");
        step.ReadUnit(lengthUnits, contextUnits, solidContexts);
        step.ReadVertices(points, vertices);
        return step;
    }

    /// <summary>The entity types of an instance's right-hand side: one for a simple instance, each part's for a complex one, (A() B() C()).</summary>
    static List<string> TypesOf(string body)
    {
        var types = new List<string>();
        if (!body.StartsWith("(", StringComparison.Ordinal))
        {
            var k = Keyword.Match(body);
            if (k.Success) types.Add(k.Groups[1].Value.ToUpperInvariant());
            return types;
        }
        int depth = 0;
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (c == '\'')
            {
                i = SkipString(body, i);
                continue;
            }
            if (c == '(')
            {
                depth++;
                continue;
            }
            if (c == ')')
            {
                depth--;
                continue;
            }
            if (depth == 1 && (char.IsLetter(c) || c == '_') && (i == 0 || !(char.IsLetterOrDigit(body[i - 1]) || body[i - 1] == '_' || body[i - 1] == '.')))
            {
                var k = Keyword.Match(body.Substring(i));
                if (k.Success)
                {
                    types.Add(k.Groups[1].Value.ToUpperInvariant());
                    i += k.Groups[1].Length - 1;
                }
            }
        }
        return types;
    }

    /// <summary>The shape representations that hold B-rep solids or surface models; their context's unit is the geometry's.</summary>
    static readonly HashSet<string> SolidShapeTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "ADVANCED_BREP_SHAPE_REPRESENTATION", "MANIFOLD_SURFACE_SHAPE_REPRESENTATION", "FACETED_BREP_SHAPE_REPRESENTATION",
    };

    static readonly Regex Reference = new Regex(@"#(\d+)", RegexOptions.CultureInvariant);

    static readonly Regex AssignedUnitsPattern = new Regex(@"GLOBAL_UNIT_ASSIGNED_CONTEXT\s*\(\s*\(([^)]*)\)", RegexOptions.CultureInvariant);

    static readonly Regex CoordinatesPattern = new Regex(@"\(\s*([-+0-9.Ee]+)\s*,\s*([-+0-9.Ee]+)\s*(?:,\s*([-+0-9.Ee]+)\s*)?\)\s*\)\s*$", RegexOptions.CultureInvariant);

    static int? LastReference(string body)
    {
        var all = Reference.Matches(body);
        return all.Count == 0 ? (int?)null : int.Parse(all[all.Count - 1].Groups[1].Value, CultureInfo.InvariantCulture);
    }

    static List<int> AssignedUnits(string body)
    {
        var m = AssignedUnitsPattern.Match(body);
        return m.Success ? Reference.Matches(m.Groups[1].Value).Cast<Match>().Select(r => int.Parse(r.Groups[1].Value, CultureInfo.InvariantCulture)).ToList() : new List<int>();
    }

    static double[]? Coordinates(string body)
    {
        var m = CoordinatesPattern.Match(body);
        if (!m.Success) return null;
        double D(Group g) => g.Success ? double.Parse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture) : 0;
        return new[] { D(m.Groups[1]), D(m.Groups[2]), D(m.Groups[3]) };
    }

    /// <summary>
    /// The length unit of the solids' and surface models' representation contexts. SOLIDWORKS 2027 SP0 writes two contexts
    /// with a LENGTH_UNIT each, in either order (10.B live run), so the first LENGTH_UNIT in the file is not necessarily the
    /// geometry's. With no such context, the file's first LENGTH_UNIT; when the contexts disagree, "mixed" with no scale.
    /// </summary>
    void ReadUnit(Dictionary<int, string> lengthUnits, Dictionary<int, List<int>> contextUnits, List<int> solidContexts)
    {
        var used = solidContexts.Distinct()
            .SelectMany(c => contextUnits.TryGetValue(c, out var u) ? u : new List<int>())
            .Where(lengthUnits.ContainsKey).Distinct().ToList();
        var bodies = used.Count > 0 ? used.Select(u => lengthUnits[u]).ToList() : lengthUnits.OrderBy(u => u.Key).Select(u => u.Value).Take(1).ToList();
        foreach (var body in bodies)
        {
            string? before = LengthUnit;
            double? scale = MmPerUnit;
            LengthUnit = null;
            Unit(body);
            if (before != null && (before != LengthUnit || scale != MmPerUnit))
            {
                (LengthUnit, MmPerUnit) = ("mixed", null);
                return;
            }
        }
    }

    void ReadVertices(Dictionary<int, double[]> points, List<int> vertices)
    {
        var at = vertices.Where(points.ContainsKey).Select(v => points[v]).ToList();
        if (at.Count == 0) return;
        VertexExtents = new SwAgent.Contracts.Box3
        {
            Min = new SwAgent.Contracts.Point3(at.Min(p => p[0]), at.Min(p => p[1]), at.Min(p => p[2])),
            Max = new SwAgent.Contracts.Point3(at.Max(p => p[0]), at.Max(p => p[1]), at.Max(p => p[2])),
        };
    }

    /// <summary>A length unit: SI_UNIT(prefix, .METRE.) or CONVERSION_BASED_UNIT('INCH', …).</summary>
    void Unit(string body)
    {
        var si = Regex.Match(body, @"SI_UNIT\s*\(\s*(\$|\.[A-Z]+\.)\s*,\s*\.METRE\.\s*\)", RegexOptions.CultureInvariant);
        if (si.Success)
        {
            string prefix = si.Groups[1].Value.Trim('.');
            (LengthUnit, MmPerUnit) = prefix switch
            {
                "$" => ("m", 1000.0),
                "MILLI" => ("mm", 1.0),
                "CENTI" => ("cm", 10.0),
                "DECI" => ("dm", 100.0),
                "MICRO" => ("µm", 0.001),
                "KILO" => ("km", 1e6),
                _ => (prefix.ToLowerInvariant() + "metre", (double?)null),
            };
            return;
        }
        var named = Regex.Match(body, @"CONVERSION_BASED_UNIT\s*\(\s*'([^']*)'", RegexOptions.CultureInvariant);
        if (!named.Success) return;
        LengthUnit = named.Groups[1].Value;
        MmPerUnit = LengthUnit.ToUpperInvariant() switch
        {
            "INCH" => 25.4,
            "FOOT" => 304.8,
            "MILLIMETRE" or "MILLIMETER" => 1.0,
            "CENTIMETRE" or "CENTIMETER" => 10.0,
            "METRE" or "METER" => 1000.0,
            _ => null,
        };
    }

    /// <summary>The file's statements, each without its closing semicolon, comments and line breaks removed, strings kept whole.</summary>
    static IEnumerable<string> Statements(TextReader reader)
    {
        var current = new StringBuilder();
        bool inString = false;
        int c;
        while ((c = reader.Read()) >= 0)
        {
            char ch = (char)c;
            if (inString)
            {
                current.Append(ch);
                if (ch == '\'')
                {
                    if (reader.Peek() == '\'') current.Append((char)reader.Read());
                    else inString = false;
                }
                continue;
            }
            if (ch == '/' && reader.Peek() == '*')
            {
                reader.Read();
                int prev = 0;
                while ((c = reader.Read()) >= 0 && !(prev == '*' && c == '/')) prev = c;
                continue;
            }
            if (ch == '\r' || ch == '\n') continue;
            if (ch == '\'') inString = true;
            if (ch == ';')
            {
                yield return current.ToString().Trim();
                current.Clear();
                continue;
            }
            current.Append(ch);
        }
        string rest = current.ToString().Trim();
        if (rest.Length > 0) yield return rest;
    }

    static int SkipString(string text, int start)
    {
        for (int i = start + 1; i < text.Length; i++)
        {
            if (text[i] != '\'') continue;
            if (i + 1 < text.Length && text[i + 1] == '\'')
            {
                i++;
                continue;
            }
            return i;
        }
        return text.Length - 1;
    }

    static string Short(string value) => value.Length > 40 ? value.Substring(0, 40) + "…" : value;

    /// <summary>The counts file.import compares, as one line for a result or a message.</summary>
    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "{0} solid B-reps, {1} surface models, {2} products, {3} assembly occurrences, length unit {4}",
            Solids, Surfaces, Products, Occurrences, LengthUnit ?? "not given");
}
