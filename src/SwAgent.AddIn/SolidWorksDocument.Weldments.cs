using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Weldments (design 1135; plan 11.F). UI thread only. Each call makes its feature through MakeSurface (11.D's: features
/// noted, selection cleared, the call, the feature it returned or the newest one, selection cleared), and millimetres
/// become metres here. [MEASURED] Task 13 measures each call shape on SOLIDWORKS 2027 SP0, and Task 14 writes what it
/// found here and in the run ids.
/// </summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>[MEASURED] Whether the Weldment feature must be inserted before the first member: InsertStructuralWeldment5 may add it itself.</summary>
    const bool WeldmentFirst = true;

    /// <summary>[MEASURED] The trim's options: the trimmed members may be extended to the boundary (swWeldmentTrimExtendOption_AllowTrimmedExtensionTrim).</summary>
    const int TrimOptions = (int)swWeldmentTrimExtendOptionType_e.swWeldmentTrimExtendOption_AllowTrimmedExtensionTrim;

    /// <summary>[MEASURED] The mark InsertGussetFeature3 reads its two faces with.</summary>
    const int GussetFaceMark = 0;

    /// <summary>[MEASURED] InsertGussetFeature3's BIsProfile for a triangle (IGussetFeatureData.ProfileType reads back which it made).</summary>
    const bool TriangleIsProfile = true;

    /// <summary>[MEASURED] Whether the cut list needs a rebuild after IBodyFolder.UpdateCutList before its items' properties read right.</summary>
    static readonly bool RebuildAfterCutListUpdate = false;

    public bool IsWeldment() => Doc is IPartDoc part && part.IsWeldment();

    /// <summary>
    /// InsertStructuralWeldment5 with one IStructuralMemberGroup per group (segments, rotation, corner treatment, gap,
    /// mirror and alignment set on the group), simple cuts where segments meet, no protrusion, the size as the library
    /// feature's configuration. [MEASURED] whether it makes the part a weldment itself, whether it takes a profile path
    /// outside the preference's folders, and whether the groups pass as an array of StructuralMemberGroup.
    /// </summary>
    public object? StructuralMember(StructuralMemberSpec s) => MakeSurface(() => { }, () =>
    {
        var fm = Doc.FeatureManager;
        if (WeldmentFirst && !IsWeldment()) fm.InsertWeldmentFeature();
        object[] groups = s.Groups.Select(g => (object)Group(fm, g, s)).ToArray();
        return fm.InsertStructuralWeldment5(s.ProfilePath, (int)swConnectedSegmentsOption_e.swConnectedSegments_SimpleCut, false, groups, s.Configuration);
    });

    static SolidWorks.Interop.sldworks.StructuralMemberGroup Group(IFeatureManager fm, List<object> segments, StructuralMemberSpec s)
    {
        var group = fm.CreateStructuralMemberGroup();
        group.Segments = segments.ToArray();
        group.Angle = s.RotationDeg * Math.PI / 180;
        group.ApplyCornerTreatment = s.Corner != null;
        if (s.Corner != null) group.CornerTreatmentType = EndCondition(s.Corner.Value);
        group.GapWithinGroup = s.GapMm / Mm;
        group.GapForOtherGroups = s.GapMm / Mm;
        group.MirrorProfile = s.Mirror != null;
        if (s.Mirror != null) group.MirrorProfileAxis = s.Mirror == ProfileAxis.Vertical ? 1 : 0;
        if (s.AlignTo != null)
        {
            group.AlignmentVector = s.AlignTo;
            group.AlignAxis = s.AlignAxis == ProfileAxis.Vertical ? 1 : 0;
        }
        return group;
    }

    static int EndCondition(CornerTreatment c) => c switch
    {
        CornerTreatment.EndMiter => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionMiter,
        CornerTreatment.EndButt1 => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionButt1,
        _ => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionButt2,
    };

    static int EndCondition(MemberTrim t) => t switch
    {
        MemberTrim.EndMiter => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionMiter,
        MemberTrim.EndButt1 => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionButt1,
        MemberTrim.EndButt2 => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionButt2,
        _ => (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionTrim,
    };

    /// <summary>The wire name of SOLIDWORKS' end condition, as the definition reads it back.</summary>
    static string EndConditionName(int code) => code switch
    {
        (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionMiter => "end_miter",
        (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionButt1 => "end_butt1",
        (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionButt2 => "end_butt2",
        (int)swSolidworksWeldmentEndCondOptions_e.swEndConditionTrim => "end_trim",
        _ => "none",
    };

    /// <summary>
    /// InsertWeldmentTrimFeature2 with the members (their folders' bodies) and the boundary passed as arrays, the weld
    /// gap option with a gap. [MEASURED] whether a plane passes in BodiesOrFaces, or must be selected.
    /// </summary>
    public object? WeldmentTrim(IReadOnlyList<object> members, IReadOnlyList<object> boundary, WeldmentTrimSpec s) => MakeSurface(() => { }, () =>
    {
        int options = TrimOptions | (s.GapMm > 0 ? (int)swWeldmentTrimExtendOptionType_e.swWeldmentTrimExtendOption_WeldGap : 0);
        object[] trimmed = members.Select(m => (object)FolderBody(m)).ToArray();
        object[] bounds = boundary.Select(b => b is IBody2 ? FolderBody(b) : b).ToArray();
        return Doc.FeatureManager.InsertWeldmentTrimFeature2(EndCondition(s.Type), options, s.GapMm / Mm, trimmed, bounds);
    });

    /// <summary>
    /// InsertEndCapFeature2 with the faces passed: the thickness, the inset given (BIsGivenOffset, so no wall-thickness
    /// ratio), corners chamfered when asked. [MEASURED] whether OffsetValue is the inset from the outer edges.
    /// </summary>
    public object? EndCap(IReadOnlyList<object> faces, EndCapSpec s) => MakeSurface(() => { }, () =>
        Doc.FeatureManager.InsertEndCapFeature2(s.ThicknessMm / Mm, true, s.ChamferMm != null, s.InsetMm / Mm, 0.5, (s.ChamferMm ?? 0) / Mm, faces.ToArray()));

    /// <summary>
    /// InsertGussetFeature3 with the two faces selected (<see cref="GussetFaceMark"/>): the thickness to both sides of
    /// the profile, at its location, d1 and d2 as the legs and d3 the polygon's, lengths not angles (BUseLenDim), a chamfer
    /// of equal legs when asked. [MEASURED] which leg is d1, and whether ProfileD3 is the polygon's cut height.
    /// </summary>
    public object? Gusset(object face1, object face2, GussetSpec s) => MakeSurface(() =>
    {
        Pick(face1, append: false, mark: GussetFaceMark);
        Pick(face2, append: true, mark: GussetFaceMark);
    }, () =>
    {
        bool triangle = s.Shape == GussetShape.Triangular;
        short location = (short)(s.Location == GussetLocation.Start ? swGussetProfileLocationType_e.swGussetProfileLocationStart
            : s.Location == GussetLocation.End ? swGussetProfileLocationType_e.swGussetProfileLocationEnd
            : swGussetProfileLocationType_e.swGussetProfileLocationCenter);
        double c = (s.ChamferMm ?? 0) / Mm;
        return Doc.FeatureManager.InsertGussetFeature3(s.ThicknessMm / Mm, (short)swGussetThicknessType_e.swGussetThicknessBothSides, location,
            triangle ? TriangleIsProfile : !TriangleIsProfile, s.D1Mm / Mm, s.D2Mm / Mm, s.D3Mm / Mm, Math.PI / 4, 0,
            false, 0, 0, false, false, true, c, c, Math.PI / 4, true, s.ChamferMm != null);
    });

    /// <summary>The definition read back in mm and degrees (IFeature.GetDefinition, cast by kind); null for another feature.</summary>
    public WeldmentDefinition? ReadWeldment(object feature)
    {
        var d = new WeldmentDefinition();
        switch (((IFeature)feature).GetDefinition())
        {
            case IStructuralMemberFeatureData m:
                d.Texts["profile"] = m.WeldmentProfilePath ?? "";
                d.Texts["configuration"] = m.ConfigurationName ?? "";
                var g = (m.Groups as object[] ?? new object[0]).OfType<IStructuralMemberGroup>().FirstOrDefault();
                bool treated = g?.ApplyCornerTreatment ?? m.ApplyCornerTreatment;
                d.Texts["corner"] = treated ? EndConditionName(g?.CornerTreatmentType ?? m.CornerTreatmentType) : "none";
                d.Numbers["rotation_deg"] = (g?.Angle ?? m.RotationAngle) * 180 / Math.PI;
                if (treated && g != null) d.Numbers["gap_mm"] = g.GapWithinGroup * Mm;
                return d;
            case IWeldmentTrimExtendFeatureData t:
                d.Texts["corner"] = EndConditionName(t.CornerType);
                return d;
            case IEndCapFeatureData e:
                d.Numbers["thickness_mm"] = e.Thickness * Mm;
                d.Numbers["inset_mm"] = e.OffsetDistance * Mm;
                if (e.UseChamferCorners) d.Numbers["chamfer_mm"] = e.ChamferDistance * Mm;
                return d;
            case IGussetFeatureData gs:
                bool polygon = gs.ProfileType == (int)swGussetProfileType_e.swGussetProfilePolygon;
                d.Texts["shape"] = polygon ? "polygonal" : "triangular";
                d.Numbers["thickness_mm"] = gs.Thickness * Mm;
                d.Numbers["d1_mm"] = gs.ProfileDistance1 * Mm;
                d.Numbers["d2_mm"] = gs.ProfileDistance2 * Mm;
                if (polygon) d.Numbers["d3_mm"] = gs.ProfileDistance3 * Mm;
                return d;
            default:
                return null;
        }
    }

    /// <summary>The CutListFolder sub-features of the Solid Bodies folder, in its order.</summary>
    IEnumerable<IFeature> CutListFolders() => TopFeatures().Where(f => f.GetTypeName2() == "SolidBodyFolder").SelectMany(top =>
    {
        var subs = new List<IFeature>();
        for (var sub = top.GetFirstSubFeature() as IFeature; sub != null; sub = sub.GetNextSubFeature() as IFeature)
        {
            if (sub.GetTypeName2() == "CutListFolder") subs.Add(sub);
        }
        return subs;
    });

    public IReadOnlyList<CutListFacts> CutList(bool update)
    {
        if (update)
        {
            foreach (var top in TopFeatures().Where(f => f.GetTypeName2() == "SolidBodyFolder")) (top.GetSpecificFeature2() as IBodyFolder)?.UpdateCutList();
            if (RebuildAfterCutListUpdate) Doc.ForceRebuild3(false);
        }
        return CutListFolders().Select(f => new CutListFacts(f, f.Name,
            ((f.GetSpecificFeature2() as IBodyFolder)?.GetBodies() as object[] ?? new object[0]).OfType<IBody2>().Select(b => b.Name ?? "").ToList())).ToList();
    }

    ICustomPropertyManager? CutListManager(string item) => CutListFolders().FirstOrDefault(f => f.Name == item)?.CustomPropertyManager;

    public IReadOnlyList<CustomPropertyFacts> CutListItemProperties(string item) => ReadProperties(CutListManager(item));

    public string? WriteCutListItemProperty(string item, string name, CustomPropertyType type, string value) => WriteProperty(CutListManager(item), name, type, value);

    public string? DeleteCutListItemProperty(string item, string name) => DeleteProperty(CutListManager(item), name);
}
