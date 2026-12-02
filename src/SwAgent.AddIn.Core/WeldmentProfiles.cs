using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>A profile type: a library feature of a standard (sizes are its configurations), or a folder of one file per size.</summary>
public sealed class ProfileType
{
    public ProfileType(string standard, string type, string path, string folder, bool perFile)
    {
        Standard = standard;
        Type = type;
        Path = path;
        Folder = folder;
        PerFile = perFile;
    }

    public string Standard { get; }
    public string Type { get; }

    /// <summary>The .sldlfp, or the type's folder when <see cref="PerFile"/>.</summary>
    public string Path { get; }

    /// <summary>The profile folder it was found in (whose data file lists its sizes).</summary>
    public string Folder { get; }

    public bool PerFile { get; }
}

/// <summary>One size of a profile type, as structural members take it: the file and configuration, with its area and box, mm.</summary>
public sealed class ProfileSize
{
    public string Standard { get; set; } = "";
    public string Type { get; set; } = "";
    public string Size { get; set; } = "";

    /// <summary>The library feature file to insert.</summary>
    public string Path { get; set; } = "";

    /// <summary>Its configuration in that file; "" for a type kept as one file per size.</summary>
    public string Configuration { get; set; } = "";

    public double? AreaMm2 { get; set; }
    public double? WidthMm { get; set; }
    public double? HeightMm { get; set; }
}

/// <summary>What the profile folders hold, and which folders were read.</summary>
public sealed class ProfileCatalogue
{
    public List<string> Folders { get; } = new List<string>();
    public List<string> Missing { get; } = new List<string>();
    public string? Fallback { get; set; }
    public List<ProfileType> Types { get; } = new List<ProfileType>();

    public List<string> Standards => Types.Select(t => t.Standard).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>
/// SOLIDWORKS' weldment profile library, read without SOLIDWORKS (design 1135, Weldments; plan 11.F). A profile folder
/// holds a folder per standard; each type is a library feature (&lt;standard&gt;\&lt;type&gt;.sldlfp, its sizes its
/// configurations, as 2027 ships them) or a folder of one file per size (older libraries). SOLIDWORKS 2027's folder also
/// holds weldment_profiles_data\weldment_profiles_data.json, every size's sketch_area (m²) and bbox_width and
/// bbox_height (m), which makes a member's volume known before it is built. The preference is only read: when none of
/// its folders exists, the running version's own folder is read instead (decided in review, Q1551).
/// </summary>
public static class WeldmentProfiles
{
    public const string DataFile = @"weldment_profiles_data\weldment_profiles_data.json";

    const string DataFolder = "weldment_profiles_data";

    /// <summary>The running version's own profile folder: SOLIDWORKS &lt;1992 + major revision&gt;; null for a revision it cannot read.</summary>
    public static string? VersionFolder(string revision, string programData)
    {
        string major = (revision ?? "").Split('.')[0];
        if (!int.TryParse(major, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) || m < 1) return null;
        return Path.Combine(programData, "SOLIDWORKS", $"SOLIDWORKS {1992 + m}", "weldment profiles");
    }

    /// <summary>The types the preference's folders hold, in order (the first folder holding a standard and type wins); the version's folder when none of them exists.</summary>
    public static ProfileCatalogue Read(IReadOnlyList<string> preference, string? versionFolder)
    {
        var c = new ProfileCatalogue();
        foreach (string folder in preference)
        {
            if (Directory.Exists(folder)) c.Folders.Add(folder);
            else c.Missing.Add(folder);
        }
        if (c.Folders.Count == 0 && versionFolder != null && Directory.Exists(versionFolder))
        {
            c.Folders.Add(versionFolder);
            c.Fallback = versionFolder;
        }
        foreach (string folder in c.Folders)
        {
            foreach (string standardDir in Directory.GetDirectories(folder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                string standard = Path.GetFileName(standardDir);
                if (string.Equals(standard, DataFolder, StringComparison.OrdinalIgnoreCase)) continue;
                var found = Directory.GetFiles(standardDir, "*.sldlfp").Select(f => new ProfileType(standard, Path.GetFileNameWithoutExtension(f), f, folder, false))
                    .Concat(Directory.GetDirectories(standardDir).Where(d => Directory.GetFiles(d, "*.sldlfp").Length > 0)
                        .Select(d => new ProfileType(standard, Path.GetFileName(d), d, folder, true)));
                foreach (var t in found.OrderBy(t => t.Type, StringComparer.OrdinalIgnoreCase))
                {
                    bool had = c.Types.Any(x => Same(x.Standard, t.Standard) && Same(x.Type, t.Type));
                    if (!had) c.Types.Add(t);
                }
            }
        }
        c.Types.Sort((a, b) =>
        {
            int s = string.Compare(a.Standard, b.Standard, StringComparison.OrdinalIgnoreCase);
            return s != 0 ? s : string.Compare(a.Type, b.Type, StringComparison.OrdinalIgnoreCase);
        });
        return c;
    }

    /// <summary>
    /// A type's sizes: the data file's entries for it (area and box in mm), else its library's configurations
    /// (<paramref name="configurations"/>: ISldWorks.GetConfigurationNames), else, for a folder type, its files.
    /// </summary>
    public static IReadOnlyList<ProfileSize> Sizes(ProfileCatalogue c, ProfileType t, Func<string, IReadOnlyList<string>> configurations)
    {
        if (t.PerFile)
        {
            return Directory.GetFiles(t.Path, "*.sldlfp").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(f => With(t, Path.GetFileNameWithoutExtension(f), f, "", Data(t))).ToList();
        }
        var data = Data(t);
        if (data.Count > 0) return data.Select(d => With(t, d.Size, t.Path, d.Size, data)).ToList();
        return configurations(t.Path).Select(n => With(t, n, t.Path, n, data)).ToList();
    }

    /// <summary>The size of that standard and type, each matched in any case; invalid_argument naming the field and the nearest names otherwise.</summary>
    public static ProfileSize Find(ProfileCatalogue c, string standard, string type, string size, Func<string, IReadOnlyList<string>> configurations)
    {
        var t = FindType(c, standard, type);
        var sizes = Sizes(c, t, configurations);
        var found = sizes.FirstOrDefault(x => Same(x.Size, size));
        if (found == null) throw Missing("size", size, sizes.Select(x => x.Size).ToList(), c, $"of {t.Standard} {t.Type}");
        return found;
    }

    /// <summary>The standard as its folder is named, matched in any case; invalid_argument (field standard) with the nearest names otherwise.</summary>
    public static string FindStandard(ProfileCatalogue c, string standard)
    {
        var standards = c.Standards;
        return standards.FirstOrDefault(x => Same(x, standard)) ?? throw Missing("standard", standard, standards, c);
    }

    /// <summary>The type of that standard, matched in any case; invalid_argument (field standard or type) with the nearest names otherwise.</summary>
    public static ProfileType FindType(ProfileCatalogue c, string standard, string type)
    {
        string s = FindStandard(c, standard);
        var types = c.Types.Where(t => Same(t.Standard, s)).ToList();
        return types.FirstOrDefault(x => Same(x.Type, type)) ?? throw Missing("type", type, types.Select(x => x.Type).ToList(), c, $"of {s}");
    }

    /// <summary>Up to <paramref name="count"/> names nearest <paramref name="wanted"/>: those containing it first, then by edit distance, case not mattering.</summary>
    public static IReadOnlyList<string> Nearest(IEnumerable<string> names, string wanted, int count = 5)
    {
        string w = (wanted ?? "").Trim().ToLowerInvariant();
        return names.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => (Name: n, Contains: w.Length > 0 && n.ToLowerInvariant().Contains(w), Distance: Distance(w, n.ToLowerInvariant())))
            .OrderBy(x => x.Contains ? 0 : 1).ThenBy(x => x.Distance).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Take(count).Select(x => x.Name).ToList();
    }

    static SwAgentException Missing(string field, string asked, IReadOnlyList<string> names, ProfileCatalogue c, string of = "")
    {
        var nearest = Nearest(names, asked);
        string where = c.Folders.Count == 0 ? "no weldment profile folder exists" : $"the profile folders ({string.Join("; ", c.Folders)}) hold no {field} '{asked}'{(of.Length > 0 ? " " + of : "")}";
        string hint = nearest.Count == 0 ? "" : $"; the nearest: {string.Join(", ", nearest)}";
        return new SwAgentException(ErrorCode.InvalidArgument, $"{field}: {where}{hint} (weldment.profiles lists them)",
            new JsonObject { ["field"] = field, ["nearest"] = nearest.Select(n => (object?)n).ToList() });
    }

    static ProfileSize With(ProfileType t, string size, string path, string configuration, IReadOnlyList<DataEntry> data)
    {
        var d = data.FirstOrDefault(x => Same(x.Size, size));
        return new ProfileSize
        {
            Standard = t.Standard, Type = t.Type, Size = size, Path = path, Configuration = configuration,
            AreaMm2 = d?.AreaM2 * 1e6, WidthMm = d?.WidthM * 1000, HeightMm = d?.HeightM * 1000,
        };
    }

    sealed class DataEntry
    {
        public string Size { get; set; } = "";
        public double? AreaM2 { get; set; }
        public double? WidthM { get; set; }
        public double? HeightM { get; set; }
    }

    /// <summary>The data file's entries for the type, from the folder it was found in; none when the file is missing, unreadable or does not list it.</summary>
    static IReadOnlyList<DataEntry> Data(ProfileType t)
    {
        string file = Path.Combine(t.Folder, DataFile);
        if (!File.Exists(file)) return Array.Empty<DataEntry>();
        object? root;
        try
        {
            root = Json.Parse(File.ReadAllText(file));
        }
        catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException || e is ArgumentException)
        {
            return Array.Empty<DataEntry>();
        }
        var all = Member(root as JsonObject, "weldment_profile_data") as JsonObject;
        var list = Member(Member(all, t.Standard) as JsonObject, t.Type) as List<object?>;
        if (list == null) return Array.Empty<DataEntry>();
        return list.OfType<JsonObject>().Select(e => new DataEntry
        {
            Size = Member(e, "size") as string ?? "",
            AreaM2 = Number(Member(e, "sketch_area")),
            WidthM = Number(Member(e, "bbox_width")),
            HeightM = Number(Member(e, "bbox_height")),
        }).Where(e => e.Size.Length > 0).ToList();
    }

    /// <summary>The member of that name in any case (the data file writes standards in lower case, the folders do not).</summary>
    static object? Member(JsonObject? o, string name) => o == null ? null : o.Keys.Where(k => Same(k, name)).Select(k => o[k]).FirstOrDefault();

    static double? Number(object? v) => v is long l ? l : v is double d ? d : (double?)null;

    static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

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
}
