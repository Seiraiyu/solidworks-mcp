using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the weldment operations (design 1135, Weldments; plan 11.F) share: SOLIDWORKS' type names, the tolerances and the checks.</summary>
public static partial class WeldmentFacts
{
    // SOLIDWORKS' type names (IFeature.GetTypeName2) [MEASURED: Task 13 reads them on 2027; Task 14 writes what it read].
    public const string MemberType = "WeldMemberFeat";
    public const string TrimType = "WeldCornerFeat";
    public const string EndCapType = "EndCapFeat";
    public const string GussetType = "GussetFeat";

    /// <summary>A cut-list item's folder (11.A's body.list reads them by this name).</summary>
    public const string CutListType = "CutListFolder";

    /// <summary>How close an end must lie to its boundary, or a corner to a member's box, mm.</summary>
    public const double PositionMm = 1e-6;

    /// <summary>A cap's or gusset's volume to its prediction, relative (design 1135).</summary>
    public const double VolumeTolerance = 1e-6;

    /// <summary>The profile library: the preference's folders, else the running version's own (never written; Q1551).</summary>
    public static ProfileCatalogue Catalogue(AddInServices services) =>
        WeldmentProfiles.Read(services.SolidWorks.WeldmentProfileFolders(), WeldmentProfiles.VersionFolder(services.SolidWorks.RevisionNumber, services.ProgramData));

    /// <summary>Records a feature just made in the transaction (deleting it, never its sketches, takes it back), and starts the result.</summary>
    public static WeldmentResult Made(ReferenceService references, ISwDocument doc, object feature, ModelTransaction tx)
    {
        var made = new CreatedItem { Name = doc.Describe(feature).Name ?? "a feature", Kind = doc.KindOf(feature) ?? ReferenceKind.Feature };
        tx.Made(made, () =>
        {
            doc.Delete(feature, children: false, absorbed: false);
            doc.Rebuild(false);
        });
        var result = new WeldmentResult { Feature = references.Describe(doc, feature) };
        made.Reference = result.Feature.Reference;
        return result;
    }

    /// <summary>The folder features SOLIDWORKS keeps bodies in, which a change never records as made.</summary>
    static readonly HashSet<string> Folders = new HashSet<string>(StringComparer.Ordinal) { "SolidBodyFolder", "SurfaceBodyFolder", CutListType };

    /// <summary>
    /// Records every top-level feature the call added besides <paramref name="made"/> (a structural member's Weldment
    /// feature), so a rollback deletes them after the feature itself. Called whether or not the feature was made.
    /// </summary>
    public static void RecordAdded(ISwDocument doc, ModelTransaction tx, HashSet<string> before, object? made)
    {
        string? name = made == null ? null : doc.Describe(made).Name;
        foreach (var f in doc.Features().Where(f => f.Parent == null && !before.Contains(f.Name) && f.Name != name && !Folders.Contains(f.Type)).ToList())
        {
            var feature = f.Feature;
            tx.Made(new CreatedItem { Name = f.Name, Kind = ReferenceKind.Feature }, () =>
            {
                doc.Delete(feature, children: false, absorbed: false);
                doc.Rebuild(false);
            });
        }
    }

    /// <summary>The part's solid bodies now.</summary>
    public static List<BodyFacts> Solids(ISwDocument doc) => doc.ListBodies().Where(b => b.Kind == BodyKind.Solid).ToList();

    /// <summary>The solid bodies whose names were not there before.</summary>
    public static List<BodyFacts> NewSolids(ISwDocument doc, IReadOnlyList<BodyFacts> before)
    {
        var names = new HashSet<string>(before.Select(b => b.Name), StringComparer.Ordinal);
        return Solids(doc).Where(b => !names.Contains(b.Name)).ToList();
    }

    /// <summary>Every body of <paramref name="before"/> but <paramref name="except"/> is still there with its volume and centre (BodyChecks.Match); verification_failed otherwise.</summary>
    public static void Untouched(ISwDocument doc, WeldmentResult result, string what, IReadOnlyList<BodyFacts> before, ICollection<string> except)
    {
        var kept = before.Where(b => !except.Contains(b.Name)).ToList();
        if (kept.Count == 0) return;
        var (missing, _) = BodyChecks.Match(kept.Select(b => b.Signature).ToList(), Solids(doc).Select(b => b.Signature).ToList());
        if (missing.Count > 0)
        {
            var names = missing.Select(i => kept[i].Name).ToList();
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} changed {string.Join(", ", names)}, which it was not to touch",
                new JsonObject { ["check"] = "others", ["bodies"] = names.Select(n => (object?)n).ToList() });
        }
        result.Checks.Add($"the part's other {kept.Count} solid {(kept.Count == 1 ? "body keeps its" : "bodies keep their")} volume and centre");
    }

    /// <summary>A body as the result names it.</summary>
    public static WeldmentBody Body(ReferenceService references, ISwDocument doc, BodyFacts b) =>
        new WeldmentBody { Name = b.Name, Reference = references.IssueBody(doc, b.Body, b.Name), VolumeMm3 = b.VolumeMm3 };

    /// <summary>Whether <paramref name="p"/> lies in the box, to <see cref="PositionMm"/>.</summary>
    public static bool Inside(Box3? box, Point3 p) => box != null
        && p.X >= box.Min.X - PositionMm && p.X <= box.Max.X + PositionMm
        && p.Y >= box.Min.Y - PositionMm && p.Y <= box.Max.Y + PositionMm
        && p.Z >= box.Min.Z - PositionMm && p.Z <= box.Max.Z + PositionMm;

    public static Point3 Middle(ModelCurve line) => new Point3((line.Start.X + line.End.X) / 2, (line.Start.Y + line.End.Y) / 2, (line.Start.Z + line.End.Z) / 2);

    /// <summary>
    /// The feature's definition reads back every number of <paramref name="asked"/> to 1e-9 relative and every text in any
    /// case (11.A: a double set in a definition may not take); verification_failed (check definition) otherwise.
    /// </summary>
    public static void ReadsBack(ISwDocument doc, WeldmentResult result, object feature, WeldmentDefinition asked, string what)
    {
        var read = doc.ReadWeldment(feature)
            ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} has no definition SOLIDWORKS reads back as a {what}",
                new JsonObject { ["check"] = "definition" });
        foreach (var pair in asked.Numbers)
        {
            bool has = read.Numbers.TryGetValue(pair.Key, out double got);
            if (!has || Math.Abs(got - pair.Value) > 1e-9 * Math.Max(1, Math.Abs(pair.Value)))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the {what} {result.Feature.Name} reads back {pair.Key} {(has ? got.ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture) : "missing")}, not {pair.Value:0.#########} as asked"),
                    new JsonObject { ["check"] = "definition", ["field"] = pair.Key, ["expected"] = pair.Value, ["measured"] = has ? got : (double?)null });
            }
        }
        foreach (var pair in asked.Texts)
        {
            if (!read.Texts.TryGetValue(pair.Key, out string? got) || !string.Equals(got, pair.Value, StringComparison.OrdinalIgnoreCase))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed, $"the {what} {result.Feature.Name} reads back {pair.Key} '{got}', not '{pair.Value}' as asked",
                    new JsonObject { ["check"] = "definition", ["field"] = pair.Key, ["expected"] = pair.Value, ["measured"] = got });
            }
        }
        var said = asked.Numbers.Select(p => FormattableString.Invariant($"{p.Key} {p.Value:0.######}")).Concat(asked.Texts.Select(p => $"{p.Key} {p.Value}")).ToList();
        result.Checks.Add($"the definition reads back {string.Join(", ", said)}");
    }

    /// <summary>One thing members end at: a face, a reference plane (with its origin and normal) or a solid body.</summary>
    public sealed class Bound
    {
        public Bound(object entity, ReferenceKind kind, string name, EntityInfo info)
        {
            Entity = entity;
            Kind = kind;
            Name = name;
            Info = info;
        }

        public object Entity { get; }
        public ReferenceKind Kind { get; }
        public string Name { get; }
        public EntityInfo Info { get; }
    }

    /// <summary>A boundary named by a body's reference or name (a solid body), else a face's reference or a plane's name or reference.</summary>
    public static Bound Boundary(ReferenceService references, ISwDocument doc, string text, string field)
    {
        bool body = References.IsReference(text)
            ? References.Decode(text, field).Kind == ReferenceKind.Body
            : doc.ListBodies().Any(b => b.Kind == BodyKind.Solid && b.Name == text);
        if (body)
        {
            var b = references.ResolveBody(doc, text, field, BodyKind.Solid);
            return new Bound(b.Body, ReferenceKind.Body, b.Name, new EntityInfo { Name = b.Name });
        }
        var (entity, kind) = references.Resolve(doc, text, field, ReferenceKind.Face, ReferenceKind.Plane);
        var info = doc.Describe(entity);
        return new Bound(entity, kind, info.Name ?? text, info);
    }

    /// <summary>
    /// How far <paramref name="p"/> is from the nearest of the boundaries, mm: a plane by its origin and normal, a face
    /// by SOLIDWORKS' distance, a body by its nearest face (the body of that name now, if it changed).
    /// </summary>
    public static double OffBoundary(ISwDocument doc, IReadOnlyList<Bound> bounds, IReadOnlyList<BodyFacts> now, Point3 p) => bounds.Min(b =>
    {
        if (b.Kind == ReferenceKind.Plane && b.Info.Origin != null && b.Info.Normal != null)
            return Math.Abs(SketchCurves.Dot(SketchCurves.Minus(p, b.Info.Origin), SketchCurves.Unit(b.Info.Normal)));
        if (b.Kind == ReferenceKind.Body)
        {
            var body = now.FirstOrDefault(x => x.Name == b.Name)?.Body ?? b.Entity;
            return doc.TopologyOf(body, TopologyKind.Face).Select(f => doc.DistanceMm(f, p)).DefaultIfEmpty(double.MaxValue).Min();
        }
        return doc.DistanceMm(b.Entity, p);
    });
}

/// <summary>weldment.profiles (design 1135, Weldments): the profile library SOLIDWORKS offers, read from its folders without SOLIDWORKS' help but for the preference and a library's configurations.</summary>
public sealed class WeldmentProfilesOperation : Operation<WeldmentProfilesRequest, WeldmentProfilesResult>
{
    readonly AddInServices _services;

    public WeldmentProfilesOperation(AddInServices services)
    {
        _services = services;
    }

    protected override WeldmentProfilesResult Run(WeldmentProfilesRequest request, IOperationContext context)
    {
        if (request.Type != null && request.Standard == null)
            throw FeatureFacts.Invalid("type", "type: name its standard too; without standard, weldment.profiles lists every standard's types");
        var c = WeldmentFacts.Catalogue(_services);
        var result = new WeldmentProfilesResult { Folders = c.Folders.ToList(), Missing = c.Missing.ToList(), Fallback = c.Fallback, Standards = c.Standards };
        if (c.Fallback != null) context.Log.Info($"weldment.profiles: none of the preference's folders exists ({string.Join("; ", c.Missing)}); read {c.Fallback}");
        if (request.Standard == null)
        {
            result.Types = c.Types.Select(t => new WeldmentProfileType { Standard = t.Standard, Type = t.Type, Path = t.Path }).ToList();
            return result;
        }
        var types = request.Type != null
            ? new List<ProfileType> { WeldmentProfiles.FindType(c, request.Standard, request.Type) }
            : c.Types.Where(t => string.Equals(t.Standard, WeldmentProfiles.FindStandard(c, request.Standard), StringComparison.OrdinalIgnoreCase)).ToList();
        result.Types = types.Select(t => new WeldmentProfileType
        {
            Standard = t.Standard, Type = t.Type, Path = t.Path,
            Sizes = WeldmentProfiles.Sizes(c, t, _services.SolidWorks.LibraryConfigurations)
                .Select(s => new WeldmentProfileSize { Size = s.Size, AreaMm2 = s.AreaMm2, WidthMm = s.WidthMm, HeightMm = s.HeightMm }).ToList(),
        }).ToList();
        return result;
    }

    /// <summary>The library is files on disk, and SOLIDWORKS changed nothing: there is nothing to read again.</summary>
    protected override void Verify(WeldmentProfilesRequest request, WeldmentProfilesResult result, IOperationContext context)
    {
    }
}

/// <summary>
/// A weldment change (design 1135, Weldments; plan 11.F). Make checks the request, resolves what it names and makes the
/// feature, recording any other feature it added; Check reads back that the feature has its type and its definition
/// what was asked, then runs the operation's own Measure. A failure deletes the feature (and what it added):
/// ModelChangeOperation rolls the transaction back.
/// </summary>
public abstract class WeldmentOperation<TRequest> : ModelChangeOperation<TRequest, WeldmentResult>
    where TRequest : class
{
    object? _feature;

    protected WeldmentOperation(AddInServices services)
        : base(services)
    {
    }

    /// <summary>What the feature is called in messages (structural member).</summary>
    protected abstract string What { get; }

    /// <summary>SOLIDWORKS' type name for it (a <see cref="WeldmentFacts"/> constant).</summary>
    protected abstract string Type { get; }

    /// <summary>The part's solid bodies before the change.</summary>
    protected IReadOnlyList<BodyFacts> Before { get; private set; } = Array.Empty<BodyFacts>();

    /// <summary>Checks the request, resolves what it names, and makes the feature: never null (FeatureFacts.NotMade when SOLIDWORKS made none).</summary>
    protected abstract object Make(ISwDocument doc, TRequest request, ModelTransaction tx);

    /// <summary>What the definition must read back.</summary>
    protected abstract WeldmentDefinition Asked(TRequest request);

    /// <summary>The operation's own checks of what the feature built; it fills the result's bodies.</summary>
    protected abstract void Measure(ISwDocument doc, TRequest request, WeldmentResult result);

    protected sealed override WeldmentResult Change(ISwDocument doc, TRequest request, ModelTransaction tx, IOperationContext context)
    {
        Before = WeldmentFacts.Solids(doc);
        _feature = Make(doc, request, tx);
        return WeldmentFacts.Made(Services.References, doc, _feature, tx);
    }

    protected sealed override void Check(ISwDocument doc, TRequest request, WeldmentResult result)
    {
        FeatureFacts.ExpectType(doc, new FeatureResult { Feature = result.Feature }, Type, What);
        WeldmentFacts.ReadsBack(doc, result, _feature!, Asked(request), What);
        Measure(doc, request, result);
    }
}

/// <summary>
/// weldment.structural_member (design 1135, Weldments): members of one library profile along straight segments, each
/// checked against the profile's area and its own straight edges, its segment's ends, and the cut list.
/// </summary>
public sealed class WeldmentStructuralMemberOperation : WeldmentOperation<WeldmentStructuralMemberRequest>
{
    sealed class Segment
    {
        public Segment(string reference, ModelCurve line)
        {
            Reference = reference;
            Line = line;
        }

        public string Reference { get; }
        public ModelCurve Line { get; }
        public MemberEnd Start { get; set; } = MemberEnd.Free;
        public MemberEnd End { get; set; } = MemberEnd.Free;
    }

    ProfileSize _profile = new ProfileSize();
    List<Segment> _segments = new List<Segment>();
    List<(int A, int B, Point3 At)> _corners = new List<(int, int, Point3)>();
    double _gap;

    public WeldmentStructuralMemberOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "structural member";

    protected override string Type => WeldmentFacts.MemberType;

    protected override string? DocumentOf(WeldmentStructuralMemberRequest request) => request.Document;

    protected override object Make(ISwDocument doc, WeldmentStructuralMemberRequest r, ModelTransaction tx)
    {
        var groups = r.Groups ?? new List<StructuralMemberGroup>();
        if (groups.Count == 0 || groups.Any(g => g?.Segments == null || g.Segments.Count == 0))
            throw FeatureFacts.Invalid("groups", "groups: give at least one group, each with at least one segment");
        if (r.GapMm != null && r.Corner == null) throw FeatureFacts.Invalid("gap_mm", "gap_mm is the gap at a treated corner: give corner too");
        _gap = r.GapMm ?? 0;
        if (double.IsNaN(_gap) || _gap < 0 || _gap > SketchDraft.Reach) throw FeatureFacts.Invalid("gap_mm", $"gap_mm must be at least 0 and at most {SketchDraft.Reach} mm, not {_gap}");
        double rotation = r.RotationDeg ?? 0;
        if (double.IsNaN(rotation) || Math.Abs(rotation) >= 360) throw FeatureFacts.Invalid("rotation_deg", $"rotation_deg must be more than -360 and less than 360 degrees, not {rotation}");
        var references = Services.References;
        var spec = new StructuralMemberSpec { Corner = r.Corner, GapMm = _gap, RotationDeg = rotation, Mirror = r.MirrorProfile };
        _segments = new List<Segment>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int g = 0; g < groups.Count; g++)
        {
            var entities = new List<object>();
            for (int i = 0; i < groups[g].Segments.Count; i++)
            {
                string at = $"/groups/{g}/segments/{i}";
                string text = groups[g].Segments[i] ?? "";
                if (seen.TryGetValue(text, out string? first)) throw FeatureFacts.Invalid(at, $"{at} names the same segment as {first}");
                seen[text] = at;
                var (entity, _) = references.Resolve(doc, text, at, ReferenceKind.SketchEntity);
                var curves = doc.CurvesOf(entity);
                if (curves.Count != 1 || curves[0].Kind != CurveKind.Line)
                {
                    string kind = curves.Count == 1 ? WireNames.ForEnum(curves[0].Kind) : "curve";
                    throw FeatureFacts.Invalid(at, $"{at}: structural members here follow straight lines, and this segment is a{(kind.StartsWith("a") ? "n" : "")} {kind}; draw it as lines");
                }
                entities.Add(entity);
                _segments.Add(new Segment(text, curves[0]));
            }
            spec.Groups.Add(entities);
        }
        Ends(r.Corner);
        if (r.Alignment != null)
        {
            spec.AlignTo = references.Resolve(doc, r.Alignment.To, "/alignment/to", ReferenceKind.SketchEntity, ReferenceKind.Edge, ReferenceKind.Axis).Entity;
            spec.AlignAxis = r.Alignment.Axis ?? ProfileAxis.Horizontal;
        }
        _profile = WeldmentProfiles.Find(WeldmentFacts.Catalogue(Services), r.Standard ?? "", r.Type ?? "", r.Size ?? "", Services.SolidWorks.LibraryConfigurations);
        spec.ProfilePath = _profile.Path;
        spec.Configuration = _profile.Configuration;
        var before = new HashSet<string>(doc.Features().Select(f => f.Name), StringComparer.Ordinal);
        var made = doc.StructuralMember(spec);
        WeldmentFacts.RecordAdded(doc, tx, before, made);
        return made ?? throw FeatureFacts.NotMade(doc, What, $"of {_profile.Standard} {_profile.Type} {_profile.Size}",
            "check that each group's segments are parallel or join end to end, and that no segment is in a member already");
    }

    /// <summary>Each segment's ends: free, or (with a corner treatment) mitred or butted where another segment's end meets it.</summary>
    void Ends(CornerTreatment? corner)
    {
        _corners = new List<(int, int, Point3)>();
        var kind = corner == CornerTreatment.EndMiter ? MemberEndKind.Miter : MemberEndKind.Butt;
        for (int a = 0; a < _segments.Count; a++)
        {
            for (int b = a + 1; b < _segments.Count; b++)
            {
                foreach (bool aEnd in new[] { false, true })
                {
                    foreach (bool bEnd in new[] { false, true })
                    {
                        var p = aEnd ? _segments[a].Line.End : _segments[a].Line.Start;
                        var q = bEnd ? _segments[b].Line.End : _segments[b].Line.Start;
                        if (SketchCurves.Distance(p, q) > WeldmentFacts.PositionMm) continue;
                        _corners.Add((a, b, p));
                        if (corner == null) continue;
                        double deg = MemberLength.CornerDeg(Away(_segments[a].Line, aEnd), Away(_segments[b].Line, bEnd));
                        if (aEnd) _segments[a].End = new MemberEnd(kind, deg);
                        else _segments[a].Start = new MemberEnd(kind, deg);
                        if (bEnd) _segments[b].End = new MemberEnd(kind, deg);
                        else _segments[b].Start = new MemberEnd(kind, deg);
                    }
                }
            }
        }
    }

    /// <summary>The direction a line leaves its end (<paramref name="atEnd"/>) or its start by.</summary>
    static Vector3 Away(ModelCurve line, bool atEnd) => atEnd ? SketchCurves.Minus(line.Start, line.End) : SketchCurves.Minus(line.End, line.Start);

    protected override WeldmentDefinition Asked(WeldmentStructuralMemberRequest r)
    {
        var d = new WeldmentDefinition();
        d.Texts["profile"] = _profile.Path;
        d.Texts["configuration"] = _profile.Configuration;
        d.Texts["corner"] = r.Corner == null ? "none" : WireNames.ForEnum(r.Corner.Value);
        d.Numbers["rotation_deg"] = r.RotationDeg ?? 0;
        if (r.Corner != null) d.Numbers["gap_mm"] = _gap;
        return d;
    }

    /// <summary>A body per segment along it, of the profile's area × its length, reaching its ends, in the cut list; the part's other bodies as they were.</summary>
    protected override void Measure(ISwDocument doc, WeldmentStructuralMemberRequest r, WeldmentResult result)
    {
        var made = WeldmentFacts.NewSolids(doc, Before);
        if (made.Count != _segments.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the {What} {result.Feature.Name} made {made.Count} solid bodies for {_segments.Count} segments: SOLIDWORKS makes one per segment",
                new JsonObject { ["check"] = "members", ["expected"] = _segments.Count, ["measured"] = made.Count });
        }
        var cutList = doc.CutList(update: true);
        var free = made.ToList();
        var bodies = new List<BodyFacts>();
        foreach (var seg in _segments)
        {
            var mid = WeldmentFacts.Middle(seg.Line);
            var body = free.Where(b => WeldmentFacts.Inside(b.Box, mid)).OrderBy(b => SketchCurves.Distance(b.Centroid, mid)).FirstOrDefault()
                ?? throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"no member of {result.Feature.Name} holds the middle of the segment {seg.Reference}, {mid}: SOLIDWORKS did not build along it",
                    new JsonObject { ["check"] = "segment", ["segment"] = seg.Reference });
            free.Remove(body);
            bodies.Add(body);
            string length = Length(doc, result, seg, body);
            foreach (var (end, kind) in new[] { (seg.Line.Start, seg.Start.Kind), (seg.Line.End, seg.End.Kind) })
            {
                if (kind != MemberEndKind.Free || _corners.Any(c => SketchCurves.Distance(c.At, end) <= WeldmentFacts.PositionMm)) continue;
                if (!WeldmentFacts.Inside(body.Box, end))
                {
                    throw new SwAgentException(ErrorCode.VerificationFailed, $"the member {body.Name} does not reach its segment's free end {end}",
                        new JsonObject { ["check"] = "end", ["segment"] = seg.Reference });
                }
            }
            var w = WeldmentFacts.Body(Services.References, doc, body);
            w.Length = length;
            w.Segment = seg.Reference;
            w.CutListItem = cutList.FirstOrDefault(i => i.Bodies.Contains(body.Name))?.Name;
            result.Bodies.Add(w);
        }
        foreach (var (a, b, at) in _corners)
        {
            if (WeldmentFacts.Inside(bodies[a].Box, at) || WeldmentFacts.Inside(bodies[b].Box, at)) continue;
            throw new SwAgentException(ErrorCode.VerificationFailed, $"neither {bodies[a].Name} nor {bodies[b].Name} reaches the corner {at} their segments share",
                new JsonObject { ["check"] = "corner" });
        }
        var outside = result.Bodies.Where(b => b.CutListItem == null).Select(b => b.Name).ToList();
        if (outside.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{string.Join(", ", outside)} {(outside.Count == 1 ? "is" : "are")} in no cut-list item after the cut list was updated",
                new JsonObject { ["check"] = "cut_list", ["bodies"] = outside.Select(n => (object?)n).ToList() });
        }
        result.Checks.Add($"every member is in the cut list: {string.Join(", ", result.Bodies.GroupBy(b => b.CutListItem).Select(g => $"{g.Key} ({g.Count()})"))}");
        WeldmentFacts.Untouched(doc, result, What, Before, Array.Empty<string>());
    }

    /// <summary>
    /// The member's volume against the profile's area × its length (MemberLength): between its shortest and longest
    /// straight edges along its segment, or, with none (a round profile), one of the lengths its corner treatment gives;
    /// its length as the result writes it.
    /// </summary>
    string Length(ISwDocument doc, WeldmentResult result, Segment seg, BodyFacts body)
    {
        var dir = SketchCurves.Minus(seg.Line.End, seg.Line.Start);
        var edges = doc.TopologyOf(body.Body, TopologyKind.Edge).SelectMany(e => doc.CurvesOf(e)).ToList();
        var along = MemberLength.AlongEdges(dir, edges);
        string size = $"{_profile.Standard} {_profile.Type} {_profile.Size}";
        if (along is (double shortest, double longest))
        {
            string length = longest - shortest <= WeldmentFacts.PositionMm
                ? FormattableString.Invariant($"{shortest:0.###} mm")
                : FormattableString.Invariant($"{shortest:0.###} to {longest:0.###} mm");
            if (!(_profile.AreaMm2 is double area))
            {
                result.Checks.Add(FormattableString.Invariant($"{body.Name} is {body.VolumeMm3:0.###} mm³, {length} long; not predicted: the data file gives no area for {size}"));
                return length;
            }
            if (!MemberLength.Within(body.VolumeMm3, area, shortest, longest))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the member {body.Name} along {seg.Reference} is {body.VolumeMm3:0.###} mm³, not {size}'s {area:0.###} mm² × {length}, to 1e-4 relative"),
                    new JsonObject { ["check"] = "member_volume", ["body"] = body.Name, ["low"] = area * shortest, ["high"] = area * longest, ["measured"] = body.VolumeMm3 });
            }
            result.Checks.Add(FormattableString.Invariant($"{body.Name} is {body.VolumeMm3:0.###} mm³: {area:0.###} mm² × {length}, to 1e-4 relative"));
            return length;
        }
        var halves = new[] { _profile.WidthMm, _profile.HeightMm }.OfType<double>().Select(x => x / 2).Distinct().ToList();
        if (!(_profile.AreaMm2 is double a) || halves.Count == 0)
        {
            result.Checks.Add(FormattableString.Invariant($"{body.Name} is {body.VolumeMm3:0.###} mm³; not predicted: the data file gives no area or box for {size}"));
            return FormattableString.Invariant($"{seg.Line.LengthMm:0.###} mm (its segment)");
        }
        var lengths = MemberLength.Centred(seg.Line.LengthMm, seg.Start, seg.End, halves, _gap);
        var hit = lengths.Where(l => Math.Abs(body.VolumeMm3 - a * l) <= MemberLength.Relative * a * l).Cast<double?>().FirstOrDefault();
        if (hit == null)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                FormattableString.Invariant($"the member {body.Name} along {seg.Reference} is {body.VolumeMm3:0.###} mm³, not {size}'s {a:0.###} mm² × any length its corners give ({string.Join(", ", lengths.Select(l => l.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)))} mm), to 1e-4 relative"),
                new JsonObject { ["check"] = "member_volume", ["body"] = body.Name, ["measured"] = body.VolumeMm3 });
        }
        result.Checks.Add(FormattableString.Invariant($"{body.Name} is {body.VolumeMm3:0.###} mm³: {a:0.###} mm² × {hit.Value:0.###} mm, its centroid on its segment, to 1e-4 relative"));
        return FormattableString.Invariant($"{hit.Value:0.###} mm");
    }
}

/// <summary>
/// weldment.trim_extend (design 1135, Weldments): members trimmed or extended to faces, planes or other members, each
/// checked by an edge on the boundary; an end trim changes nothing else.
/// </summary>
public sealed class WeldmentTrimExtendOperation : WeldmentOperation<WeldmentTrimExtendRequest>
{
    List<BodyFacts> _members = new List<BodyFacts>();
    List<WeldmentFacts.Bound> _bounds = new List<WeldmentFacts.Bound>();
    MemberTrim _type;
    double _gap;

    public WeldmentTrimExtendOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "trim/extend";

    protected override string Type => WeldmentFacts.TrimType;

    protected override string? DocumentOf(WeldmentTrimExtendRequest request) => request.Document;

    protected override object Make(ISwDocument doc, WeldmentTrimExtendRequest r, ModelTransaction tx)
    {
        var members = r.Members ?? new List<string>();
        var boundary = r.Boundary ?? new List<string>();
        if (members.Count == 0) throw FeatureFacts.Invalid("members", "members: name at least one member to trim or extend (body.list names them)");
        if (boundary.Count == 0) throw FeatureFacts.Invalid("boundary", "boundary: name at least one face, plane or member to end the members at");
        _gap = r.GapMm ?? 0;
        if (double.IsNaN(_gap) || _gap < 0 || _gap > SketchDraft.Reach) throw FeatureFacts.Invalid("gap_mm", $"gap_mm must be at least 0 and at most {SketchDraft.Reach} mm, not {_gap}");
        _type = r.Type ?? MemberTrim.EndTrim;
        var references = Services.References;
        _members = new List<BodyFacts>();
        for (int i = 0; i < members.Count; i++)
        {
            var b = references.ResolveBody(doc, members[i], $"/members/{i}", BodyKind.Solid);
            if (_members.Any(m => m.Name == b.Name)) throw FeatureFacts.Invalid($"/members/{i}", $"/members/{i} names {b.Name} again");
            _members.Add(b);
        }
        _bounds = new List<WeldmentFacts.Bound>();
        for (int i = 0; i < boundary.Count; i++)
        {
            string at = $"/boundary/{i}";
            var b = WeldmentFacts.Boundary(references, doc, boundary[i], at);
            if (b.Kind == ReferenceKind.Body && _members.Any(m => m.Name == b.Name))
                throw FeatureFacts.Invalid(at, $"{at}: {b.Name} is one of members; a member cannot end at itself");
            _bounds.Add(b);
        }
        var spec = new WeldmentTrimSpec { Type = _type, GapMm = _gap };
        return doc.WeldmentTrim(_members.Select(m => m.Body).ToList(), _bounds.Select(b => b.Entity).ToList(), spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"of {string.Join(", ", _members.Select(m => m.Name))}", "check that each member reaches or points at the boundary");
    }

    /// <summary>The type; IWeldmentTrimExtendFeatureData has no gap to read back, so the gap is checked where the ends are.</summary>
    protected override WeldmentDefinition Asked(WeldmentTrimExtendRequest r)
    {
        var d = new WeldmentDefinition();
        d.Texts["corner"] = WireNames.ForEnum(_type);
        return d;
    }

    /// <summary>As many bodies; each member changed, with an edge on the boundary; with end_trim nothing else changed, with the corner types nothing but the boundary's members.</summary>
    protected override void Measure(ISwDocument doc, WeldmentTrimExtendRequest r, WeldmentResult result)
    {
        var now = WeldmentFacts.Solids(doc);
        if (now.Count != Before.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What} {result.Feature.Name} left {now.Count} solid bodies where there were {Before.Count}",
                new JsonObject { ["check"] = "bodies", ["expected"] = Before.Count, ["measured"] = now.Count });
        }
        var (missing, extra) = BodyChecks.Match(Before.Select(b => b.Signature).ToList(), now.Select(b => b.Signature).ToList());
        var changed = new HashSet<string>(missing.Select(i => Before[i].Name), StringComparer.Ordinal);
        var kept = _members.Where(m => !changed.Contains(m.Name)).Select(m => m.Name).ToList();
        if (kept.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{string.Join(", ", kept)} kept {(kept.Count == 1 ? "its" : "their")} volume and centre: the {What} did not reach {(kept.Count == 1 ? "it" : "them")}",
                new JsonObject { ["check"] = "member_unchanged", ["bodies"] = kept.Select(n => (object?)n).ToList() });
        }
        var allowed = new HashSet<string>(_members.Select(m => m.Name), StringComparer.Ordinal);
        if (_type != MemberTrim.EndTrim) allowed.UnionWith(_bounds.Where(b => b.Kind == ReferenceKind.Body).Select(b => b.Name));
        var others = changed.Where(n => !allowed.Contains(n)).ToList();
        if (others.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What} {result.Feature.Name} also changed {string.Join(", ", others)}",
                new JsonObject { ["check"] = "others", ["bodies"] = others.Select(n => (object?)n).ToList() });
        }
        var free = extra.Select(i => now[i]).ToList();
        string boundary = string.Join(", ", _bounds.Select(b => b.Name));
        foreach (var m in _members)
        {
            var body = free.OrderBy(b => SketchCurves.Distance(b.Centroid, m.Centroid)).First();
            free.Remove(body);
            double best = double.MaxValue;
            foreach (var curve in doc.TopologyOf(body.Body, TopologyKind.Edge).SelectMany(e => doc.CurvesOf(e)))
            {
                double off = CurveChains.Samples(curve).Max(p => Math.Abs(WeldmentFacts.OffBoundary(doc, _bounds, now, p) - _gap));
                best = Math.Min(best, off);
            }
            string where = _gap == 0 ? $"on {boundary}" : FormattableString.Invariant($"{_gap:0.######} mm from {boundary}");
            if (best > WeldmentFacts.PositionMm)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"no edge of {body.Name} lies {where}: the nearest is {(best == double.MaxValue ? "none" : best.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + " mm")} off"),
                    new JsonObject { ["check"] = "end", ["body"] = body.Name, ["measured"] = best == double.MaxValue ? (double?)null : best });
            }
            result.Checks.Add($"{m.Name} changed and an edge of it lies {where}, to 1e-6 mm");
            var w = WeldmentFacts.Body(Services.References, doc, body);
            w.CutListItem = body.CutListItem;
            result.Bodies.Add(w);
        }
        result.Checks.Add(_type == MemberTrim.EndTrim
            ? $"nothing but the {_members.Count} {(_members.Count == 1 ? "member" : "members")} changed"
            : $"nothing but the members and their boundary's members changed");
    }
}

/// <summary>
/// weldment.end_cap (design 1135, Weldments): a cap body on each planar end face, checked against the face's outer loop
/// (inset where that is predictable) × the thickness.
/// </summary>
public sealed class WeldmentEndCapOperation : WeldmentOperation<WeldmentEndCapRequest>
{
    sealed class Site
    {
        public Site(Point3 centre, double? outline, double? predicted)
        {
            Centre = centre;
            Outline = outline;
            Predicted = predicted;
        }

        public Point3 Centre { get; }

        /// <summary>The outer loop's area, mm², before inset; null when it is not a closed loop of lines, arcs or a circle.</summary>
        public double? Outline { get; }

        /// <summary>The cap's area, mm², inset; null when not predictable.</summary>
        public double? Predicted { get; }
    }

    List<Site> _sites = new List<Site>();
    EndCapSpec _spec = new EndCapSpec();

    public WeldmentEndCapOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "end cap";

    protected override string Type => WeldmentFacts.EndCapType;

    protected override string? DocumentOf(WeldmentEndCapRequest request) => request.Document;

    protected override object Make(ISwDocument doc, WeldmentEndCapRequest r, ModelTransaction tx)
    {
        if (r.Faces == null || r.Faces.Count == 0) throw FeatureFacts.Invalid("faces", "faces: name at least one end face of a structural member (model.find kind face)");
        var faces = FeatureFacts.Entities(Services.References, doc, r.Faces, "faces", ReferenceKind.Face);
        double thickness = FeatureFacts.Length(r.ThicknessMm, "thickness_mm", "an end cap");
        double inset = r.InsetMm ?? 0;
        if (double.IsNaN(inset) || inset < 0 || inset > SketchDraft.Reach) throw FeatureFacts.Invalid("inset_mm", $"inset_mm must be at least 0 and at most {SketchDraft.Reach} mm, not {inset}");
        if (r.ChamferMm != null) FeatureFacts.Length(r.ChamferMm, "chamfer_mm", "a chamfered end cap");
        _sites = new List<Site>();
        for (int i = 0; i < faces.Count; i++)
        {
            var info = doc.Describe(faces[i]);
            if (info.Geometry != GeometryType.Plane)
                throw FeatureFacts.Invalid($"/faces/{i}", $"/faces/{i}: an end cap closes a planar end face, and this face is a {WireNames.ForEnum(info.Geometry)}");
            var loop = doc.CurvesOf(faces[i]);
            _sites.Add(new Site(Outline.Centre(loop), Outline.Area(loop), Outline.Inset(loop, inset)));
        }
        _spec = new EndCapSpec { ThicknessMm = thickness, InsetMm = inset, ChamferMm = r.ChamferMm };
        return doc.EndCap(faces, _spec)
            ?? throw FeatureFacts.NotMade(doc, What, $"on {faces.Count} {(faces.Count == 1 ? "face" : "faces")}", "check that each face is the open end of a structural member and the inset leaves an outline");
    }

    protected override WeldmentDefinition Asked(WeldmentEndCapRequest r)
    {
        var d = new WeldmentDefinition();
        d.Numbers["thickness_mm"] = _spec.ThicknessMm;
        d.Numbers["inset_mm"] = _spec.InsetMm;
        if (_spec.ChamferMm is double c) d.Numbers["chamfer_mm"] = c;
        return d;
    }

    /// <summary>One new body per face, matched by the nearest outline centre; each the predicted area × the thickness (chamfered: less, reported); the rest as it was.</summary>
    protected override void Measure(ISwDocument doc, WeldmentEndCapRequest r, WeldmentResult result)
    {
        var made = WeldmentFacts.NewSolids(doc, Before);
        if (made.Count != _sites.Count)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What} {result.Feature.Name} made {made.Count} bodies for {_sites.Count} faces",
                new JsonObject { ["check"] = "caps", ["expected"] = _sites.Count, ["measured"] = made.Count });
        }
        var free = made.ToList();
        double t = _spec.ThicknessMm;
        foreach (var site in _sites)
        {
            var cap = free.OrderBy(b => SketchCurves.Distance(b.Centroid, site.Centre)).First();
            free.Remove(cap);
            if (_spec.ChamferMm is double c)
            {
                double? whole = site.Predicted * t;
                if (!(cap.VolumeMm3 > 0) || (whole != null && cap.VolumeMm3 >= whole.Value))
                {
                    throw new SwAgentException(ErrorCode.VerificationFailed,
                        FormattableString.Invariant($"the chamfered cap {cap.Name} is {cap.VolumeMm3:0.###} mm³, not less than unchamfered {whole:0.###} mm³"),
                        new JsonObject { ["check"] = "cap_volume", ["body"] = cap.Name, ["measured"] = cap.VolumeMm3 });
                }
                result.Checks.Add(FormattableString.Invariant($"{cap.Name} is {cap.VolumeMm3:0.###} mm³, less than unchamfered {whole:0.###} mm³; chamfered {c:0.###} mm, not predicted"));
            }
            else if (site.Predicted is double area)
            {
                double expected = area * t;
                string outline = _spec.InsetMm == 0 ? "its face's outline" : FormattableString.Invariant($"its face's outline inset {_spec.InsetMm:0.###} mm");
                if (Math.Abs(cap.VolumeMm3 - expected) > WeldmentFacts.VolumeTolerance * Math.Max(1, expected))
                {
                    throw new SwAgentException(ErrorCode.VerificationFailed,
                        FormattableString.Invariant($"the cap {cap.Name} is {cap.VolumeMm3:0.######} mm³, not {outline}, {area:0.######} mm², × {t:0.###} mm = {expected:0.######} mm³"),
                        new JsonObject { ["check"] = "cap_volume", ["body"] = cap.Name, ["expected"] = expected, ["measured"] = cap.VolumeMm3 });
                }
                result.Checks.Add(FormattableString.Invariant($"{cap.Name} is {cap.VolumeMm3:0.###} mm³: {outline}, {area:0.###} mm², × {t:0.###} mm, to 1e-6 relative"));
            }
            else
            {
                result.Checks.Add(FormattableString.Invariant($"{cap.Name} is {cap.VolumeMm3:0.###} mm³; not predicted: its face's outline is not a convex loop of lines and arcs at least the inset in radius"));
            }
            result.Bodies.Add(WeldmentFacts.Body(Services.References, doc, cap));
        }
        WeldmentFacts.Untouched(doc, result, What, Before, Array.Empty<string>());
    }
}

/// <summary>weldment.gusset (design 1135, Weldments): a plate between two planar faces, checked against its profile's area × its thickness.</summary>
public sealed class WeldmentGussetOperation : WeldmentOperation<WeldmentGussetRequest>
{
    GussetSpec _spec = new GussetSpec();
    double _angle;
    double? _area;

    public WeldmentGussetOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string What => "gusset";

    protected override string Type => WeldmentFacts.GussetType;

    protected override string? DocumentOf(WeldmentGussetRequest request) => request.Document;

    protected override object Make(ISwDocument doc, WeldmentGussetRequest r, ModelTransaction tx)
    {
        if (r.Faces == null || r.Faces.Count != 2) throw FeatureFacts.Invalid("faces", "faces: a gusset joins exactly two planar faces that meet at an edge");
        var faces = FeatureFacts.Entities(Services.References, doc, r.Faces, "faces", ReferenceKind.Face);
        var normals = new List<Vector3>();
        for (int i = 0; i < 2; i++)
        {
            var info = doc.Describe(faces[i]);
            if (info.Geometry != GeometryType.Plane || info.Normal == null)
                throw FeatureFacts.Invalid($"/faces/{i}", $"/faces/{i}: a gusset stands on planar faces, and this face is a {WireNames.ForEnum(info.Geometry)}");
            normals.Add(info.Normal);
        }
        var cross = SketchCurves.Cross(SketchCurves.Unit(normals[0]), SketchCurves.Unit(normals[1]));
        if (Math.Sqrt(SketchCurves.Dot(cross, cross)) < 1e-9) throw FeatureFacts.Invalid("/faces/1", "/faces/1 is parallel to /faces/0; a gusset joins two faces that meet at an edge");
        var p = r.Profile ?? new GussetProfile();
        var shape = p.Shape ?? GussetShape.Triangular;
        double d1 = FeatureFacts.Length(p.D1Mm, "/profile/d1_mm", "a gusset");
        double d2 = FeatureFacts.Length(p.D2Mm, "/profile/d2_mm", "a gusset");
        double d3 = 0;
        if (shape == GussetShape.Triangular && p.D3Mm != null) throw FeatureFacts.Invalid("/profile/d3_mm", "/profile/d3_mm is a polygonal gusset's; a triangle has only its two legs");
        if (shape == GussetShape.Polygonal)
        {
            d3 = FeatureFacts.Length(p.D3Mm, "/profile/d3_mm", "a polygonal gusset");
            if (d3 >= d2) throw FeatureFacts.Invalid("/profile/d3_mm", $"/profile/d3_mm must be less than d2_mm ({d2} mm): it is the height of the cut tip at the end of d1");
        }
        if (p.ChamferMm != null)
        {
            double c = FeatureFacts.Length(p.ChamferMm, "/profile/chamfer_mm", "a chamfered gusset");
            if (c >= Math.Min(d1, d2)) throw FeatureFacts.Invalid("/profile/chamfer_mm", $"/profile/chamfer_mm must be less than both legs ({Math.Min(d1, d2)} mm), not {c}");
        }
        double thickness = FeatureFacts.Length(r.ThicknessMm, "thickness_mm", "a gusset");
        _angle = Gussets.FaceAngleDeg(normals[0], normals[1]);
        _area = Gussets.Area(shape, d1, d2, shape == GussetShape.Polygonal ? d3 : (double?)null, p.ChamferMm, _angle);
        _spec = new GussetSpec { Shape = shape, D1Mm = d1, D2Mm = d2, D3Mm = d3, ChamferMm = p.ChamferMm, ThicknessMm = thickness, Location = r.Location ?? GussetLocation.Middle };
        return doc.Gusset(faces[0], faces[1], _spec)
            ?? throw FeatureFacts.NotMade(doc, What, "between the two faces", "check that the faces meet at an edge and the legs fit on them");
    }

    protected override WeldmentDefinition Asked(WeldmentGussetRequest r)
    {
        var d = new WeldmentDefinition();
        d.Texts["shape"] = WireNames.ForEnum(_spec.Shape);
        d.Numbers["thickness_mm"] = _spec.ThicknessMm;
        d.Numbers["d1_mm"] = _spec.D1Mm;
        d.Numbers["d2_mm"] = _spec.D2Mm;
        if (_spec.Shape == GussetShape.Polygonal) d.Numbers["d3_mm"] = _spec.D3Mm;
        return d;
    }

    /// <summary>One new body, of the profile's area × the thickness where that is predicted; the rest as it was.</summary>
    protected override void Measure(ISwDocument doc, WeldmentGussetRequest r, WeldmentResult result)
    {
        var made = WeldmentFacts.NewSolids(doc, Before);
        if (made.Count != 1)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the {What} {result.Feature.Name} made {made.Count} bodies, not one plate",
                new JsonObject { ["check"] = "gusset", ["expected"] = 1, ["measured"] = made.Count });
        }
        var plate = made[0];
        double t = _spec.ThicknessMm;
        string profile = _spec.Shape == GussetShape.Triangular
            ? FormattableString.Invariant($"a triangle of {_spec.D1Mm:0.###} and {_spec.D2Mm:0.###} mm at {_angle:0.###}°")
            : FormattableString.Invariant($"a polygon of {_spec.D1Mm:0.###}, {_spec.D2Mm:0.###} and {_spec.D3Mm:0.###} mm");
        if (_spec.ChamferMm is double c) profile += FormattableString.Invariant($" less a {c:0.###} mm chamfer");
        if (_area is double area)
        {
            double expected = area * t;
            if (Math.Abs(plate.VolumeMm3 - expected) > WeldmentFacts.VolumeTolerance * Math.Max(1, expected))
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    FormattableString.Invariant($"the {What} {plate.Name} is {plate.VolumeMm3:0.######} mm³, not {profile}, {area:0.######} mm², × {t:0.###} mm = {expected:0.######} mm³"),
                    new JsonObject { ["check"] = "gusset_volume", ["expected"] = expected, ["measured"] = plate.VolumeMm3 });
            }
            result.Checks.Add(FormattableString.Invariant($"{plate.Name} is {plate.VolumeMm3:0.###} mm³: {profile}, {area:0.###} mm², × {t:0.###} mm, to 1e-6 relative"));
        }
        else
        {
            result.Checks.Add(FormattableString.Invariant($"{plate.Name} is {plate.VolumeMm3:0.###} mm³; not predicted: a polygonal gusset between faces at {_angle:0.###}°"));
        }
        result.Bodies.Add(WeldmentFacts.Body(Services.References, doc, plate));
        WeldmentFacts.Untouched(doc, result, What, Before, Array.Empty<string>());
    }
}

/// <summary>weldment.cut_list (design 1135, Weldments): a part's cut-list items, their bodies and properties, after SOLIDWORKS updates the cut list (unless asked not to).</summary>
public sealed class WeldmentCutListOperation : Operation<WeldmentCutListRequest, WeldmentCutListResult>
{
    readonly AddInServices _services;

    public WeldmentCutListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override WeldmentCutListResult Run(WeldmentCutListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindPart(_services.SolidWorks, request.Document, Name);
        var items = doc.CutList(request.Update != false);
        return new WeldmentCutListResult
        {
            Document = doc.Info(),
            Items = items.Select(i => new CutListItemInfo
            {
                Name = i.Name,
                Reference = _services.References.Describe(doc, i.Feature).Reference ?? "",
                Quantity = i.Bodies.Count,
                Bodies = i.Bodies.ToList(),
                Properties = PropertyScopes.Scope("", doc.CutListItemProperties(i.Name)).Properties,
            }).ToList(),
        };
    }

    /// <summary>The items read again, without updating, are the same, in the same order.</summary>
    protected override void Verify(WeldmentCutListRequest request, WeldmentCutListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentKeys.Of(result.Document));
        var names = doc.CutList(false).Select(i => i.Name);
        if (!names.SequenceEqual(result.Items.Select(i => i.Name)))
            throw new SwAgentException(ErrorCode.VerificationFailed, $"the cut list of {result.Document.Title} changed while it was read; ask again");
    }
}
