using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>
/// One of SOLIDWORKS' material databases, read without SOLIDWORKS (design 1123, Material; plan 9.B). A database is an
/// XML file (.sldmat; UTF-16 with a BOM on 2027) whose root, mstns:materials, holds classifications, each holding
/// materials; a material's density is physicalproperties/DENS's value in kg/m³ ("0.79E+04" for AISI 1020).
/// </summary>
public static class MaterialDatabase
{
    /// <summary>A database's name as SOLIDWORKS gives it in the API: the file's name without .sldmat. A bare name is returned trimmed.</summary>
    public static string NameOf(string pathOrName)
    {
        string s = (pathOrName ?? "").Trim();
        bool isPath = s.IndexOfAny(new[] { '\\', '/' }) >= 0 || s.EndsWith(".sldmat", StringComparison.OrdinalIgnoreCase);
        return isPath ? Path.GetFileNameWithoutExtension(s) : s;
    }

    /// <summary>
    /// Every material in the database at <paramref name="path"/>, in the file's order. IOException or XmlException when
    /// it cannot be read; InvalidDataException when it is XML but not a material database.
    /// </summary>
    public static IReadOnlyList<MaterialEntry> Read(string path)
    {
        var xml = new XmlDocument { XmlResolver = null };
        using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            xml.Load(reader);
        }
        var root = xml.DocumentElement;
        if (root == null || root.LocalName != "materials")
            throw new InvalidDataException($"its root element is {root?.Name ?? "missing"}, not materials");
        string database = NameOf(path);
        var list = new List<MaterialEntry>();
        foreach (var classification in Children(root, "classification"))
        {
            string group = classification.GetAttribute("name");
            foreach (var material in Children(classification, "material"))
            {
                string name = material.GetAttribute("name");
                if (name.Length == 0) continue;
                list.Add(new MaterialEntry { Database = database, Classification = group, Name = name, DensityKgM3 = Density(material) });
            }
        }
        return list;
    }

    static IEnumerable<XmlElement> Children(XmlElement parent, string localName) =>
        parent.ChildNodes.OfType<XmlElement>().Where(e => e.LocalName == localName);

    static double? Density(XmlElement material)
    {
        var dens = Children(material, "physicalproperties").SelectMany(p => Children(p, "DENS")).FirstOrDefault();
        return dens != null && double.TryParse(dens.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0
            ? v
            : (double?)null;
    }
}

/// <summary>
/// The materials of every database SOLIDWORKS uses, in its order (design 1123, Material). A database that cannot be read
/// is kept in <see cref="Unreadable"/> with the reason, and the others are still read. Two files can share a name
/// (SOLIDWORKS 2027 lists its own Custom Materials.sldmat beside 2026's, 9.B live run): both are read, and each material
/// keeps the file it came from. SOLIDWORKS names a material's database by name only, so a material name both files have
/// is the first's, in SOLIDWORKS' order, and listed once. The same path twice is read once.
/// </summary>
public sealed class MaterialLibrary
{
    readonly List<(string Name, string Path)> _databases = new List<(string, string)>();
    readonly List<MaterialEntry> _materials = new List<MaterialEntry>();
    readonly Dictionary<MaterialEntry, string> _fileOf = new Dictionary<MaterialEntry, string>();
    readonly List<UnreadableDatabase> _unreadable = new List<UnreadableDatabase>();

    public static MaterialLibrary Load(IEnumerable<string> paths)
    {
        var library = new MaterialLibrary();
        foreach (string path in paths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string name = MaterialDatabase.NameOf(path);
            try
            {
                var read = MaterialDatabase.Read(path);
                library._databases.Add((name, path));
                foreach (var m in read)
                {
                    if (library._materials.Any(x => Same(x.Database, m.Database) && Same(x.Name, m.Name))) continue;
                    library._materials.Add(m);
                    library._fileOf[m] = path;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is XmlException || e is InvalidDataException)
            {
                library._unreadable.Add(new UnreadableDatabase { Path = path, Reason = e.Message });
            }
        }
        return library;
    }

    /// <summary>Each database read, by name, in SOLIDWORKS' order; a name two files share once.</summary>
    public IReadOnlyList<string> Names => _databases.Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Each database read, by full path, in SOLIDWORKS' order.</summary>
    public IReadOnlyList<string> Paths => _databases.Select(d => d.Path).ToList();

    public IReadOnlyList<MaterialEntry> Materials => _materials;

    public IReadOnlyList<UnreadableDatabase> Unreadable => _unreadable;

    /// <summary>
    /// The full path of the database named <paramref name="database"/> (a name or a path), or null when none was read.
    /// With <paramref name="material"/>, the file that material was listed from, when two files share the name.
    /// </summary>
    public string? PathOf(string database, string? material = null)
    {
        string name = MaterialDatabase.NameOf(database);
        if (!string.IsNullOrWhiteSpace(material))
        {
            var entry = _materials.FirstOrDefault(m => Same(m.Database, name) && Same(m.Name, material!.Trim()));
            if (entry != null) return _fileOf[entry];
        }
        return _databases.Where(d => Same(d.Name, name)).Select(d => (string?)d.Path).FirstOrDefault();
    }

    /// <summary>invalid_argument on <paramref name="field"/> unless <paramref name="database"/> is absent or names a database read.</summary>
    public void RequireDatabase(string? database, string field)
    {
        if (string.IsNullOrWhiteSpace(database) || PathOf(database!) != null) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{field}: SOLIDWORKS uses no material database named '{database!.Trim()}'; it uses {(_databases.Count == 0 ? "none that could be read" : string.Join(", ", Names))}",
            new JsonObject { ["field"] = field, ["databases"] = Names.Select(n => (object?)n).ToList() });
    }

    /// <summary>The materials that match: database and classification whole, match any part of the name; case does not matter, and a blank filter matches all.</summary>
    public IReadOnlyList<MaterialEntry> Filter(string? database, string? classification, string? match) =>
        _materials.Where(m =>
            (string.IsNullOrWhiteSpace(database) || Same(m.Database, MaterialDatabase.NameOf(database!)))
            && (string.IsNullOrWhiteSpace(classification) || Same(m.Classification, classification!.Trim()))
            && (string.IsNullOrWhiteSpace(match) || m.Name.IndexOf(match!.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

    /// <summary>
    /// The one material named <paramref name="name"/> (case not mattering), in <paramref name="database"/> when given.
    /// invalid_argument: an unknown database (field database, with those read); a name in two databases without one
    /// named (with both); a name in none (with the nearest names). Each on <paramref name="field"/> but the first.
    /// </summary>
    public MaterialEntry Find(string name, string? database, string field)
    {
        RequireDatabase(database, "database");
        string wanted = (name ?? "").Trim();
        var found = Filter(database, null, null).Where(m => Same(m.Name, wanted))
            .GroupBy(m => m.Database, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        if (found.Count == 1) return found[0];
        if (found.Count > 1)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: {wanted} is in {found.Count} databases ({string.Join(", ", found.Select(f => f.Database))}); name one with database",
                new JsonObject { ["field"] = field, ["databases"] = found.Select(f => (object?)f.Database).ToList() });
        }
        var nearest = Nearest(wanted, database);
        string where = string.IsNullOrWhiteSpace(database) ? "no material database SOLIDWORKS uses" : $"the database {MaterialDatabase.NameOf(database!)}";
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{field}: {where} has a material '{wanted}'{(nearest.Count == 0 ? "" : "; the nearest are " + string.Join(", ", nearest))}",
            new JsonObject { ["field"] = field, ["nearest"] = nearest.Select(n => (object?)n).ToList() });
    }

    /// <summary>Up to <paramref name="count"/> names nearest <paramref name="name"/>: those containing it first, then by edit distance, case not mattering.</summary>
    public IReadOnlyList<string> Nearest(string name, string? database = null, int count = 5)
    {
        string wanted = (name ?? "").Trim().ToLowerInvariant();
        return Filter(database, null, null).Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => (Name: n, Contains: wanted.Length > 0 && n.ToLowerInvariant().Contains(wanted), Distance: Distance(wanted, n.ToLowerInvariant())))
            .OrderBy(x => x.Contains ? 0 : 1).ThenBy(x => x.Distance).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Take(count).Select(x => x.Name).ToList();
    }

    /// <summary>The Levenshtein distance between <paramref name="a"/> and <paramref name="b"/>.</summary>
    static int Distance(string a, string b)
    {
        var row = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) row[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Length];
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
