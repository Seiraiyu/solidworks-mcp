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
