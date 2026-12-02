using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

static class DiagGate
{
    public static void Require(AddInServices services)
    {
        if (!services.Runtime.DiagnosticsEnabled)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                @"diagnostic operations are off; set HKCU\Software\solidworks-mcp\Diagnostics (DWORD) to 1 and reload the add-in to use them");
        }
    }

    public static bool Same(string? a, string? b) => a != null && b != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// diag.mirror_components (plan 12.C's diagnostic pass): one MirrorComponents3 call with one recipe, logged before
/// SOLIDWORKS is asked so that a crash names it. What was made is read back raw, then undone.
/// </summary>
public sealed class DiagMirrorComponentsOperation : Operation<DiagMirrorRequest, DiagMirrorResult>
{
    readonly AddInServices _services;
    ISwAssembly? _asm;
    int _components, _mirrors;
    List<string> _written = new List<string>();

    public DiagMirrorComponentsOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DiagMirrorResult Run(DiagMirrorRequest request, IOperationContext context)
    {
        DiagGate.Require(_services);
        var (doc, asm) = DocumentLocator.FindAssembly(_services.SolidWorks, request.Document, Name);
        AssemblyChangeGuard.Require(_services.SolidWorks, doc, asm, Name);
        if (ComponentRecipes.Refusal(request.Recipe, request.Kind) is string why)
            throw new SwAgentException(ErrorCode.InvalidArgument, why, new JsonObject { ["field"] = "/recipe" });
        if (request.Components.Count == 0)
            throw new SwAgentException(ErrorCode.InvalidArgument, "components is empty; name at least one", new JsonObject { ["field"] = "/components" });
        var seeds = request.Components.Select((c, i) => ComponentLookup.Find(_services.References, doc, asm, c, $"/components/{i}")).ToList();
        var plane = _services.References.Resolve(doc, request.Plane, "/plane", ReferenceKind.Plane, ReferenceKind.Face).Entity;
        var planeInfo = _services.References.Describe(doc, plane);
        if (MateGeometry.ShapeOf(planeInfo) != MateShape.Planar || planeInfo.Normal == null || planeInfo.Origin == null)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{request.Plane} is not a plane or planar face", new JsonObject { ["field"] = "/plane" });
        bool opposite = request.Kind == ComponentMirrorKind.OppositeHand;
        string suffix = request.Suffix ?? "-mirror";
        string? folder = opposite ? request.Folder ?? Path.GetDirectoryName(asm.Read(seeds[0]).Path) : null;
        var expected = opposite ? seeds.Select(s => MirrorGeometry.OppositeHandPath(asm.Read(s).Path!, folder!, suffix)).ToList() : new List<string>();
        var taken = expected.Where(File.Exists).ToList();
        if (taken.Count > 0)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{string.Join(", ", taken)} exists; nothing was overwritten", new JsonObject { ["field"] = "/folder" });
        var filesBefore = folder != null && Directory.Exists(folder)
            ? new HashSet<string>(Directory.GetFiles(folder), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _asm = asm;
        _components = asm.Components(true).Count;
        _mirrors = asm.Mirrors().Count;
        _written = new List<string>();
        var result = new DiagMirrorResult { Recipe = ComponentRecipes.Mirror(request.Recipe).Say(), ComponentsBefore = _components };
        result.Seeds.AddRange(seeds.Select(s => Part(asm, s)));
        string kind = WireNames.ForEnum(request.Kind);
        // Logged before SOLIDWORKS is asked, so a crash names the recipe it was trying.
        context.Log.Info($"{Name} {kind}: trying {result.Recipe}, on {string.Join(", ", result.Seeds.Select(s => s.Name))} about {planeInfo.Name ?? request.Plane}");
        object? mirror = null;
        try
        {
            mirror = asm.Mirror(new ComponentMirrorSpec { Seeds = seeds, Plane = plane, Kind = request.Kind, Folder = folder, Suffix = suffix, Recipe = request.Recipe }, out string tried);
            result.Tried = tried;
            result.Made = mirror != null;
            result.ComponentsAfter = asm.Components(true).Count;
            if (mirror != null)
            {
                asm.Rebuild();
                var facts = asm.ReadMirror(mirror);
                result.Feature = facts.Name;
                result.Raw = facts.Raw;
                result.SeedsFrom = facts.SeedsFrom;
                result.Error = facts.Error;
                for (int i = 0; i < facts.Made.Count; i++)
                {
                    var part = Part(asm, facts.Made[i]);
                    var seed = result.Seeds.FirstOrDefault(s => DiagGate.Same(s.Path, part.Path)) ?? result.Seeds[Math.Min(i, result.Seeds.Count - 1)];
                    if (seed.CentreOfMass != null && !opposite)
                    {
                        var (orientation, offset, _) = MirrorGeometry.MatchCopy(MirrorGeometry.CopyPlacements(seed.Transform, seed.CentreOfMass, planeInfo.Origin, planeInfo.Normal), part.Transform);
                        part.Orientation = orientation;
                        part.OffsetMm = offset;
                    }
                    if (seed.CentreOfMass != null && opposite && part.CentreOfMass != null)
                        part.OffsetMm = PatternGeometry.Distance(MirrorGeometry.Reflect(seed.CentreOfMass, planeInfo.Origin, planeInfo.Normal), part.CentreOfMass);
                    result.Copies.Add(part);
                }
            }
            var named = expected.Concat(result.Copies.Where(c => opposite && c.Path != null).Select(c => c.Path!)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var path in named)
            {
                bool exists = File.Exists(path);
                result.Files.Add(new DiagFile
                {
                    Path = path, Exists = exists, Bytes = exists ? new FileInfo(path).Length : (long?)null,
                    Open = _services.SolidWorks.Documents().Any(d => DiagGate.Same(d.Info().Path, path)),
                });
            }
            if (folder != null && Directory.Exists(folder))
                _written = Directory.GetFiles(folder).Where(f => !filesBefore.Contains(f)).ToList();
        }
        finally
        {
            result.Undone = Undo(asm, mirror, result.Files.Select(f => f.Path).Concat(_written).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), filesBefore);
        }
        context.Log.Info($"{Name} {kind}: {result.Tried}; undone: {result.Undone}");
        return result;
    }

    static DiagMirrorPart Part(ISwAssembly asm, object component)
    {
        var info = asm.Read(component);
        var mass = asm.Mass(component, out string? refused);
        return new DiagMirrorPart
        {
            Name = info.Name, Path = info.Path, Configuration = info.Configuration, Transform = info.Transform,
            CentreOfMass = mass?.CenterOfMass, VolumeMm3 = mass?.VolumeMm3, MassRefused = refused,
        };
    }

    /// <summary>Deletes the mirror, closes and deletes every file it wrote (one not in the folder before), and rebuilds.</summary>
    string Undo(ISwAssembly asm, object? mirror, IReadOnlyList<string> files, HashSet<string> before)
    {
        var said = new List<string>();
        if (mirror != null)
        {
            string name = asm.ReadMirror(mirror).Name;
            asm.DeleteMirrors(new[] { mirror });
            said.Add($"deleted {name}");
        }
        int deleted = 0;
        var left = new List<string>();
        foreach (var path in files.Where(p => File.Exists(p) && !before.Contains(p)))
        {
            foreach (var d in _services.SolidWorks.Documents().Where(d => DiagGate.Same(d.Info().Path, path)).ToList()) _services.SolidWorks.Close(d);
            try
            {
                File.Delete(path);
                deleted++;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                left.Add(path);
            }
        }
        if (deleted > 0) said.Add($"deleted {deleted} file(s)");
        if (left.Count > 0) said.Add($"could not delete {string.Join(", ", left)}");
        asm.Rebuild();
        return said.Count == 0 ? "nothing to undo" : string.Join("; ", said);
    }

    /// <summary>The diagnostic leaves the assembly as it found it: no component or mirror more, no file it wrote.</summary>
    protected override void Verify(DiagMirrorRequest request, DiagMirrorResult result, IOperationContext context)
    {
        var asm = _asm ?? throw new InvalidOperationException($"{Name} was verified without being run");
        int components = asm.Components(true).Count - _components, mirrors = asm.Mirrors().Count - _mirrors;
        var files = _written.Concat(result.Files.Where(f => f.Exists).Select(f => f.Path)).Where(File.Exists).Distinct().ToList();
        if (components != 0 || mirrors != 0 || files.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the diagnostic left {components} components, {mirrors} mirror features and {files.Count} files more",
                new JsonObject { ["files"] = files.Select(f => (object?)f).ToList() });
        }
    }
}

/// <summary>
/// diag.replace_component (plan 12.C's diagnostic pass): one ReplaceComponents2 call with one recipe, logged before
/// SOLIDWORKS is asked; the component and its mates read before and after; then the old file put back.
/// </summary>
public sealed class DiagReplaceComponentOperation : Operation<DiagReplaceRequest, DiagReplaceResult>
{
    readonly AddInServices _services;
    ISwAssembly? _asm;
    List<string> _before = new List<string>();

    public DiagReplaceComponentOperation(AddInServices services)
    {
        _services = services;
    }

    /// <summary>
    /// The top-level components' files, sorted: one entry per component, so the list also counts them. Not their names:
    /// SOLIDWORKS 2027 put mir-pin-1 back as mir-pin-2 (12.C's diagnostic pass), so a put-back changes the instance number.
    /// </summary>
    static List<string> Names(ISwAssembly asm) => asm.Components(true).Select(c => asm.Identify(c).Path ?? "").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();

    protected override DiagReplaceResult Run(DiagReplaceRequest request, IOperationContext context)
    {
        DiagGate.Require(_services);
        var (doc, asm) = DocumentLocator.FindAssembly(_services.SolidWorks, request.Document, Name);
        AssemblyChangeGuard.Require(_services.SolidWorks, doc, asm, Name);
        if (ComponentRecipes.ReplaceFor(request.Recipe).Count == 0)
            throw new SwAgentException(ErrorCode.InvalidArgument, $"recipe is 0 or 1, not {request.Recipe}", new JsonObject { ["field"] = "/recipe" });
        if (!File.Exists(request.Path))
            throw new SwAgentException(ErrorCode.InvalidArgument, $"{request.Path} does not exist", new JsonObject { ["field"] = "/path" });
        var component = ComponentLookup.Find(_services.References, doc, asm, request.Component, "/component");
        _asm = asm;
        _before = Names(asm);
        var result = new DiagReplaceResult { Before = State(asm, component) };
        var names = new HashSet<string>(asm.Components(true).Select(c => asm.Identify(c).Name), StringComparer.OrdinalIgnoreCase);
        var conf = asm.ConfigurationsOf(request.Path);
        result.Configurations = conf.Names;
        result.Loaded = conf.Loaded;
        string configuration = request.Configuration ?? conf.Active;
        // Logged before SOLIDWORKS is asked, so a crash names the recipe it was trying.
        context.Log.Info($"{Name}: trying replace recipe {request.Recipe}, {result.Before.Name} with {request.Path} ({configuration})");
        result.Replaced = asm.Replace(new ReplaceSpec { Components = new[] { component }, Path = request.Path, Configuration = configuration, Recipe = request.Recipe }, out string tried);
        result.Tried = tried;
        result.PutBack = "nothing to put back";
        if (result.Replaced)
        {
            asm.Rebuild();
            object? now = null;
            try
            {
                if (DiagGate.Same(asm.Identify(component).Path, request.Path)) now = component;
                result.SameObject = now != null;
            }
            catch (Exception)
            {
                result.SameObject = false;
            }
            now ??= asm.Components(true).FirstOrDefault(c => DiagGate.Same(asm.Identify(c).Path, request.Path) && !names.Contains(asm.Identify(c).Name));
            if (now == null) result.PutBack = "the replaced component was not found; nothing put back";
            else
            {
                result.After = State(asm, now);
                bool back = asm.Replace(new ReplaceSpec { Components = new[] { now }, Path = result.Before.Path!, Configuration = result.Before.Configuration ?? "", Recipe = request.Recipe }, out string again);
                asm.Rebuild();
                result.PutBack = $"{back}: {again}";
            }
        }
        if (conf.Loaded && !asm.Components(false).Any(c => DiagGate.Same(asm.Identify(c).Path, request.Path)))
        {
            foreach (var d in _services.SolidWorks.Documents().Where(d => DiagGate.Same(d.Info().Path, request.Path)).ToList()) _services.SolidWorks.Close(d);
        }
        context.Log.Info($"{Name}: {result.Tried}; after {result.After?.Name ?? "none"}; put back {result.PutBack}");
        return result;
    }

    static DiagReplacedState State(ISwAssembly asm, object component)
    {
        var info = asm.Read(component);
        var state = new DiagReplacedState { Name = info.Name, Path = info.Path, Configuration = info.Configuration, Origin = info.Transform.Origin, Components = asm.Components(true).Count };
        foreach (var name in asm.MatesOf(component))
        {
            var mate = asm.MateByName(name);
            state.Mates.Add(mate == null ? $"{name}: gone" : $"{name}: {asm.ReadMate(mate).Error ?? "ok"}");
        }
        return state;
    }

    /// <summary>The diagnostic leaves as many components as it found, using the same files; their instance names may change.</summary>
    protected override void Verify(DiagReplaceRequest request, DiagReplaceResult result, IOperationContext context)
    {
        var asm = _asm ?? throw new InvalidOperationException($"{Name} was verified without being run");
        var now = Names(asm);
        if (!now.SequenceEqual(_before, StringComparer.OrdinalIgnoreCase))
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the diagnostic left {now.Count} components using {string.Join(", ", now)}, not {_before.Count} using {string.Join(", ", _before)}");
        }
    }
}
