using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace SwAgent.AddIn.Core;

/// <summary>One way of getting the PLM Services add-in's entry object (IEnoSwInterface) inside SOLIDWORKS.</summary>
public sealed class PlatformEntryRoute
{
    public PlatformEntryRoute(string name, Func<object?> get)
    {
        Name = name;
        Get = get;
    }

    /// <summary>addin_clsid, addin_progid:&lt;ProgID&gt; or task_pane_infra.</summary>
    public string Name { get; }

    public Func<object?> Get { get; }

    public override string ToString() => Name;
}

/// <summary>
/// The routes to the PLM Services add-in's API inside SOLIDWORKS (plan 8.B). 8.A measured that GetAddInObject with the
/// add-in's CLSID gives null on R2027x. Dassault's own add-ins reach the API two other ways, read from their metadata
/// on seiraiyu2: the cache explorer asks GetAddInObject for the ProgID EnoviaSW2.EnoviaSWAddIn, and Batch Save to
/// 3DEXPERIENCE constructs TaskPaneInfra.EnoSwInterfaceImpl, a public class implementing IEnoSwInterface. Every route
/// runs in the add-in, on the UI thread; none is out-of-process COM.
/// </summary>
public static class PlatformEntryRoutes
{
    public const string AddInClsid = "addin_clsid";
    public const string AddInProgIdPrefix = "addin_progid:";
    public const string TaskPaneInfra = "task_pane_infra";
    public const string ImplAssembly = "TaskPaneInfra";
    public const string ImplType = "TaskPaneInfra.EnoSwInterfaceImpl";

    /// <summary>
    /// The routes the bridge binds over outside the probe, in order: those measured to work on R2027x. 8.A measured that
    /// the CLSID gives null; plan 8.B, Task 7 adds what Task 6's run bound. Kept first because it costs nothing.
    /// </summary>
    public static readonly IReadOnlyList<string> Measured = new[] { AddInClsid };

    /// <summary>True when <paramref name="route"/> is one of <see cref="Measured"/> (a ProgID route matches its prefix).</summary>
    public static bool IsMeasured(PlatformEntryRoute route) =>
        Measured.Any(m => route.Name == m || (m == AddInProgIdPrefix && route.Name.StartsWith(AddInProgIdPrefix, StringComparison.Ordinal)));

    /// <summary>The add-in's ProgID and version-independent ProgID from its COM registration, then each without its version digits, each once.</summary>
    public static IReadOnlyList<string> ProgIds(RegistryKey classesRoot)
    {
        var ids = new List<string>();
        foreach (var sub in new[] { "ProgID", "VersionIndependentProgID" })
        {
            using var key = classesRoot.OpenSubKey($@"CLSID\{PlatformMembers.AddInClsid}\{sub}");
            if (key?.GetValue(null) is string id && id.Length > 0 && !ids.Contains(id, StringComparer.OrdinalIgnoreCase)) ids.Add(id);
        }
        // The cache explorer asks for the ProgID without its version (EnoviaSW2.EnoviaSWAddIn).
        foreach (var id in ids.ToList())
        {
            int dot = id.LastIndexOf('.');
            if (dot <= 0 || dot == id.Length - 1 || !id.Substring(dot + 1).All(char.IsDigit)) continue;
            string bare = id.Substring(0, dot);
            if (!ids.Contains(bare, StringComparer.OrdinalIgnoreCase)) ids.Add(bare);
        }
        return ids;
    }

    /// <summary>
    /// Every route, in the order they are tried: the CLSID (8.A's), each ProgID, then constructing
    /// TaskPaneInfra.EnoSwInterfaceImpl, which only <paramref name="construct"/> adds.
    /// </summary>
    public static IReadOnlyList<PlatformEntryRoute> All(Func<string, object?> getAddInObject, RegistryKey classesRoot,
        Func<IEnumerable<Assembly>> loaded, string? addinPath, Func<string, Assembly> load, bool construct)
    {
        var routes = new List<PlatformEntryRoute> { new PlatformEntryRoute(AddInClsid, () => getAddInObject(PlatformMembers.AddInClsid)) };
        foreach (var id in ProgIds(classesRoot)) routes.Add(new PlatformEntryRoute(AddInProgIdPrefix + id, () => getAddInObject(id)));
        if (construct) routes.Add(new PlatformEntryRoute(TaskPaneInfra, () => Construct(ImplAssembly, ImplType, loaded, addinPath, load)));
        return routes;
    }

    /// <summary>
    /// A new <paramref name="typeName"/> from the assembly <paramref name="assemblyName"/>: the copy already loaded, else
    /// the file of that name beside the add-in. Null when there is neither, or no public type with a public parameterless
    /// constructor of that name.
    /// </summary>
    public static object? Construct(string assemblyName, string typeName, Func<IEnumerable<Assembly>> loaded, string? addinPath, Func<string, Assembly> load)
    {
        var assembly = loaded().FirstOrDefault(a => string.Equals(a.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase));
        if (assembly == null && !string.IsNullOrEmpty(addinPath))
        {
            string file = Path.Combine(Path.GetDirectoryName(addinPath)!, assemblyName + ".dll");
            if (File.Exists(file)) assembly = load(file);
        }
        var type = assembly?.GetType(typeName, throwOnError: false);
        if (type == null || !type.IsPublic || type.GetConstructor(Type.EmptyTypes) == null) return null;
        return Activator.CreateInstance(type);
    }

    /// <summary>
    /// The first object a route gives that <paramref name="accept"/> takes, logging what each route gave; null when none
    /// does. A route that throws is logged and passed over.
    /// </summary>
    public static object? First(IEnumerable<PlatformEntryRoute> routes, ILog log, Func<object, bool> accept)
    {
        foreach (var route in routes)
        {
            try
            {
                var o = route.Get();
                if (o == null)
                {
                    log.Info($"platform: route {route.Name} gave nothing");
                    continue;
                }
                bool taken = accept(o);
                log.Info($"platform: route {route.Name} gave {PlatformApi.Describe(o)}{(taken ? "" : ", which is not the add-in's API")}");
                if (taken) return o;
            }
            catch (Exception e)
            {
                log.Warn($"platform: route {route.Name} failed: {e.GetType().Name}: {e.Message}");
            }
        }
        return null;
    }
}
