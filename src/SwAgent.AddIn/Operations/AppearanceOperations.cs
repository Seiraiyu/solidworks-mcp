using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the appearance operations share (design 1123, Appearances; plan 9.D): targets found, configurations checked, entries read.</summary>
public static class AppearanceScopes
{
    /// <summary>
    /// The targets that can have an appearance of their own, beside the document: a part's solid bodies (by name), the
    /// features that made faces, and those faces, each once; an assembly's components, every level.
    /// </summary>
    public static List<AppearanceSubject> All(ISwDocument doc)
    {
        var list = new List<AppearanceSubject>();
        if (doc.Assembly() is ISwAssembly asm)
        {
            list.AddRange(asm.Components(false).Select(c => new AppearanceSubject(AppearanceTargetKind.Component, asm.Identify(c).Name, c)));
            return list;
        }
        list.AddRange(doc.BodyMaterials(doc.ActiveConfiguration()).Select(b => new AppearanceSubject(AppearanceTargetKind.Body, b.Body, null)));
        var faces = new List<AppearanceSubject>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in doc.Features())
        {
            if (doc.KindOf(f.Feature) != ReferenceKind.Feature) continue;
            var made = doc.FacesOf(f.Feature);
            if (made.Count == 0) continue;
            list.Add(new AppearanceSubject(AppearanceTargetKind.Feature, f.Name, f.Feature));
            foreach (var face in made)
            {
                var id = doc.PersistId(face);
                if (id == null || seen.Add(Convert.ToBase64String(id))) faces.Add(new AppearanceSubject(AppearanceTargetKind.Face, f.Name, face));
            }
        }
        list.AddRange(faces);
        return list;
    }

    /// <summary>
    /// The target a request names: the document when absent or of kind document; a body by name; a feature by name or
    /// reference; a face by reference; a component (assembly only) by name or reference.
    /// </summary>
    public static AppearanceSubject Find(AddInServices services, ISwDocument doc, AppearanceTarget? target)
    {
        if (target == null || target.Kind == AppearanceTargetKind.Document) return AppearanceSubject.Document;
        string kind = WireNames.ForEnum(target.Kind);
        bool assembly = doc.Assembly() != null;
        if (assembly != (target.Kind == AppearanceTargetKind.Component))
        {
            throw new SwAgentException(ErrorCode.InvalidArgument, assembly
                    ? $"/target/kind: in an assembly the targets are the assembly itself and its components; a {kind} belongs to a component's file, so open it with document.open and set it there"
                    : $"/target/kind: only an assembly has components, and {doc.Info().Title} is a part",
                new JsonObject { ["field"] = "/target/kind", ["kind"] = kind });
        }
        bool byReference = !string.IsNullOrWhiteSpace(target.Reference);
        string field = byReference ? "/target/reference" : "/target/name";
        string text = (byReference ? target.Reference : target.Name)?.Trim() ?? "";
        if (text.Length == 0) throw FeatureFacts.Invalid("/target", $"/target: name the {kind} by its name or its reference");
        switch (target.Kind)
        {
            case AppearanceTargetKind.Component:
                var asm = doc.Assembly()!;
                var component = ComponentLookup.Find(services.References, doc, asm, text, field);
                return new AppearanceSubject(AppearanceTargetKind.Component, asm.Identify(component).Name, component);
            case AppearanceTargetKind.Body:
                if (byReference) throw FeatureFacts.Invalid(field, $"{field}: a body has no reference; name it by its name, as material.get and appearance.list give it");
                var names = doc.BodyMaterials(doc.ActiveConfiguration()).Select(b => b.Body).ToList();
                string? found = names.FirstOrDefault(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase));
                if (found == null)
                {
                    throw new SwAgentException(ErrorCode.InvalidArgument,
                        $"{field}: {doc.Info().Title} has no solid body '{text}'; it has {(names.Count == 0 ? "none" : string.Join(", ", names))}",
                        new JsonObject { ["field"] = field, ["bodies"] = names.Select(n => (object?)n).ToList() });
                }
                return new AppearanceSubject(AppearanceTargetKind.Body, found, null);
            case AppearanceTargetKind.Feature:
                var feature = services.References.Resolve(doc, text, field, ReferenceKind.Feature).Entity;
                return new AppearanceSubject(AppearanceTargetKind.Feature, doc.Describe(feature).Name ?? text, feature);
            default:
                if (!byReference)
                    throw FeatureFacts.Invalid("/target/reference", "/target/reference: a face has no name; give its reference (model.find, a feature tool's result or appearance.list give one)");
                var face = services.References.Resolve(doc, text, field, ReferenceKind.Face).Entity;
                return new AppearanceSubject(AppearanceTargetKind.Face, doc.Describe(face).Feature ?? "", face);
        }
    }

    /// <summary>
    /// Every configuration when none is named; else each named once, each one the document has. A body has its
    /// appearance in the active configuration only (the 2027 interop gives IBody2 none per configuration), so for a body
    /// absent means the active one, and naming any other is refused.
    /// </summary>
    public static List<string> Configurations(ISwDocument doc, AppearanceSubject subject, List<string>? named)
    {
        string active = doc.ActiveConfiguration();
        if (subject.Kind == AppearanceTargetKind.Body)
        {
            if (named == null || (named.Count == 1 && (named[0] ?? "").Trim() == active)) return new List<string> { active };
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"/configurations: SOLIDWORKS gives a body an appearance in the active configuration only ({active}); leave configurations out, or make the configuration active with configuration.activate first",
                new JsonObject { ["field"] = "/configurations", ["active"] = active });
        }
        if (named == null) return doc.ConfigurationNames().ToList();
        if (named.Count == 0) throw FeatureFacts.Invalid("configurations", "configurations: name at least one, or leave it out for every configuration");
        var list = new List<string>();
        for (int i = 0; i < named.Count; i++)
        {
            string c = ConfigurationFacts.Existing(doc, named[i], $"/configurations/{i}");
            if (list.Contains(c)) throw FeatureFacts.Invalid($"/configurations/{i}", $"/configurations/{i}: {c} is named twice");
            list.Add(c);
        }
        return list;
    }

    /// <summary>How changed items and messages name a target: the document's title, "the body Cube", "Boss-Extrude1", "a face of Boss-Extrude1", "block-1".</summary>
    public static string Label(ISwDocument doc, AppearanceSubject s) => s.Kind switch
    {
        AppearanceTargetKind.Document => doc.Info().Title,
        AppearanceTargetKind.Body => $"the body {s.Name}",
        AppearanceTargetKind.Face => $"a face of {s.Name}",
        _ => s.Name,
    };

    /// <summary>The target as results give it: its kind, its name (none for the document or a face), and its reference where it has one.</summary>
    public static AppearanceTarget Describe(AddInServices services, ISwDocument doc, AppearanceSubject s) => s.Kind switch
    {
        AppearanceTargetKind.Document => new AppearanceTarget { Kind = s.Kind },
        AppearanceTargetKind.Body => new AppearanceTarget { Kind = s.Kind, Name = s.Name },
        AppearanceTargetKind.Face => new AppearanceTarget { Kind = s.Kind, Feature = s.Name, Reference = services.References.Describe(doc, s.Entity!).Reference },
        _ => new AppearanceTarget { Kind = s.Kind, Name = s.Name, Reference = services.References.Describe(doc, s.Entity!).Reference },
    };

    /// <summary>The target's appearance in a configuration as results give it: its own, or what it shows.</summary>
    public static AppearanceEntry Entry(AddInServices services, ISwDocument doc, AppearanceSubject s, string configuration)
    {
        var own = doc.OwnAppearance(s, configuration);
        var shown = own ?? doc.ShownAppearance(s, configuration);
        return new AppearanceEntry
        {
            Target = Describe(services, doc, s),
            Configuration = configuration,
            Colour = Colour.Format(shown),
            Transparency = Math.Round(shown[Colour.Transparency], 4),
            Source = own != null ? AppearanceSource.Own : s.Kind == AppearanceTargetKind.Document ? AppearanceSource.Material : AppearanceSource.Inherited,
        };
    }

    /// <summary>
    /// The configurations grouped by <paramref name="key"/>, in order, with the active configuration's group first: one
    /// write per group, and the write that can include the active configuration does (9.C measured that 2027 refuses an
    /// equation written only to configurations that are not active; plan 9.D's live run measures appearances).
    /// </summary>
    public static List<List<string>> Groups(IReadOnlyList<string> configurations, string active, Func<string, string> key) =>
        configurations.GroupBy(key, StringComparer.Ordinal).Select(g => g.ToList()).OrderBy(g => g.Contains(active) ? 0 : 1).ToList();

    /// <summary>A key that is equal for equal values: "none" for no appearance.</summary>
    public static string Key(double[]? values) =>
        values == null ? "none" : string.Join(",", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Removes the target's own appearance in these configurations: true when SOLIDWORKS says it did, or when the target
    /// reads back with none of its own there. The 9.D live run (2026-12-02) found IFace2.RemoveMaterialProperty2 removes a
    /// face's appearance and still returns false, so a false is checked by reading back; one that removed nothing stays false.
    /// </summary>
    public static bool Clear(ISwDocument doc, AppearanceSubject subject, IReadOnlyList<string> configurations) =>
        doc.ClearAppearance(subject, configurations) || configurations.All(c => doc.OwnAppearance(subject, c) == null);

    /// <summary>Gives the target its old own appearance back in these configurations, or removes the one given when it had none.</summary>
    public static void PutBack(ISwDocument doc, AppearanceSubject subject, IReadOnlyList<string> configurations, double[]? own, string label)
    {
        if (own != null) doc.SetAppearance(subject, configurations, own);
        else if (!Clear(doc, subject, configurations))
            throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not remove the appearance given to {label} in {string.Join(", ", configurations)}");
    }

    /// <summary>The active configuration is still <paramref name="active"/>; verification_failed otherwise.</summary>
    public static void RequireActive(ISwDocument doc, string active)
    {
        string now = doc.ActiveConfiguration();
        if (now != active)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the active configuration became {now}; it was {active}",
                new JsonObject { ["check"] = "active_configuration", ["expected"] = active, ["measured"] = now });
        }
    }
}

/// <summary>appearance.list (design 1123, Appearances; plan 9.D): read-only; the document's appearance, then each target's own, in one configuration.</summary>
public sealed class AppearanceListOperation : Operation<AppearanceListRequest, AppearanceListResult>
{
    readonly AddInServices _services;

    public AppearanceListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override AppearanceListResult Run(AppearanceListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindModel(_services.SolidWorks, request.Document, Name);
        string active = doc.ActiveConfiguration();
        string configuration = request.Configuration == null ? active : ConfigurationFacts.Existing(doc, request.Configuration, "configuration");
        var entries = new List<AppearanceEntry> { AppearanceScopes.Entry(_services, doc, AppearanceSubject.Document, configuration) };
        foreach (var s in AppearanceScopes.All(doc))
        {
            if (s.Kind == AppearanceTargetKind.Body && configuration != active) continue;
            if (doc.OwnAppearance(s, configuration) == null) continue;
            entries.Add(AppearanceScopes.Entry(_services, doc, s, configuration));
        }
        return new AppearanceListResult { Document = doc.Info(), Configuration = configuration, Active = configuration == active, Appearances = entries };
    }

    /// <summary>The document's appearance read again is the same, and the active configuration has not changed.</summary>
    protected override void Verify(AppearanceListRequest request, AppearanceListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentKeys.Of(result.Document));
        if ((doc.ActiveConfiguration() == result.Configuration) != result.Active)
            throw new SwAgentException(ErrorCode.VerificationFailed, "the active configuration changed while the appearances were read; ask again");
        var again = AppearanceScopes.Entry(_services, doc, AppearanceSubject.Document, result.Configuration);
        var first = result.Appearances[0];
        if (again.Colour != first.Colour || Math.Abs(again.Transparency - first.Transparency) > Colour.Step)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the appearance of {result.Document.Title} changed while it was read; ask again",
                new JsonObject { ["check"] = "appearance", ["expected"] = first.Colour, ["measured"] = again.Colour });
        }
    }
}

/// <summary>
/// appearance.set (design 1123, Appearances; plan 9.D): a target's own colour and transparency in its configurations.
/// A model change: guarded, recorded in the transaction one write at a time, checked by reading each configuration back
/// within 1/255, and rolled back on any failure; Verify adds the rebuild-error check. Nothing is rebuilt. One request
/// runs at a time on the UI thread, so what Check needs is held in fields.
/// </summary>
public sealed class AppearanceSetOperation : ModelChangeOperation<AppearanceSetRequest, AppearanceChangeResult>
{
    AppearanceSubject _subject = AppearanceSubject.Document;
    List<string> _configurations = new List<string>();
    readonly Dictionary<string, double[]> _expected = new Dictionary<string, double[]>(StringComparer.Ordinal);
    string _active = "";
    string _label = "";

    public AppearanceSetOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(AppearanceSetRequest request) => request.Document;

    protected override bool TakesAssemblies => true;

    protected override AppearanceChangeResult Change(ISwDocument doc, AppearanceSetRequest request, ModelTransaction tx, IOperationContext context)
    {
        if (request.Colour == null && request.Transparency == null)
            throw FeatureFacts.Invalid("colour", "colour: give a colour (#RRGGBB), a transparency (0 to 1), or both");
        if (request.Colour != null) Colour.Parse(request.Colour, "colour");
        if (request.Transparency != null) Colour.CheckTransparency(request.Transparency, "transparency");
        var subject = _subject = AppearanceScopes.Find(Services, doc, request.Target);
        _configurations = AppearanceScopes.Configurations(doc, subject, request.Configurations);
        _active = doc.ActiveConfiguration();
        string label = _label = AppearanceScopes.Label(doc, subject);
        _expected.Clear();
        var before = new Dictionary<string, double[]?>(StringComparer.Ordinal);
        foreach (string c in _configurations)
        {
            var own = doc.OwnAppearance(subject, c);
            before[c] = own;
            _expected[c] = Colour.With(own ?? doc.ShownAppearance(subject, c), request.Colour, request.Transparency);
        }
        foreach (var group in AppearanceScopes.Groups(_configurations, _active, c => AppearanceScopes.Key(before[c]) + "|" + AppearanceScopes.Key(_expected[c])))
        {
            var own = before[group[0]];
            var values = _expected[group[0]];
            doc.SetAppearance(subject, group, values);
            tx.Edited(new ChangedItem { Name = $"{label} ({string.Join(", ", group)})", Property = "appearance", Before = own == null ? "" : Colour.Describe(own), After = Colour.Describe(values) },
                () => AppearanceScopes.PutBack(doc, subject, group, own, label));
        }
        context.Log.Info($"appearance.set: {label} of {doc.Info().Title} in {string.Join(", ", _configurations)}: {Colour.Describe(_expected[_configurations[0]])}");
        return new AppearanceChangeResult { Appearances = _configurations.Select(c => AppearanceScopes.Entry(Services, doc, subject, c)).ToList() };
    }

    /// <summary>Design 1123: the value reads back on the target in each configuration set, within 1/255 per channel; the active configuration is still active.</summary>
    protected override void Check(ISwDocument doc, AppearanceSetRequest request, AppearanceChangeResult result)
    {
        AppearanceScopes.RequireActive(doc, _active);
        foreach (string c in _configurations)
        {
            string? differs = Colour.Differs(_expected[c], doc.OwnAppearance(_subject, c));
            if (differs == null) continue;
            string expected = Colour.Describe(_expected[c]);
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{_label} in {c} failed its appearance check: {expected} was written, and it reads back {differs}",
                new JsonObject { ["check"] = "appearance", ["configuration"] = c, ["expected"] = expected, ["measured"] = differs });
        }
    }
}

/// <summary>
/// appearance.clear (design 1123, Appearances; plan 9.D): removes a target's own appearance where it has one, so it
/// shows what is beneath it. Recorded before SOLIDWORKS' answer is looked at, so a refusal that removed some of it
/// still puts it back; checked by the target having none of its own in each configuration it had one in.
/// </summary>
public sealed class AppearanceClearOperation : ModelChangeOperation<AppearanceClearRequest, AppearanceChangeResult>
{
    AppearanceSubject _subject = AppearanceSubject.Document;
    List<string> _cleared = new List<string>();
    string _active = "";
    string _label = "";

    public AppearanceClearOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(AppearanceClearRequest request) => request.Document;

    protected override bool TakesAssemblies => true;

    protected override AppearanceChangeResult Change(ISwDocument doc, AppearanceClearRequest request, ModelTransaction tx, IOperationContext context)
    {
        var subject = _subject = AppearanceScopes.Find(Services, doc, request.Target);
        var configurations = AppearanceScopes.Configurations(doc, subject, request.Configurations);
        _active = doc.ActiveConfiguration();
        string label = _label = AppearanceScopes.Label(doc, subject);
        var had = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (string c in configurations)
        {
            if (doc.OwnAppearance(subject, c) is double[] own) had[c] = own;
        }
        _cleared = configurations.Where(had.ContainsKey).ToList();
        foreach (var group in AppearanceScopes.Groups(_cleared, _active, c => AppearanceScopes.Key(had[c])))
        {
            var own = had[group[0]];
            bool done = AppearanceScopes.Clear(doc, subject, group);
            tx.Edited(new ChangedItem { Name = $"{label} ({string.Join(", ", group)})", Property = "appearance", Before = Colour.Describe(own), After = "" },
                () => doc.SetAppearance(subject, group, own));
            if (!done)
            {
                throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not remove the appearance of {label} in {string.Join(", ", group)}",
                    new JsonObject { ["configurations"] = group.Select(g => (object?)g).ToList() });
            }
        }
        context.Log.Info($"appearance.clear: {label} of {doc.Info().Title} in {(_cleared.Count == 0 ? "no configuration (it had none of its own)" : string.Join(", ", _cleared))}");
        return new AppearanceChangeResult { Appearances = configurations.Select(c => AppearanceScopes.Entry(Services, doc, subject, c)).ToList() };
    }

    /// <summary>The target has none of its own in each configuration cleared; the active configuration is still active.</summary>
    protected override void Check(ISwDocument doc, AppearanceClearRequest request, AppearanceChangeResult result)
    {
        AppearanceScopes.RequireActive(doc, _active);
        foreach (string c in _cleared)
        {
            if (!(doc.OwnAppearance(_subject, c) is double[] still)) continue;
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{_label} still has its own appearance in {c} ({Colour.Describe(still)}) after it was cleared",
                new JsonObject { ["check"] = "appearance_cleared", ["configuration"] = c, ["measured"] = Colour.Describe(still) });
        }
    }
}
