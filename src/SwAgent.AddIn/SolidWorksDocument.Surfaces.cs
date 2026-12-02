using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Surfaces from sketches (design 1135; plan 11.D), with the selection marks and call shapes plan 11.D's diagnostic pass
/// measured on SOLIDWORKS 2027 SP0 (run 20261202-121954-490-surface-diagnostics). UI thread only. Each call selects what
/// it needs, makes the feature and clears the selection; most surface calls return nothing, so what they made is the
/// newest feature that was not in the tree before (the body folders aside). Millimetres and degrees become metres and
/// radians here. Every shape below made its surface at the first try, and none crashed SOLIDWORKS.
/// </summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>The mark FeatureExtruRefSurface3 reads its sketch with (measured: 0 made it).</summary>
    const int SurfaceSketchMark = 0;

    /// <summary>The mark it reads an up_to face, plane or vertex with (measured for a plane: 1; the second direction's is one more, as for FeatureExtrusion3).</summary>
    const int SurfaceUpToMark = 1;

    /// <summary>The marks a surface sweep reads its profile and path with (measured: 1 and 4); guides as the solid sweep's, 2.</summary>
    const int SweepProfileMark = 1, SweepPathMark = 4, SweepGuideMark = 2;

    /// <summary>The mark InsertLoftRefSurface2 reads its profiles with (measured: 1); guides as the solid loft's, 2.</summary>
    const int LoftProfileMark = 1, LoftGuideMark = 2;

    /// <summary>Selects, calls and clears; the feature the call returned, else the newest feature not in the tree before.</summary>
    object? MakeSurface(Action select, Func<object?> call)
    {
        var before = FeatureNames();
        Doc.ClearSelection2(true);
        try
        {
            select();
            if (call() is IFeature made) return made;
            return AllFeatures().LastOrDefault(f => !before.Contains(f.Name)
                && f.GetTypeName2() != "SurfaceBodyFolder" && f.GetTypeName2() != "SolidBodyFolder");
        }
        finally
        {
            Doc.ClearSelection2(true);
        }
    }

    /// <summary>
    /// FeatureExtruRefSurface3 with the sketch selected (<see cref="SurfaceSketchMark"/>) and up-to entities after it:
    /// from the sketch plane, one direction unless a second is given (Sd false), no draft, no offset, uncapped, not knitted.
    /// Measured: Dir false extrudes along the sketch's normal (a front sketch went z 0 to 20, Dir true z -20 to 0), as the
    /// contract's reverse false does; mid-plane, blind both ways and up to a plane (mark 1) built as asked. CapEnd1 and
    /// CapEnd2 true capped one end only, knitted (live run 20261202-122611-185, 2000 mm² for 2800) or not (the diagnostic
    /// pass, 5 faces), so caps are not offered (issue #78).
    /// </summary>
    public object? SurfaceExtrude(object sketch, SurfaceExtrudeSpec s) => MakeSurface(() =>
    {
        Pick(sketch, append: false, mark: SurfaceSketchMark);
        if (s.UpTo != null) Pick(s.UpTo, append: true, mark: SurfaceUpToMark);
        if (s.Direction2?.UpTo != null) Pick(s.Direction2.UpTo, append: true, mark: SurfaceUpToMark + 1);
    }, () =>
    {
        var second = s.Direction2;
        Doc.FeatureManager.FeatureExtruRefSurface3(second == null, s.Reverse, (int)swStartConditions_e.swStartSketchPlane, 0,
            EndCondition(s.End), second == null ? (int)swEndConditions_e.swEndCondBlind : EndCondition(second.End),
            s.DepthMm / Mm, (second?.DepthMm ?? s.DepthMm) / Mm, false, false, false, false, 0, 0,
            false, false, false, false, false, false, false, false);
        return null;
    });

    /// <summary>
    /// InsertRevolvedRefSurface with the sketch (mark 0) and the axis selected, one direction
    /// (swRevolveTypeOneDirection: measured to make a full turn from 2π as well). It returns the feature. The axis is
    /// selected with mark 4, and again with 16 when SOLIDWORKS made nothing, as the solid revolve does: in the pass a
    /// sketch's lone centerline was used whatever was selected, so which mark a reference axis or edge needs is the live
    /// suite's to prove. Measured: reverse false turned a front sketch's profile towards -z, reverse true towards +z.
    /// </summary>
    public object? SurfaceRevolve(object sketch, SurfaceRevolveSpec s)
    {
        foreach (int mark in new[] { 4, 16 })
        {
            var made = MakeSurface(() =>
            {
                Pick(sketch, append: false, mark: 0);
                Pick(s.Axis, append: true, mark: mark);
            }, () => Doc.FeatureManager.InsertRevolvedRefSurface(s.AngleDeg * Rad, s.Reverse, 0, (int)swRevolveType_e.swRevolveTypeOneDirection));
            if (made != null) return made;
        }
        return null;
    }

    /// <summary>
    /// InsertSweepSurface3 (measured: it made the sweep, with the profile at mark 1 and the path at 4) with the profile,
    /// path and guides selected: the profile follows the path (twist control 0), no tangency, one direction.
    /// </summary>
    public object? SurfaceSweep(object profile, SurfaceSweepSpec s) => MakeSurface(() =>
    {
        Pick(profile, append: false, mark: SweepProfileMark);
        Pick(s.Path, append: true, mark: SweepPathMark);
        foreach (var guide in s.Guides) Pick(guide, append: true, mark: SweepGuideMark);
    }, () => Doc.FeatureManager.InsertSweepSurface3(false, (int)swTwistControlType_e.swTwistControlFollowPath, false, false,
        (int)swTangencyType_e.swTangencyNone, (int)swTangencyType_e.swTangencyNone, (int)swTangencyType_e.swTangencyNone,
        false, true, 0, false, false, 0, (int)swSweepDirection_e.swSweepDirection1));

    /// <summary>InsertLoftRefSurface2 with the profiles selected in order (<see cref="LoftProfileMark"/>) and the guides: open, no tangency.</summary>
    public object? SurfaceLoft(SurfaceLoftSpec s) => MakeSurface(() =>
    {
        for (int i = 0; i < s.Profiles.Count; i++) Pick(s.Profiles[i], append: i > 0, mark: LoftProfileMark);
        foreach (var guide in s.Guides) Pick(guide, append: true, mark: LoftGuideMark);
    }, () =>
    {
        Doc.InsertLoftRefSurface2(false, true, false, 1.0, (short)swTangencyType_e.swTangencyNone, (short)swTangencyType_e.swTangencyNone);
        return null;
    });

    /// <summary>InsertPlanarRefSurface with the sketch, or the edges, selected (mark 0, measured for both). It returns whether it worked, not the feature.</summary>
    public object? SurfacePlanar(object? sketch, IReadOnlyList<object> edges) => MakeSurface(() =>
    {
        if (sketch != null) Pick(sketch, append: false, mark: 0);
        for (int i = 0; i < edges.Count; i++) Pick(edges[i], append: i > 0 || sketch != null, mark: 0);
    }, () =>
    {
        Doc.InsertPlanarRefSurface();
        return null;
    });

    /// <summary>
    /// The body's edges that bound one face: IEdge.GetTwoAdjacentFaces2 gives the two faces an edge joins, and an open
    /// edge of a surface body has only one (the other is null). Measured in the live suite (run 20261202-123122-082):
    /// it found the boundary of every surface the open-edge checks read (cases 29, 30, 32, 33, 34 and 35).
    /// </summary>
    public IReadOnlyList<object> OpenEdges(object body) =>
        (((IBody2)body).GetEdges() as object[] ?? new object[0]).OfType<IEdge>()
            .Where(e => (e.GetTwoAdjacentFaces2() as object[] ?? new object[0]).Count(f => f != null) == 1)
            .Cast<object>()
            .ToList();
}
