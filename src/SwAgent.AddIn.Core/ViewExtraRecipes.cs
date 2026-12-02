using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// How view.auxiliary, view.break, view.crop and view.set ask SOLIDWORKS 2027 (plan 12.E). Before the diagnostic pass
/// (Task 7) every candidate is tried in order. Task 8 pins what the pass found; records each recipe that crashed or hung
/// SOLIDWORKS, which is never asked again; and names the kinds and options 2027 cannot do, each with its issue. The
/// numbers are SOLIDWORKS' own (swBreakLineOrientation_e, swBreakLineStyle_e, swCropViewErrors_e), written out because
/// Core does not see the interop; AddIn.Tests checks them against it.
/// </summary>
public static class ViewExtraRecipes
{
    static readonly string[] AuxiliaryCandidates =
    {
        "the edge selected through the parent (IView.SelectEntity); IDrawingDoc.CreateAuxiliaryViewAt2",
        "the edge selected by IEntity.Select4 with mark 0 and the parent as its SelectData's view; CreateAuxiliaryViewAt2",
        "the edge selected by IEntity.Select4 with mark 1 and the parent as its SelectData's view; CreateAuxiliaryViewAt2",
        "the edge selected through the parent (IView.SelectEntity); IDrawingDoc.CreateAuxiliaryViewAt, the new view found by name",
    };

    static readonly string[] BreakCandidates =
    {
        "positions in sheet metres",
        "positions in the view's own sketch: metres about its position, at model size",
        "positions in model metres along the view's axis",
    };

    static readonly string[] CropCandidates =
    {
        "the profile drawn in the view's sketch and selected; IView.Crop",
        "the profile drawn in the view's sketch and selected; IView.Crop2, outline shown, not jagged",
    };

    static readonly string[] UncropCandidates =
    {
        "every segment of the view's own sketch selected and deleted (only when it holds no section line or detail circle)",
        "IView.Crop again with nothing selected",
        "IModelDoc2.EditUndo2(1) straight after the crop (a rollback only)",
    };

    static readonly string[] EndCommandCandidates =
    {
        "the selection cleared and the view's sheet activated again (IDrawingDoc.ActivateSheet)",
        "the sheet's own view activated (IDrawingDoc.ActivateView with the sheet's view), as the add-in settles a drawing",
        "IModelDoc2.EditRebuild3",
        "the new view selected by name, then the selection cleared",
    };

    /// <summary>
    /// The end-command recipe that closes the Auxiliary View command SOLIDWORKS 2027 leaves open after CreateAuxiliaryViewAt2
    /// (extras live run 20261202-155514-769: every call after view.auxiliary was refused as the user's); null until measured,
    /// when every candidate is tried in turn while a command stays open.
    /// </summary>
    static readonly int? EndCommandPinned = 0; // ended it each of 4 times in run 20261202-160710-518

    /// <summary>How many ways there are to end a command an auxiliary view leaves open.</summary>
    public static int EndCommandCount => EndCommandCandidates.Length;

    /// <summary>The end-command recipes to try, in order: the pinned one, or every candidate.</summary>
    public static IReadOnlyList<int> EndCommand() => EndCommandPinned is int pinned ? new[] { pinned } : Enumerable.Range(0, EndCommandCandidates.Length).ToList();

    /// <summary>An end-command recipe in words.</summary>
    public static string SayEndCommand(int index) => $"end-command recipe {index}: {EndCommandCandidates[index]}";

    /// <summary>The uncrop recipe that undoes the last step, which only a rollback straight after the crop may use.</summary>
    public const int UndoRecipe = 2;

    /// <summary>swCropViewErrors_NoError.</summary>
    public const int CropNoError = 1;

    // Pinned by 12.E's diagnostic pass (SOLIDWORKS 2027 SP0, 2026-12-02, runs 20261202-153905-188 and 20261202-154310-054): auxiliary 0, break frame 1, crop 0, uncrop none (#94).
    static readonly Dictionary<ViewExtraKind, int> Pinned = new Dictionary<ViewExtraKind, int>
    {
        [ViewExtraKind.Auxiliary] = 0,
        [ViewExtraKind.Break] = 1,
        [ViewExtraKind.Crop] = 0,
    };

    /// <summary>The uncrop recipe view.crop's rollback uses when it is not the pinned one (only the undo can be); null until the pass says.</summary>
    static readonly int? RollbackUncropPinned = null;

    /// <summary>Recipes that crashed or hung SOLIDWORKS, with the run that found it: never asked again.</summary>
    static readonly Dictionary<(ViewExtraKind Kind, int Index), string> Crashed = new Dictionary<(ViewExtraKind, int), string>
    {
        // Not a crash: it opened SOLIDWORKS' interactive Crop View command and left it open, so nothing could run after it.
        [(ViewExtraKind.Uncrop, 1)] = "run 20261202-153905-188: it opened the interactive Crop View command and left it open",
    };

    /// <summary>
    /// What SOLIDWORKS 2027 cannot do, with why and the issue: a kind by its wire name (auxiliary, break, crop, uncrop), or
    /// an option (label, flip, aligned_false, gap_mm, or a break style's wire name). Filled by Task 8.
    /// </summary>
    static readonly Dictionary<string, string> Gaps = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["label"] = "SOLIDWORKS 2027 SP0 does not read back the arrow label asked: an aligned view asked for B reads none, and A reads back only as its own next label (12.E diagnostic pass, #91)",
        ["flip"] = "SOLIDWORKS 2027 SP0 turns a flipped auxiliary view, but IView.FlipView reads false, so the flip cannot be read back (12.E diagnostic pass, #92)",
        ["gap_mm"] = "SOLIDWORKS 2027 SP0 gives no way to measure the break gap's unit: a broken view's drawn geometry does not read (12.E diagnostic pass, #93)",
        ["crop"] = "SOLIDWORKS 2027 SP0 crops a view, but nothing takes a crop off again (deleting the profile, cropping with nothing selected, undo), so a crop cannot be rolled back (12.E diagnostic pass, #94)",
        ["uncrop"] = "SOLIDWORKS 2027 SP0 has no call that takes a crop off: deleting the profile and undo leave it cropped, and cropping with nothing selected opens the interactive Crop View command (12.E diagnostic pass, #94)",
    };

    /// <summary>The sign an unflipped auxiliary view's facing takes against the side it is put on: 1 toward it, -1 away, 0 not checked. Pinned by the pass.</summary>
    public static readonly int AuxiliaryFacesSide = 1;

    /// <summary>True once the pass has seen an auxiliary view's arrow label (IProjectionArrow.GetLabel) read back as it was asked.</summary>
    public static readonly bool LabelReadsBack = false;

    /// <summary>True when swBreakLineVertical shortens a view along the sheet's x. Pinned by the pass.</summary>
    public static readonly bool VerticalLinesShortenX = true;

    /// <summary>True when IView.BreakLineGap is sheet metres; false when it is model metres, drawn at the view's scale. Pinned by the pass.</summary>
    public static readonly bool GapOnSheet = true;

    /// <summary>
    /// False: on SOLIDWORKS 2027 SP0 a broken view's IView.GetPolylines5 and IView.GetOutline do not show the model with its band
    /// left out (four fragments for a horizontal break, nothing for a vertical one; 12.E diagnostic pass). So a break is checked
    /// by IsBroken and its read-back line, not by what the view draws (plan 12.E, deviation 7).
    /// </summary>
    public static readonly bool BrokenViewDrawsReadable = false;

    static string[] Candidates(ViewExtraKind kind) => kind switch
    {
        ViewExtraKind.Auxiliary => AuxiliaryCandidates,
        ViewExtraKind.Break => BreakCandidates,
        ViewExtraKind.Crop => CropCandidates,
        _ => UncropCandidates,
    };

    public static int Count(ViewExtraKind kind) => Candidates(kind).Length;

    public static string Say(ViewExtraKind kind, int index) => $"{WireNames.ForEnum(kind)} recipe {index}: {Candidates(kind)[index]}";

    /// <summary>The recipes to try for a kind, in order: none for a gap, the pinned one, or every candidate that has not crashed.</summary>
    public static IReadOnlyList<int> For(ViewExtraKind kind)
    {
        if (Gap(kind) != null) return Array.Empty<int>();
        if (Pinned.TryGetValue(kind, out int pinned)) return new[] { pinned };
        return Enumerable.Range(0, Count(kind)).Where(i => !Crashed.ContainsKey((kind, i))).ToList();
    }

    /// <summary>The one recipe an operation uses for a kind (the first of <see cref="For"/>); null when 2027 cannot do it.</summary>
    public static int? Use(ViewExtraKind kind) => For(kind).Count > 0 ? For(kind)[0] : (int?)null;

    /// <summary>
    /// The uncrop recipe view.crop's rollback uses: the one pinned for rollbacks (the undo, when only it takes a crop off),
    /// else the uncrop recipe; null when no crop can be taken off.
    /// </summary>
    public static int? RollbackUncrop() => RollbackUncropPinned ?? (Gap(ViewExtraKind.Uncrop) != null ? null : Use(ViewExtraKind.Uncrop));

    /// <summary>Why 2027 cannot do a kind, naming its issue; null when it can.</summary>
    public static string? Gap(ViewExtraKind kind) => Gaps.TryGetValue(WireNames.ForEnum(kind), out var gap) ? gap : null;

    /// <summary>Why 2027 cannot do an option, naming its issue; null when it can.</summary>
    public static string? OptionGap(string option) => Gaps.TryGetValue(option, out var gap) ? gap : null;

    /// <summary>Why diag.view_extras may not try a recipe; null when it may.</summary>
    public static string? Refusal(ViewExtraKind kind, int index)
    {
        if (index < 0 || index >= Count(kind)) return $"{WireNames.ForEnum(kind)} recipe is 0 to {Count(kind) - 1}, not {index}";
        return Crashed.TryGetValue((kind, index), out var run) ? $"{Say(kind, index)} crashed or hung SOLIDWORKS ({run}) and is never asked again" : null;
    }

    /// <summary>swBreakLineOrientation_e for a break that shortens the view this way: swBreakLineVertical (2) or swBreakLineHorizontal (1).</summary>
    public static int Lines(BreakOrientation orientation) => (orientation == BreakOrientation.Horizontal) == VerticalLinesShortenX ? 2 : 1;

    /// <summary>The orientation a break line's swBreakLineOrientation_e shortens; null for a number SOLIDWORKS does not use.</summary>
    public static BreakOrientation? OrientationOf(int lines) => lines switch
    {
        2 => VerticalLinesShortenX ? BreakOrientation.Horizontal : BreakOrientation.Vertical,
        1 => VerticalLinesShortenX ? BreakOrientation.Vertical : BreakOrientation.Horizontal,
        _ => null,
    };

    /// <summary>swBreakLineStyle_e for a style.</summary>
    public static int Style(BreakStyle style) => style switch
    {
        BreakStyle.Straight => 1,
        BreakStyle.Zigzag => 2,
        BreakStyle.Curve => 3,
        _ => 4,
    };

    /// <summary>The style a swBreakLineStyle_e names; null for jagged (5) and anything else, which the add-in does not name.</summary>
    public static BreakStyle? StyleOf(int style) => style switch
    {
        1 => BreakStyle.Straight,
        2 => BreakStyle.Zigzag,
        3 => BreakStyle.Curve,
        4 => BreakStyle.SmallZigzag,
        _ => null,
    };

    /// <summary>
    /// A band's end (model mm along the view's axis) as a position SOLIDWORKS takes in <paramref name="frame"/>: 0, sheet
    /// metres; 1, the view's own sketch (metres about its position, at model size; ViewCutGeometry.ToViewSketch); 2, model
    /// metres along the axis.
    /// </summary>
    public static double ToSolidWorks(int frame, double modelMm, ViewTransform t, BreakOrientation orientation, SheetPoint position)
    {
        bool horizontal = orientation == BreakOrientation.Horizontal;
        double sheet = modelMm * t.Scale + (horizontal ? t.TxMm : t.TyMm);
        double origin = horizontal ? position.X : position.Y;
        return frame switch
        {
            0 => sheet / 1000,
            1 => (sheet - origin) / t.Scale / 1000,
            _ => modelMm / 1000,
        };
    }

    /// <summary>A position SOLIDWORKS gives in <paramref name="frame"/>, as model mm along the view's axis (the inverse of <see cref="ToSolidWorks"/>).</summary>
    public static double FromSolidWorks(int frame, double raw, ViewTransform t, BreakOrientation orientation, SheetPoint position)
    {
        bool horizontal = orientation == BreakOrientation.Horizontal;
        double offset = horizontal ? t.TxMm : t.TyMm;
        double origin = horizontal ? position.X : position.Y;
        double sheet = frame switch
        {
            0 => raw * 1000,
            1 => origin + raw * 1000 * t.Scale,
            _ => raw * 1000 * t.Scale + offset,
        };
        return (sheet - offset) / t.Scale;
    }

    /// <summary>A gap as SOLIDWORKS holds it (IView.BreakLineGap, metres), as drawn on the sheet, mm.</summary>
    public static double GapMm(double raw, double scale) => GapOnSheet ? raw * 1000 : raw * 1000 * scale;

    /// <summary>A gap drawn on the sheet, mm, as IView.BreakLineGap takes it.</summary>
    public static double GapRaw(double gapMm, double scale) => GapOnSheet ? gapMm / 1000 : gapMm / scale / 1000;

    /// <summary>SOLIDWORKS' answer to a crop (swCropViewErrors_e), in words.</summary>
    public static string CropAnswer(int? answer) => answer switch
    {
        null => "nothing could be drawn or selected",
        0 => "swCropViewErrors_Unknown",
        CropNoError => "no error",
        2 => "it cannot crop a detail or broken view",
        3 => "it cannot unfold the view",
        4 => "the profile is not one it takes",
        _ => $"answer {answer}",
    };
}
