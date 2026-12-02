using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the weldment operations (design 1135, Weldments; plan 11.F) share: SOLIDWORKS' type names, the tolerances and the checks.</summary>
public static partial class WeldmentFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2) [MEASURED: Task 13 reads them on 2027; Task 14 writes what it read].
    public const string MemberType = "WeldMemberFeat";
    public const string TrimType = "WeldCornerFeat";
    public const string EndCapType = "EndCapFeat";
    public const string GussetType = "GussetFeat";

    /// <summary>A cut-list item's folder (11.A's body.list reads them by this name).</summary>
    public const string CutListType = "CutListFolder";

    /// <summary>How close an end must lie to its boundary, or a corner to a member's box, mm.</summary>
    public const double PositionMm = 1e-6;

    /// <summary>A cap's or gusset's volume to its prediction, relative (design 1135).</summary>
    public const double VolumeTolerance = 1e-6;

    /// <summary>The profile library: the preference's folders, else the running version's own (never written; Q1551).</summary>
    public static ProfileCatalogue Catalogue(AddInServices services) =>
        WeldmentProfiles.Read(services.SolidWorks.WeldmentProfileFolders(), WeldmentProfiles.VersionFolder(services.SolidWorks.RevisionNumber, services.ProgramData));
}

/// <summary>weldment.profiles (design 1135, Weldments): the profile library SOLIDWORKS offers, read from its folders without SOLIDWORKS' help but for the preference and a library's configurations.</summary>
public sealed class WeldmentProfilesOperation : Operation<WeldmentProfilesRequest, WeldmentProfilesResult>
{
    readonly AddInServices _services;

    public WeldmentProfilesOperation(AddInServices services)
    {
        _services = services;
    }

    protected override WeldmentProfilesResult Run(WeldmentProfilesRequest request, IOperationContext context)
    {
        if (request.Type != null && request.Standard == null)
            throw FeatureFacts.Invalid("type", "type: name its standard too; without standard, weldment.profiles lists every standard's types");
        var c = WeldmentFacts.Catalogue(_services);
        var result = new WeldmentProfilesResult { Folders = c.Folders.ToList(), Missing = c.Missing.ToList(), Fallback = c.Fallback, Standards = c.Standards };
        if (c.Fallback != null) context.Log.Info($"weldment.profiles: none of the preference's folders exists ({string.Join("; ", c.Missing)}); read {c.Fallback}");
        if (request.Standard == null)
        {
            result.Types = c.Types.Select(t => new WeldmentProfileType { Standard = t.Standard, Type = t.Type, Path = t.Path }).ToList();
            return result;
        }
        var types = request.Type != null
            ? new List<ProfileType> { WeldmentProfiles.FindType(c, request.Standard, request.Type) }
            : c.Types.Where(t => string.Equals(t.Standard, WeldmentProfiles.FindStandard(c, request.Standard), StringComparison.OrdinalIgnoreCase)).ToList();
        result.Types = types.Select(t => new WeldmentProfileType
        {
            Standard = t.Standard, Type = t.Type, Path = t.Path,
            Sizes = WeldmentProfiles.Sizes(c, t, _services.SolidWorks.LibraryConfigurations)
                .Select(s => new WeldmentProfileSize { Size = s.Size, AreaMm2 = s.AreaMm2, WidthMm = s.WidthMm, HeightMm = s.HeightMm }).ToList(),
        }).ToList();
        return result;
    }

    /// <summary>The library is files on disk, and SOLIDWORKS changed nothing: there is nothing to read again.</summary>
    protected override void Verify(WeldmentProfilesRequest request, WeldmentProfilesResult result, IOperationContext context)
    {
    }
}
