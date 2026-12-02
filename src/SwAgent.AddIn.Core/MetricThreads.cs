using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwAgent.AddIn.Core;

/// <summary>An ISO metric thread (ISO 261): its size, major diameter, pitch and tap drill (ISO 2306, class 6H), mm.</summary>
public sealed class MetricThread
{
    public MetricThread(string size, double majorMm, double pitchMm, double tapDrillMm, bool coarse)
    {
        Size = size;
        MajorMm = majorMm;
        PitchMm = pitchMm;
        TapDrillMm = tapDrillMm;
        Coarse = coarse;
    }

    /// <summary>As the table writes it: M8x1.25.</summary>
    public string Size { get; }
    public double MajorMm { get; }
    public double PitchMm { get; }
    public double TapDrillMm { get; }

    /// <summary>The coarse pitch for its diameter, which a size without a pitch (M8) names.</summary>
    public bool Coarse { get; }

    /// <summary>An external thread's minor diameter (ISO 724: d3 = d − 1.226869 P), mm, to 0.001.</summary>
    public double MinorMm => Math.Round(MajorMm - 1.226869 * PitchMm, 3);

    /// <summary>The cylinder the thread goes on: a hole's tap drill, a shaft's major diameter.</summary>
    public double CylinderMm(bool hole) => hole ? TapDrillMm : MajorMm;
}

/// <summary>
/// The ISO metric threads a cosmetic thread can name (design 1135, Cosmetic threads; plan 11.C): ISO 261's coarse sizes
/// from M1.6 to M36 and the common fine ones, as both the ISO and ANSI metric Hole Wizard standards list them. Without
/// SOLIDWORKS: the Hole Wizard's own database cannot be read through the API.
/// </summary>
public static class MetricThreads
{
    /// <summary>How close a cylinder must be to a size's tap drill or major diameter to fit it, mm (design 1135).</summary>
    public const double FitToleranceMm = 0.01;

    public static IReadOnlyList<MetricThread> All { get; } = new List<MetricThread>
    {
        new MetricThread("M1.6x0.35", 1.6, 0.35, 1.25, true),
        new MetricThread("M2x0.4", 2, 0.4, 1.6, true),
        new MetricThread("M2.5x0.45", 2.5, 0.45, 2.05, true),
        new MetricThread("M3x0.5", 3, 0.5, 2.5, true),
        new MetricThread("M3.5x0.6", 3.5, 0.6, 2.9, true),
        new MetricThread("M4x0.7", 4, 0.7, 3.3, true),
        new MetricThread("M5x0.8", 5, 0.8, 4.2, true),
        new MetricThread("M6x1", 6, 1, 5, true),
        new MetricThread("M8x1.25", 8, 1.25, 6.8, true),
        new MetricThread("M8x1", 8, 1, 7, false),
        new MetricThread("M10x1.5", 10, 1.5, 8.5, true),
        new MetricThread("M10x1.25", 10, 1.25, 8.8, false),
        new MetricThread("M10x1", 10, 1, 9, false),
        new MetricThread("M12x1.75", 12, 1.75, 10.2, true),
        new MetricThread("M12x1.5", 12, 1.5, 10.5, false),
        new MetricThread("M12x1.25", 12, 1.25, 10.8, false),
        new MetricThread("M14x2", 14, 2, 12, true),
        new MetricThread("M14x1.5", 14, 1.5, 12.5, false),
        new MetricThread("M16x2", 16, 2, 14, true),
        new MetricThread("M16x1.5", 16, 1.5, 14.5, false),
        new MetricThread("M18x2.5", 18, 2.5, 15.5, true),
        new MetricThread("M20x2.5", 20, 2.5, 17.5, true),
        new MetricThread("M20x1.5", 20, 1.5, 18.5, false),
        new MetricThread("M22x2.5", 22, 2.5, 19.5, true),
        new MetricThread("M24x3", 24, 3, 21, true),
        new MetricThread("M24x2", 24, 2, 22, false),
        new MetricThread("M27x3", 27, 3, 24, true),
        new MetricThread("M30x3.5", 30, 3.5, 26.5, true),
        new MetricThread("M30x2", 30, 2, 28, false),
        new MetricThread("M36x4", 36, 4, 32, true),
    };

    static readonly Regex Pattern = new Regex(@"^m(\d+(?:\.\d+)?)(?:x(\d+(?:\.\d+)?))?$", RegexOptions.CultureInvariant);

    static string Number(string text) => double.Parse(text, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A size as the table writes it (M8x1.25; M8 when it names no pitch), or null when it is not an M size.</summary>
    public static string? Canonical(string? size)
    {
        if (size == null) return null;
        var m = Pattern.Match(size.Replace(" ", "").Replace("×", "x").ToLowerInvariant());
        if (!m.Success) return null;
        string major = Number(m.Groups[1].Value);
        return m.Groups[2].Success ? $"M{major}x{Number(m.Groups[2].Value)}" : $"M{major}";
    }

    /// <summary>The thread a size names (M8x1.25, m8 x 1.25, M8×1.25, or M8 for the coarse pitch), or null.</summary>
    public static MetricThread? Find(string? size)
    {
        string? c = Canonical(size);
        if (c == null) return null;
        return All.FirstOrDefault(t => t.Size == c)
            ?? All.FirstOrDefault(t => t.Coarse && "M" + t.MajorMm.ToString("0.###", CultureInfo.InvariantCulture) == c);
    }

    /// <summary>The threads a cylinder of this diameter takes: a hole by its tap drill, a shaft by its major diameter, to <see cref="FitToleranceMm"/>.</summary>
    public static IReadOnlyList<MetricThread> Fitting(double diameterMm, bool hole) =>
        All.Where(t => Math.Abs(t.CylinderMm(hole) - diameterMm) <= FitToleranceMm).ToList();

    /// <summary>The thread whose cylinder is nearest this diameter.</summary>
    public static MetricThread Nearest(double diameterMm, bool hole) =>
        All.OrderBy(t => Math.Abs(t.CylinderMm(hole) - diameterMm)).First();

    /// <summary>Three sizes near one that is not in the table, by major diameter (coarse first); the three smallest coarse ones when it names no number.</summary>
    public static IReadOnlyList<string> NearestNames(string? size)
    {
        var m = size == null ? Match.Empty : Regex.Match(size, @"\d+(\.\d+)?");
        if (!m.Success) return All.Where(t => t.Coarse).Take(3).Select(t => t.Size).ToList();
        double n = double.Parse(m.Value, CultureInfo.InvariantCulture);
        return All.OrderBy(t => Math.Abs(t.MajorMm - n)).ThenBy(t => t.Coarse ? 0 : 1).Take(3).Select(t => t.Size).ToList();
    }
}
