using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwAgent.AddIn.Core;

/// <summary>
/// Equations as SOLIDWORKS holds them ("target" = expression), without SOLIDWORKS (design 1123, Equations; plan 9.C):
/// building one from its target and expression, splitting one back, comparing two as SOLIDWORKS may respace them, and
/// finding the names an expression uses.
/// </summary>
public static class EquationText
{
    static readonly Regex Held = new Regex("^\\s*\"([^\"]+)\"\\s*=\\s*(.*?)\\s*$", RegexOptions.Singleline);
    static readonly Regex Quoted = new Regex("\"([^\"]*)\"");

    /// <summary>"target" = expression. The add-in writes the left side, so the agent never quotes it.</summary>
    public static string Build(string target, string expression) => $"\"{target.Trim()}\" = {expression.Trim()}";

    /// <summary>The unquoted left side and the right side of a held equation; false for text that is not "name" = something.</summary>
    public static bool TrySplit(string text, out string target, out string expression)
    {
        var m = Held.Match(text ?? "");
        target = m.Success ? m.Groups[1].Value.Trim() : "";
        expression = m.Success ? m.Groups[2].Value : "";
        return m.Success && target.Length > 0;
    }

    /// <summary>The target of a held equation, or "" when it has none.</summary>
    public static string TargetOf(string text) => TrySplit(text, out string target, out _) ? target : "";

    public static bool SameTarget(string a, string b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when two equations say the same: equal once whitespace outside quotes is dropped, case not mattering. SOLIDWORKS
    /// may respace an equation it stores. Measured on 2027 (plan 9.C's live run, case 12): it holds the text as the add-in
    /// writes it ("Width" = 40mm), spacing and case kept; Same stays tolerant in case another release respaces it.
    /// </summary>
    public static bool Same(string a, string b) => string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);

    static string Normal(string text)
    {
        var sb = new StringBuilder();
        bool quoted = false;
        foreach (char c in text ?? "")
        {
            if (c == '"') quoted = !quoted;
            if (!quoted && char.IsWhiteSpace(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Every quoted name an expression uses (global variables, dimensions, features), in order, each once.</summary>
    public static IReadOnlyList<string> Names(string expression) =>
        Quoted.Matches(expression ?? "").Cast<Match>().Select(m => m.Groups[1].Value.Trim()).Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>True when the expression uses the name <paramref name="name"/> ("Width"), whole and in any case.</summary>
    public static bool Uses(string expression, string name) => Names(expression).Any(n => SameTarget(n, name));

    /// <summary>A dimension's full name has an @ (D1@Boss-Extrude1); a global variable's or a feature's has none.</summary>
    public static bool IsDimension(string target) => (target ?? "").IndexOf('@') >= 0;

    /// <summary>Why a target cannot be written, or null when it can: it is empty, or holds a quote or an equals sign.</summary>
    public static string? Problem(string? target)
    {
        string t = (target ?? "").Trim();
        if (t.Length == 0) return "is empty: give a global variable's name or a dimension's full name";
        if (t.IndexOf('"') >= 0) return "holds a quote: give the name without quotes, and the add-in quotes it";
        if (t.IndexOf('=') >= 0) return "holds '=': give only the left side's name, and the right side as expression";
        return null;
    }

    /// <summary>"suppressed" or "unsuppressed" for a suppression's expression, else null.</summary>
    public static string? State(string expression)
    {
        string e = (expression ?? "").Trim().Trim('"').Trim();
        if (string.Equals(e, "suppressed", StringComparison.OrdinalIgnoreCase)) return "suppressed";
        if (string.Equals(e, "unsuppressed", StringComparison.OrdinalIgnoreCase)) return "unsuppressed";
        return null;
    }
}

/// <summary>
/// SOLIDWORKS' bare equation values in mm and degrees (design 1123, Units): a length in the document's length unit, an
/// angle in the equation manager's angle unit. ft_in is read as feet; that is not measured.
/// </summary>
public static class EquationUnits
{
    static readonly Dictionary<string, double> MmPer = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["mm"] = 1, ["cm"] = 10, ["m"] = 1000, ["in"] = 25.4, ["ft"] = 304.8, ["ft_in"] = 304.8,
        ["angstrom"] = 1e-7, ["nm"] = 1e-6, ["um"] = 1e-3, ["mil"] = 0.0254, ["uin"] = 2.54e-5,
    };

    public static double ToMm(double value, string unit) =>
        MmPer.TryGetValue(unit ?? "", out double f) ? value * f : throw new ArgumentException($"unknown length unit '{unit}'", nameof(unit));

    public static double ToDeg(double value, string unit) => unit switch
    {
        "deg" => value,
        "rad" => value * 180 / Math.PI,
        _ => throw new ArgumentException($"unknown angle unit '{unit}'", nameof(unit)),
    };
}
