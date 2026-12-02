using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// diag.platform_routes (plan 8.B): each route to the PLM Services add-in's entry object, what it gives, a bind over it,
/// every capability and the connection. Calls only GetAddInObject, an optional constructor (request.construct),
/// GetManager and the allowed reads. Writes nothing. Diagnostics only.
/// </summary>
public sealed class DiagPlatformRoutesOperation : Operation<DiagPlatformRoutesRequest, DiagPlatformRoutesResult>
{
    readonly AddInServices _services;

    public DiagPlatformRoutesOperation(AddInServices services)
    {
        _services = services;
    }

    protected override DiagPlatformRoutesResult Run(DiagPlatformRoutesRequest request, IOperationContext context)
    {
        ProbeSteps.RequireDiagnostics(_services);
        var result = new DiagPlatformRoutesResult();
        void Step(string name, Func<string?> body) => ProbeSteps.Run(result.Steps, "diag.platform_routes", name, body, context);

        string? folder = _services.PlatformAddInPath() is string addin ? Path.GetDirectoryName(addin) : null;
        Step("state", () => WireNames.ForEnum(_services.SolidWorks.ReadPlatformState()));
        Step("api_assembly_before", () => Loaded(PlatformMembers.AssemblyName));
        Step("add_in_folder_assemblies_before", () => FromFolder(folder));
        foreach (var route in _services.PlatformRoutes(request.Construct == true))
        {
            object? entry = null;
            Step("route " + route.Name, () => (entry = route.Get()) == null ? null : PlatformApi.Describe(entry));
            if (entry == null) continue;
            PlatformApi? api = null;
            Step("bind " + route.Name, () =>
            {
                var o = entry;
                if (!PlatformApi.IsEntry(o, _services.PlatformApiAssembly()))
                    throw PlatformApi.Unavailable("not_the_api", $"{PlatformApi.Describe(o)} is not IEnoSwInterface nor an interface swmcp uses", route.Name);
                api = PlatformApi.Bind(() => o, _services.PlatformApiAssembly, context.Log);
                return $"{api.ApiVersion}; entry {api.EntryKind}";
            });
            if (api == null) continue;
            var bound = api;
            int available = 0;
            Step("capabilities " + route.Name, () =>
            {
                var missing = PlatformMembers.Interfaces.Where(i => bound.MissingFor(i) != null).ToList();
                available = PlatformMembers.Interfaces.Count - missing.Count;
                return $"{available}/{PlatformMembers.Interfaces.Count}" + (missing.Count == 0 ? "" : " (missing: " + string.Join(", ", missing) + ")");
            });
            Step("connection " + route.Name, bound.ConnectionStatus);
            if (available == PlatformMembers.Interfaces.Count && result.Bound == null) result.Bound = route.Name;
        }
        Step("api_assembly_after", () => Loaded(PlatformMembers.AssemblyName));
        Step("add_in_folder_assemblies_after", () => FromFolder(folder));
        return result;
    }

    static string? Loaded(string name) =>
        AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase)) is System.Reflection.Assembly a
            ? $"{a.GetName().Name} {a.GetName().Version}"
            : null;

    /// <summary>The loaded assemblies whose file is in the PLM add-in's folder, by name and version.</summary>
    static string? FromFolder(string? folder)
    {
        if (folder == null) return null;
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return string.Join(", ", AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && Location(a) is string l && l.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            .Select(a => $"{a.GetName().Name} {a.GetName().Version}")
            .OrderBy(s => s, StringComparer.Ordinal));
    }

    static string? Location(System.Reflection.Assembly a)
    {
        try
        {
            return a.Location;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Every route was recorded.</summary>
    protected override void Verify(DiagPlatformRoutesRequest request, DiagPlatformRoutesResult result, IOperationContext context)
    {
        if (!result.Steps.Any(s => s.Name.StartsWith("route ", StringComparison.Ordinal)))
            throw new SwAgentException(ErrorCode.VerificationFailed, "the route probe tried no route");
    }
}
