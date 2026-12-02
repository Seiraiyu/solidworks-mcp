using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>Design 1142, Pack and Go: what document.pack_and_go refuses before SOLIDWORKS is asked to write.</summary>
public static class PackAndGoRules
{
    /// <summary>The folder's full path; refused unless it is a full path that is not a file.</summary>
    public static string Folder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder)) throw Invalid("folder", $"folder must be a full path, not '{folder}'");
        string full = Path.GetFullPath(folder);
        if (File.Exists(full)) throw Invalid("folder", $"{full} is a file; give a folder");
        return full;
    }

    /// <summary>
    /// Whether to flatten: true when absent. False is refused: SOLIDWORKS 2027 SP0 puts each copy under the folder at its
    /// full source path without the drive, with FolderStructureOption MinimalFolders too (12.D passes 20261202-141949-250
    /// and 20261202-142415-109), and naming each copy needs an object array, which strings and flags never set.
    /// </summary>
    public static bool Flatten(bool? flatten)
    {
        if (flatten == false)
            throw Invalid("flatten", "flatten: false is not offered: SOLIDWORKS 2027 SP0 keeps each copy's full source path (without the drive) below the folder rather than the folders below the document's; leave flatten out or true");
        return true;
    }

    /// <summary>A prefix or suffix: empty when absent; refused when it holds a character a file name cannot.</summary>
    public static string Affix(string? value, string field)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value!.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw Invalid(field, $"{field} '{value}' holds a character a file name cannot");
        return value;
    }

    /// <summary>platform_document for a document on the 3DEXPERIENCE platform, or one it uses: platform.export copies those.</summary>
    public static void RefusePlatform(DocumentInfo top, IEnumerable<DocumentInfo> used)
    {
        var platform = new[] { top }.Concat(used).FirstOrDefault(d => d.Platform != null);
        if (platform == null) return;
        throw new SwAgentException(ErrorCode.PlatformDocument,
            $"{platform.Title} lives on the 3DEXPERIENCE platform (PLM id {platform.Platform!.PlmId}); document.pack_and_go copies local files only. Use platform.export to copy it",
            new JsonObject { ["document"] = platform.Path ?? platform.Title, ["plm_id"] = platform.Platform.PlmId, ["use"] = "platform.export" });
    }

    /// <summary>
    /// A document never saved, or with unsaved changes, among the document and those it uses. A part file.import made
    /// counts as never saved whatever path SOLIDWORKS gives it (10.B live run), so <paramref name="imported"/> is asked by
    /// title, and the path is not trusted.
    /// </summary>
    public static void RefuseUnsaved(DocumentInfo top, IEnumerable<DocumentInfo> used, Func<string, bool> imported)
    {
        var all = new[] { top }.Concat(used).ToList();
        var never = all.Where(d => d.Path == null || imported(d.Title)).Select(d => d.Title).Distinct().ToList();
        if (never.Count > 0)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{string.Join(", ", never)} {(never.Count == 1 ? "has" : "have")} never been saved, so there is no file to copy; save {(never.Count == 1 ? "it" : "each")} with document.save_as first",
                new JsonObject { ["field"] = "document", ["never_saved"] = never.Select(n => (object?)n).ToList() });
        }
        var dirty = all.Where(d => d.Dirty).Select(d => d.Title).Distinct().ToList();
        if (dirty.Count > 0)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{string.Join(", ", dirty)} {(dirty.Count == 1 ? "has" : "have")} unsaved changes, and Pack and Go copies what SOLIDWORKS holds in memory, not the file; save {top.Title} with document.save first (it saves what it uses too)",
                new JsonObject { ["field"] = "document", ["unsaved"] = dirty.Select(n => (object?)n).ToList() });
        }
    }

    /// <summary>The document's own folder with no prefix or suffix: the copies would overwrite the originals.</summary>
    public static void RefuseSourceFolder(string folder, string topPath, string prefix, string suffix)
    {
        if (prefix.Length > 0 || suffix.Length > 0) return;
        string own = Path.GetDirectoryName(Path.GetFullPath(topPath))!;
        if (string.Equals(own.TrimEnd(Path.DirectorySeparatorChar), folder.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw Invalid("folder", $"{folder} is {Path.GetFileName(topPath)}'s own folder, so the copies would overwrite the originals; choose another folder, or give a prefix or suffix");
    }

    /// <summary>Any target that exists: Pack and Go never writes over a file.</summary>
    public static void RefuseExisting(IEnumerable<string> targets, Func<string, bool> exists)
    {
        var there = targets.Where(t => t.Length > 0 && exists(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (there.Count == 0) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{there.Count} target file(s) exist and would be written over: {string.Join(", ", there)}; choose an empty folder, or a prefix or suffix",
            new JsonObject { ["field"] = "folder", ["existing"] = there.Select(t => (object?)t).ToList() });
    }

    static SwAgentException Invalid(string field, string message) =>
        new SwAgentException(ErrorCode.InvalidArgument, message, new JsonObject { ["field"] = field });
}
