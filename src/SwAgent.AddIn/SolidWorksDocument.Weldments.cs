using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Weldments (design 1135; plan 11.F). UI thread only. Each call makes its feature through MakeSurface (11.D's: features
/// noted, selection cleared, what the call needs selected, the call, the feature it returned or the newest one, selection
/// cleared), and millimetres become metres here. Every call shape below was measured on SOLIDWORKS 2027 SP0 by plan
/// 11.F's diagnostic pass (runs 20261202-145044-068 to 20261202-151904-261, each "-weldment-diagnostics"), through the
/// add-in; nothing crashed SOLIDWORKS. What 2027 does not take through its API is out of 11.F: a member's gap, mirror and
/// alignment (#86), a trim's weld gap (#87), an end cap's chamfer (#88), a polygonal or chamfered gusset (#89).
/// </summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>
    /// The mark InsertStructuralWeldment2 reads its path segments with: 0. Measured: the L's two 3D-sketch lines selected
    /// at mark 0 made two members of 534.796 mm² × their lengths.
    /// </summary>
    const int MemberSegmentMark = 0;

    /// <summary>The marks InsertWeldmentTrimFeature reads the members (1) and the boundary (2) with; measured: a member trimmed to a plane at 80 of its 100 mm.</summary>
    const int TrimMemberMark = 1;

    const int TrimBoundaryMark = 2;

    /// <summary>The mark InsertEndCapFeature3 reads its faces with: 0 (InsertEndCapFeature2 made nothing at 0 or 1, or with the faces passed).</summary>
    const int EndCapFaceMark = 0;

    /// <summary>The mark InsertGussetFeature3 reads its two faces with: 1 (it made nothing with them at 0/0 or 1/2).</summary>
    const int GussetFaceMark = 1;

    /// <summary>
    /// Whether the cut list needs a rebuild after IBodyFolder.UpdateCutList before its items read right: no. Measured: a
    /// member's items read their bodies and resolved LENGTH, ANGLE1/2 and DESCRIPTION alike without an update, with one,
    /// and after a forced rebuild.
    /// </summary>
    static readonly bool RebuildAfterCutListUpdate = false;

    public bool IsWeldment() => Doc is IPartDoc part && part.IsWeldment();

    /// <summary>
    /// The Weldment feature first when the part is not a weldment (InsertWeldmentFeature; InsertStructuralWeldment2 does
    /// not add it, and leaves IsWeldment false and no cut list), then InsertStructuralWeldment2 with the segments selected
    /// at <see cref="MemberSegmentMark"/>: the corner treatment and the rotation (radians) are its own arguments, Merge
    /// false. It takes no size and makes the library feature's first configuration (20 x 20 x 2 for ISO square tube), so
    /// the size is then set as IStructuralMemberFeatureData.ConfigurationName through ModifyDefinition, which reads back.
    /// Measured: InsertStructuralWeldment5, 4 and 3 with groups (plain or DispatchWrapper arrays, the segments selected or
    /// not, protrusion allowed or not, the Weldment feature there or not) made nothing (#86). A mitred L of ISO 40 x 40 x 4
    /// was 53479.657 and 42784.393 mm³ (534.796 mm² × 100 and 80 mm); butt1 with a 30° rotation read back both. The
    /// member is named for its profile ("Square tube 40 X 40 X 4(1)") and its bodies "…(1)[1]", "…(1)[2]". The one group
    /// the operation allows is selected as it is (InsertStructuralWeldment2 knows no groups). Only a structural member is
    /// returned: when the call makes none, MakeSurface's newest new feature is the Weldment feature added here, which is not it.
    /// </summary>
    public object? StructuralMember(StructuralMemberSpec s) => MakeSurface(() =>
    {
        if (!IsWeldment()) Doc.FeatureManager.InsertWeldmentFeature();
        Doc.ClearSelection2(true);
        int i = 0;
        foreach (var segment in s.Groups.Single()) Pick(segment, append: i++ > 0, mark: MemberSegmentMark);
    }, () =>
    {
        var made = Doc.FeatureManager.InsertStructuralWeldment2(s.ProfilePath, s.Corner == null ? 0 : EndCondition(s.Corner.Value), s.RotationDeg * Math.PI / 180, false);
        if (made is IFeature feature && s.Configuration.Length > 0)
        {
            var data = (IStructuralMemberFeatureData)feature.GetDefinition();
            data.AccessSelections((ModelDoc2)Doc, null);
            data.ConfigurationName = s.Configuration;
            feature.ModifyDefinition(data, (ModelDoc2)Doc, null);
        }
        return made;
    }) is IFeature member && member.GetTypeName2() == WeldmentFacts.MemberType ? member : null;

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
    /// InsertWeldmentTrimFeature with the members (their Solid Bodies folder bodies) at <see cref="TrimMemberMark"/> and
    /// the boundary (faces, planes, or other members' bodies) at <see cref="TrimBoundaryMark"/>. Measured: ISO 40 x 40 x 4
    /// along x 200 to 300 trimmed to a plane at x 280 was 42783.716 mm³ (534.796 × 80), its end on the plane, and read
    /// back end_trim; the trimmed body takes the feature's name (Trim/Extend1). InsertWeldmentTrimFeature2, with arrays,
    /// a selection or both, returned a feature that was not kept, so a weld gap is not offered (#87).
    /// </summary>
    public object? WeldmentTrim(IReadOnlyList<object> members, IReadOnlyList<object> boundary, WeldmentTrimSpec s) => MakeSurface(() =>
    {
        int i = 0;
        foreach (var m in members) Pick(FolderBody(m), append: i++ > 0, mark: TrimMemberMark);
        foreach (var b in boundary) Pick(b is IBody2 ? FolderBody(b) : b, append: true, mark: TrimBoundaryMark);
    }, () => Doc.FeatureManager.InsertWeldmentTrimFeature(EndCondition(s.Type)));

    /// <summary>
    /// InsertEndCapFeature3 with the faces selected at <see cref="EndCapFaceMark"/>: the thickness, the inset given
    /// (BIsGivenOffset, OffsetValue the inset), no chamfer, no corner treatment, outward. Measured on ISO 40 x 40 x 4's end
    /// (its outer corners rounded): 5 mm thick, 8000 mm³ (40 × 40, the corners made square); inset 2 mm, 6480 mm³
    /// (36 × 36). Thickness and OffsetDistance read back. A chamfer reads back UseChamferCorners with ChamferDistance 0,
    /// even after ModifyDefinition, so it is not offered (#88).
    /// </summary>
    public object? EndCap(IReadOnlyList<object> faces, EndCapSpec s) => MakeSurface(() =>
    {
        int i = 0;
        foreach (var f in faces) Pick(f, append: i++ > 0, mark: EndCapFaceMark);
    }, () => Doc.FeatureManager.InsertEndCapFeature3(s.ThicknessMm / Mm, true, false, s.InsetMm / Mm, 0.5, 0, false, 0, false, 0));

    /// <summary>
    /// InsertGussetFeature3 with the two faces selected at <see cref="GussetFaceMark"/>: BIsProfile false (true made
    /// nothing), the thickness to both sides of the profile, at its location, d1 and d2 the legs as lengths (BUseLenDim),
    /// no offset, no chamfer. Measured: legs 30 and 30 mm between faces at 90°, 5 mm thick, was 2250 mm³ exactly, centred
    /// on the profile (z −2.5 to 2.5), and read back triangle (ProfileType 1), d1 30, d2 30, thickness 5. A ProfileD3, or a
    /// chamfer (BNeedChamferInGusset with ProfileD5/D6), changed nothing, so neither is offered (#89).
    /// </summary>
    public object? Gusset(object face1, object face2, GussetSpec s) => MakeSurface(() =>
    {
        Pick(face1, append: false, mark: GussetFaceMark);
        Pick(face2, append: true, mark: GussetFaceMark);
    }, () =>
    {
        short location = (short)(s.Location == GussetLocation.Start ? swGussetProfileLocationType_e.swGussetProfileLocationStart
            : s.Location == GussetLocation.End ? swGussetProfileLocationType_e.swGussetProfileLocationEnd
            : swGussetProfileLocationType_e.swGussetProfileLocationCenter);
        return Doc.FeatureManager.InsertGussetFeature3(s.ThicknessMm / Mm, (short)swGussetThicknessType_e.swGussetThicknessBothSides, location,
            false, s.D1Mm / Mm, s.D2Mm / Mm, 0, Math.PI / 4, 0, false, 0, 0, false, false, true, 0, 0, Math.PI / 4, true, false);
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
                d.Texts["corner"] = m.ApplyCornerTreatment ? EndConditionName(m.CornerTreatmentType) : "none";
                d.Numbers["rotation_deg"] = m.RotationAngle * 180 / Math.PI;
                return d;
            case IWeldmentTrimExtendFeatureData t:
                d.Texts["corner"] = EndConditionName(t.CornerType);
                return d;
            case IEndCapFeatureData e:
                d.Numbers["thickness_mm"] = e.Thickness * Mm;
                d.Numbers["inset_mm"] = e.OffsetDistance * Mm;
                return d;
            case IGussetFeatureData gs:
                d.Texts["shape"] = gs.ProfileType == (int)swGussetProfileType_e.swGussetProfilePolygon ? "polygonal" : "triangular";
                d.Numbers["thickness_mm"] = gs.Thickness * Mm;
                d.Numbers["d1_mm"] = gs.ProfileDistance1 * Mm;
                d.Numbers["d2_mm"] = gs.ProfileDistance2 * Mm;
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
