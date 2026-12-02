using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>A component before or after a replacement: its name, origin and the mates that use it.</summary>
public sealed class ReplacedSide
{
    public ReplacedSide(string name, Point3 origin, IEnumerable<string> mates)
    {
        Name = name;
        Origin = origin;
        Mates = new HashSet<string>(mates, StringComparer.OrdinalIgnoreCase);
    }

    public string Name { get; }

    public Point3 Origin { get; }

    public HashSet<string> Mates { get; }
}

/// <summary>
/// Which old component became which new one (plan 12.C, Deviation 5). SOLIDWORKS renames a replaced component after its
/// new file, so names cannot pair them. A component keeps its mates (they are re-attached), so the same set of mates pairs
/// first; components without mates pair by the nearest origin, since they keep their placement.
/// </summary>
public static class ReplacePairs
{
    public static List<(ReplacedSide Old, ReplacedSide New)> Pair(IReadOnlyList<ReplacedSide> old, IReadOnlyList<ReplacedSide> now)
    {
        if (old.Count != now.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"{old.Count} components were to be replaced, and {now.Count} now use the new file ({string.Join(", ", now.Select(n => n.Name))})",
                new JsonObject { ["check"] = "count", ["expected"] = old.Count, ["measured"] = now.Count });
        }
        var left = now.ToList();
        var paired = new Dictionary<ReplacedSide, ReplacedSide>();
        foreach (var o in old.Where(o => o.Mates.Count > 0))
        {
            var match = left.FirstOrDefault(n => n.Mates.SetEquals(o.Mates));
            if (match == null) continue;
            paired[o] = match;
            left.Remove(match);
        }
        foreach (var o in old.Where(o => !paired.ContainsKey(o)))
        {
            var match = left.OrderBy(n => PatternGeometry.Distance(n.Origin, o.Origin)).First();
            paired[o] = match;
            left.Remove(match);
        }
        return old.Select(o => (o, paired[o])).ToList();
    }
}
