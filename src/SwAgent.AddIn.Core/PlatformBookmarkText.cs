using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The PLM add-in's bookmark text as bookmarks. Its shape is unmeasured (8.A could not bind), so only a JSON array of
/// objects that each carry an id is read; anything else is null and passed on as it is.
/// </summary>
public static class PlatformBookmarkText
{
    static readonly string[] IdKeys = { "id", "physicalid", "phid", "bookmarkId" };
    static readonly string[] TitleKeys = { "title", "name", "label" };
    static readonly string[] ParentKeys = { "parent", "parentTitle", "path" };

    public static List<PlatformBookmark>? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<PlatformBookmark>();
        object? parsed;
        try
        {
            parsed = Json.Parse(text!);
        }
        catch (JsonParseException)
        {
            return null;
        }
        var items = parsed as List<object?> ?? (parsed is JsonObject one ? new List<object?> { one } : null);
        if (items == null) return null;
        var list = new List<PlatformBookmark>();
        foreach (var o in items)
        {
            if (!(o is JsonObject j) || First(j, IdKeys) is not string id) return null;
            list.Add(new PlatformBookmark { Id = id, Title = First(j, TitleKeys), Parent = First(j, ParentKeys) });
        }
        return list;
    }

    static string? First(JsonObject j, string[] keys) =>
        j.Keys.Where(k => keys.Any(x => string.Equals(x, k, StringComparison.OrdinalIgnoreCase)))
            .Select(k => j[k] as string)
            .FirstOrDefault(s => !string.IsNullOrEmpty(s));
}
