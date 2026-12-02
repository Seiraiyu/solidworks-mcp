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

    static readonly Dictionary<MateKind, MateRecipe[]> Lists = new Dictionary<MateKind, MateRecipe[]>
    {
        // Pinned by 12.A's live run (SOLIDWORKS 2027 SP0, 2026-12-02): symmetric marks 1/2 (the two entities, then the
        // plane), profile centre mark 0.
        [MateKind.Symmetric] = new[] { R(1, 2) },
        [MateKind.ProfileCenter] = new[] { R(0) },
        // Pinned by 12.B's diagnostic passes (SOLIDWORKS 2027 SP0, 2026-12-02, runs 20261202-101148-883,
        // 20261202-110344-966 and 20261202-110756-113): every selection tried made gear, screw and slot; the first is kept.
        // Gear {a} {b} marks 0/0; screw {a} {b} marks 0/0; slot {slot face} {other} marks 1/2.
        [MateKind.Gear] = new[] { R(0, 0) },
        [MateKind.Screw] = new[] { R(0, 0) },
        [MateKind.Slot] = new[] { R(1, 2) },
    };

    /// <summary>Kinds SOLIDWORKS 2027 makes by no selection, and why: their operations refuse before anything is selected.</summary>
    static readonly Dictionary<MateKind, string> Gaps = new Dictionary<MateKind, string>
    {
        [MateKind.Width] = "SOLIDWORKS 2027 SP0 refused AddMate5 for every selection tried (12.A live run, #61)",
        [MateKind.Cam] = "SOLIDWORKS 2027 SP0 crashed making a cam mate through AddMate5, twice (12.B diagnostic pass, #67)",
        [MateKind.Hinge] = "SOLIDWORKS 2027 SP0 refused AddMate5 for every selection tried (12.B diagnostic pass, #68)",
        [MateKind.RackPinion] = "SOLIDWORKS 2027 SP0 refused AddMate5 for every selection tried (12.B diagnostic pass, #69)",
    };

    /// <summary>
    /// Values a kind's mate is made with but SOLIDWORKS 2027 does not hold, and why: their operations refuse them before
    /// anything is made, so a mate never accepts one value and holds another. Keyed by the request's field name.
    /// </summary>
    static readonly Dictionary<(MateKind, string), string> ValueGaps = new Dictionary<(MateKind, string), string>
    {
        [(MateKind.Slot, "percent")] = "SOLIDWORKS 2027 SP0 holds a slot mate's percentage at 0 whatever is set (12.B diagnostic passes, #72)",
    };

    /// <summary>Why the add-in cannot give a kind's mate this value (the request's field name), or null when it can.</summary>
    public static string? ValueGap(MateKind kind, string value) => ValueGaps.TryGetValue((kind, value), out var gap) ? gap : null;

    /// <summary>The selections to try for a kind, in order; empty for a kind the add-in does not make.</summary>
    public static IReadOnlyList<MateRecipe> For(MateKind kind) => Lists.TryGetValue(kind, out var list) ? list : Array.Empty<MateRecipe>();

    /// <summary>Why the add-in makes no mate of this kind, or null when it does.</summary>
    public static string? Gap(MateKind kind) => Gaps.TryGetValue(kind, out var gap) ? gap : null;
}
