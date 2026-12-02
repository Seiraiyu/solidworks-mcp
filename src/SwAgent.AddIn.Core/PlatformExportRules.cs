using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>Design 1124's rules for platform exports: PLM ids, bookmark ids, the target folder, subfolders and references.</summary>
public static class PlatformExportRules
{
    static readonly Regex PlmIdPattern = new Regex("^[0-9A-Fa-f]{32}$");
    static readonly Regex BookmarkPattern = new Regex(@"^[0-9A-Za-z._:\-]{1,128}$");

    /// <summary><paramref name="value"/> when it is a PLM id (32 hexadecimal characters); invalid_argument naming <paramref name="field"/> otherwise.</summary>
    public static string PlmId(string? value, string field)
    {
        if (value != null && PlmIdPattern.IsMatch(value)) return value;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{field} must be a PLM id: 32 hexadecimal characters, as DocumentInfo.platform.plm_id gives it; '{value}' is not",
            new JsonObject { ["field"] = field });
    }

    public static string BookmarkId(string? value)
    {
        if (value != null && BookmarkPattern.IsMatch(value) && !value.Contains("..")) return value;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"bookmark_id must be a bookmark's id as platform.bookmarks gives it (letters, digits and . _ : -, at most 128); '{value}' is not",
            new JsonObject { ["field"] = "bookmark_id" });
    }

    /// <summary>The full path of <paramref name="target"/>, which must not exist or be an empty folder: an export never merges or overwrites.</summary>
    public static string Target(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathRooted(target))
            throw Invalid($"target must be a full path to a folder, not '{target}'");
        string full = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar);
        if (File.Exists(full)) throw Invalid($"target {full} is a file; give a folder that does not exist or is empty");
        if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
            throw Invalid($"target {full} is not empty; an export never merges into or overwrites a folder, so give a new or empty one");
        return full;
    }

    /// <summary>A subfolder name for <paramref name="title"/>: the title without its extension, unsafe characters as _, -2, -3 … (in the spelling first used) when already used.</summary>
    public static string Subfolder(string title, ISet<string> used)
    {
        // Unsafe characters first: .NET Framework reads "a:b" as a drive and would keep only "b".
        string name = title ?? "";
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = Path.GetFileNameWithoutExtension(name);
        name = name.Trim().TrimEnd('.');
        if (name.Length == 0) name = "item";
        // Folders differ only in case on Windows: a clash takes the spelling of the folder already used.
        name = used.FirstOrDefault(u => string.Equals(u, name, StringComparison.OrdinalIgnoreCase)) ?? name;
        string chosen = name;
        for (int n = 2; used.Contains(chosen); n++) chosen = $"{name}-{n}";
        used.Add(chosen);
        return chosen;
    }

    /// <summary>The references in <paramref name="references"/> that are not inside <paramref name="root"/>.</summary>
    public static IReadOnlyList<string> Outside(string root, IEnumerable<string> references)
    {
        string inside = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return references.Where(r => !Path.GetFullPath(r).StartsWith(inside, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    static SwAgentException Invalid(string message) =>
        new SwAgentException(ErrorCode.InvalidArgument, message, new JsonObject { ["field"] = "target" });
}
