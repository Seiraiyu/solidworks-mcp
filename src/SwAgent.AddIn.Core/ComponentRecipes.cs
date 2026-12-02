using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>One way of asking MirrorComponents3: what is selected with which mark, and what is passed.</summary>
public sealed class MirrorRecipe
{
    public MirrorRecipe(int index, string label, int? planeMark, int componentsMark, bool arrays = false)
    {
        Index = index;
        Label = label;
        PlaneMark = planeMark;
        ComponentsMark = componentsMark;
        Arrays = arrays;
    }

    /// <summary>Its index in the candidates, or <see cref="ComponentRecipes.ArraysRecipe"/>.</summary>
    public int Index { get; }

    public string Label { get; }

    /// <summary>The plane's selection mark; null when the plane is passed as MirrorPlane instead of selected.</summary>
    public int? PlaneMark { get; }

    /// <summary>The components' selection mark (unused when <see cref="Arrays"/>).</summary>
    public int ComponentsMark { get; }

    /// <summary>The probe: the components passed as MirrorComponents3's ComponentsToInstance or ComponentsToMirror, nothing selected (Q1564).</summary>
    public bool Arrays { get; }

    public string Say() => $"recipe {Index}: {Label}";
}

/// <summary>
/// How component.mirror and component.replace ask SOLIDWORKS (plan 12.C). Before the diagnostic pass (Task 7) every
/// selection candidate is tried in order. Task 8 pins what the pass found; records each recipe that crashed or hung
/// SOLIDWORKS, which is then never asked again; and lists the kinds every selection failed for. The object-array probe
/// may run only for those kinds (Q1564). After the probe (Task 9), a kind either ships through the arrays or is a stated gap.
/// </summary>
public static class ComponentRecipes
{
    /// <summary>The index of the object-array probe's recipe.</summary>
    public const int ArraysRecipe = -1;

    // Pinned by 12.C's diagnostic pass (SOLIDWORKS 2027 SP0, 2026-12-02, run 20261202-121129-244): copy none, opposite hand
    // none, replace 0. Every one of these returned null and made nothing for both kinds, in under 0.1 s, and none crashed
    // (#76, #77). They are kept so that the diagnostic can still name them. MirrorComponents3's documentation does not
    // describe a selection; these are the marks 4.D's patterns took (seeds 1, direction 2, and the reverse) and the plane
    // passed as its argument.
    static readonly MirrorRecipe[] MirrorCandidates =
    {
        new MirrorRecipe(0, "plane mark 1, components mark 2, nothing passed", 1, 2),
        new MirrorRecipe(1, "components mark 1, plane mark 2, nothing passed", 2, 1),
        new MirrorRecipe(2, "components mark 0, plane passed as MirrorPlane", null, 0),
        new MirrorRecipe(3, "components mark 1, plane passed as MirrorPlane", null, 1),
    };

    /// <summary>The probe (Q1564): only for a kind in <see cref="SelectionFailed"/>.</summary>
    public static readonly MirrorRecipe Arrays = new MirrorRecipe(ArraysRecipe,
        "object-array probe: components passed in ComponentsToInstance or ComponentsToMirror, plane passed as MirrorPlane, nothing selected", null, 0, arrays: true);

    /// <summary>The recipe each kind is made with, pinned by the diagnostic pass (Task 8); empty until then.</summary>
    static readonly Dictionary<ComponentMirrorKind, int> Pinned = new Dictionary<ComponentMirrorKind, int>();

    /// <summary>Recipes that crashed or hung SOLIDWORKS, with the run that found it: never asked again.</summary>
    static readonly Dictionary<int, string> Crashed = new Dictionary<int, string>();

    /// <summary>Kinds every selection recipe failed for in the pass: the only kinds the probe may run for (Task 8).</summary>
    // 12.C's diagnostic pass, run 20261202-121129-244: copy #76, opposite hand #77. The probe (Task 9) is due for both.
    static readonly HashSet<ComponentMirrorKind> SelectionFailed = new HashSet<ComponentMirrorKind> { ComponentMirrorKind.Copy, ComponentMirrorKind.OppositeHand };

    /// <summary>Kinds made through the arrays because the probe passed (Task 9).</summary>
    static readonly HashSet<ComponentMirrorKind> ArraysShip = new HashSet<ComponentMirrorKind>();

    /// <summary>Kinds SOLIDWORKS 2027 cannot be asked to mirror, with why and the issue (Tasks 8 and 9).</summary>
    // The copy probe (Q1564, run 20261202-122451-274, 2026-12-02) made nothing at mirror 1. Per the coxswain, the opposite-hand
    // probe runs only after a clean copy probe, so it was not run. Mirroring is a stated gap on SOLIDWORKS 2027 SP0 (Deviation 6).
    static readonly Dictionary<ComponentMirrorKind, string> Gaps = new Dictionary<ComponentMirrorKind, string>
    {
        [ComponentMirrorKind.Copy] = "SOLIDWORKS 2027 SP0 makes no copy mirror by selection, and the object-array probe failed at mirror 1: MirrorComponents3 returned null (12.C, #76)",
        [ComponentMirrorKind.OppositeHand] = "SOLIDWORKS 2027 SP0 makes no opposite-hand mirror by selection, and the object-array probe was not run after the copy probe failed (12.C, #77)",
    };

    public static IReadOnlyList<MirrorRecipe> Candidates => MirrorCandidates;

    public static MirrorRecipe Mirror(int index) => index == ArraysRecipe ? Arrays : MirrorCandidates[index];

    /// <summary>The recipes to try for a kind, in order: none for a gap, the arrays once they ship, the pinned one, none while selection has failed and the probe is undecided, or every candidate that has not crashed.</summary>
    public static IReadOnlyList<MirrorRecipe> MirrorFor(ComponentMirrorKind kind)
    {
        if (Gaps.ContainsKey(kind)) return Array.Empty<MirrorRecipe>();
        if (ArraysShip.Contains(kind)) return new[] { Arrays };
        if (Pinned.TryGetValue(kind, out int index)) return new[] { MirrorCandidates[index] };
        // No selection makes this kind, and the probe has not shipped it: nothing to ask until Task 9 decides.
        if (SelectionFailed.Contains(kind)) return Array.Empty<MirrorRecipe>();
        return MirrorCandidates.Where(r => !Crashed.ContainsKey(r.Index)).ToList();
    }

    /// <summary>Why a kind cannot be mirrored on SOLIDWORKS 2027, naming its issue; null when it can.</summary>
    public static string? MirrorGap(ComponentMirrorKind kind) => Gaps.TryGetValue(kind, out var gap) ? gap : null;

    /// <summary>Why the diagnostic may not try <paramref name="index"/> for <paramref name="kind"/>; null when it may.</summary>
    public static string? Refusal(int index, ComponentMirrorKind kind)
    {
        if (index == ArraysRecipe)
        {
            if (Gaps.TryGetValue(kind, out var gap)) return $"the object-array probe for {WireNames.ForEnum(kind)} is decided and never asked again: {gap}";
            return SelectionFailed.Contains(kind)
                ? null
                : $"the object-array probe runs only for a kind every selection recipe failed for in the diagnostic pass, and {WireNames.ForEnum(kind)} is not one (Q1564)";
        }
        if (index < 0 || index >= MirrorCandidates.Length) return $"recipe is 0 to {MirrorCandidates.Length - 1}, or {ArraysRecipe} for the probe; not {index}";
        return Crashed.TryGetValue(index, out var run) ? $"recipe {index} crashed or hung SOLIDWORKS ({run}) and is never asked again" : null;
    }

    static readonly (int Index, string Label, int Mark)[] ReplaceCandidates =
    {
        (0, "components mark 0", 0),
        (1, "components mark 1", 1),
    };

    // Pinned by 12.C's diagnostic pass (run 20261202-121129-244): ReplaceComponents2 on components mark 0 returned true. SOLIDWORKS
    // renames a replaced component after its new file (mir-pin-1 became mir-longpin-1), and a put-back does not restore
    // the instance number (it came back as mir-pin-2). So checks compare files and counts, never names. Whether the
    // IComponent2 survives is measured by the replace re-run before Task 9's probe.
    static readonly int? ReplacePinned = 0;

    /// <summary>The replace recipes to try: <paramref name="only"/>, the pinned one, or both candidates.</summary>
    public static IReadOnlyList<(int Index, string Label, int Mark)> ReplaceFor(int? only)
    {
        if (only is int i) return ReplaceCandidates.Where(r => r.Index == i).ToList();
        if (ReplacePinned is int p) return ReplaceCandidates.Where(r => r.Index == p).ToList();
        return ReplaceCandidates;
    }
}
