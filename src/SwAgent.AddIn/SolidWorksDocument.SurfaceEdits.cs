using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Surface editing (design 1135; plan 11.E), with the selection marks and call shapes plan 11.E's diagnostic pass
/// measured on SOLIDWORKS 2027 SP0 (runs 20261202-132124-324, 20261202-132315-089 and 20261202-132351-498, all
/// surface-edit-diagnostics; none crashed SOLIDWORKS). UI thread only. Each call selects what it needs, makes the
/// feature and clears the selection (MakeSurface, 11.D's); millimetres become metres here. A standard trim
/// (surface.trim) is not offered: SOLIDWORKS 2027 trimmed only a side it picked itself (#81).
/// The advanced-modelling suite's live run 20261202-134613-365 measured every one at its check: the offset 800 mm²
/// and its boundary 5 mm off, the copy 1200 mm²; the knit 2000 mm², the knit to a solid 8000 mm³ and 2400 mm²; the
/// fill 800 mm² bounded by its 120 mm, merged the open edges 240 to 120 mm; the thicken 3200 mm³.
/// </summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>The mark InsertOffsetSurface reads its faces with (measured: 0).</summary>
    const int OffsetFaceMark = 0;

    /// <summary>The mark InsertSewRefSurface reads its bodies with (measured: 0 made nothing, 1 made the knit).</summary>
    const int KnitBodyMark = 1;

    /// <summary>The knit tolerance SOLIDWORKS read back when given 0 with gap control off, m (measured: 2.5e-6).</summary>
    const double OwnKnitToleranceM = 2.5e-6;

    /// <summary>The mark InsertFillSurface2's boundary edges are selected with (measured: 0 made nothing, 1 made it with the edges passed too).</summary>
    const int FillEdgeMark = 1;

    /// <summary>InsertFillSurface2's resolution (1 to 3; measured with 1).</summary>
    const int FillResolution = 1;

    /// <summary>The mark FeatureBossThicken reads its surface body with (measured: 0 made nothing, 1 made it).</summary>
    const int ThickenBodyMark = 1;

    /// <summary>
    /// InsertOffsetSurface with the faces selected (<see cref="OffsetFaceMark"/>). Measured: Reverse false offset the
    /// block's top face outward, to z 15 (true: inward, to z 5), 800 mm²; distance 0 copied the top and a side as one
    /// body of 1200 mm². It returns nothing, so the feature is the newest one MakeSurface finds.
    /// </summary>
    public object? SurfaceOffset(IReadOnlyList<object> faces, double distanceMm, bool reverse) => MakeSurface(() =>
    {
        for (int i = 0; i < faces.Count; i++) Pick(faces[i], append: i > 0, mark: OffsetFaceMark);
    }, () =>
    {
        Doc.InsertOffsetSurface(distanceMm / Mm, reverse);
        return null;
    });

    /// <summary>
    /// InsertSewRefSurface with the bodies selected from their folders (<see cref="KnitBodyMark"/>), gap control always on
    /// and entities merged: TryToFormSolid made a solid only with gap control on (measured: off, it made a 2400 mm²
    /// surface and read back false; on, a solid of 8000 mm³ and 2400 mm² from a 20 mm cube's faces). The tolerance is
    /// the one asked, else SOLIDWORKS' own (2.5e-6 m), and the gap range's top the same. The knitted body takes the
    /// feature's name (Surface-Knit1), a surface or a solid.
    /// </summary>
    public object? SurfaceKnit(IReadOnlyList<object> bodies, SurfaceKnitSpec s) => MakeSurface(() =>
    {
        for (int i = 0; i < bodies.Count; i++) Pick(FolderBody(bodies[i]), append: i > 0, mark: KnitBodyMark);
    }, () =>
    {
        double tolerance = s.GapToleranceMm is double gap ? gap / Mm : OwnKnitToleranceM;
        return Doc.FeatureManager.InsertSewRefSurface(true, s.FormSolid, true, tolerance, tolerance);
    });

    /// <summary>
    /// InsertFillSurface2 with the edges selected (<see cref="FillEdgeMark"/>) and passed as the patch boundaries, each
    /// with the continuity asked (swContactType_e); merged with swMergeResult. Measured: a 40 × 20 tube's top filled flat,
    /// 800 mm², as a new body; merged, it was knitted into the tube (one body, 2000 mm²); tangent on open edges made it too.
    /// </summary>
    public object? SurfaceFill(IReadOnlyList<object> edges, SurfaceFillSpec s) => MakeSurface(() =>
    {
        for (int i = 0; i < edges.Count; i++) Pick(edges[i], append: i > 0, mark: FillEdgeMark);
    }, () =>
    {
        int options = s.Merge ? (int)swFeatureFillSurfaceOptions_e.swMergeResult : 0;
        int contact = s.Continuity == FillContinuity.Curvature ? (int)swContactType_e.swCurvature
            : s.Continuity == FillContinuity.Tangent ? (int)swContactType_e.swTangent
            : (int)swContactType_e.swContact;
        return Doc.FeatureManager.InsertFillSurface2(FillResolution, options, edges.ToArray(), edges.Select(_ => contact).ToArray(), null, null);
    });

    /// <summary>
    /// FeatureBossThicken with the surface body selected from its folder (<see cref="ThickenBodyMark"/>): merged into a
    /// solid it touches, no feature scope. Measured on a front surface: side 0 (swThickenDirection_Side1) grew towards +z,
    /// side 1 towards -z, both the thickness to each side (6400 mm³ for 2 mm of 1600 mm², so BothSidesFactor 2); the
    /// surface body was consumed; an enclosed fill (FillVolume) took thickness 0 and made a solid of 8000 mm³ and 2400 mm²
    /// from a closed 20 mm cube.
    /// </summary>
    public object? SurfaceThicken(object body, SurfaceThickenSpec s) => MakeSurface(() =>
    {
        Pick(FolderBody(body), append: false, mark: ThickenBodyMark);
    }, () =>
    {
        int side = s.Side == ThickenSide.Both ? (int)swThickenDirection_e.swThickenDirection_Both
            : s.Side == ThickenSide.Other ? (int)swThickenDirection_e.swThickenDirection_Side2
            : (int)swThickenDirection_e.swThickenDirection_Side1;
        return Doc.FeatureManager.FeatureBossThicken(s.ThicknessMm / Mm, side, 0, s.FromEnclosed, true, false, true);
    });
}
