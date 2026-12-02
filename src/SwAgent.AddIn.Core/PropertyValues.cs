using System;
using System.Globalization;
using System.Text.RegularExpressions;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// Custom property values (design 1123, Custom properties; plan 9.A): how a typed value the agent gives is checked and
/// written, how a value read back is compared with it, and whether a value is a link SOLIDWORKS resolves. No SOLIDWORKS.
/// </summary>
public static class PropertyValues
{
    const string IsoDate = "yyyy-MM-dd";

    static readonly Regex Link = new Regex("\\$PRP(SHEET)?:\"[^\"]*\"|\"[^\"@]+@[^\"]+\"", RegexOptions.CultureInvariant);

    /// <summary>
    /// The text to write for <paramref name="value"/> of <paramref name="type"/>, or null with <paramref name="why"/> when
    /// it is not one: a number in invariant notation (12.5), a date as yyyy-mm-dd, yes or no (written Yes or No). Text is
    /// written exactly as given.
    /// </summary>
    public static string? Normalise(CustomPropertyType type, string value, out string? why)
    {
        why = null;
        string v = value.Trim();
        switch (type)
        {
            case CustomPropertyType.Number:
                if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && !double.IsNaN(n) && !double.IsInfinity(n)) return v;
                why = $"'{value}' is not a number; write it with a point for decimals, for example 12.5";
                return null;
            case CustomPropertyType.Date:
                if (DateTime.TryParseExact(v, IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return v;
                why = $"'{value}' is not a date as yyyy-mm-dd, for example 2026-12-02";
                return null;
            case CustomPropertyType.YesNo:
                if (string.Equals(v, "yes", StringComparison.OrdinalIgnoreCase)) return "Yes";
                if (string.Equals(v, "no", StringComparison.OrdinalIgnoreCase)) return "No";
                why = $"'{value}' is not yes or no";
                return null;
            default:
                return value;
        }
    }

    /// <summary>
    /// True when <paramref name="read"/>, the value SOLIDWORKS gives back, is <paramref name="written"/>: text exactly,
    /// numbers by value (12.5 reads back as 12.500000 on 2027 SP0), dates by day (SOLIDWORKS gives a date back in the
    /// user's format: 2026-12-02 read back as 12/2/2026 on 2027 SP0, plan 9.A's live run), yes/no in any case.
    /// </summary>
    public static bool Same(CustomPropertyType type, string written, string read)
    {
        switch (type)
        {
            case CustomPropertyType.Number:
                return Number(written) is double a && Number(read) is double b && Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(a));
            case CustomPropertyType.Date:
                return Date(written) is DateTime x && Date(read) is DateTime y && x.Date == y.Date;
            case CustomPropertyType.YesNo:
                return string.Equals(written.Trim(), read.Trim(), StringComparison.OrdinalIgnoreCase);
            default:
                return string.Equals(written, read, StringComparison.Ordinal);
        }
    }

    /// <summary>True when the value links another property or something of a model, which SOLIDWORKS resolves.</summary>
    public static bool IsLink(string value) => Link.IsMatch(value);

    static double? Number(string text)
    {
        string t = text.Trim();
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) return n;
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out n)) return n;
        return null;
    }

    static DateTime? Date(string text)
    {
        string t = text.Trim();
        if (DateTime.TryParseExact(t, IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(t, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)) return d;
        if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
        return null;
    }
}
