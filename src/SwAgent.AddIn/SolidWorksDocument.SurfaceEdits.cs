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
/// feature and clears the selection (MakeSurface, 11.D's); millimetres become metres here.
/// </summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>The mark InsertOffsetSurface reads its faces with (measured: 0).</summary>
    const int OffsetFaceMark = 0;

    /// <summary>The mark InsertSewRefSurface reads its bodies with (measured: 0 made nothing, 1 made the knit).</summary>
    const int KnitBodyMark = 1;

    /// <summary>The knit tolerance SOLIDWORKS read back when given 0 with gap control off, m (measured: 2.5e-6).</summary>
    const double OwnKnitToleranceM = 2.5e-6;

    /// <summary>The mark PreTrimSurface reads its tool with (measured: 0).</summary>
    const int TrimToolMark = 0;

    /// <summary>
    /// The marks a pre-trimmed piece to keep is tried with, in order. Not measured: picking a piece by point through
    /// api.call never made a trim (SelectByID2 FACE or SURFACEBODY at the point returned false; SelectByRay faces or
    /// surface bodies at marks 0 to 2 selected, and then PostTrimSurface made nothing), so pieces are taken from
    /// GetPreTrimmedBodies here, and the advanced-modelling suite's case 40 (each side kept in turn) is their test.
    /// </summary>
    static readonly int[] TrimPieceMarks = { 0, 1, 2 };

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
    /// A standard trim: the tool selected (<see cref="TrimToolMark"/>), PreTrimSurface (not mutual, keep what is picked),
    /// the pieces GetPreTrimmedBodies gives for each body, the one under each keep point selected, then PostTrimSurface
    /// without knitting. PostTrimSurface always follows PreTrimSurface, so SOLIDWORKS is never left mid-trim. The piece's
    /// mark was not measured (<see cref="TrimPieceMarks"/>): each is tried until SOLIDWORKS makes the trim. Measured: the
    /// tool at mark 0 made a TrimRefSurface; with no piece picked it kept a side of its own choosing, which the operation's
    /// keep-point check refuses.
    /// </summary>
    public object? SurfaceTrim(IReadOnlyList<object> bodies, object tool, IReadOnlyList<Point3> keep)
    {
        foreach (int mark in TrimPieceMarks)
        {
            var made = MakeSurface(() => Pick(tool is IBody2 ? FolderBody(tool) : tool, append: false, mark: TrimToolMark), () =>
            {
                var features = Doc.FeatureManager;
                features.PreTrimSurface(false, false, false, false);
                var pieces = bodies.SelectMany(b => features.GetPreTrimmedBodies((Body2)FolderBody(b)) as object[] ?? new object[0]).OfType<IBody2>().ToList();
                foreach (var p in keep)
                {
                    var piece = pieces.OrderBy(b => (b.GetFaces() as object[] ?? new object[0]).Select(f => Distance(f, p)).DefaultIfEmpty(double.PositiveInfinity).Min()).FirstOrDefault();
                    piece?.Select2(true, Marked(mark));
                }
                return features.PostTrimSurface(false);
            });
            if (made != null) return made;
        }
        return null;
    }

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
