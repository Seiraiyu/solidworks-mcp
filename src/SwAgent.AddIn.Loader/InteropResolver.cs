using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SwAgent.AddIn.Loader;

/// <summary>
/// Binds the add-in's SolidWorks.Interop references to the running SOLIDWORKS' own copies (design 1000). Their assembly
/// version follows the service pack (34.4.0.78 for 2026 SP4, 35.0.0.5115 for 2027 SP0), and SOLIDWORKS ships no
/// redirect, so an add-in built against one service pack cannot otherwise bind on the next (issue #39).
/// </summary>
public sealed class InteropResolver
{
    /// <summary>The interop assemblies the add-in references; no other request is answered.</summary>
    public static readonly IReadOnlyList<string> Names = new[]
    {
        "SolidWorks.Interop.sldworks", "SolidWorks.Interop.swconst", "SolidWorks.Interop.swpublished",
    };

    readonly int _hostMajor;
    readonly bool _anyMajor;
    readonly string _applicationBase;
    readonly Func<IEnumerable<Assembly>> _loaded;
    readonly Func<string, Assembly> _loadFrom;
    readonly Action<string> _log;
    readonly HashSet<string> _said = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <param name="hostMajor">sldworks.exe's major version; a request of another major is declined.</param>
    /// <param name="anyMajor">Answer a request of any major (diagnostics only: the 7.A resolver proof).</param>
    /// <param name="applicationBase">sldworks.exe's folder, where SOLIDWORKS keeps its interop.</param>
    /// <param name="loaded">The assemblies already loaded in the domain.</param>
    /// <param name="loadFrom">Loads an assembly from a path.</param>
    /// <param name="log">Where each decision is written, once.</param>
    public InteropResolver(int hostMajor, bool anyMajor, string applicationBase, Func<IEnumerable<Assembly>> loaded,
        Func<string, Assembly> loadFrom, Action<string> log)
    {
        _hostMajor = hostMajor;
        _anyMajor = anyMajor;
        _applicationBase = applicationBase;
        _loaded = loaded;
        _loadFrom = loadFrom;
        _log = log;
    }

    public void Install(AppDomain domain) => domain.AssemblyResolve += (_, e) => Resolve(e.Name);

    /// <summary>The assembly to use for <paramref name="requested"/>, or null to let the load fail as it would.</summary>
    public Assembly? Resolve(string requested)
    {
        AssemblyName name;
        try
        {
            name = new AssemblyName(requested);
        }
        catch (Exception e) when (e is ArgumentException || e is FileLoadException)
        {
            return null;
        }
        if (!Names.Any(n => string.Equals(n, name.Name, StringComparison.OrdinalIgnoreCase))) return null;
        if (name.Version != null && name.Version.Major != _hostMajor && !_anyMajor)
        {
            Say($"loader: declined {requested}: SOLIDWORKS here is major {_hostMajor}");
            return null;
        }

        var loaded = _loaded().FirstOrDefault(a => string.Equals(a.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase));
        if (loaded != null)
        {
            Say($"loader: {requested} resolved to {loaded.FullName} (already loaded)");
            return loaded;
        }
        string path = Path.Combine(_applicationBase, name.Name + ".dll");
        if (!File.Exists(path))
        {
            Say($"loader: declined {requested}: no {path}");
            return null;
        }
        var fromBase = _loadFrom(path);
        Say($"loader: {requested} resolved to {fromBase.FullName} ({path})");
        return fromBase;
    }

    void Say(string line)
    {
        lock (_said)
        {
            if (!_said.Add(line)) return;
        }
        _log(line);
    }
}
