using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>Bodies as results report them (design 1135, Bodies; plan 11.A).</summary>
public static class BodyFactsInfo
{
    public static BodyInfo Of(ReferenceService references, ISwDocument doc, BodyFacts b) => new BodyInfo
    {
        Name = b.Name,
        Reference = references.IssueBody(doc, b.Body, b.Name),
        Kind = b.Kind,
        Faces = b.Faces,
        VolumeMm3 = b.Kind == BodyKind.Solid ? b.VolumeMm3 : (double?)null,
        AreaMm2 = b.AreaMm2,
        Centroid = b.Centroid,
        Box = b.Box,
        Hidden = b.Hidden,
        CutListItem = b.CutListItem,
    };
}

public sealed class BodyListOperation : Operation<BodyListRequest, BodyListResult>
{
    readonly AddInServices _services;

    public BodyListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override BodyListResult Run(BodyListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindPart(_services.SolidWorks, request.Document, Name);
        var bodies = doc.ListBodies().Where(b => request.Kind == null || b.Kind == request.Kind).ToList();
        return new BodyListResult { Document = doc.Info(), Bodies = bodies.Select(b => BodyFactsInfo.Of(_services.References, doc, b)).ToList() };
    }

    /// <summary>Every body listed is still in the part, as many as were listed, and each reference resolves to it.</summary>
    protected override void Verify(BodyListRequest request, BodyListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.FindPart(_services.SolidWorks, request.Document, Name);
        int now = doc.ListBodies().Count(b => request.Kind == null || b.Kind == request.Kind);
        if (now != result.Bodies.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"body.list listed {result.Bodies.Count} bodies, and the part has {now}",
                new JsonObject { ["check"] = "count", ["expected"] = result.Bodies.Count, ["measured"] = now });
        }
        foreach (var b in result.Bodies.Where(b => b.Reference != null))
        {
            string resolved = _services.References.ResolveBody(doc, b.Reference!, "reference").Name;
            if (resolved != b.Name)
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the reference listed for {b.Name} resolves to {resolved}", new JsonObject { ["check"] = "reference" });
        }
    }
}

/// <summary>
/// A feature's scope (design 1135, Bodies): the solid bodies a cut cuts or a merging boss merges into, applied by
/// editing the feature's definition just after it is made, and checked by every other solid body keeping its volume.
/// </summary>
public sealed class BodyScope
{
    BodyScope(List<BodyFacts> scoped, List<BodyFacts> outside)
    {
        Scoped = scoped;
        Outside = outside;
    }

    public List<BodyFacts> Scoped { get; }
    public List<BodyFacts> Outside { get; }

    /// <summary>The scope <paramref name="bodies"/> names, or null without one; invalid_argument for a boss that does not merge, an empty list, a surface or a body named twice.</summary>
    public static BodyScope? Resolve(ReferenceService references, ISwDocument doc, IReadOnlyList<string>? bodies, bool cut, bool merge)
    {
        if (bodies == null) return null;
        if (bodies.Count == 0) throw FeatureFacts.Invalid("bodies", "bodies: name at least one body, or leave bodies out for SOLIDWORKS' own choice");
        if (!cut && !merge) throw FeatureFacts.Invalid("bodies", "bodies is the bodies a boss merges into; with merge false the boss is a body of its own and merges into none");
        var scoped = new List<BodyFacts>();
        for (int i = 0; i < bodies.Count; i++)
        {
            var b = references.ResolveBody(doc, bodies[i], $"/bodies/{i}", BodyKind.Solid);
            if (scoped.Any(s => s.Name == b.Name)) throw FeatureFacts.Invalid($"/bodies/{i}", $"/bodies/{i} names {b.Name} again");
            scoped.Add(b);
        }
        var outside = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid && scoped.All(s => s.Name != b.Name)).ToList();
        return new BodyScope(scoped, outside);
    }

    string Names(IEnumerable<BodyFacts> bodies) => string.Join(", ", bodies.Select(b => b.Name));

    /// <summary>Limits <paramref name="feature"/> to the scope; operation_failed when SOLIDWORKS refuses (the caller's transaction deletes the feature).</summary>
    public void Apply(ISwDocument doc, object feature, string what)
    {
        if (!doc.SetFeatureScope(feature, Scoped.Select(b => b.Body).ToList()))
        {
            throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not limit the {what} to {Names(Scoped)}",
                new JsonObject { ["bodies"] = Scoped.Select(b => (object?)b.Name).ToList() });
        }
        doc.Rebuild(false);
    }

    /// <summary>Every solid body outside the scope is still there with its volume (within 1e-9 relative: an untouched body measures the same).</summary>
    public void Check(ISwDocument doc, FeatureResult result, string what)
    {
        var now = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();
        foreach (var b in Outside)
        {
            var same = now.FirstOrDefault(n => n.Name == b.Name);
            if (same == null || !BodyChecks.SameVolume(b.VolumeMm3, same.VolumeMm3, 1e-9))
            {
                string after = same == null ? "gone" : FormattableString.Invariant($"{same.VolumeMm3:0.###} mm³");
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the {what} changed {b.Name}, which is outside its scope ({Names(Scoped)}): {b.VolumeMm3:0.###} mm³ -> {after}"),
                    new JsonObject { ["check"] = "scope", ["body"] = b.Name });
            }
        }
        result.Checks.Add($"the {Outside.Count} bodies outside the scope ({Names(Outside)}) kept their volumes");
    }
}
