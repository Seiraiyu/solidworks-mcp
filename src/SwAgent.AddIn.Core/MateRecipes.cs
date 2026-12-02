using System;
using System.Collections.Generic;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>One selection for IAssemblyDoc.AddMate5: a mark per group of entities, and whether the groups are selected last to first.</summary>
public sealed class MateRecipe
{
    public MateRecipe(bool reversed, params int[] marks)
    {
        Reversed = reversed;
        Marks = marks;
    }

    public IReadOnlyList<int> Marks { get; }

    public bool Reversed { get; }

    /// <summary>Group <paramref name="group"/>'s mark: its own, or the last one given for groups past the end.</summary>
    public int MarkOf(int group) => Marks[Math.Min(group, Marks.Count - 1)];

    public string Say() => $"marks {string.Join("/", Marks)}{(Reversed ? ", groups reversed" : "")}";
}

/// <summary>
/// The selections tried for each advanced and mechanical mate kind, in order (design 1142). 12.A's live run pinned the
/// advanced ones; plan 12.B's diagnostic pass pins the mechanical ones (Task 9). An AddMate5 that SOLIDWORKS refuses
/// makes nothing, so trying is safe, and the add-in logs which selection SOLIDWORKS took. Always a selection: never
/// CreateMate or a definition's selection setters (SAFEARRAYs of dispatch, which the design forbids).
/// </summary>
public static class MateRecipes
{
    static MateRecipe R(params int[] marks) => new MateRecipe(false, marks);

    static MateRecipe Rev(params int[] marks) => new MateRecipe(true, marks);

    static readonly Dictionary<MateKind, MateRecipe[]> Lists = new Dictionary<MateKind, MateRecipe[]>
    {
        // Pinned by 12.A's live run (SOLIDWORKS 2027 SP0, 2026-12-02): symmetric marks 1/2 (the two entities, then the
        // plane), profile centre mark 0.
        [MateKind.Symmetric] = new[] { R(1, 2) },
        [MateKind.ProfileCenter] = new[] { R(0) },
        // Candidates until 12.B's diagnostic pass pins each. Groups as the operations give them: gear {a} {b}; rack and
        // pinion {rack} {pinion}; screw {a} {b}; cam {cam faces} {follower}; hinge {concentric pair} {coincident pair}
        // [{angle pair}]; slot {slot face} {other}.
        [MateKind.Gear] = new[] { R(0, 0), R(1, 2), R(1, 1), R(2, 1) },
        [MateKind.RackPinion] = new[] { R(1, 2), R(0, 0), R(2, 1), Rev(1, 2), Rev(0, 0) },
        [MateKind.Screw] = new[] { R(0, 0), R(1, 2), R(1, 1), R(2, 1) },
        [MateKind.Cam] = new[] { R(1, 2), R(0, 0), R(2, 1), R(0, 1), Rev(1, 2) },
        [MateKind.Hinge] = new[] { R(1, 2, 4), R(0, 0, 0), R(1, 2, 3), R(2, 1, 4), R(1, 1, 2) },
        [MateKind.Slot] = new[] { R(1, 2), R(0, 0), R(2, 1), Rev(1, 2), Rev(0, 0) },
    };

    /// <summary>Kinds SOLIDWORKS 2027 makes by no selection, and why: their operations refuse before anything is selected.</summary>
    static readonly Dictionary<MateKind, string> Gaps = new Dictionary<MateKind, string>
    {
        [MateKind.Width] = "SOLIDWORKS 2027 SP0 refused AddMate5 for every selection tried (12.A live run, #61)",
    };

    /// <summary>The selections to try for a kind, in order; empty for a kind the add-in does not make.</summary>
    public static IReadOnlyList<MateRecipe> For(MateKind kind) => Lists.TryGetValue(kind, out var list) ? list : Array.Empty<MateRecipe>();

    /// <summary>Why the add-in makes no mate of this kind, or null when it does.</summary>
    public static string? Gap(MateKind kind) => Gaps.TryGetValue(kind, out var gap) ? gap : null;
}
