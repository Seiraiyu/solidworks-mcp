using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// component.replace (design 1142, Mirror and replace components; plan 12.C). The components and the replacement are
/// checked, every mate that uses them is read, SOLIDWORKS replaces them by selection (ReplaceComponents2, mates
/// re-attached), each old component is paired with its new one (ReplacePairs) and recorded so that a rollback replaces it
/// back, and the mates are read again: kept, or broken. A broken mate puts everything back unless allow_broken_mates.
/// </summary>
public sealed class ComponentReplaceOperation : AssemblyChangeOperation<ComponentReplaceRequest, ComponentReplaceResult>
{
    sealed class Old
    {
        public Old(string name, string path, string? configuration, Point3 at, List<string> mates)
        {
            Name = name;
            Path = path;
            Configuration = configuration;
            At = at;
            Mates = mates;
        }

        public string Name { get; }
        public string Path { get; }
        public string? Configuration { get; }
        public Point3 At { get; }
        public List<string> Mates { get; }
    }

    List<Old> _old = new List<Old>();
    Dictionary<string, string?> _errors = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    string _path = "", _configuration = "";
    string? _mateGroup;
    int _count;
    bool _loaded;

    public ComponentReplaceOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(ComponentReplaceRequest request) => request.Document;

    protected override IEnumerable<string> Joined(ComponentReplaceResult result) => result.Components.Select(c => c.Name);

    /// <summary>
    /// With allow_broken_mates, the broken mates, and the mates folder too while any is broken: SOLIDWORKS 2027 flags the
    /// folder itself as a rebuild error then (12.C's live run: Mates, swFeatureErrorUnknown).
    /// </summary>
    protected override IEnumerable<string> ToleratedErrors(ComponentReplaceRequest request, ComponentReplaceResult result)
    {
        if (request.AllowBrokenMates != true) return Array.Empty<string>();
        var broken = result.Mates.Where(m => m.State == ReplacedMateState.Broken).Select(m => m.Name).ToList();
        if (broken.Count > 0 && _mateGroup != null) broken.Add(_mateGroup);
        return broken;
    }

    static SwAgentException Invalid(string field, string message) =>
        new SwAgentException(ErrorCode.InvalidArgument, message, new JsonObject { ["field"] = field });

    static bool Same(string? a, string? b) => a != null && b != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    protected override ComponentReplaceResult Change(ISwDocument doc, ISwAssembly asm, ComponentReplaceRequest r, ModelTransaction tx, IOperationContext context)
    {
        if (string.IsNullOrWhiteSpace(r.Path)) throw Invalid("/path", "path is empty; give the full path of the replacement .SLDPRT or .SLDASM");
        string extension = Path.GetExtension(r.Path);
        if (!extension.Equals(".SLDPRT", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".SLDASM", StringComparison.OrdinalIgnoreCase))
            throw Invalid("/path", $"{r.Path} is not a part or assembly; give a .SLDPRT or .SLDASM");
        if (!Path.IsPathRooted(r.Path) || !File.Exists(r.Path)) throw Invalid("/path", $"{r.Path} does not exist; give the full path of a saved part or assembly");
        _path = Path.GetFullPath(r.Path);
        var chosen = ComponentChoice.TopLevel(Services.References, doc, asm, r.Components, "replaced");
        for (int i = 0; i < chosen.Count; i++)
        {
            if (Same(chosen[i].Info.Path, _path)) throw Invalid($"/components/{i}", $"{chosen[i].Info.Name} already uses {_path}");
        }
        var targets = chosen.ToList();
        if (r.AllInstances == true)
        {
            var membership = PatternLookup.Membership(asm);
            foreach (var c in asm.Components(true))
            {
                var info = asm.Read(c);
                if (targets.Exists(t => string.Equals(t.Info.Name, info.Name, StringComparison.OrdinalIgnoreCase)) || membership.InstanceOf.ContainsKey(info.Name)) continue;
                if (chosen.Exists(t => Same(t.Info.Path, info.Path))) targets.Add((c, info));
            }
        }
        var conf = asm.ConfigurationsOf(_path);
        _loaded = conf.Loaded;
        _configuration = r.Configuration ?? conf.Active;
        if (!conf.Names.Contains(_configuration, StringComparer.OrdinalIgnoreCase))
        {
            Unload(asm);
            throw Invalid("/configuration", $"{Path.GetFileName(_path)} has no configuration {_configuration}; it has {string.Join(", ", conf.Names)}");
        }
        _count = asm.Components(true).Count;
        _mateGroup = asm.MateGroupName();
        var before = asm.Components(true).Select(c => asm.Identify(c)).ToDictionary(c => c.Name, c => c.Path, StringComparer.OrdinalIgnoreCase);
        _old = targets.Select(t => new Old(t.Info.Name, t.Info.Path ?? "", t.Info.Configuration, t.Info.Transform.Origin, asm.MatesOf(t.Component).ToList())).ToList();
        _errors = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in _old.SelectMany(o => o.Mates).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var mate = asm.MateByName(name);
            _errors[name] = mate == null ? "gone" : asm.ReadMate(mate).Error;
        }
        string names = string.Join(", ", _old.Select(o => o.Name));
        bool replaced = asm.Replace(new ReplaceSpec
        {
            Components = chosen.Select(c => c.Component).ToList(), Path = _path, Configuration = _configuration, AllInstances = r.AllInstances == true,
        }, out string tried);
        if (!replaced)
        {
            Unload(asm);
            throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not replace {names} with {_path}. Tried: {tried}. Nothing was changed",
                new JsonObject { ["tried"] = tried });
        }
        asm.Rebuild();
        var now = asm.Components(true).Select(c => (Component: c, Info: asm.Read(c)))
            .Where(c => Same(c.Info.Path, _path) && (!before.TryGetValue(c.Info.Name, out var was) || !Same(was, _path))).ToList();
        List<(ReplacedSide Old, ReplacedSide New)> pairs;
        try
        {
            pairs = ReplacePairs.Pair(
                _old.Select(o => new ReplacedSide(o.Name, o.At, o.Mates)).ToList(),
                now.Select(n => new ReplacedSide(n.Info.Name, n.Info.Transform.Origin, asm.MatesOf(n.Component))).ToList());
        }
        catch (SwAgentException e)
        {
            string back = PutBackAll(asm, now.Select(n => n.Component).ToList());
            throw new SwAgentException(e.Code, $"{e.Error.Message}; {back}", e.Error.Details);
        }
        var result = new ComponentReplaceResult();
        foreach (var (o, n) in pairs)
        {
            var old = _old.Single(x => x.Name == o.Name);
            tx.Edited(new ChangedItem { Name = n.Name, Property = "file", Before = $"{old.Path} ({old.Configuration})", After = $"{_path} ({_configuration})" },
                () => PutBack(asm, n.Name, old));
            result.Components.Add(new ReplacedComponent
            {
                Was = o.Name, Name = n.Name, Path = _path, Configuration = _configuration, Before = o.Origin, After = n.Origin,
                Moved = PatternGeometry.Distance(o.Origin, n.Origin) > Placement.OriginToleranceMm,
            });
        }
        context.Log.Info($"{Name}: {names} with {_path} ({_configuration}); {tried}; now {string.Join(", ", pairs.Select(p => $"{p.Old.Name} -> {p.New.Name}"))}");
        return result;
    }

    /// <summary>Replaces one component back with its old file and configuration, and reads its mates back as they were.</summary>
    void PutBack(ISwAssembly asm, string name, Old old)
    {
        var component = asm.ComponentByName(name) ?? throw new SwAgentException(ErrorCode.OperationFailed, $"{name} is gone, so {old.Path} could not be put back");
        if (!asm.Replace(new ReplaceSpec { Components = new[] { component }, Path = old.Path, Configuration = old.Configuration ?? "" }, out string tried))
            throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not put {Path.GetFileName(old.Path)} back for {name}: {tried}");
        asm.Rebuild();
        var off = old.Mates.Where(m =>
        {
            var mate = asm.MateByName(m);
            string? error = mate == null ? "gone" : asm.ReadMate(mate).Error;
            return error != (_errors.TryGetValue(m, out var was) ? was : null);
        }).ToList();
        if (off.Count > 0)
            throw new SwAgentException(ErrorCode.OperationFailed, $"{Path.GetFileName(old.Path)} is back for {old.Name}, but {string.Join(", ", off)} do not read back as they were");
        Unload(asm);
    }

    /// <summary>When pairing failed: every component now using the new file replaced back, if the old ones shared one file and configuration.</summary>
    string PutBackAll(ISwAssembly asm, IReadOnlyList<object> components)
    {
        var olds = _old.Select(o => (o.Path, o.Configuration)).Distinct().ToList();
        if (olds.Count != 1 || components.Count == 0) return $"the replacement could not be put back automatically: the components used {olds.Count} files; replace them back with component.replace";
        bool back = asm.Replace(new ReplaceSpec { Components = components, Path = olds[0].Path, Configuration = olds[0].Configuration ?? "" }, out string tried);
        asm.Rebuild();
        Unload(asm);
        return back ? $"{olds[0].Path} was put back" : $"putting {olds[0].Path} back failed too: {tried}";
    }

    /// <summary>Closes the replacement's document when this call loaded it and no component uses it.</summary>
    void Unload(ISwAssembly asm)
    {
        if (!_loaded || asm.Components(false).Any(c => Same(asm.Identify(c).Path, _path))) return;
        foreach (var d in Services.SolidWorks.Documents().Where(d => Same(d.Info().Path, _path)).ToList()) Services.SolidWorks.Close(d);
    }

    static SwAgentException Failed(string check, string message, object? expected, object? measured) =>
        new SwAgentException(ErrorCode.VerificationFailed, message, new JsonObject { ["check"] = check, ["expected"] = expected, ["measured"] = measured });

    /// <summary>As many components as before; each replaced one uses the file and configuration; every mate that used one kept, or broken and allowed.</summary>
    protected override void Check(ISwDocument doc, ISwAssembly asm, ComponentReplaceRequest request, ComponentReplaceResult result)
    {
        int count = asm.Components(true).Count;
        if (count != _count) throw Failed("count", $"the assembly has {count} top-level components after the replacement, not {_count}", _count, count);
        foreach (var rc in result.Components)
        {
            var component = asm.ComponentByName(rc.Name) ?? throw Failed("exists", $"{rc.Name} is gone after the replacement", rc.Name, null);
            var info = asm.Read(component);
            if (!Same(info.Path, _path)) throw Failed("file", $"{rc.Name} uses {info.Path}, not {_path}", _path, info.Path);
            if (!string.Equals(info.Configuration, _configuration, StringComparison.OrdinalIgnoreCase))
                throw Failed("configuration", $"{rc.Name} uses the configuration {info.Configuration}, not {_configuration}", _configuration, info.Configuration);
            rc.Reference = Services.References.Issue(doc, component, doc.Describe(component));
            rc.After = info.Transform.Origin;
            rc.Moved = PatternGeometry.Distance(rc.Before, rc.After) > Placement.OriginToleranceMm;
        }
        result.Mates = _errors.Keys.Select(name =>
        {
            var mate = asm.MateByName(name);
            string? error = mate == null ? "gone" : asm.ReadMate(mate).Error;
            bool broken = error != null && _errors[name] == null;
            return new ReplacedMate { Name = name, State = broken ? ReplacedMateState.Broken : ReplacedMateState.Kept, Error = error };
        }).ToList();
        var lost = result.Mates.Where(m => m.State == ReplacedMateState.Broken).ToList();
        if (lost.Count > 0 && request.AllowBrokenMates != true)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the replacement broke {string.Join(", ", lost.Select(m => $"{m.Name} ({m.Error})"))}; pass allow_broken_mates: true to keep it with them broken",
                new JsonObject { ["check"] = "mates_broken", ["broken"] = lost.Select(m => (object?)m.Name).ToList() });
        }
    }
}
