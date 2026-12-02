using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SwAgent.AddIn.Core;

/// <summary>A number read from a table cell: its value in mm, the decimals it was read to, and the tolerance those allow, mm.</summary>
public sealed class CellNumber
{
    public CellNumber(double mm, double toleranceMm, int decimals)
    {
        Mm = mm;
        ToleranceMm = toleranceMm;
        Decimals = decimals;
    }

    public double Mm { get; }

    public double ToleranceMm { get; }

    public int Decimals { get; }

    public override string ToString() => FormattableString.Invariant($"{Mm:0.####} mm (±{ToleranceMm:0.#####})");
}

/// <summary>
/// Reads numbers from a drawing table's cells (design 1142, Reading numbers; plan 12.F). Cells are text in the drawing's
/// unit and precision (25.00, Ø10 THRU, &lt;MOD-DIAM&gt;6.0 THRU ALL), so a check compares numbers, never strings. A
/// number's tolerance is half a unit in the last place it shows, or in the place the table's precision gives when that is
/// finer (trailing zeros suppressed). The unit is SOLIDWORKS' swLengthUnit_e, written out because Core does not see the
/// interop; feet-and-inches text is not read.
/// </summary>
public static class TableCells
{
    static readonly Regex Number = new Regex(@"[-+−]?(\d+([.,]\d*)?|[.,]\d+)", RegexOptions.CultureInvariant);

    static readonly string[] DiameterMarks = { "Ø", "⌀", "ø", "<MOD-DIAM>", "%%c", "%%C" };

    /// <summary>Millimetres in one unit of swLengthUnit_e; null for feet-and-inches (5) and any number SOLIDWORKS does not use.</summary>
    public static double? MmPer(int swLengthUnit) => swLengthUnit switch
    {
        0 => 1,
        1 => 10,
        2 => 1000,
        3 => 25.4,
        4 => 304.8,
        6 => 1e-7,
        7 => 1e-6,
        8 => 1e-3,
        9 => 0.0254,
        10 => 25.4e-6,
        _ => null,
    };

    /// <summary>The first number in <paramref name="text"/>, in mm, read to the decimals it shows or to <paramref name="precision"/> when that is more; null when it has none or the unit is not read.</summary>
    public static CellNumber? Read(string? text, int swLengthUnit, int precision = 0)
    {
        if (string.IsNullOrWhiteSpace(text) || !(MmPer(swLengthUnit) is double per)) return null;
        var m = Number.Match(text);
        if (!m.Success) return null;
        string s = m.Value.Replace('−', '-').Replace(',', '.');
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) return null;
        int dot = s.IndexOf('.');
        int shown = dot < 0 ? 0 : s.Length - dot - 1;
        int decimals = Math.Max(shown, Math.Max(0, precision));
        return new CellNumber(value * per, 0.5 * Math.Pow(10, -decimals) * per, decimals);
    }

    /// <summary>A size cell's diameter (Ø10 THRU, &lt;MOD-DIAM&gt;6.0 THRU ALL), mm: the number after its diameter mark, or its first number when it has none.</summary>
    public static CellNumber? Diameter(string? text, int swLengthUnit)
    {
        if (text == null) return null;
        foreach (var mark in DiameterMarks)
        {
            int at = text.IndexOf(mark, StringComparison.Ordinal);
            if (at >= 0) return Read(text.Substring(at + mark.Length), swLengthUnit);
        }
        return Read(text, swLengthUnit);
    }

    /// <summary>Whether <paramref name="read"/> is <paramref name="expectedMm"/> to the digits it was read to (and 1e-6 mm for arithmetic).</summary>
    public static bool Matches(CellNumber read, double expectedMm) => Math.Abs(read.Mm - expectedMm) <= read.ToleranceMm + 1e-6;
}
