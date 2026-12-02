using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>A fake document's appearances (plan 9.D): each target's own per configuration, and what each shows from beneath it.</summary>
sealed partial class FakeDocument
{
    /// <summary>What a part or component shows with no appearance anywhere: #CCCCCC, opaque.</summary>
    public static readonly double[] Grey = { 0.8, 0.8, 0.8, 1, 1, 0.5, 0.4, 0, 0 };

    /// <summary>Each target's own appearance by configuration, keyed by <see cref="Key"/>.</summary>
    public Dictionary<string, Dictionary<string, double[]>> Appearances { get; } = new Dictionary<string, Dictionary<string, double[]>>(StringComparer.Ordinal);

    /// <summary>The body each face lies on, by name; a face without one shows its feature's, then the part's.</summary>
    public Dictionary<FakeEntity, string> FaceBody { get; } = new Dictionary<FakeEntity, string>();

    /// <summary>Every write asked for: "set key configurations=#RRGGBB/transparency" or "clear key configurations".</summary>
    public List<string> AppearanceCalls { get; } = new List<string>();

    /// <summary>When true, SetAppearance and ClearAppearance answer as if they took the write, and change nothing.</summary>
    public bool AppearanceIgnored { get; set; }

    /// <summary>When set, this many SetAppearance calls succeed and the next one throws, as SOLIDWORKS failing mid-change.</summary>
    public int? AppearanceWritesBeforeFailure { get; set; }

    /// <summary>When true, ClearAppearance refuses (returns false) and changes nothing.</summary>
    public bool ClearRefused { get; set; }

    /// <summary>When true, ClearAppearance removes the appearance and still returns false, as IFace2.RemoveMaterialProperty2 does on 2027 (9.D live run).</summary>
    public bool ClearAnswersFalse { get; set; }

    /// <summary>When set, the next SetAppearance stores red off by this much, once (SOLIDWORKS keeping something else than it was given).</summary>
    public double? NextWriteDrift { get; set; }

    /// <summary>The key a fake entity's appearance is held under.</summary>
    public static string KeyOf(FakeEntity entity) => "entity:" + BitConverter.ToInt32(entity.Id!, 0);

    static string Key(AppearanceSubject s) => s.Kind switch
    {
        AppearanceTargetKind.Document => "document",
        AppearanceTargetKind.Body => "body:" + s.Name,
        _ => KeyOf((FakeEntity)s.Entity!),
    };

    /// <summary>Gives a target its own appearance directly, as a test's starting state.</summary>
    public void OwnAppearanceIs(AppearanceSubject subject, string configuration, double[] values)
    {
        if (!Appearances.TryGetValue(Key(subject), out var byConfiguration)) Appearances[Key(subject)] = byConfiguration = new Dictionary<string, double[]>(StringComparer.Ordinal);
        byConfiguration[configuration] = values.ToArray();
    }

    public double[]? OwnAppearance(AppearanceSubject subject, string configuration)
    {
        return Appearances.TryGetValue(Key(subject), out var byConfiguration) && byConfiguration.TryGetValue(configuration, out var v) ? v.ToArray() : null;
    }

    public double[] ShownAppearance(AppearanceSubject subject, string configuration)
    {
        var own = OwnAppearance(subject, configuration);
        if (own != null) return own;
        switch (subject.Kind)
        {
            case AppearanceTargetKind.Document:
            case AppearanceTargetKind.Component:
                return Grey.ToArray();
            case AppearanceTargetKind.Face:
                var face = (FakeEntity)subject.Entity!;
                var feature = _facesOf.FirstOrDefault(p => p.Value.Contains(face)).Key;
                if (feature != null && OwnAppearance(new AppearanceSubject(AppearanceTargetKind.Feature, feature.Info.Name ?? "", feature), configuration) is double[] f) return f;
                if (FaceBody.TryGetValue(face, out var body) && OwnAppearance(new AppearanceSubject(AppearanceTargetKind.Body, body, null), configuration) is double[] b) return b;
                break;
        }
        return ShownAppearance(AppearanceSubject.Document, configuration);
    }

    public void SetAppearance(AppearanceSubject subject, IReadOnlyList<string> configurations, double[] values)
    {
        AppearanceCalls.Add($"set {Key(subject)} {string.Join(",", configurations)}={Colour.Format(values)}/{values[Colour.Transparency].ToString(CultureInfo.InvariantCulture)}");
        if (AppearanceWritesBeforeFailure is int left)
        {
            if (left == 0) throw new InvalidOperationException($"SOLIDWORKS failed to set the appearance of {Key(subject)}");
            AppearanceWritesBeforeFailure = left - 1;
        }
        if (AppearanceIgnored) return;
        var stored = values.ToArray();
        if (NextWriteDrift is double drift)
        {
            stored[0] += drift;
            NextWriteDrift = null;
        }
        foreach (string c in configurations) OwnAppearanceIs(subject, c, stored);
        Document.Dirty = true;
    }

    public bool ClearAppearance(AppearanceSubject subject, IReadOnlyList<string> configurations)
    {
        AppearanceCalls.Add($"clear {Key(subject)} {string.Join(",", configurations)}");
        if (ClearRefused) return false;
        if (AppearanceIgnored) return true;
        if (Appearances.TryGetValue(Key(subject), out var byConfiguration))
        {
            foreach (string c in configurations) byConfiguration.Remove(c);
        }
        Document.Dirty = true;
        return !ClearAnswersFalse;
    }

    /// <summary>A top-level feature named <paramref name="name"/> with <paramref name="faces"/> planar faces of its own, as a feature tool makes it.</summary>
    public FakeEntity AddFeatureWithFaces(string name, int faces)
    {
        var feature = AddFeature(name, "Extrusion");
        _facesOf[feature] = Enumerable.Range(0, faces).Select(_ => Add(ReferenceKind.Face, new EntityInfo { Feature = name, Geometry = GeometryType.Plane, AreaMm2 = 1 })).ToList();
        return feature;
    }
}
