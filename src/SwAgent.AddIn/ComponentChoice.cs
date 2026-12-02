using System;
using System.Collections.Generic;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>
/// The components a mirror or a replacement may act on (plan 12.C): top-level, resolved, and not a pattern instance, each
/// once. The rules are those of a pattern's seeds (PatternSeeds), with words for any change.
/// </summary>
public static class ComponentChoice
{
    public static List<(object Component, ComponentInfo Info)> TopLevel(ReferenceService references, ISwDocument doc, ISwAssembly asm, IReadOnlyList<string> components, string verb)
    {
        if (components.Count == 0)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"components is empty; name at least one component to be {verb}", new JsonObject { ["field"] = "/components" });
        var membership = PatternLookup.Membership(asm);
        var chosen = new List<(object Component, ComponentInfo Info)>();
        for (int i = 0; i < components.Count; i++)
        {
            string field = $"/components/{i}";
            var component = ComponentLookup.Find(references, doc, asm, components[i], field);
            var info = asm.Read(component);
            if (info.Parent != null)
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"{info.Name} is inside the subassembly {info.Parent}; open {info.Parent}'s own document and do it there, or name {info.Parent} itself",
                    new JsonObject { ["field"] = field, ["component"] = info.Name, ["subassembly"] = info.Parent });
            }
            if (info.State != ComponentState.Resolved)
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"{info.Name} is {WireNames.ForEnum(info.State)}, so it cannot be {verb}; {ReferenceService.Remedy(new ComponentIdentity(info.Name, info.Path, info.State))}",
                    new JsonObject { ["field"] = field, ["component"] = info.Name, ["state"] = WireNames.ForEnum(info.State) });
            }
            if (membership.InstanceOf.TryGetValue(info.Name, out var pattern))
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"{info.Name} is an instance of the pattern {pattern}; name that pattern's seed instead",
                    new JsonObject { ["field"] = field, ["component"] = info.Name, ["pattern"] = pattern });
            }
            if (!chosen.Exists(c => string.Equals(c.Info.Name, info.Name, StringComparison.OrdinalIgnoreCase))) chosen.Add((component, info));
        }
        return chosen;
    }
}
