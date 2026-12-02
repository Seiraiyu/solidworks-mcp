using System;
using System.Collections.Generic;
using System.Globalization;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>
/// Colours as agents write them, #RRGGBB, and as SOLIDWORKS holds an appearance (design 1123, Appearances; plan 9.D):
/// MaterialPropertyValues, nine numbers from 0 to 1 -- red, green, blue, ambient, diffuse, specular, shininess,
/// transparency, emission.
/// </summary>
public static class Colour
{
    /// <summary>How many values SOLIDWORKS' MaterialPropertyValues hold.</summary>
    public const int Count = 9;

    /// <summary>The index of transparency among them.</summary>
    public const int Transparency = 7;

    /// <summary>One step of a channel written as #RRGGBB: what a value read back may differ by.</summary>
    public const double Step = 1.0 / 255;

    /// <summary>Red, green and blue from 0 to 1; invalid_argument naming <paramref name="field"/> for anything but #RRGGBB.</summary>
    public static (double R, double G, double B) Parse(string? text, string field)
    {
        string t = (text ?? "").Trim();
        if (t.Length == 7 && t[0] == '#' && Uri.IsHexDigit(t[1]) &&
            int.TryParse(t.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            return (((rgb >> 16) & 0xFF) / 255.0, ((rgb >> 8) & 0xFF) / 255.0, (rgb & 0xFF) / 255.0);
        }
        throw new SwAgentException(ErrorCode.InvalidArgument, $"{field}: '{text}' is not a colour; write it as #RRGGBB, for example #3366CC",
            new JsonObject { ["field"] = field });
    }

    /// <summary>The colour of SOLIDWORKS' values as #RRGGBB, each channel clamped to 0 to 1 and rounded.</summary>
    public static string Format(IReadOnlyList<double> values) => "#" + Channel(values[0]) + Channel(values[1]) + Channel(values[2]);

    static string Channel(double v) =>
        ((int)Math.Round(Math.Max(0, Math.Min(1, v)) * 255, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture);

    /// <summary>The transparency given, 0 to 1; invalid_argument naming <paramref name="field"/> otherwise.</summary>
    public static double CheckTransparency(double? value, string field)
    {
        if (value == null || double.IsNaN(value.Value) || value.Value < 0 || value.Value > 1)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{field}: give a transparency from 0 (opaque) to 1 (clear), not {value}",
                new JsonObject { ["field"] = field });
        }
        return value.Value;
    }

    /// <summary>A copy of <paramref name="basis"/> with the colour and/or the transparency given replaced; every other value kept.</summary>
    public static double[] With(IReadOnlyList<double> basis, string? colour, double? transparency)
    {
        if (basis.Count < Count) throw new ArgumentException($"an appearance has {Count} values, not {basis.Count}", nameof(basis));
        var v = new double[Count];
        for (int i = 0; i < Count; i++) v[i] = basis[i];
        if (colour != null)
        {
            var (r, g, b) = Parse(colour, "colour");
            v[0] = r;
            v[1] = g;
            v[2] = b;
        }
        if (transparency != null) v[Transparency] = CheckTransparency(transparency, "transparency");
        return v;
    }

    /// <summary>"#3366CC, transparency 0.25".</summary>
    public static string Describe(IReadOnlyList<double> values) =>
        $"{Format(values)}, transparency {values[Transparency].ToString("0.###", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Null when <paramref name="read"/> is <paramref name="expected"/> within one step in red, green, blue and
    /// transparency; otherwise what was read, described, or "no appearance of its own" when nothing was.
    /// </summary>
    public static string? Differs(IReadOnlyList<double> expected, IReadOnlyList<double>? read)
    {
        if (read == null || read.Count < Count) return "no appearance of its own";
        foreach (int i in new[] { 0, 1, 2, Transparency })
        {
            if (Math.Abs(expected[i] - read[i]) > Step + 1e-9) return Describe(read);
        }
        return null;
    }
}
