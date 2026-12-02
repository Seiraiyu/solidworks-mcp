using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>An equation of a fake document (plan 9.C): its text in every configuration, and in those it was set in alone.</summary>
sealed class FakeEquation
{
    /// <summary>Its text in every configuration not in <see cref="In"/>; null when it applies only in those.</summary>
    public string? Text { get; set; }

    /// <summary>Its text in the configurations it was set in alone.</summary>
    public Dictionary<string, string> In { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public bool Global { get; set; }

    /// <summary>What the last solve gave it in the active configuration, in the document's unit (degrees for an angle).</summary>
    public double? Value { get; set; }

    public string? Error { get; set; }

    public string? TextIn(string configuration) => In.TryGetValue(configuration, out string? t) ? t : Text;
}

/// <summary>
/// A fake document's equation manager (plan 9.C). SolveEquations evaluates the active configuration's equations in order
/// with a small evaluator: numbers with mm, in or deg (a bare number is in the document's unit, except after * or /),
/// quoted global variables, and + - * / from left to right. It drives dimensions by their full names. Lengths are held in
/// mm, and values are reported in the document's unit, as SOLIDWORKS reports them.
/// </summary>
sealed partial class FakeDocument
{
    static readonly Regex EquationToken = new Regex("\\s*(\"[^\"]*\"|[0-9]+(?:\\.[0-9]+)?(?:mm|in|deg)?|[-+*/])\\s*");

    public List<FakeEquation> EquationList { get; } = new List<FakeEquation>();

    /// <summary>Every call: "add i text [configurations]", "set i text [configurations]", "delete i", "solve".</summary>
    public List<string> EquationCalls { get; } = new List<string>();

    public string LengthUnit { get; set; } = "mm";

    public string AngleUnit { get; set; } = "deg";

    /// <summary>The external file the equations are linked to, or null.</summary>
    public string? EquationFile { get; set; }

    /// <summary>When set, AddEquation and SetEquation refuse a text containing it (-1) and change nothing.</summary>
    /// <remarks>They also refuse a list of configurations that leaves out the active one, as SOLIDWORKS 2027 does (plan 9.C's live probe).</remarks>
    public string? EquationRefused { get; set; }

    /// <summary>When true, writes and deletes answer success and change nothing (SOLIDWORKS ignoring them).</summary>
    public bool EquationsIgnored { get; set; }

    /// <summary>When true, solving gives each equation its value but drives no dimension.</summary>
    public bool EquationsDriveNothing { get; set; }

    /// <summary>A dimension's value in a configuration that is not active, by "full name/configuration", mm or degrees.</summary>
    public Dictionary<string, double> DimensionIn { get; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

    double MmPerLengthUnit => EquationUnits.ToMm(1, LengthUnit);

    /// <summary>An equation as the document holds it: in every configuration, or only in those named in <paramref name="only"/>.</summary>
    public FakeEquation AddEquationText(string text, bool global = false, string[]? only = null)
    {
        var e = new FakeEquation { Text = only == null ? text : null, Global = global };
        foreach (string c in only ?? new string[0]) e.In[c] = text;
        EquationList.Add(e);
        return e;
    }

    public EquationTable Equations() => new EquationTable(
        EquationList.Select((e, i) => new EquationFacts(i, e.TextIn(Active) ?? e.In.Values.First(), e.Global, e.Value, e.In.Count == 0, e.TextIn(Active) == null, e.Error)).ToList(),
        LengthUnit, AngleUnit, EquationFile);

    public int AddEquation(int index, string text, IReadOnlyList<string>? configurations)
    {
        EquationCalls.Add($"add {index} {text}{Scope(configurations)}");
        if (EquationRefused != null && text.Contains(EquationRefused)) return -1;
        if (configurations != null && !configurations.Contains(Active)) return -1;
        if (EquationsIgnored) return EquationList.Count;
        string target = EquationText.TargetOf(text);
        var e = new FakeEquation { Text = configurations == null ? text : null, Global = !EquationText.IsDimension(target) && FeatureByName(target) == null };
        if (configurations != null)
        {
            foreach (string c in configurations) e.In[c] = text;
        }
        int at = index < 0 || index > EquationList.Count ? EquationList.Count : index;
        EquationList.Insert(at, e);
        Document.Dirty = true;
        return at;
    }

    public int SetEquation(int index, string text, IReadOnlyList<string>? configurations)
    {
        EquationCalls.Add($"set {index} {text}{Scope(configurations)}");
        if (EquationRefused != null && text.Contains(EquationRefused)) return -1;
        if (configurations != null && !configurations.Contains(Active)) return -1;
        if (EquationsIgnored) return 1;
        var e = EquationList[index];
        if (configurations == null)
        {
            e.Text = text;
            e.In.Clear();
        }
        else
        {
            foreach (string c in configurations) e.In[c] = text;
        }
        Document.Dirty = true;
        return 1;
    }

    public int DeleteEquation(int index)
    {
        EquationCalls.Add($"delete {index}");
        if (EquationsIgnored) return 1;
        EquationList.RemoveAt(index);
        Document.Dirty = true;
        return 1;
    }

    public int SolveEquations()
    {
        EquationCalls.Add("solve");
        var globals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in EquationList)
        {
            e.Value = null;
            e.Error = null;
            string? text = e.TextIn(Active);
            if (text == null || !EquationText.TrySplit(text, out string target, out string expression)) continue;
            if (EquationText.State(expression) != null) continue;
            var d = e.Global ? null : FindDimension(target);
            bool angle = d?.Kind == DimensionKind.Angle;
            double? value = Evaluate(expression, globals, angle, out string? error);
            if (value == null)
            {
                e.Error = error;
                continue;
            }
            if (e.Global) globals[target] = value.Value;
            else if (d == null)
            {
                e.Error = $"there is no dimension {target}";
                continue;
            }
            else if (!EquationsDriveNothing) d.Value = value.Value;
            e.Value = angle ? value.Value : value.Value / MmPerLengthUnit;
        }
        return 1;
    }

    public DimensionReading? DimensionNamed(string fullName, string? configuration)
    {
        var d = FindDimension(fullName);
        if (d == null) return null;
        double value = configuration != null && configuration != Active && DimensionIn.TryGetValue($"{d.FullName}/{configuration}", out double v) ? v : d.Value;
        return new DimensionReading(value, d.Kind == DimensionKind.Angle);
    }

    FakeDimension? FindDimension(string fullName) =>
        Sketches.SelectMany(s => s.Dimensions).Concat(FeatureDimensions).FirstOrDefault(d => string.Equals(d.FullName, fullName, StringComparison.OrdinalIgnoreCase));

    static string Scope(IReadOnlyList<string>? configurations) => configurations == null ? "" : " [" + string.Join(", ", configurations) + "]";

    /// <summary>Lengths in mm, angles in degrees; null with why when the expression cannot be read or names an unknown variable.</summary>
    double? Evaluate(string expression, Dictionary<string, double> globals, bool angle, out string? error)
    {
        error = null;
        double? result = null;
        char op = '+';
        int at = 0;
        foreach (Match m in EquationToken.Matches(expression))
        {
            if (m.Index != at) break;
            at = m.Index + m.Length;
            string t = m.Groups[1].Value;
            if (t.Length == 1 && "+-*/".IndexOf(t[0]) >= 0)
            {
                op = t[0];
                continue;
            }
            double v;
            if (t.StartsWith("\"", StringComparison.Ordinal))
            {
                string name = t.Trim('"');
                if (!globals.TryGetValue(name, out v))
                {
                    error = $"unknown global variable \"{name}\"";
                    return null;
                }
            }
            else
            {
                string unit = t.EndsWith("mm", StringComparison.Ordinal) ? "mm" : t.EndsWith("in", StringComparison.Ordinal) ? "in" : t.EndsWith("deg", StringComparison.Ordinal) ? "deg" : "";
                v = double.Parse(t.Substring(0, t.Length - unit.Length), CultureInfo.InvariantCulture);
                if (unit == "in") v *= 25.4;
                else if (unit == "" && !angle && op != '*' && op != '/') v *= MmPerLengthUnit;
            }
            result = result == null ? v : op switch { '+' => result + v, '-' => result - v, '*' => result * v, _ => result / v };
        }
        if (at != expression.Length || result == null)
        {
            error = $"cannot read '{expression}'";
            return null;
        }
        return result;
    }
}
