using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Tests;

/// <summary>A mirror-component feature of a <see cref="FakeAssembly"/>.</summary>
sealed class FakeMirror
{
    public FakeMirror(FakeEntity entity, string name, ComponentMirrorKind kind)
    {
        Entity = entity;
        Name = name;
        Kind = kind;
    }

    public FakeEntity Entity { get; }

    public string Name { get; }

    public ComponentMirrorKind Kind { get; }

    public List<FakeComponent> Seeds { get; } = new List<FakeComponent>();

    public List<FakeComponent> Made { get; } = new List<FakeComponent>();
}

sealed partial class FakeAssembly
{
    int _mirrors;

    public List<FakeMirror> MirrorItems { get; } = new List<FakeMirror>();

    /// <summary>When true, Mirror makes nothing (SOLIDWORKS returning no feature).</summary>
    public bool MirrorFails { get; set; }

    /// <summary>Which of MirrorGeometry's rigid placements a copy takes.</summary>
    public string MirrorOrientation { get; set; } = "x_flipped";

    /// <summary>When set, where a copy of a seed lands instead (a mirror that went wrong).</summary>
    public Func<FakeComponent, Transform>? MirrorLandsAt { get; set; }

    /// <summary>When set, where an opposite-hand part's centre of mass is instead of the seed's reflected one.</summary>
    public Func<FakeComponent, Point3>? MirrorCentreLandsAt { get; set; }

    /// <summary>An opposite-hand part's volume as a multiple of its seed's.</summary>
    public double MirrorVolumeFactor { get; set; } = 1;

    /// <summary>When false, an opposite-hand part's file is not written to disk (left in memory), as SOLIDWORKS may.</summary>
    public bool MirrorWritesFiles { get; set; } = true;

    /// <summary>Each recipe Mirror was asked to use, in order (null: the operation's own list).</summary>
    public List<int?> MirrorRecipesAsked { get; } = new List<int?>();

    public FakeMirror MirrorOf(object mirror) => MirrorItems.Single(m => ReferenceEquals(m.Entity, mirror));

    public IReadOnlyList<object> Mirrors() => MirrorItems.Select(m => (object)m.Entity).ToList();

    public MirrorFacts ReadMirror(object mirror)
    {
        var m = MirrorOf(mirror);
        var facts = new MirrorFacts { Name = m.Name, TypeName = "MirrorCompFeat", SeedsFrom = "fake", Raw = "fake" };
        facts.Seeds.AddRange(m.Seeds.Select(s => (object)s.Entity));
        facts.Made.AddRange(m.Made.Select(s => (object)s.Entity));
        return facts;
    }

    public object? Mirror(ComponentMirrorSpec spec, out string tried)
    {
        Calls.Add($"mirror {WireNames.ForEnum(spec.Kind)}");
        MirrorRecipesAsked.Add(spec.Recipe);
        if (MirrorFails)
        {
            tried = "fake: returned null";
            return null;
        }
        var plane = (FakeEntity)spec.Plane;
        string name = "MirrorComponent" + ++_mirrors;
        var mirror = new FakeMirror(_doc.AddFeature(name, "MirrorCompFeat"), name, spec.Kind);
        foreach (var seed in spec.Seeds.Select(Of))
        {
            mirror.Seeds.Add(seed);
            var mass = Mass(seed.Entity, out _) ?? throw new InvalidOperationException($"set {seed.Info.Name}'s mass in the test");
            bool copy = spec.Kind == ComponentMirrorKind.Copy;
            string path = copy ? seed.Info.Path! : MirrorGeometry.OppositeHandPath(seed.Info.Path!, spec.Folder!, spec.Suffix);
            if (!copy && MirrorWritesFiles) File.WriteAllText(path, "mirrored");
            string stem = Path.GetFileNameWithoutExtension(path);
            int k = 1;
            while (Items.Any(c => c.Info.Name == $"{stem}-{k}")) k++;
            var made = AddComponent($"{stem}-{k}", path);
            made.Info.Configuration = seed.Info.Configuration;
            var at = MirrorGeometry.CopyPlacements(seed.Info.Transform, mass.CenterOfMass!, plane.Info.Origin!, plane.Info.Normal!).Single(c => c.Orientation == MirrorOrientation).At;
            made.Info.Transform = JsonCodec.Deserialize<Transform>(JsonCodec.Serialize(MirrorLandsAt?.Invoke(seed) ?? at));
            var centre = copy
                ? Placement.ToAssembly(made.Info.Transform, Placement.ToComponent(seed.Info.Transform, mass.CenterOfMass!))
                : MirrorCentreLandsAt?.Invoke(seed) ?? MirrorGeometry.Reflect(mass.CenterOfMass!, plane.Info.Origin!, plane.Info.Normal!);
            SetMass(made.Info.Name, mass.VolumeMm3 * (copy ? 1 : MirrorVolumeFactor), mass.MassG, centre, made.Info.Configuration ?? "Default");
            mirror.Made.Add(made);
        }
        MirrorItems.Add(mirror);
        tried = $"fake: made {name}";
        OnSolve?.Invoke(this);
        return mirror.Entity;
    }

    public void DeleteMirrors(IReadOnlyList<object> mirrors)
    {
        foreach (var m in mirrors.Select(MirrorOf).ToList())
        {
            Calls.Add($"delete {m.Name}");
            foreach (var c in m.Made) Remove(c);
            MirrorItems.Remove(m);
            _doc.RemoveFeature(m.Entity);
            m.Entity.State = PersistState.Deleted;
        }
    }

    /// <summary>The configurations ConfigurationsOf reports for every file, the first active.</summary>
    public List<string> ReplacementConfigurations { get; } = new List<string> { "Default" };

    public FileConfigurationFacts ConfigurationsOf(string path)
    {
        Calls.Add($"configurations of {Path.GetFileName(path)}");
        return new FileConfigurationFacts { Names = ReplacementConfigurations.ToList(), Active = ReplacementConfigurations[0], Loaded = true };
    }

    /// <summary>When true, a replaced component never gets back an instance number it had (SOLIDWORKS 2027 put pin-1 back as pin-2, 12.C's pass).</summary>
    public bool ReplaceRenumbers { get; set; }

    readonly HashSet<string> _replacedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public string? MateGroupName() => "Mates";

    /// <summary>When true, Replace reports SOLIDWORKS refusing.</summary>
    public bool ReplaceRefused { get; set; }

    /// <summary>The mates a replacement file breaks, by the file's path.</summary>
    public Dictionary<string, HashSet<string>> BreaksMates { get; } = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

    public bool Replace(ReplaceSpec spec, out string tried)
    {
        var targets = spec.Components.Select(Of).ToList();
        Calls.Add($"replace {string.Join(", ", targets.Select(t => t.Info.Name))} with {Path.GetFileName(spec.Path)}");
        if (ReplaceRefused)
        {
            tried = "fake: ReplaceComponents2 returned false";
            return false;
        }
        if (spec.AllInstances)
        {
            var paths = new HashSet<string>(targets.Select(t => t.Info.Path!), StringComparer.OrdinalIgnoreCase);
            targets = Items.Where(c => c.Info.Parent == null && paths.Contains(c.Info.Path!)).ToList();
        }
        string stem = Path.GetFileNameWithoutExtension(spec.Path);
        foreach (var c in targets)
        {
            string old = c.Info.Name;
            int k = 1;
            _replacedNames.Add(old);
            while (Items.Any(i => i != c && i.Info.Name == $"{stem}-{k}") || (ReplaceRenumbers && _replacedNames.Contains($"{stem}-{k}"))) k++;
            string now = $"{stem}-{k}";
            c.Info.Name = now;
            c.Entity.Info.Name = now;
            c.Info.Path = spec.Path;
            c.Info.Configuration = spec.Configuration;
            if (Masses.TryGetValue(old, out var masses))
            {
                Masses.Remove(old);
                Masses[now] = masses;
            }
            foreach (var mate in MateItems.Where(m => c.Mates.Contains(m.Facts.Name)))
            {
                bool broken = BreaksMates.TryGetValue(spec.Path, out var names) && names.Contains(mate.Facts.Name);
                mate.Facts.Error = broken ? "swMateErrorEntityMissing" : null;
                _doc.Problems.RemoveAll(p => p.Feature == mate.Facts.Name);
                if (broken) _doc.Problems.Add(new RebuildItem { Feature = mate.Facts.Name, Code = "swMateErrorEntityMissing" });
            }
        }
        // SOLIDWORKS 2027 also flags the mates folder itself while any mate in it is broken (12.C's live run: "Mates",
        // swFeatureErrorUnknown).
        _doc.Problems.RemoveAll(p => p.Feature == MateGroupName());
        if (MateItems.Any(m => m.Facts.Error != null)) _doc.Problems.Add(new RebuildItem { Feature = MateGroupName()!, Code = "swFeatureErrorUnknown" });
        tried = "fake: replaced";
        OnSolve?.Invoke(this);
        return true;
    }
}
