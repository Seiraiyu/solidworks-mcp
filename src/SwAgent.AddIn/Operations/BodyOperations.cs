using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>Bodies as results report them (design 1135, Bodies; plan 11.A).</summary>
public static class BodyFactsInfo
{
    public static BodyInfo Of(ReferenceService references, ISwDocument doc, BodyFacts b) => new BodyInfo
    {
        Name = b.Name,
        Reference = references.IssueBody(doc, b.Body, b.Name),
        Kind = b.Kind,
        Faces = b.Faces,
        VolumeMm3 = b.Kind == BodyKind.Solid ? b.VolumeMm3 : (double?)null,
        AreaMm2 = b.AreaMm2,
        Centroid = b.Centroid,
        Box = b.Box,
        Hidden = b.Hidden,
        CutListItem = b.CutListItem,
    };
}

public sealed class BodyListOperation : Operation<BodyListRequest, BodyListResult>
{
    readonly AddInServices _services;

    public BodyListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override BodyListResult Run(BodyListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindPart(_services.SolidWorks, request.Document, Name);
        var bodies = doc.ListBodies().Where(b => request.Kind == null || b.Kind == request.Kind).ToList();
        return new BodyListResult { Document = doc.Info(), Bodies = bodies.Select(b => BodyFactsInfo.Of(_services.References, doc, b)).ToList() };
    }

    /// <summary>Every body listed is still in the part, as many as were listed, and each reference resolves to it.</summary>
    protected override void Verify(BodyListRequest request, BodyListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.FindPart(_services.SolidWorks, request.Document, Name);
        int now = doc.ListBodies().Count(b => request.Kind == null || b.Kind == request.Kind);
        if (now != result.Bodies.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"body.list listed {result.Bodies.Count} bodies, and the part has {now}",
                new JsonObject { ["check"] = "count", ["expected"] = result.Bodies.Count, ["measured"] = now });
        }
        foreach (var b in result.Bodies.Where(b => b.Reference != null))
        {
            string resolved = _services.References.ResolveBody(doc, b.Reference!, "reference").Name;
            if (resolved != b.Name)
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the reference listed for {b.Name} resolves to {resolved}", new JsonObject { ["check"] = "reference" });
        }
    }
}

/// <summary>
/// A feature's scope (design 1135, Bodies): the solid bodies a cut cuts or a merging boss merges into, applied by
/// editing the feature's definition just after it is made, and checked by every other solid body keeping its volume.
/// </summary>
public sealed class BodyScope
{
    BodyScope(List<BodyFacts> scoped, List<BodyFacts> outside)
    {
        Scoped = scoped;
        Outside = outside;
    }

    public List<BodyFacts> Scoped { get; }
    public List<BodyFacts> Outside { get; }

    /// <summary>The scope <paramref name="bodies"/> names, or null without one; invalid_argument for a boss that does not merge, an empty list, a surface or a body named twice.</summary>
    public static BodyScope? Resolve(ReferenceService references, ISwDocument doc, IReadOnlyList<string>? bodies, bool cut, bool merge)
    {
        if (bodies == null) return null;
        if (bodies.Count == 0) throw FeatureFacts.Invalid("bodies", "bodies: name at least one body, or leave bodies out for SOLIDWORKS' own choice");
        if (!cut && !merge) throw FeatureFacts.Invalid("bodies", "bodies is the bodies a boss merges into; with merge false the boss is a body of its own and merges into none");
        var scoped = new List<BodyFacts>();
        for (int i = 0; i < bodies.Count; i++)
        {
            var b = references.ResolveBody(doc, bodies[i], $"/bodies/{i}", BodyKind.Solid);
            if (scoped.Any(s => s.Name == b.Name)) throw FeatureFacts.Invalid($"/bodies/{i}", $"/bodies/{i} names {b.Name} again");
            scoped.Add(b);
        }
        var outside = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid && scoped.All(s => s.Name != b.Name)).ToList();
        return new BodyScope(scoped, outside);
    }

    string Names(IEnumerable<BodyFacts> bodies) => string.Join(", ", bodies.Select(b => b.Name));

    /// <summary>Limits <paramref name="feature"/> to the scope; operation_failed when SOLIDWORKS refuses (the caller's transaction deletes the feature).</summary>
    public void Apply(ISwDocument doc, object feature, string what)
    {
        if (!doc.SetFeatureScope(feature, Scoped.Select(b => b.Body).ToList()))
        {
            throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not limit the {what} to {Names(Scoped)}",
                new JsonObject { ["bodies"] = Scoped.Select(b => (object?)b.Name).ToList() });
        }
        doc.Rebuild(false);
    }

    /// <summary>Every solid body outside the scope is still there with its volume (within 1e-9 relative: an untouched body measures the same).</summary>
    public void Check(ISwDocument doc, FeatureResult result, string what)
    {
        var now = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();
        foreach (var b in Outside)
        {
            var same = now.FirstOrDefault(n => n.Name == b.Name);
            if (same == null || !BodyChecks.SameVolume(b.VolumeMm3, same.VolumeMm3, 1e-9))
            {
                string after = same == null ? "gone" : FormattableString.Invariant($"{same.VolumeMm3:0.###} mm³");
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the {what} changed {b.Name}, which is outside its scope ({Names(Scoped)}): {b.VolumeMm3:0.###} mm³ -> {after}"),
                    new JsonObject { ["check"] = "scope", ["body"] = b.Name });
            }
        }
        result.Checks.Add($"the {Outside.Count} bodies outside the scope ({Names(Outside)}) kept their volumes");
    }
}

/// <summary>What the body changes share (design 1135, Bodies): resolving the bodies named, and recording the feature made.</summary>
public static class BodyChanges
{
    /// <summary>The bodies named, each once, of <paramref name="kind"/> when given; fields /<paramref name="field"/>/i.</summary>
    public static List<BodyFacts> Named(ReferenceService references, ISwDocument doc, IReadOnlyList<string>? texts, string field, BodyKind? kind)
    {
        if (texts == null || texts.Count == 0) throw FeatureFacts.Invalid(field, $"{field}: name at least one body (body.list lists them)");
        var list = new List<BodyFacts>();
        for (int i = 0; i < texts.Count; i++)
        {
            string at = $"/{field}/{i}";
            var b = references.ResolveBody(doc, texts[i], at, kind);
            if (list.Any(x => ReferenceEquals(x.Body, b.Body) || x.Name == b.Name)) throw FeatureFacts.Invalid(at, $"{at} names {b.Name} again");
            list.Add(b);
        }
        return list;
    }

    /// <summary>Records the body feature in the transaction (deleting it takes the change back) and describes it.</summary>
    public static EntityInfo Made(ReferenceService references, ISwDocument doc, object feature, ModelTransaction tx) =>
        FeatureFacts.Made(references, doc, feature, tx).Feature;

    /// <summary>Every body in <paramref name="before"/> not named in <paramref name="changed"/> is still there by name with its volume (or area) and centre.</summary>
    public static void Untouched(IReadOnlyList<BodyFacts> before, IReadOnlyList<BodyFacts> now, ICollection<string> changed, BodyChangeResult result, string what)
    {
        var kept = before.Where(b => !changed.Contains(b.Name)).ToList();
        foreach (var b in kept)
        {
            var same = now.FirstOrDefault(n => n.Name == b.Name && n.Kind == b.Kind);
            if (same == null || BodyChecks.Match(new[] { b.Signature }, new[] { same.Signature }).Missing.Count > 0)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} changed {b.Name}, which it was not given",
                    new JsonObject { ["check"] = "untouched", ["body"] = b.Name });
            }
        }
        if (kept.Count > 0) result.Checks.Add($"the bodies not named ({string.Join(", ", kept.Select(b => b.Name))}) are as they were");
    }

    public static string Mm3(double v) => FormattableString.Invariant($"{v:0.###} mm³");
}

public sealed class BodyCombineOperation : ModelChangeOperation<BodyCombineRequest, BodyChangeResult>
{
    List<BodyFacts> _before = new List<BodyFacts>();
    List<BodyFacts> _used = new List<BodyFacts>();
    BooleanOutcome? _expected;

    public BodyCombineOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(BodyCombineRequest request) => request.Document;

    protected override BodyChangeResult Change(ISwDocument doc, BodyCombineRequest request, ModelTransaction tx, IOperationContext context)
    {
        var references = Services.References;
        bool subtract = request.Operation == BodyBoolean.Subtract;
        if (!subtract && request.Main != null) throw FeatureFacts.Invalid("main", "main is the body subtract takes from; add and common treat every body alike, so name them all in bodies");
        if (subtract && request.Main == null) throw FeatureFacts.Invalid("main", "subtract needs main: the body the others are taken from");
        var bodies = BodyChanges.Named(references, doc, request.Bodies, "bodies", BodyKind.Solid);
        if (subtract)
        {
            var main = references.ResolveBody(doc, request.Main!, "main", BodyKind.Solid);
            int again = bodies.FindIndex(b => b.Name == main.Name);
            if (again >= 0) throw FeatureFacts.Invalid($"/bodies/{again}", $"/bodies/{again} is main, {main.Name}; bodies are what is taken from it");
            bodies.Insert(0, main);
        }
        else if (bodies.Count < 2)
        {
            throw FeatureFacts.Invalid("bodies", $"{WireNames.ForEnum(request.Operation)} needs at least two bodies");
        }
        _used = bodies;
        _before = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();
        var tools = bodies.Skip(1).Select(b => b.Body).ToList();
        _expected = doc.TryBoolean(request.Operation, bodies[0].Body, tools);
        string what = $"{WireNames.ForEnum(request.Operation)} combine";
        var feature = doc.Combine(request.Operation, bodies[0].Body, tools)
            ?? throw FeatureFacts.NotMade(doc, what, $"of {string.Join(", ", bodies.Select(b => b.Name))}", "check that the bodies touch (add) or overlap (subtract, common)");
        return new BodyChangeResult { Feature = BodyChanges.Made(references, doc, feature, tx) };
    }

    /// <summary>The bodies not named are untouched; the result's volume is the modeller's and within the boolean's bounds.</summary>
    protected override void Check(ISwDocument doc, BodyCombineRequest request, BodyChangeResult result)
    {
        string what = $"{WireNames.ForEnum(request.Operation)} combine";
        var now = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();
        var usedNames = new HashSet<string>(_used.Select(b => b.Name), StringComparer.Ordinal);
        BodyChanges.Untouched(_before, now, usedNames, result, what);
        var untouched = new HashSet<string>(_before.Where(b => !usedNames.Contains(b.Name)).Select(b => b.Name), StringComparer.Ordinal);
        var made = now.Where(b => !untouched.Contains(b.Name)).ToList();
        if (made.Count == 0) throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} left no body", new JsonObject { ["check"] = "bodies" });
        double volume = made.Sum(b => b.VolumeMm3);
        string? outOfBounds = BodyChecks.CombineBounds(request.Operation, _used[0].VolumeMm3, _used.Skip(1).Select(b => b.VolumeMm3).ToList(), volume);
        if (outOfBounds != null)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} is not what it should be: {outOfBounds}", new JsonObject { ["check"] = "bounds", ["measured"] = volume });
        if (_expected != null)
        {
            if (!BodyChecks.SameVolume(_expected.VolumeMm3, volume) || made.Count != _expected.Pieces)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the {what} left {made.Count} bodies of {BodyChanges.Mm3(volume)}; the modeller gives {_expected.Pieces} of {BodyChanges.Mm3(_expected.VolumeMm3)}",
                    new JsonObject { ["check"] = "volume", ["expected"] = _expected.VolumeMm3, ["measured"] = volume });
            }
            result.Checks.Add($"{made.Count} bodies of {BodyChanges.Mm3(volume)}, the modeller's {BodyChanges.Mm3(_expected.VolumeMm3)} for the same boolean on temporary copies");
        }
        else
        {
            result.Checks.Add($"{BodyChanges.Mm3(volume)} lies within the {WireNames.ForEnum(request.Operation)} bounds (the modeller gave no volume to compare; bounds only)");
        }
        result.Bodies = made.Select(b => BodyFactsInfo.Of(Services.References, doc, b)).ToList();
    }
}

public sealed class BodySplitOperation : ModelChangeOperation<BodySplitRequest, BodyChangeResult>
{
    List<BodyFacts> _before = new List<BodyFacts>();
    HashSet<string> _mayChange = new HashSet<string>(StringComparer.Ordinal);

    public BodySplitOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(BodySplitRequest request) => request.Document;

    protected override BodyChangeResult Change(ISwDocument doc, BodySplitRequest request, ModelTransaction tx, IOperationContext context)
    {
        var references = Services.References;
        if (request.Tools == null || request.Tools.Count == 0) throw FeatureFacts.Invalid("tools", "tools: name at least one plane, planar face, sketch or surface body to split with");
        var tools = new List<object>();
        for (int i = 0; i < request.Tools.Count; i++) tools.Add(Tool(doc, request.Tools[i], $"/tools/{i}"));
        _before = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();
        var allowed = request.Bodies == null ? _before : BodyChanges.Named(references, doc, request.Bodies, "bodies", BodyKind.Solid);
        _mayChange = new HashSet<string>(allowed.Select(b => b.Name), StringComparer.Ordinal);
        var feature = doc.Split(tools)
            ?? throw FeatureFacts.NotMade(doc, "split", $"with {request.Tools.Count} tools", "check that the tools cross a body");
        return new BodyChangeResult { Feature = BodyChanges.Made(references, doc, feature, tx) };
    }

    /// <summary>A tool: a surface body (by reference or by name), or a plane, planar face or sketch.</summary>
    object Tool(ISwDocument doc, string text, string field)
    {
        var references = Services.References;
        if (References.KindOf(text) == ReferenceKind.Body) return references.ResolveBody(doc, text, field, BodyKind.Surface).Body;
        // A surface body is usually named after the feature that made it (Surface-Plane1), so a surface body's name wins over that feature's.
        if (!References.IsReference(text) && doc.ListBodies().Any(b => b.Kind == BodyKind.Surface && b.Name == text))
            return references.ResolveBody(doc, text, field, BodyKind.Surface).Body;
        var (entity, kind) = references.Resolve(doc, text, field, ReferenceKind.Plane, ReferenceKind.Face, ReferenceKind.Sketch);
        if (kind == ReferenceKind.Face && doc.Describe(entity).Geometry != GeometryType.Plane)
            throw FeatureFacts.Invalid(field, $"{field}: a face that splits must be planar; give a surface body for a curved cut");
        return entity;
    }

    /// <summary>There are more bodies; the bodies that may change hold the same volume in their pieces; no other body changed.</summary>
    protected override void Check(ISwDocument doc, BodySplitRequest request, BodyChangeResult result)
    {
        var now = doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();
        if (now.Count <= _before.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the split left {now.Count} bodies, no more than the {_before.Count} before: the tools crossed no body",
                new JsonObject { ["check"] = "bodies", ["before"] = _before.Count, ["after"] = now.Count });
        }
        BodyChanges.Untouched(_before, now, _mayChange, result, "split");
        var untouched = new HashSet<string>(_before.Where(b => !_mayChange.Contains(b.Name)).Select(b => b.Name), StringComparer.Ordinal);
        var pieces = now.Where(b => !untouched.Contains(b.Name)).ToList();
        double before = _before.Where(b => _mayChange.Contains(b.Name)).Sum(b => b.VolumeMm3), after = pieces.Sum(b => b.VolumeMm3);
        if (!BodyChecks.SameVolume(before, after))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the split's pieces hold {BodyChanges.Mm3(after)}, and the bodies split held {BodyChanges.Mm3(before)}",
                new JsonObject { ["check"] = "volume", ["expected"] = before, ["measured"] = after });
        }
        result.Checks.Add($"{pieces.Count} pieces of {BodyChanges.Mm3(after)} in all, as the bodies split held");
        result.Bodies = pieces.Select(b => BodyFactsInfo.Of(Services.References, doc, b)).ToList();
    }
}

public sealed class BodyMoveCopyOperation : ModelChangeOperation<BodyMoveCopyRequest, BodyChangeResult>
{
    List<BodyFacts> _before = new List<BodyFacts>();
    List<BodyFacts> _moved = new List<BodyFacts>();

    public BodyMoveCopyOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(BodyMoveCopyRequest request) => request.Document;

    static string What(BodyMoveCopyRequest request) => request.Copy == true ? "copy" : "move";

    protected override BodyChangeResult Change(ISwDocument doc, BodyMoveCopyRequest request, ModelTransaction tx, IOperationContext context)
    {
        if (request.TranslateMm != null && request.Rotate != null) throw FeatureFacts.Invalid("rotate", "give translate_mm or rotate, not both: one transform per call keeps the check exact; make two calls");
        if (request.TranslateMm == null && request.Rotate == null) throw FeatureFacts.Invalid("translate_mm", "give translate_mm (mm) or rotate");
        if (request.TranslateMm is Vector3 t)
        {
            double length = Math.Sqrt(t.X * t.X + t.Y * t.Y + t.Z * t.Z);
            if (double.IsNaN(length) || length == 0 || length > SketchDraft.Reach) throw FeatureFacts.Invalid("translate_mm", $"translate_mm must move by more than 0 and at most {SketchDraft.Reach} mm");
        }
        if (request.Rotate is BodyRotation r && (double.IsNaN(r.AngleDeg) || r.AngleDeg == 0 || Math.Abs(r.AngleDeg) >= 360))
            throw FeatureFacts.Invalid("/rotate/angle_deg", "angle_deg must be more than -360 and less than 360, and not 0");
        _moved = BodyChanges.Named(Services.References, doc, request.Bodies, "bodies", null);
        _before = doc.ListBodies().ToList();
        var feature = doc.MoveCopy(_moved.Select(b => b.Body).ToList(), request.TranslateMm, request.Rotate, request.Copy == true)
            ?? throw FeatureFacts.NotMade(doc, What(request), $"of {string.Join(", ", _moved.Select(b => b.Name))}", "check that the bodies can be moved (a body other features build on moves with them)");
        return new BodyChangeResult { Feature = BodyChanges.Made(Services.References, doc, feature, tx) };
    }

    /// <summary>Each body is where the transform puts it, with its size; a copy adds one body per body and leaves the originals; a translation moves the box as much.</summary>
    protected override void Check(ISwDocument doc, BodyMoveCopyRequest request, BodyChangeResult result)
    {
        bool copy = request.Copy == true;
        var now = doc.ListBodies().ToList();
        int expectedCount = _before.Count + (copy ? _moved.Count : 0);
        if (now.Count != expectedCount)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What(request)} left {now.Count} bodies; {expectedCount} were expected",
                new JsonObject { ["check"] = "bodies", ["expected"] = expectedCount, ["measured"] = now.Count });
        }
        var expected = _moved.Select(b => new BodySignature(b.Kind, b.Signature.Size, BodyChecks.Moved(b.Centroid, request.TranslateMm, request.Rotate))).ToList();
        if (copy) expected.AddRange(_moved.Select(b => b.Signature));
        var stay = _before.Where(b => _moved.All(m => m.Name != b.Name)).Select(b => b.Signature);
        var (missing, _) = BodyChecks.Match(expected.Concat(stay).ToList(), now.Select(b => b.Signature).ToList());
        if (missing.Count > 0)
        {
            int i = missing[0];
            string which = i < _moved.Count ? $"{_moved[i].Name} is not where the transform puts it ({Text(expected[i].Centroid)})" : "a body that should not have moved did";
            throw new SwAgentException(ErrorCode.VerificationFailed, $"after the {What(request)}, {which}", new JsonObject { ["check"] = "position" });
        }
        var landed = now.Where(n => expected.Take(_moved.Count).Any(e => e.Kind == n.Kind && BodyChecks.SamePoint(e.Centroid, n.Centroid) && BodyChecks.SameVolume(e.Size, n.Signature.Size))).ToList();
        if (request.TranslateMm is Vector3 t)
        {
            foreach (var m in _moved.Where(m => m.Box != null))
            {
                var at = BodyChecks.Moved(m.Box!.Min, t, null);
                if (!landed.Any(n => n.Box != null && BodyChecks.SamePoint(n.Box.Min, at)))
                    throw new SwAgentException(ErrorCode.VerificationFailed, $"{m.Name}'s box did not move by the translation", new JsonObject { ["check"] = "box" });
            }
        }
        result.Checks.Add($"{_moved.Count} bodies {(copy ? "copied" : "moved")}, each centre where the transform puts it within {BodyChecks.PositionMm} mm, each the same size{(copy ? ", the originals where they were" : "")}");
        result.Bodies = landed.Select(b => BodyFactsInfo.Of(Services.References, doc, b)).ToList();
    }

    static string Text(Point3 p) => FormattableString.Invariant($"{p.X:0.####}, {p.Y:0.####}, {p.Z:0.####} mm");
}

public sealed class BodyDeleteOperation : ModelChangeOperation<BodyDeleteRequest, BodyChangeResult>
{
    List<BodyFacts> _remain = new List<BodyFacts>();

    public BodyDeleteOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(BodyDeleteRequest request) => request.Document;

    protected override BodyChangeResult Change(ISwDocument doc, BodyDeleteRequest request, ModelTransaction tx, IOperationContext context)
    {
        bool keep = request.Keep == true;
        var named = BodyChanges.Named(Services.References, doc, request.Bodies, "bodies", null);
        var all = doc.ListBodies().ToList();
        if (keep && named.Count == all.Count) throw FeatureFacts.Invalid("bodies", "keep names every body, so nothing would be deleted");
        _remain = all.Where(b => keep == named.Any(n => n.Name == b.Name && n.Kind == b.Kind)).ToList();
        var feature = doc.DeleteBodies(named.Select(b => b.Body).ToList(), keep)
            ?? throw FeatureFacts.NotMade(doc, keep ? "keep body" : "delete body", $"of {string.Join(", ", named.Select(b => b.Name))}", "check that the bodies are in the part");
        return new BodyChangeResult { Feature = BodyChanges.Made(Services.References, doc, feature, tx) };
    }

    /// <summary>The bodies remaining are exactly those expected, each with its size and centre.</summary>
    protected override void Check(ISwDocument doc, BodyDeleteRequest request, BodyChangeResult result)
    {
        var now = doc.ListBodies().ToList();
        var (missing, extra) = BodyChecks.Match(_remain.Select(b => b.Signature).ToList(), now.Select(b => b.Signature).ToList());
        if (missing.Count > 0 || extra.Count > 0)
        {
            string what = missing.Count > 0
                ? $"{string.Join(", ", missing.Select(i => _remain[i].Name))} should remain and did not"
                : $"{string.Join(", ", extra.Select(i => now[i].Name))} should be gone and is not";
            throw new SwAgentException(ErrorCode.VerificationFailed, $"after the {(request.Keep == true ? "keep" : "delete")} body, {what}", new JsonObject { ["check"] = "bodies" });
        }
        result.Checks.Add($"exactly the {now.Count} bodies expected remain ({string.Join(", ", now.Select(b => b.Name))}), each as it was");
        result.Bodies = now.Select(b => BodyFactsInfo.Of(Services.References, doc, b)).ToList();
    }
}
