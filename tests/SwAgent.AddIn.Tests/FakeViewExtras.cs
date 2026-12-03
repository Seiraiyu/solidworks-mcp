using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Auxiliary, broken and cropped views in the fake drawing (plan 12.E), as SOLIDWORKS is expected to make them and the
/// extras live suite proves. An auxiliary view looks square to its edge from the side it is put on (away when flipped)
/// and sits on its projection line when aligned. A break leaves its band out and closes up to the gap. A crop draws only
/// what lies inside its profile. Each way SOLIDWORKS can fail or answer wrongly is a flag the tests set.
/// </summary>
sealed partial class FakeDrawing
{
    /// <summary>When true, AuxiliaryView makes nothing.</summary>
    public bool AuxiliaryFails { get; set; }

    /// <summary>When true, an auxiliary view faces 1° out of its parent's plane.</summary>
    public bool AuxiliaryTilts { get; set; }

    /// <summary>When true, an auxiliary view's arrow reads no label.</summary>
    public bool AuxiliaryLosesLabel { get; set; }

    /// <summary>The template's break gap, sheet mm, for a view given none.</summary>
    public double TemplateGapMm { get; set; } = 10;

    /// <summary>When true, Break makes nothing.</summary>
    public bool BreakFails { get; set; }

    /// <summary>When true, a break reads as made, but the view draws what it drew.</summary>
    public bool BreakDrawsWhole { get; set; }

    /// <summary>When true, a break's line reads 1 mm (model) off where it was asked.</summary>
    public bool BreakLandsOff { get; set; }

    /// <summary>When true, Unbreak takes nothing out.</summary>
    public bool UnbreakFails { get; set; }

    /// <summary>SOLIDWORKS' answer to a crop: no error unless a test sets another.</summary>
    public int CropAnswerGiven { get; set; } = ViewExtraRecipes.CropNoError;

    /// <summary>When true, a crop reads as made, but the view draws what it drew.</summary>
    public bool CropDrawsWhole { get; set; }

    /// <summary>When true, Uncrop takes nothing off.</summary>
    public bool UncropFails { get; set; }

    /// <summary>The recipe each call was asked with, in order: "auxiliary 0", "break 2", "crop 1", "uncrop 0".</summary>
    public List<string> Recipes { get; } = new List<string>();

    public string? AuxiliaryView(string parent, object edge, SheetPoint at, bool aligned, string label, bool flip, int recipe)
    {
        Calls.Add($"auxiliary {parent} {label}");
        Recipes.Add($"auxiliary {recipe}");
        // SOLIDWORKS can leave its Auxiliary View command open whether or not it made a view (#100).
        if (AuxiliaryLeavesCommand != null && Sw != null) Sw.OpenCommandTitle = AuxiliaryLeavesCommand;
        if (AuxiliaryFails || CreateFails) return null;
        var p = View(parent);
        var sheet = Sheets.Single(s => s.Views.Contains(p));
        if (p.Transform == null || !(edge is FakeEntity e) || e.Info.Origin == null || e.Info.Axis == null) return null;
        var sight = ViewExtrasGeometry.Sight(p.Transform, e.Info.Origin, e.Info.Axis, at);
        if (sight == null) return null;
        var parentRight = ViewGeometry.Right(p.Transform);
        var parentUp = ViewGeometry.Up(p.Transform);
        var parentFacing = ViewGeometry.Facing(p.Transform);
        var along = new Vector3(
            sight.AlongX * parentRight.X + sight.AlongY * parentUp.X,
            sight.AlongX * parentRight.Y + sight.AlongY * parentUp.Y,
            sight.AlongX * parentRight.Z + sight.AlongY * parentUp.Z);
        // Third angle: the parent's front is drawn back toward the parent, along -Off (along +Off when flipped).
        var back = flip ? parentFacing : Times(parentFacing, -1);
        var right = Plus(Times(along, sight.AlongX), Times(back, sight.OffX));
        var up = Plus(Times(along, sight.AlongY), Times(back, sight.OffY));
        // It faces the side it was put on, or away from it, as 12.E's pass pinned (toward it until then); the other way when flipped.
        int sign = ViewExtraRecipes.AuxiliaryFacesSide == 0 ? 1 : ViewExtraRecipes.AuxiliaryFacesSide;
        var facing = Times(sight.Side, flip ? -sign : sign);
        if (AuxiliaryTilts) facing = Plus(facing, Times(parentFacing, Math.Tan(Math.PI / 180)));
        var facts = new ViewFacts
        {
            Name = "Drawing View" + ++_views, Sheet = sheet.Facts.Name, Type = ViewType.Auxiliary, Model = p.Facts.Model, Configuration = p.Facts.Configuration,
            Parent = parent, Scale = new ScaleRatio(p.Facts.Scale.Numerator, p.Facts.Scale.Denominator), SheetScale = p.Facts.SheetScale, Display = p.Facts.Display,
        };
        var view = new FakeView(facts, p.Model, null) { Auxiliary = new AuxiliaryFacts { Label = AuxiliaryLosesLabel ? null : label, Flipped = flip, Alignment = aligned ? 0 : 1 } };
        Place(view, right, up, facing, new SheetPoint(at.X + LandsOffByMm, at.Y), p.Transform.Scale);
        if (aligned)
        {
            // SOLIDWORKS keeps an aligned view on its projection line: it slides along the edge until the edge's middle lines up.
            var b = ViewGeometry.ToSheet(view.Transform!, e.Info.Origin);
            double slide = (b.X - sight.Middle.X) * sight.AlongX + (b.Y - sight.Middle.Y) * sight.AlongY;
            Shift(view, -slide * sight.AlongX, -slide * sight.AlongY);
        }
        sheet.Views.Add(view);
        AfterCreate?.Invoke(view);
        if (AuxiliaryLeavesCommand != null && Sw != null) Sw.OpenCommandTitle = AuxiliaryLeavesCommand;
        return facts.Name;
    }

    public AuxiliaryFacts? ReadAuxiliary(string view) => AllViews.FirstOrDefault(v => v.Facts.Name == view)?.Auxiliary;

    public bool Break(string view, BreakSpec spec)
    {
        Calls.Add(FormattableString.Invariant($"break {view} {spec.FromMm}..{spec.ToMm}"));
        Recipes.Add($"break {spec.Frame}");
        if (BreakFails) return false;
        var v = View(view);
        if (v.Transform == null || v.Model?.ExactBox == null) return false;
        if (spec.GapRaw is double raw) v.BreakGapRaw = raw;
        double gap = ViewExtraRecipes.GapMm(BreakGap(view), v.Transform.Scale);
        double off = BreakLandsOff ? 1 : 0;
        v.Breaks.Add(new BreakLineFacts
        {
            Orientation = ViewExtraRecipes.Lines(spec.Orientation), Style = ViewExtraRecipes.Style(spec.Style),
            Position1 = ViewExtraRecipes.ToSolidWorks(spec.Frame, spec.FromMm + off, v.Transform, spec.Orientation, v.Facts.Position),
            Position2 = ViewExtraRecipes.ToSolidWorks(spec.Frame, spec.ToMm + off, v.Transform, spec.Orientation, v.Facts.Position),
        });
        v.Facts.Broken = true;
        if (!BreakDrawsWhole)
        {
            var full = ViewGeometry.Project(v.Transform, v.Model.ExactBox);
            var (lo, hi) = ViewExtrasGeometry.BandOnSheet(v.Transform, spec.Orientation, spec.FromMm, spec.ToMm);
            v.Drawn = spec.Orientation == BreakOrientation.Horizontal
                ? Outline(v, new SheetBox { Min = full.Min, Max = new SheetPoint(lo, full.Max.Y) }, new SheetBox { Min = new SheetPoint(lo + gap, full.Min.Y), Max = new SheetPoint(lo + gap + full.Max.X - hi, full.Max.Y) })
                : Outline(v, new SheetBox { Min = full.Min, Max = new SheetPoint(full.Max.X, lo) }, new SheetBox { Min = new SheetPoint(full.Min.X, lo + gap), Max = new SheetPoint(full.Max.X, lo + gap + full.Max.Y - hi) });
        }
        return true;
    }

    public IReadOnlyList<BreakLineFacts> BreakLines(string view) => View(view).Breaks.ToList();

    public double BreakGap(string view)
    {
        var v = View(view);
        return v.BreakGapRaw ?? ViewExtraRecipes.GapRaw(TemplateGapMm, v.Transform?.Scale ?? 1);
    }

    public void SetBreakGap(string view, double raw) => View(view).BreakGapRaw = raw;

    public bool Unbreak(string view)
    {
        Calls.Add($"unbreak {view}");
        if (UnbreakFails) return false;
        var v = View(view);
        v.Breaks.Clear();
        v.Facts.Broken = false;
        v.Drawn = null;
        return true;
    }

    public int? Crop(string view, CropProfile profile, int recipe)
    {
        Calls.Add($"crop {view}");
        Recipes.Add($"crop {recipe}");
        Sketched.Add(profile.Centre != null ? FormattableString.Invariant($"circle {profile.Centre} {profile.RadiusMm:0.###}") : $"rectangle {profile.CornerA} {profile.CornerB}");
        if (CropAnswerGiven != ViewExtraRecipes.CropNoError) return CropAnswerGiven;
        var v = View(view);
        if (v.Transform == null || v.Model?.ExactBox == null) return null;
        var full = ViewGeometry.Project(v.Transform, v.Model.ExactBox);
        // What it keeps: a square inside the circle (corners at 0.99 of its radius), or the rectangle, cut to what it drew.
        var inside = profile.Centre is SheetPoint c
            ? ViewExtrasGeometry.CircleBox(c, profile.RadiusMm * 0.7)
            : ViewExtrasGeometry.Span(profile.CornerA!, profile.CornerB!);
        var kept = new SheetBox
        {
            Min = new SheetPoint(Math.Max(full.Min.X, inside.Min.X), Math.Max(full.Min.Y, inside.Min.Y)),
            Max = new SheetPoint(Math.Min(full.Max.X, inside.Max.X), Math.Min(full.Max.Y, inside.Max.Y)),
        };
        v.Facts.Cropped = true;
        v.Crop = profile;
        if (!CropDrawsWhole) v.Drawn = Outline(v, kept);
        return ViewExtraRecipes.CropNoError;
    }

    /// <summary>The command SOLIDWORKS leaves open after an auxiliary view is made (12.E's extras live run), or null for none.</summary>
    public string? AuxiliaryLeavesCommand { get; set; }

    /// <summary>The end-command recipe that closes it; any recipe when null.</summary>
    public int? EndCommandCloses { get; set; }

    /// <summary>Each end-command recipe asked, in order.</summary>
    public List<int> EndCommands { get; } = new List<int>();

    public void EndCommand(string view, int recipe)
    {
        EndCommands.Add(recipe);
        if ((EndCommandCloses == null || EndCommandCloses == recipe) && Sw != null) Sw.OpenCommandTitle = null;
    }

    /// <summary>The fake's outline is the box around what it draws.</summary>
    public SheetBox? Outline(string view)
    {
        var v = View(view);
        return ViewGeometry.DrawnExtents(Polylines(view), v.Facts.Position, (double)v.Facts.Scale.Numerator / v.Facts.Scale.Denominator);
    }

    public bool Uncrop(string view, int recipe)
    {
        Calls.Add($"uncrop {view}");
        Recipes.Add($"uncrop {recipe}");
        if (UncropFails) return false;
        var v = View(view);
        v.Facts.Cropped = false;
        v.Crop = null;
        v.Drawn = null;
        return true;
    }

    /// <summary>Each box's outline as one closed polyline, in IView.GetPolylines5's numbers: metres about the view's position at its scale.</summary>
    static List<double> Outline(FakeView v, params SheetBox[] boxes)
    {
        var numbers = new List<double>();
        foreach (var box in boxes)
        {
            var corners = new[] { box.Min, new SheetPoint(box.Max.X, box.Min.Y), box.Max, new SheetPoint(box.Min.X, box.Max.Y), box.Min };
            numbers.AddRange(new double[] { 1, 0, 0, 1, 2, 3, 4, 5, corners.Length });
            foreach (var c in corners)
            {
                numbers.Add((c.X - v.Facts.Position.X) / v.Transform!.Scale / 1000);
                numbers.Add((c.Y - v.Facts.Position.Y) / v.Transform.Scale / 1000);
                numbers.Add(0);
            }
        }
        return numbers;
    }

    static Vector3 Plus(Vector3 a, Vector3 b) => new Vector3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    static Vector3 Times(Vector3 v, double by) => new Vector3(v.X * by, v.Y * by, v.Z * by);
}
