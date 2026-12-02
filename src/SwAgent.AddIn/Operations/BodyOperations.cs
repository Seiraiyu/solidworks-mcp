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
