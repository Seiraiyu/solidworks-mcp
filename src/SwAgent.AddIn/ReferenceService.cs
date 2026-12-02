using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>
/// Issues and resolves references (design 371, References). A reference names its document; it resolves only in that
/// document, following saves under a new name, and only to an entity of its own kind. It never substitutes a nearby
/// entity: anything else is reference_unresolved, with what the entity was when the reference was issued. A string that
/// is not a reference is a name: front, top, right and origin first (the template's own planes and origin, whatever
/// their language), then a feature's exact name. UI thread only.
/// In an assembly (design 455, Assembly references) a reference to an entity of a component is issued against the
/// assembly and carries the component's name and file; it resolves only while that component is loaded and is still
/// that file.
/// </summary>
public sealed class ReferenceService
{
    static readonly string[] StandardPlaneNames = { "front", "top", "right" };

    readonly RenameMap _renames;

    /// <summary>
    /// The component each assembly-context entity was resolved through, for the ones SOLIDWORKS names no component for
    /// (a component's plane, named front@bracket-1): so it is described and referenced as that component's.
    /// </summary>
    readonly ConditionalWeakTable<object, object> _components = new ConditionalWeakTable<object, object>();

    public ReferenceService(RenameMap renames)
    {
        _renames = renames;
    }

    /// <summary>The entity's description with its reference, when SOLIDWORKS can give one; in an assembly, an entity of a component in the assembly's coordinates, naming it.</summary>
    public EntityInfo Describe(ISwDocument doc, object entity)
    {
        var asm = doc.Assembly();
        var component = asm == null ? null : ComponentOf(doc, entity);
        var info = component != null ? asm!.Describe(component, entity) : doc.Describe(entity);
        info.Reference = Issue(doc, entity, info);
        return info;
    }

    /// <summary>
    /// A reference to <paramref name="entity"/> in <paramref name="doc"/>, or null when SOLIDWORKS gives no persistent id.
    /// In an assembly a component's entity (and a component itself) carries the component's name and file, and
    /// <paramref name="info"/> gains the component's name.
    /// </summary>
    public string? Issue(ISwDocument doc, object entity, EntityInfo info)
    {
        if (info.Kind == ReferenceKind.Body) return IssueBody(doc, entity, info.Name ?? "");
        var id = doc.PersistId(entity);
        if (id == null || id.Length == 0) return null;
        string? component = null, componentPath = null;
        if (doc.Assembly() is ISwAssembly asm)
        {
            var owner = info.Kind == ReferenceKind.Component ? entity : ComponentOf(doc, entity);
            if (owner != null)
            {
                var who = asm.Identify(owner);
                component = who.Name;
                componentPath = who.Path;
                if (info.Kind != ReferenceKind.Component) info.Component ??= who.Name;
            }
        }
        return References.Encode(new ReferenceData(info.Kind, DocumentKeys.Of(doc.Info()), id, EntityFilter.Describe(info), component, componentPath));
    }

    /// <summary>The component an entity of an assembly belongs to: as SOLIDWORKS says, or as it was resolved; null for the assembly's own.</summary>
    public object? ComponentOf(ISwDocument doc, object entity) =>
        doc.KindOf(entity) == ReferenceKind.Component ? null : doc.ComponentOf(entity) ?? (_components.TryGetValue(entity, out var c) ? c : null);

    void Remember(object entity, object component)
    {
        _components.Remove(entity);
        _components.Add(entity, component);
    }

    /// <summary>
    /// The entity <paramref name="text"/> (a reference or a name) names in <paramref name="doc"/>, which must be one of
    /// <paramref name="accepted"/> kinds (any when none are given). invalid_argument for a malformed reference or an
    /// unknown name; reference_unresolved for a reference that no longer finds its entity.
    /// </summary>
    public (object Entity, ReferenceKind Kind) Resolve(ISwDocument doc, string text, string field, params ReferenceKind[] accepted)
    {
        if (References.KindOf(text) is ReferenceKind onDrawing && DrawingKinds.Contains(onDrawing))
        {
            string needs = accepted.Length > 0 ? string.Join(" or ", accepted.Select(Wire)) : "a face, edge, vertex, feature, plane, axis, point or component of a part or assembly";
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field} names a {Wire(onDrawing)} of a drawing, but this needs {needs}",
                new JsonObject
                {
                    ["field"] = field, ["kind"] = Wire(onDrawing),
                    ["accepted"] = (accepted.Length > 0 ? accepted : ModelKinds).Select(k => (object?)Wire(k)).ToList(),
                });
        }
        var (entity, kind) = References.IsReference(text) ? ResolveReference(doc, text, field) : ResolveName(doc, text, field);
        if (accepted.Length > 0 && !accepted.Contains(kind))
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field} names a {Wire(kind)}, but this needs {string.Join(" or ", accepted.Select(Wire))}",
                new JsonObject { ["field"] = field, ["kind"] = Wire(kind), ["accepted"] = accepted.Select(k => (object?)Wire(k)).ToList() });
        }
        return (entity, kind);
    }

    /// <summary>
    /// The pair form <c>{component, entity}</c> (design 455, Assembly references): <paramref name="text"/> is a reference
    /// issued in <paramref name="component"/>'s own document, or a name there (front, top, right and origin are its own),
    /// mapped into the assembly with IComponent2.GetCorresponding. invalid_argument naming
    /// <paramref name="componentField"/> when <paramref name="doc"/> is not an assembly, or the component is not loaded
    /// in full; reference_unresolved (other_document) when the reference belongs to another file.
    /// </summary>
    public (object Entity, ReferenceKind Kind) ResolveInComponent(ISwDocument doc, string text, string component, string field, string componentField, params ReferenceKind[] accepted)
    {
        if (!(doc.Assembly() is ISwAssembly asm))
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{componentField} names a component, which only an assembly has; {doc.Info().Title} is not one. Leave it out and name the entity in the part itself",
                new JsonObject { ["field"] = componentField });
        }
        var owner = ComponentLookup.Find(this, doc, asm, component, componentField);
        var (entity, kind) = Resolve(Loaded(asm, owner, componentField), text, field, accepted);
        return (InAssembly(asm, owner, entity, kind, field), kind);
    }

    /// <summary>
    /// For api.call only: as <see cref="Resolve"/>, except that a feature SOLIDWORKS reports suppressed resolves, to the
    /// entity SOLIDWORKS returns for that very reference (never another), so the escape hatch can act on it (unsuppress
    /// it, read it). Anything else that does not resolve, a deleted feature or a suppressed face included, is still
    /// reference_unresolved.
    /// </summary>
    public (object Entity, ReferenceKind Kind) ResolveForApiCall(ISwDocument doc, string text, string field) =>
        References.IsReference(text) ? ResolveReference(doc, text, field, allowSuppressedFeature: true) : ResolveName(doc, text, field);

    /// <summary>
    /// A reference to a body of <paramref name="doc"/> (design 1135, Bodies): its block holds SOLIDWORKS' persistent id of
    /// the body when SOLIDWORKS gives one, else the body's name (<see cref="BodyIds"/>); described as "body name".
    /// 11.A's live run on 2027 SP0: SOLIDWORKS gives bodies persistent ids (a reference of 219 characters), and they
    /// resolve after a forced rebuild (cases 2 and 3), so the name fallback is for bodies SOLIDWORKS gives none.
    /// </summary>
    public string IssueBody(ISwDocument doc, object body, string name)
    {
        var id = doc.PersistId(body);
        byte[] block = id != null && id.Length > 0 ? BodyIds.FromPersistId(id) : BodyIds.FromName(name);
        return References.Encode(new ReferenceData(ReferenceKind.Body, DocumentKeys.Of(doc.Info()), block, $"body {name}"));
    }

    /// <summary>
    /// The body <paramref name="text"/> names in a part: a body reference issued in it, or a body's name as body.list gives
    /// it. With <paramref name="kind"/>, a body of another kind is invalid_argument. invalid_argument for a name no body
    /// has (with the names it has) or that a solid and a surface body share; reference_unresolved for a reference whose
    /// body is gone.
    /// </summary>
    public BodyFacts ResolveBody(ISwDocument doc, string text, string field, BodyKind? kind = null)
    {
        var bodies = doc.ListBodies();
        BodyFacts found;
        if (References.IsReference(text))
        {
            found = ResolveBodyReference(doc, text, field, References.Decode(text, field), bodies);
        }
        else
        {
            var named = bodies.Where(b => string.Equals(b.Name, text, StringComparison.Ordinal)).ToList();
            if (named.Count != 1)
            {
                string what = named.Count == 0
                    ? $"{doc.Info().Title} has no body named '{text}' (body.list lists them: {string.Join(", ", bodies.Select(b => b.Name).DefaultIfEmpty("none"))})"
                    : $"'{text}' names a solid and a surface body; give the reference body.list gives the one you mean";
                throw new SwAgentException(ErrorCode.InvalidArgument, $"{field}: {what}", new JsonObject { ["field"] = field, ["name"] = text });
            }
            found = named[0];
        }
        if (kind != null && found.Kind != kind)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: {found.Name} is a {Wire(found.Kind)} body, but this needs a {Wire(kind.Value)} body",
                new JsonObject { ["field"] = field, ["body"] = found.Name, ["kind"] = Wire(found.Kind) });
        }
        return found;
    }

    BodyFacts ResolveBodyReference(ISwDocument doc, string text, string field, ReferenceData data, IReadOnlyList<BodyFacts> bodies)
    {
        const string hint = "body.list";
        if (data.Kind != ReferenceKind.Body)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{field} names a {Wire(data.Kind)}, but this needs a body",
                new JsonObject { ["field"] = field, ["kind"] = Wire(data.Kind), ["accepted"] = new List<object?> { Wire(ReferenceKind.Body) } });
        }
        string docKey = DocumentKeys.Of(doc.Info());
        string now = _renames.Current(data.DocumentKey);
        if (!DocumentKeys.Same(now, docKey))
            throw Unresolved(text, field, data, "other_document", $"it belongs to {now}, not {docKey}", hint);
        if (!BodyIds.TryRead(data.PersistId, out var id, out var name))
            throw Unresolved(text, field, data, "not_found", "it holds neither a body's persistent id nor its name", hint);
        if (id != null)
        {
            var entity = doc.Resolve(id, out var state);
            if (state != PersistState.Ok || entity == null)
            {
                string reason = state == PersistState.Deleted ? "deleted" : state == PersistState.Suppressed ? "suppressed" : "not_found";
                throw Unresolved(text, field, data, reason, reason == "not_found" ? "SOLIDWORKS no longer finds it" : $"it was {reason}", hint);
            }
            if (doc.KindOf(entity) != ReferenceKind.Body)
                throw Unresolved(text, field, data, "changed_kind", "it now names something that is not a body", hint);
            return bodies.FirstOrDefault(b => ReferenceEquals(b.Body, entity))
                ?? bodies.FirstOrDefault(b => doc.PersistId(b.Body) is byte[] other && other.SequenceEqual(id))
                ?? throw Unresolved(text, field, data, "not_found", "SOLIDWORKS finds the body, but it is in neither body folder", hint);
        }
        var named = bodies.Where(b => string.Equals(b.Name, name, StringComparison.Ordinal)).ToList();
        if (named.Count == 1) return named[0];
        throw Unresolved(text, field, data, named.Count == 0 ? "not_found" : "ambiguous",
            named.Count == 0
                ? $"no body is named {name} now: SOLIDWORKS names a body after the feature that last changed it"
                : $"{named.Count} bodies are named {name} now", hint);
    }

    static string Wire(BodyKind kind) => WireNames.ForEnum(kind);

    (object, ReferenceKind) ResolveReference(ISwDocument doc, string text, string field, bool allowSuppressedFeature = false)
    {
        var data = References.Decode(text, field);
        if (data.Kind == ReferenceKind.Body) return (ResolveBodyReference(doc, text, field, data, doc.ListBodies()).Body, ReferenceKind.Body);
        string docKey = DocumentKeys.Of(doc.Info());
        string now = _renames.Current(data.DocumentKey);
        if (!DocumentKeys.Same(now, docKey))
            throw Unresolved(text, field, data, "other_document", $"it belongs to {now}, not {docKey}");
        var entity = doc.Resolve(data.PersistId, out var state);
        bool suppressedFeature = allowSuppressedFeature && state == PersistState.Suppressed && data.Kind == ReferenceKind.Feature && entity != null;
        // A suppressed component is still in the assembly, and component.set must be able to resolve it again (4.A live run).
        bool suppressedComponent = state == PersistState.Suppressed && data.Kind == ReferenceKind.Component && entity != null;
        if ((state != PersistState.Ok && !suppressedFeature && !suppressedComponent) || entity == null)
        {
            if (Owner(doc, data, null) is (ISwAssembly asm, object owner)) NotLoaded(text, field, data, asm.Identify(owner));
            string reason = state switch
            {
                PersistState.Deleted => "deleted",
                PersistState.Suppressed => "suppressed",
                _ => "not_found",
            };
            string why = reason == "not_found" ? "SOLIDWORKS no longer finds it" : $"it was {reason}";
            if (allowSuppressedFeature && state == PersistState.Suppressed && data.Kind == ReferenceKind.Feature && entity == null)
                why += " and SOLIDWORKS returned no object for it";
            throw Unresolved(text, field, data, reason, why);
        }
        var kind = doc.KindOf(entity);
        if (kind != data.Kind)
            throw Unresolved(text, field, data, "changed_kind", $"it now names a {(kind == null ? "different kind of entity" : Wire(kind.Value))}");
        if (Owner(doc, data, entity) is (ISwAssembly assembly, object component))
        {
            var who = assembly.Identify(component);
            if (data.Kind != ReferenceKind.Component)
            {
                NotLoaded(text, field, data, who);
                Remember(entity, component);
            }
            if (data.ComponentPath != null && who.Path != null && !DocumentKeys.Same(_renames.Current(data.ComponentPath), who.Path))
            {
                throw Unresolved(text, field, data, "component_file_changed",
                    $"its component {who.Name} is now the file {who.Path}, not {data.ComponentPath} (SOLIDWORKS loads a same-named file from another folder when the file is not where the assembly says: document.open lists it under substituted)");
            }
        }
        return (entity, data.Kind);
    }

    /// <summary>
    /// The assembly and component an assembly reference was issued for: the resolved entity's own component, or the
    /// component with the name recorded at issue. Null for a part's references and an assembly's own entities.
    /// </summary>
    (ISwAssembly, object)? Owner(ISwDocument doc, ReferenceData data, object? entity)
    {
        if (data.Component == null || !(doc.Assembly() is ISwAssembly asm)) return null;
        object? owner = data.Kind == ReferenceKind.Component ? entity : entity == null ? null : ComponentOf(doc, entity);
        owner ??= asm.ComponentByName(data.Component);
        return owner == null ? ((ISwAssembly, object)?)null : (asm, owner);
    }

    /// <summary>reference_unresolved when an entity's component is not loaded in full (design 455): suppressed, lightweight or missing have no geometry to resolve.</summary>
    void NotLoaded(string text, string field, ReferenceData data, ComponentIdentity who)
    {
        if (data.Kind == ReferenceKind.Component || who.State == ComponentState.Resolved) return;
        string reason = "component_" + WireNames.ForEnum(who.State);
        throw Unresolved(text, field, data, reason, $"its component {who.Name} is {WireNames.ForEnum(who.State)}, so it has no geometry; {Remedy(who)}");
    }

    /// <summary>What to do about a component that is not loaded in full.</summary>
    internal static string Remedy(ComponentIdentity who) => who.State switch
    {
        ComponentState.Missing => $"its file {who.Path} is not there (document.open lists missing files)",
        _ => $"load it with component.set {{components: [\"{who.Name}\"], suppression: \"resolved\"}}",
    };

    (object, ReferenceKind) ResolveName(ISwDocument doc, string name, string field)
    {
        int at = name.IndexOf('@');
        if (at >= 0) return ResolveComponentName(doc, name.Substring(0, at), name.Substring(at + 1), field);
        object? entity = null;
        int plane = Array.FindIndex(StandardPlaneNames, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (plane >= 0) entity = doc.StandardPlane(plane);
        else if (string.Equals(name, "origin", StringComparison.OrdinalIgnoreCase)) entity = doc.Origin();
        entity ??= doc.FeatureByName(name);
        var kind = entity == null ? null : doc.KindOf(entity);
        if (entity == null || kind == null)
        {
            string hint = doc.Assembly() != null
                ? "front, top, right and origin name the assembly's own; a component's is name@component, such as front@bracket-1"
                : "front, top, right and origin name the template's own";
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: no feature, plane, axis or point is named '{name}' in {doc.Info().Title} ({hint})",
                new JsonObject { ["field"] = field, ["name"] = name });
        }
        return (entity, kind.Value);
    }

    /// <summary>
    /// <c>name@component</c> (design 455): the component's own feature, plane, axis or point (front, top, right and origin
    /// by position, as in a part), in the assembly. Only an assembly has components.
    /// </summary>
    (object, ReferenceKind) ResolveComponentName(ISwDocument doc, string own, string component, string field)
    {
        if (!(doc.Assembly() is ISwAssembly asm))
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: '{own}@{component}' names an entity of a component (name@component), which only an assembly has; in {doc.Info().Title} name it without @",
                new JsonObject { ["field"] = field, ["name"] = own + "@" + component });
        }
        if (own.Length == 0 || component.Length == 0)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: '{own}@{component}' needs a name before the @ and a component after it, such as front@bracket-1 or Axis1@sub-1/pin-1",
                new JsonObject { ["field"] = field, ["name"] = own + "@" + component });
        }
        var owner = ComponentLookup.Find(this, doc, asm, component, field);
        var (entity, kind) = ResolveName(Loaded(asm, owner, field), own, field);
        return (InAssembly(asm, owner, entity, kind, field), kind);
    }

    /// <summary>The document of a component loaded in full; invalid_argument naming the component when it is suppressed, lightweight or missing (design 455).</summary>
    static ISwDocument Loaded(ISwAssembly asm, object component, string field)
    {
        var who = asm.Identify(component);
        var model = who.State == ComponentState.Resolved ? asm.ModelOf(component) : null;
        if (model != null) return model;
        string state = who.State == ComponentState.Resolved ? "not loaded" : WireNames.ForEnum(who.State);
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{field}: the component {who.Name} is {state}, so it has no geometry to name; {Remedy(who)}",
            new JsonObject { ["field"] = field, ["component"] = who.Name, ["state"] = state });
    }

    /// <summary>An entity of a component's own document, in the assembly; remembered as that component's.</summary>
    object InAssembly(ISwAssembly asm, object component, object entity, ReferenceKind kind, string field)
    {
        var mapped = asm.Corresponding(component, entity);
        if (mapped == null)
        {
            string name = asm.Identify(component).Name;
            throw new SwAgentException(ErrorCode.OperationFailed,
                $"{field}: SOLIDWORKS gave no counterpart in the assembly for the {Wire(kind)} of {name}",
                new JsonObject { ["field"] = field, ["component"] = name });
        }
        Remember(mapped, component);
        return mapped;
    }

    /// <summary>The kinds a drawing has (design 611): named by their drawing-unique name, never resolved in a model.</summary>
    static readonly ReferenceKind[] DrawingKinds = { ReferenceKind.Sheet, ReferenceKind.View, ReferenceKind.Annotation, ReferenceKind.Table };

    /// <summary>The kinds a part or assembly has.</summary>
    static readonly ReferenceKind[] ModelKinds = Enum.GetValues(typeof(ReferenceKind)).Cast<ReferenceKind>().Where(k => !DrawingKinds.Contains(k)).ToArray();

    /// <summary>
    /// A reference to a sheet of <paramref name="drawing"/> (design 611, plan 5.A): its persistent-id block holds the
    /// sheet's name, which every SOLIDWORKS call that takes a sheet takes. SOLIDWORKS gives a sheet no persistent id (2026 SP4 and 2027 SP0, 7.C: drawings cases 9, 27 and 33).
    /// </summary>
    public string IssueSheet(ISwDocument drawing, string name) =>
        References.Encode(new ReferenceData(ReferenceKind.Sheet, DocumentKeys.Of(drawing.Info()), Encoding.UTF8.GetBytes(name), $"sheet {name}"));

    /// <summary>A reference to a view, by its drawing-unique name; described by its name, sheet, model and orientation.</summary>
    public string IssueView(ISwDocument drawing, ViewFacts view)
    {
        string model = view.Model == null ? "no model" : System.IO.Path.GetFileName(view.Model);
        string description = $"view {view.Name} on {view.Sheet}, {model}{(view.Orientation == null ? "" : ", " + view.Orientation)}";
        return References.Encode(new ReferenceData(ReferenceKind.View, DocumentKeys.Of(drawing.Info()), Encoding.UTF8.GetBytes(view.Name), description));
    }

    /// <summary>
    /// The name of the sheet <paramref name="text"/> names in <paramref name="drawing"/>: a sheet reference issued in this
    /// drawing, or a sheet's name. reference_unresolved for a sheet renamed or deleted since; invalid_argument for a name
    /// no sheet has, or a reference of another kind.
    /// </summary>
    public string ResolveSheet(ISwDocument doc, ISwDrawing drawing, string text, string field) =>
        ResolveByName(doc, text, field, ReferenceKind.Sheet, drawing.SheetNames(), "drawing.read lists its sheets");

    /// <summary>The name of the view <paramref name="text"/> names, as <see cref="ResolveSheet"/> does for sheets.</summary>
    public string ResolveView(ISwDocument doc, ISwDrawing drawing, string text, string field) =>
        ResolveByName(doc, text, field, ReferenceKind.View, drawing.SheetNames().SelectMany(drawing.ViewNames).ToList(), "drawing.read lists its views");

    /// <summary>
    /// A reference to an annotation of <paramref name="drawing"/> (design 611, plan 5.C): its persistent-id block holds
    /// its sheet, its view (empty for one on the sheet itself) and its name, which is unique in its view (SOLIDWORKS gives an annotation no persistent id: 2026 SP4 and 2027 SP0, 7.C: drawings cases 9, 27 and 33); described by its
    /// kind, name and view.
    /// </summary>
    public string IssueAnnotation(ISwDocument drawing, AnnotationFacts annotation)
    {
        string where = annotation.View ?? "sheet " + annotation.Sheet;
        string description = $"{WireNames.ForEnum(annotation.Kind).Replace('_', ' ')} {annotation.Name} in {where}";
        byte[] id = Encoding.UTF8.GetBytes(annotation.Sheet + "\n" + (annotation.View ?? "") + "\n" + annotation.Name);
        return References.Encode(new ReferenceData(ReferenceKind.Annotation, DocumentKeys.Of(drawing.Info()), id, description));
    }

    /// <summary>
    /// The annotation <paramref name="text"/> names in <paramref name="drawing"/>, as SOLIDWORKS holds it now: an annotation
    /// reference issued in this drawing, or a name: one no other annotation of the drawing has, or name@view (or
    /// name@sheet for one on the sheet itself) when names repeat. reference_unresolved for one deleted, or whose view or
    /// sheet was renamed or deleted, since; invalid_argument for a name no annotation has, or one that names several.
    /// </summary>
    public AnnotationFacts ResolveAnnotation(ISwDocument doc, ISwDrawing drawing, string text, string field)
    {
        const string hint = "annotation.list lists them";
        var all = DrawingAnnotations.All(drawing);
        if (!References.IsReference(text))
        {
            var named = all.Where(a => string.Equals(a.Name, text, StringComparison.Ordinal)).ToList();
            int at = text.LastIndexOf('@');
            if (named.Count == 0 && at > 0)
            {
                string name = text.Substring(0, at), owner = text.Substring(at + 1);
                named = all.Where(a => string.Equals(a.Name, name, StringComparison.Ordinal) && string.Equals(a.View ?? a.Sheet, owner, StringComparison.Ordinal)).ToList();
            }
            if (named.Count == 1) return named[0];
            string what = named.Count == 0
                ? $"{doc.Info().Title} has no annotation named '{text}' ({hint})"
                : $"'{text}' names {named.Count} annotations ({string.Join(", ", named.Select(a => a.Name + "@" + (a.View ?? a.Sheet)))}); give its reference, or name@view";
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{field}: {what}", new JsonObject { ["field"] = field, ["name"] = text });
        }
        var data = References.Decode(text, field);
        if (data.Kind != ReferenceKind.Annotation)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field} names a {Wire(data.Kind)}, but this needs an annotation",
                new JsonObject { ["field"] = field, ["kind"] = Wire(data.Kind), ["accepted"] = new List<object?> { Wire(ReferenceKind.Annotation) } });
        }
        string docKey = DocumentKeys.Of(doc.Info());
        string now = _renames.Current(data.DocumentKey);
        if (!DocumentKeys.Same(now, docKey))
            throw Unresolved(text, field, data, "other_document", $"it belongs to {now}, not {docKey}", hint);
        var parts = Encoding.UTF8.GetString(data.PersistId).Split('\n');
        if (parts.Length != 3) throw Unresolved(text, field, data, "not_found", "it does not name an annotation's sheet, view and name", hint);
        string? view = parts[1].Length == 0 ? null : parts[1];
        var found = all.FirstOrDefault(a => a.Sheet == parts[0] && a.View == view && a.Name == parts[2]);
        return found ?? throw Unresolved(text, field, data, "not_found", "no annotation of that name is in that view now: it, or its view or sheet, was deleted or renamed", hint);
    }

    /// <summary>
    /// A reference to a table of <paramref name="drawing"/> (design 611, plan 5.D): its persistent-id block holds its sheet
    /// and its name, which is unique on its sheet (SOLIDWORKS gives a table's annotation no persistent id, as 5.C measured, 2026 SP4 and 2027 SP0, 7.C: drawings cases 9, 27 and 33,
    /// for annotations); described by its kind, name and sheet.
    /// </summary>
    public string IssueTable(ISwDocument drawing, TableFacts table)
    {
        string description = $"{(table.Bom ? "bill of materials" : "table")} {table.Name} on {table.Sheet}";
        byte[] id = Encoding.UTF8.GetBytes(table.Sheet + "\n" + table.Name);
        return References.Encode(new ReferenceData(ReferenceKind.Table, DocumentKeys.Of(drawing.Info()), id, description));
    }

    /// <summary>
    /// The table <paramref name="text"/> names in <paramref name="drawing"/>, as SOLIDWORKS holds it now: a table reference
    /// issued in this drawing, or a name: one no other table of the drawing has, or name@sheet when names repeat.
    /// reference_unresolved for one deleted, or whose sheet was renamed or deleted, since; invalid_argument for a name no
    /// table has, or one that names several.
    /// </summary>
    public TableFacts ResolveTable(ISwDocument doc, ISwDrawing drawing, string text, string field)
    {
        const string hint = "table.read lists them";
        var all = DrawingTables.All(drawing);
        if (!References.IsReference(text))
        {
            var named = all.Where(t => string.Equals(t.Name, text, StringComparison.Ordinal)).ToList();
            int at = text.LastIndexOf('@');
            if (named.Count == 0 && at > 0)
            {
                string name = text.Substring(0, at), sheet = text.Substring(at + 1);
                named = all.Where(t => string.Equals(t.Name, name, StringComparison.Ordinal) && string.Equals(t.Sheet, sheet, StringComparison.Ordinal)).ToList();
            }
            if (named.Count == 1) return named[0];
            string what = named.Count == 0
                ? $"{doc.Info().Title} has no table named '{text}' ({hint}: {string.Join(", ", all.Select(t => t.Name + "@" + t.Sheet).DefaultIfEmpty("none"))})"
                : $"'{text}' names {named.Count} tables ({string.Join(", ", named.Select(t => t.Name + "@" + t.Sheet))}); give its reference, or name@sheet";
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{field}: {what}", new JsonObject { ["field"] = field, ["name"] = text });
        }
        var data = References.Decode(text, field);
        if (data.Kind != ReferenceKind.Table)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field} names a {Wire(data.Kind)}, but this needs a table",
                new JsonObject { ["field"] = field, ["kind"] = Wire(data.Kind), ["accepted"] = new List<object?> { Wire(ReferenceKind.Table) } });
        }
        string docKey = DocumentKeys.Of(doc.Info());
        string now = _renames.Current(data.DocumentKey);
        if (!DocumentKeys.Same(now, docKey))
            throw Unresolved(text, field, data, "other_document", $"it belongs to {now}, not {docKey}", hint);
        var parts = Encoding.UTF8.GetString(data.PersistId).Split('\n');
        if (parts.Length != 2) throw Unresolved(text, field, data, "not_found", "it does not name a table's sheet and name", hint);
        var found = all.FirstOrDefault(t => t.Sheet == parts[0] && t.Name == parts[1]);
        return found ?? throw Unresolved(text, field, data, "not_found", "no table of that name is on that sheet now: it, or its sheet, was deleted or renamed", hint);
    }

    string ResolveByName(ISwDocument doc, string text, string field, ReferenceKind kind, IReadOnlyList<string> names, string hint)
    {
        if (!References.IsReference(text))
        {
            string? match = names.FirstOrDefault(n => string.Equals(n, text, StringComparison.Ordinal))
                ?? (names.Count(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase)) == 1 ? names.First(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase)) : null);
            if (match != null) return match;
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field}: {doc.Info().Title} has no {Wire(kind)} named '{text}' ({hint}: {string.Join(", ", names.DefaultIfEmpty("none"))})",
                new JsonObject { ["field"] = field, ["name"] = text, [kind == ReferenceKind.Sheet ? "sheets" : "views"] = names.Select(n => (object?)n).ToList() });
        }
        var data = References.Decode(text, field);
        if (data.Kind != kind)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                $"{field} names a {Wire(data.Kind)}, but this needs a {Wire(kind)}",
                new JsonObject { ["field"] = field, ["kind"] = Wire(data.Kind), ["accepted"] = new List<object?> { Wire(kind) } });
        }
        string docKey = DocumentKeys.Of(doc.Info());
        string now = _renames.Current(data.DocumentKey);
        if (!DocumentKeys.Same(now, docKey))
            throw Unresolved(text, field, data, "other_document", $"it belongs to {now}, not {docKey}", hint);
        string name = Encoding.UTF8.GetString(data.PersistId);
        if (names.Contains(name, StringComparer.Ordinal)) return name;
        throw Unresolved(text, field, data, "not_found", $"no {Wire(kind)} is named {name} now: it was renamed or deleted", hint);
    }

    static SwAgentException Unresolved(string text, string field, ReferenceData data, string reason, string why, string hint = "model.find, model.tree") =>
        new SwAgentException(ErrorCode.ReferenceUnresolved,
            $"{field} no longer resolves: {why}. It was the {data.Description}. Find it again ({hint}) rather than guessing",
            new JsonObject
            {
                ["field"] = field,
                ["reference"] = text,
                ["kind"] = Wire(data.Kind),
                ["last_was"] = data.Description,
                ["reason"] = reason,
            });

    static string Wire(ReferenceKind kind) => WireNames.ForEnum(kind);
}
