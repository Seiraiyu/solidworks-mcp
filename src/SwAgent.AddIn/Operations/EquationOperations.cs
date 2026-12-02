using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the equation operations share (design 1123, Equations; plan 9.C): equations as results report them, found by target, solved and checked.</summary>
public static class EquationScopes
{
    /// <summary>Each equation as equation.list reports it.</summary>
    public static List<Equation> Of(ISwDocument doc, EquationTable table) => table.Equations.Select(e => Of(doc, e)).ToList();

    /// <summary>One equation as equation.list reports it: a dimension's value read from the dimension, in mm or degrees.</summary>
    public static Equation Of(ISwDocument doc, EquationFacts e)
    {
        EquationText.TrySplit(e.Text, out string target, out string expression);
        var kind = e.GlobalVariable ? EquationKind.GlobalVariable : EquationText.IsDimension(target) ? EquationKind.Dimension : EquationKind.Suppression;
        var eq = new Equation
        {
            Index = e.Index, Text = e.Text, Kind = kind, Target = target, Expression = expression,
            AllConfigurations = e.AllConfigurations, Suppressed = e.Suppressed, Error = e.Error,
        };
        if (kind == EquationKind.GlobalVariable)
        {
            eq.Value = e.Value;
        }
        else if (kind == EquationKind.Dimension)
        {
            var d = doc.DimensionNamed(target, null);
            eq.Value = d?.Value;
            eq.Unit = d == null ? null : d.Angle ? "deg" : "mm";
        }
        else
        {
            eq.State = EquationText.State(expression);
        }
        return eq;
    }

    /// <summary>The equation for this target, in any case, or null.</summary>
    public static EquationFacts? Find(EquationTable table, string target) =>
        table.Equations.FirstOrDefault(e => EquationText.SameTarget(EquationText.TargetOf(e.Text), target));

    /// <summary>invalid_argument when the equations are linked to an external file: they are listed, not changed (design 1123, Out).</summary>
    public static void RequireNotLinked(EquationTable table, string operation)
    {
        if (table.LinkedFile == null) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{operation}: the equations are linked to the file {table.LinkedFile}; change them there, not through {operation}",
            new JsonObject { ["field"] = "document", ["linked_file"] = table.LinkedFile });
    }

    /// <summary>The index of the equation for this target now; indexes move as equations are added and deleted.</summary>
    public static int IndexOf(ISwDocument doc, string target) =>
        Find(doc.Equations(), target)?.Index ?? throw new SwAgentException(ErrorCode.OperationFailed, $"the equation for {target} is not in the document any more");

    /// <summary>Solves and rebuilds, for an undo step: a rollback leaves the model solved as it was.</summary>
    public static void Resolve(ISwDocument doc)
    {
        doc.SolveEquations();
        doc.Rebuild(false);
    }

    /// <summary>Each dimension an equation applying in the active configuration drives, read now, by the name the equation gives it.</summary>
    public static Dictionary<string, DimensionReading> Driven(ISwDocument doc, EquationTable table)
    {
        var map = new Dictionary<string, DimensionReading>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in table.Equations.Where(e => !e.GlobalVariable && !e.Suppressed))
        {
            string target = EquationText.TargetOf(e.Text);
            if (!EquationText.IsDimension(target) || map.ContainsKey(target)) continue;
            var d = doc.DimensionNamed(target, null);
            if (d != null) map[target] = d;
        }
        return map;
    }

    /// <summary>
    /// Solves the equations once and rebuilds once (design 1123: solved once at the end, then the model rebuilt).
    /// operation_failed names each equation that solved before and does not now, with SOLIDWORKS' message; Abort rolls
    /// the change back. Returns the equations after, and each dimension read before with its value now.
    /// </summary>
    public static EquationChangeResult Solve(ISwDocument doc, EquationTable before, Dictionary<string, DimensionReading> dimensionsBefore)
    {
        doc.SolveEquations();
        if (!doc.Rebuild(false)) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not rebuild {doc.Info().Title} after its equations were solved");
        var after = doc.Equations();
        var failing = after.Equations.Where(e => e.Error != null && Find(before, EquationText.TargetOf(e.Text))?.Error == null).ToList();
        if (failing.Count > 0)
        {
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"SOLIDWORKS cannot solve {string.Join("; ", failing.Select(e => $"{e.Text} ({e.Error})"))}",
                new JsonObject
                {
                    ["equations"] = failing.Select(e => (object?)e.Text).ToList(),
                    ["errors"] = failing.Select(e => (object?)e.Error).ToList(),
                });
        }
        var names = dimensionsBefore.Keys.Concat(Driven(doc, after).Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new EquationChangeResult
        {
            Equations = Of(doc, after),
            LengthUnit = after.LengthUnit,
            AngleUnit = after.AngleUnit,
            Dimensions = names.Select(n =>
            {
                dimensionsBefore.TryGetValue(n, out var b);
                var a = doc.DimensionNamed(n, null);
                return new DrivenDimension { Name = n, Unit = (a ?? b)!.Angle ? "deg" : "mm", Before = b?.Value, After = a?.Value };
            }).ToList(),
        };
    }

    /// <summary>verification_failed unless <paramref name="active"/> is still the active configuration: no write activates one.</summary>
    public static void RequireActive(ISwDocument doc, string active)
    {
        string now = doc.ActiveConfiguration();
        if (now != active)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the active configuration became {now}; it was {active}",
                new JsonObject { ["check"] = "active_configuration", ["expected"] = active, ["measured"] = now });
        }
    }

    /// <summary>
    /// What an equation evaluates to as a dimension's value, in mm or degrees: SOLIDWORKS' bare value in the document's
    /// length unit or the equation manager's angle unit (design 1123, Units). Measured on 2027 (plan 9.C's live run,
    /// cases 12 and 16, and its probe): IEquationMgr.Value is in the document's units, for a global variable and for a
    /// dimension (6mm reads 0.23622047 in an inch part; "Len" = 2in reads 2).
    /// </summary>
    public static double? Expected(EquationTable table, EquationFacts e, bool angle) =>
        e.Value == null ? (double?)null : angle ? EquationUnits.ToDeg(e.Value.Value, table.AngleUnit) : EquationUnits.ToMm(e.Value.Value, table.LengthUnit);

    /// <summary>
    /// Design 1123: each dimension an equation drives in the active configuration reads the value its equation evaluates
    /// to, in mm or degrees, within 1e-6 relative.
    /// </summary>
    public static void CheckDriven(ISwDocument doc, EquationTable table)
    {
        foreach (var e in table.Equations.Where(e => !e.GlobalVariable && !e.Suppressed && e.Error == null))
        {
            string target = EquationText.TargetOf(e.Text);
            if (!EquationText.IsDimension(target)) continue;
            var d = doc.DimensionNamed(target, null) ?? throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the equation {e.Text} drives {target}, which the document does not have",
                new JsonObject { ["check"] = "driven_dimension", ["dimension"] = target });
            double? expected = Expected(table, e, d.Angle);
            if (expected == null || Math.Abs(d.Value - expected.Value) <= 1e-6 * Math.Max(1, Math.Abs(expected.Value))) continue;
            string unit = d.Angle ? "deg" : "mm";
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{target} reads {d.Value} {unit}, but its equation {e.Text} gives {expected.Value} {unit}",
                new JsonObject { ["check"] = "driven_dimension", ["dimension"] = target, ["expected"] = expected.Value, ["measured"] = d.Value });
        }
    }

    /// <summary>The equation that drives this dimension in the active configuration, or null.</summary>
    public static EquationFacts? Driving(ISwDocument doc, string fullName) =>
        doc.Equations().Equations.FirstOrDefault(e => !e.GlobalVariable && !e.Suppressed && EquationText.SameTarget(EquationText.TargetOf(e.Text), fullName));
}

public sealed class EquationListOperation : Operation<EquationListRequest, EquationListResult>
{
    readonly AddInServices _services;

    public EquationListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override EquationListResult Run(EquationListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindModel(_services.SolidWorks, request.Document, Name);
        var table = doc.Equations();
        return new EquationListResult
        {
            Document = doc.Info(),
            Equations = EquationScopes.Of(doc, table),
            LengthUnit = table.LengthUnit,
            AngleUnit = table.AngleUnit,
            LinkedFile = table.LinkedFile,
        };
    }

    /// <summary>Read again, the same equations are there in the same order.</summary>
    protected override void Verify(EquationListRequest request, EquationListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentKeys.Of(result.Document));
        if (!doc.Equations().Equations.Select(e => e.Text).SequenceEqual(result.Equations.Select(e => e.Text)))
            throw new SwAgentException(ErrorCode.VerificationFailed, "the equations changed while they were read; ask again");
    }
}

/// <summary>
/// equation.set (design 1123, Equations; plan 9.C): adds or replaces equations by their target, then solves once and
/// rebuilds once. A model change on parts and assemblies: guarded, each write recorded in the transaction with how to
/// undo it, checked by reading every equation back and every dimension an equation drives, and rolled back on any
/// failure; Verify adds the rebuild-error check. One request runs at a time on the UI thread, so what Check needs is
/// held in fields.
/// </summary>
public sealed class EquationSetOperation : ModelChangeOperation<EquationSetRequest, EquationChangeResult>
{
    List<Planned> _planned = new List<Planned>();
    string _active = "";

    public EquationSetOperation(AddInServices services)
        : base(services)
    {
    }

    protected override bool TakesAssemblies => true;

    protected override string? DocumentOf(EquationSetRequest request) => request.Document;

    protected override EquationChangeResult Change(ISwDocument doc, EquationSetRequest request, ModelTransaction tx, IOperationContext context)
    {
        var before = doc.Equations();
        EquationScopes.RequireNotLinked(before, Name);
        _active = doc.ActiveConfiguration();
        _planned = Plan(doc, before, request.Equations);
        var dimensionsBefore = EquationScopes.Driven(doc, before);
        foreach (var p in _planned.Where(p => EquationText.IsDimension(p.Target) && !dimensionsBefore.ContainsKey(p.Target)))
        {
            var d = doc.DimensionNamed(p.Target, null);
            if (d != null) dimensionsBefore[p.Target] = d;
        }
        foreach (var p in _planned) Write(doc, p, tx);
        var result = EquationScopes.Solve(doc, before, dimensionsBefore);
        context.Log.Info($"equation.set: {string.Join("; ", _planned.Select(p => p.Text + Shown(p.Configurations)))} in {doc.Info().Title}");
        return result;
    }

    /// <summary>Each item checked and resolved before anything is written: its target, its expression, and its configurations.</summary>
    List<Planned> Plan(ISwDocument doc, EquationTable table, List<EquationValue>? items)
    {
        if (items == null || items.Count == 0) throw FeatureFacts.Invalid("equations", "equations: give at least one {target, expression}");
        var list = new List<Planned>();
        for (int i = 0; i < items.Count; i++)
        {
            string field = $"/equations/{i}";
            var item = items[i] ?? throw FeatureFacts.Invalid(field, $"{field}: give a target and an expression");
            string? problem = EquationText.Problem(item.Target);
            if (problem != null) throw FeatureFacts.Invalid($"{field}/target", $"{field}/target {problem}");
            string target = item.Target.Trim();
            string expression = (item.Expression ?? "").Trim();
            if (expression.Length == 0) throw FeatureFacts.Invalid($"{field}/expression", $"{field}/expression: give the right side, for example 40mm or \"Width\" * 2");
            if (list.Any(p => EquationText.SameTarget(p.Target, target))) throw FeatureFacts.Invalid($"{field}/target", $"{field}/target: {target} is named twice");
            var had = EquationScopes.Find(table, target);
            if (had == null) RequireNewTarget(doc, target, $"{field}/target");
            else target = EquationText.TargetOf(had.Text);
            var configurations = Configurations(doc, item.Configurations, had, $"{field}/configurations");
            list.Add(new Planned(target, EquationText.Build(target, expression), configurations, had));
        }
        return list;
    }

    /// <summary>A new target is a dimension the document has, by its full name, or a global variable's name; a feature's name is refused.</summary>
    static void RequireNewTarget(ISwDocument doc, string target, string field)
    {
        if (EquationText.IsDimension(target))
        {
            if (doc.DimensionNamed(target, null) != null) return;
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: {doc.Info().Title} has no dimension named '{target}'; model.dimensions lists them (full names such as D1@Boss-Extrude1)",
                new JsonObject { ["field"] = field, ["dimension"] = target });
        }
        if (doc.FeatureByName(target) != null)
        {
            throw FeatureFacts.Invalid(field,
                $"{field}: {target} is a feature; equation.set sets global variables and dimensions, and changes a feature's suppression only where an equation for it already exists");
        }
    }

    /// <summary>
    /// Null for every configuration (design 1123: absent means every configuration; naming them all is the same); else each
    /// named once, each one the document has. An equation that already applies in some configurations only is changed only
    /// in the active configuration, named alone: its text in another configuration cannot be read without activating it,
    /// so a rollback could not put it back (plan 9.C, Where this plan refines design 1123). A list must include the active
    /// configuration: SOLIDWORKS 2027 refuses one that does not.
    /// </summary>
    IReadOnlyList<string>? Configurations(ISwDocument doc, List<string>? named, EquationFacts? had, string field)
    {
        List<string>? list = null;
        if (named != null)
        {
            if (named.Count == 0) throw FeatureFacts.Invalid(field, $"{field}: name at least one, or leave it out for every configuration");
            list = new List<string>();
            for (int i = 0; i < named.Count; i++)
            {
                string c = ConfigurationFacts.Existing(doc, named[i], $"{field}/{i}");
                if (list.Contains(c)) throw FeatureFacts.Invalid($"{field}/{i}", $"{field}/{i}: {c} is named twice");
                list.Add(c);
            }
            if (doc.ConfigurationNames().All(list.Contains)) list = null;
            // Measured on 2027 (plan 9.C's live probe): Add3 and SetEquationAndConfigurationOption answer -1 for a list of
            // configurations that leaves out the active one, so a configuration is written only while it is active.
            else if (!list.Contains(_active))
            {
                throw new SwAgentException(ErrorCode.InvalidArgument,
                    $"{field}: SOLIDWORKS writes an equation only in configurations that include the active one ({_active}); " +
                    $"make {string.Join(", ", list)} active with configuration.activate first, or add {_active} to the list",
                    new JsonObject { ["field"] = field, ["active"] = _active });
            }
        }
        if (had != null && !had.AllConfigurations && !(list != null && list.Count == 1 && list[0] == _active))
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: the equation for {EquationText.TargetOf(had.Text)} applies in some configurations only, and its text in a configuration that is not active cannot be read to put it back; " +
                $"set it with configurations [\"{_active}\"], or make another configuration active with configuration.activate first",
                new JsonObject { ["field"] = field, ["active"] = _active });
        }
        return list;
    }

    /// <summary>Replaces or adds one equation, recorded with how to undo it. Each undo re-solves and rebuilds.</summary>
    void Write(ISwDocument doc, Planned p, ModelTransaction tx)
    {
        string after = p.Text + Shown(p.Configurations);
        if (p.Had != null)
        {
            var had = p.Had;
            IReadOnlyList<string>? scope = had.AllConfigurations ? null : new[] { _active };
            int answer = doc.SetEquation(EquationScopes.IndexOf(doc, p.Target), p.Text, p.Configurations);
            if (answer < 0) throw Refused(p.Text, answer);
            tx.Edited(new ChangedItem { Name = p.Target, Property = "equation", Before = had.Text, After = after }, () =>
            {
                doc.SetEquation(EquationScopes.IndexOf(doc, p.Target), had.Text, scope);
                EquationScopes.Resolve(doc);
            });
        }
        else
        {
            int answer = doc.AddEquation(-1, p.Text, p.Configurations);
            if (answer < 0) throw Refused(p.Text, answer);
            tx.Edited(new ChangedItem { Name = p.Target, Property = "equation", Before = "", After = after }, () =>
            {
                doc.DeleteEquation(EquationScopes.IndexOf(doc, p.Target));
                EquationScopes.Resolve(doc);
            });
        }
    }

    static SwAgentException Refused(string text, int answer) =>
        new SwAgentException(ErrorCode.OperationFailed,
            $"SOLIDWORKS refused the equation {text} (it answered {answer}); check its syntax and the names it uses (equation.list, model.dimensions)",
            new JsonObject { ["equation"] = text, ["result"] = answer });

    static string Shown(IReadOnlyList<string>? configurations) => configurations == null ? "" : $" (in {string.Join(", ", configurations)})";

    /// <summary>
    /// Design 1123: each equation reads back as written where it was written and unchanged where it was not, the active
    /// configuration is still active, and each driven dimension reads its equation's value. A configuration that is not
    /// active is checked by the equation's scope only: SOLIDWORKS solves equations in the active configuration.
    /// </summary>
    protected override void Check(ISwDocument doc, EquationSetRequest request, EquationChangeResult result)
    {
        EquationScopes.RequireActive(doc, _active);
        var table = doc.Equations();
        foreach (var p in _planned)
        {
            var read = EquationScopes.Find(table, p.Target) ?? throw Failed(p.Target, "it is not there", "equation_text");
            bool inActive = p.Configurations == null || p.Configurations.Contains(_active);
            if (inActive && !EquationText.Same(read.Text, p.Text)) throw Failed(p.Target, $"it reads {read.Text}, not {p.Text}", "equation_text");
            if (!inActive && p.Had != null && !EquationText.Same(read.Text, p.Had.Text))
                throw Failed(p.Target, $"it reads {read.Text} in {_active}, which was not named; it was {p.Had.Text}", "equation_text");
            if (!inActive && p.Had == null && !read.Suppressed) throw Failed(p.Target, $"it applies in {_active}, which was not named", "equation_scope");
            if (p.Configurations == null && !read.AllConfigurations) throw Failed(p.Target, "it does not apply in every configuration", "equation_scope");
            if (p.Configurations != null && read.AllConfigurations)
                throw Failed(p.Target, $"it applies in every configuration, not only in {string.Join(", ", p.Configurations)}", "equation_scope");
        }
        EquationScopes.CheckDriven(doc, table);
    }

    static SwAgentException Failed(string target, string what, string check) =>
        new SwAgentException(ErrorCode.VerificationFailed, $"the equation for {target} failed its check: {what}", new JsonObject { ["check"] = check, ["target"] = target });

    sealed class Planned
    {
        public Planned(string target, string text, IReadOnlyList<string>? configurations, EquationFacts? had)
        {
            Target = target;
            Text = text;
            Configurations = configurations;
            Had = had;
        }

        public string Target { get; }

        public string Text { get; }

        /// <summary>The configurations it is written in; null for every one.</summary>
        public IReadOnlyList<string>? Configurations { get; }

        /// <summary>The equation it replaces, as read before; null for a new one.</summary>
        public EquationFacts? Had { get; }
    }
}

/// <summary>
/// equation.delete (design 1123, Equations; plan 9.C): deletes equations by target, the last first, then solves once and
/// rebuilds once. Each delete is recorded with how to add the equation back at its old index; a rollback runs newest
/// first, so the equations come back in their old order. Verify adds the rebuild-error check.
/// </summary>
public sealed class EquationDeleteOperation : ModelChangeOperation<EquationDeleteRequest, EquationChangeResult>
{
    List<string> _targets = new List<string>();
    string _active = "";

    public EquationDeleteOperation(AddInServices services)
        : base(services)
    {
    }

    protected override bool TakesAssemblies => true;

    protected override string? DocumentOf(EquationDeleteRequest request) => request.Document;

    protected override EquationChangeResult Change(ISwDocument doc, EquationDeleteRequest request, ModelTransaction tx, IOperationContext context)
    {
        var before = doc.Equations();
        EquationScopes.RequireNotLinked(before, Name);
        _active = doc.ActiveConfiguration();
        var doomed = Doomed(doc, before, request.Targets);
        _targets = doomed.Select(e => EquationText.TargetOf(e.Text)).ToList();
        var dimensionsBefore = EquationScopes.Driven(doc, before);
        foreach (var e in doomed.OrderByDescending(e => e.Index))
        {
            string target = EquationText.TargetOf(e.Text);
            int answer = doc.DeleteEquation(EquationScopes.IndexOf(doc, target));
            if (EquationScopes.Find(doc.Equations(), target) != null)
            {
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not delete the equation {e.Text} (it answered {answer})",
                    new JsonObject { ["equation"] = e.Text, ["result"] = answer });
            }
            tx.Edited(new ChangedItem { Name = target, Property = "equation", Before = e.Text, After = "deleted" }, () =>
            {
                if (doc.AddEquation(e.Index, e.Text, null) < 0) throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not add {e.Text} back");
                EquationScopes.Resolve(doc);
            });
        }
        var result = EquationScopes.Solve(doc, before, dimensionsBefore);
        context.Log.Info($"equation.delete: {string.Join(", ", _targets)} in {doc.Info().Title}");
        return result;
    }

    /// <summary>
    /// The equations named, each once, each one of every configuration; and no global variable among them that an
    /// equation left behind uses (design 1123: refused with the equations that use it).
    /// </summary>
    static List<EquationFacts> Doomed(ISwDocument doc, EquationTable table, List<string>? targets)
    {
        if (targets == null || targets.Count == 0) throw FeatureFacts.Invalid("targets", "targets: name at least one equation's target (equation.list lists them)");
        var list = new List<EquationFacts>();
        for (int i = 0; i < targets.Count; i++)
        {
            string field = $"/targets/{i}";
            string name = (targets[i] ?? "").Trim();
            var have = table.Equations.Select(x => EquationText.TargetOf(x.Text)).ToList();
            var e = EquationScopes.Find(table, name) ?? throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: {doc.Info().Title} has no equation for '{name}'; it has {(have.Count == 0 ? "none" : string.Join(", ", have))}",
                new JsonObject { ["field"] = field, ["targets"] = have.Select(t => (object?)t).ToList() });
            if (list.Contains(e)) throw FeatureFacts.Invalid(field, $"{field}: {name} is named twice");
            if (!e.AllConfigurations)
            {
                throw FeatureFacts.Invalid(field,
                    $"{field}: the equation for {name} applies in some configurations only; its text in a configuration that is not active cannot be read to put it back if the delete failed. Change it in each configuration with equation.set instead, making each active with configuration.activate first");
            }
            list.Add(e);
        }
        foreach (var g in list.Where(e => e.GlobalVariable))
        {
            string name = EquationText.TargetOf(g.Text);
            var users = table.Equations.Where(u => !list.Contains(u) && EquationText.TrySplit(u.Text, out _, out string expression) && EquationText.Uses(expression, name)).ToList();
            if (users.Count == 0) continue;
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"the global variable {name} is used by {string.Join("; ", users.Select(u => u.Text))}: change or delete those first, or delete them in the same call",
                new JsonObject { ["field"] = "targets", ["global_variable"] = name, ["used_by"] = users.Select(u => (object?)u.Text).ToList() });
        }
        return list;
    }

    /// <summary>Design 1123: they are gone, the active configuration is the same, and the rest still drive their dimensions.</summary>
    protected override void Check(ISwDocument doc, EquationDeleteRequest request, EquationChangeResult result)
    {
        EquationScopes.RequireActive(doc, _active);
        var table = doc.Equations();
        string? left = _targets.FirstOrDefault(t => EquationScopes.Find(table, t) != null);
        if (left != null)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the equation for {left} is still there", new JsonObject { ["check"] = "deleted", ["target"] = left });
        EquationScopes.CheckDriven(doc, table);
    }
}
