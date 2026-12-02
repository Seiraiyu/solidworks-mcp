using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Core;

/// <summary>One member of EnoSwApiItf the bridge may call, with the signature it was measured with (design 1124).</summary>
public sealed class PlatformMember
{
    public PlatformMember(string iface, string name, string signature)
    {
        Interface = iface;
        Name = name;
        Signature = signature;
    }

    public string Interface { get; }

    public string Name { get; }

    /// <summary>Name(ParameterTypeNames):ReturnTypeName, as <see cref="PlatformMembers.SignatureOf"/> writes it.</summary>
    public string Signature { get; }

    /// <summary>An interface name without its version digits: IEnoSwOpen3 is IEnoSwOpen.</summary>
    public static string CapabilityOf(string iface) => iface.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

    public override string ToString() => $"{Interface}.{Signature}";
}

/// <summary>
/// What the platform bridge may call in the 3DEXPERIENCE PLM Services add-in's API (EnoSwApiItf, undocumented; design
/// 1124, decided in review, question 1534): reads and downloads only. Nothing that saves, uploads, deletes, reserves,
/// adds to a bookmark or opens UI is ever on <see cref="Allowed"/>.
/// </summary>
public static class PlatformMembers
{
    /// <summary>The PLM Services add-in (PDMSWV6.dll), as SOLIDWORKS registers it.</summary>
    public const string AddInClsid = "{DD2533E5-1513-40D8-82B4-927790D0A896}";

    public const string AssemblyName = "EnoSwApiItf";

    public const string Namespace = "EnoSwApiItf";

    public const string EntryInterface = "IEnoSwInterface";

    public const string ProgressInterface = "IEnoSwProgress";

    public static readonly IReadOnlyList<PlatformMember> Allowed = new[]
    {
        new PlatformMember("IEnoSwConnection2", "GetConnectionStatus", "GetConnectionStatus():EnoSwConnectionStatus"),
        new PlatformMember("IEnoSwApi", "GetTenant", "GetTenant(String&):Boolean"),
        new PlatformMember("IEnoSwApi", "GetPlatformUrl", "GetPlatformUrl():String"),
        new PlatformMember("IEnoSwApi", "GetWorkFolder", "GetWorkFolder():String"),
        new PlatformMember("IEnoSwApi", "GetPhidForFile", "GetPhidForFile(String):String"),
        new PlatformMember("IEnoSwApi", "GetFileStatus", "GetFileStatus(String):FileStatus"),
        new PlatformMember("IEnoSwApi", "IsFileInWorkFolder", "IsFileInWorkFolder(String):String"),
        new PlatformMember("IEnoSwApi3", "GetRevision", "GetRevision(String):String"),
        new PlatformMember("IEnoSwApi3", "GetMaturityState", "GetMaturityState(String):String"),
        new PlatformMember("IEnoSwRevisions", "GetRevisions", "GetRevisions(String):String"),
        new PlatformMember("IEnoSwRelations4", "GetBookmarks", "GetBookmarks(String,Boolean):String"),
        new PlatformMember("IEnoSwRelations5", "GetDrawings", "GetDrawings(String[]):String[]"),
        new PlatformMember("IEnoSwRecentBookmarks", "Get", "Get():String"),
        new PlatformMember("IEnoSwMySession", "GetSessionStatus", "GetSessionStatus(String,String):EnoSwMySessionStatus"),
        new PlatformMember("IEnoSwOpen3", "Export", "Export(String,String):String"),
        new PlatformMember("IEnoSwOpen3", "GetWorkFolder", "GetWorkFolder():String"),
        new PlatformMember("IEnoSwBookmarkDownload", "set_TargetFolder", "set_TargetFolder(String):Void"),
        new PlatformMember("IEnoSwBookmarkDownload", "Download", "Download(String,eBookmarkContentType,eBookmarkContentMaturity,IEnoSwProgress):Int32"),
        new PlatformMember("IEnoSwBookmarkDownload", "get_LocallyModifiedFiles", "get_LocallyModifiedFiles():String[]"),
        new PlatformMember("IEnoSwBookmarkDownload", "get_DuplicateBookmarks", "get_DuplicateBookmarks():String[]"),
        new PlatformMember("IEnoSwBookmarkDownload", "get_WrongBookmarks", "get_WrongBookmarks():String[]"),
        new PlatformMember("IEnoSwBookmarkDownload3", "CheckBeforeDownload", "CheckBeforeDownload(String,eBookmarkContentType,eBookmarkContentMaturity,IEnoSwProgress):Int32"),
    };

    /// <summary>The interfaces on <see cref="Allowed"/>, in order, each once.</summary>
    public static IReadOnlyList<string> Interfaces { get; } = Allowed.Select(m => m.Interface).Distinct().ToList();

    /// <summary>
    /// Members of EnoSwApiItf that write to the platform, change the user's files or session, or open UI. None is ever on
    /// <see cref="Allowed"/> (PlatformApiTests).
    /// </summary>
    public static readonly IReadOnlyList<string> NeverCalled = new[]
    {
        "Save", "SaveModel", "SaveNoOption", "SaveWithOption", "SaveAllNoOption", "SaveFile", "SaveFiles", "SaveAsNew",
        "SaveAsTemplate", "SaveFolder", "SaveActiveWindow", "SaveActiveWindowAsNew", "ImportModel", "Delete",
        "AddToBookmark", "ReserveFiles", "UnreserveFiles", "Upload", "Commit", "Prepare", "Run", "ShowDialog",
        "ShowDialog2", "ShowDialog4", "SetSecurityContext", "UpdateCache", "ManageLocalCache", "PLMNewPart",
        "PLMNewAssembly", "PLMNewDrawing", "Remove", "Add", "RemoveAllForCurrentTenant", "RemoveAllForAllTenants",
        "ReloadFromServer", "ReloadFileOnly", "ReloadReferencesOnly", "ReloadFileAndReferences", "ReplaceByRevision",
        "ReplaceContent", "UpdateRevisions", "Maturity", "Download2", "DownloadFilter", "AddInputFolder",
    };

    /// <summary>Name(ParameterTypeNames):ReturnTypeName, for example Export(String,String):String.</summary>
    public static string SignatureOf(MethodInfo method) =>
        $"{method.Name}({string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name))}):{method.ReturnType.Name}";
}

/// <summary>
/// The platform bridge (design 1124): the only code that calls the PLM Services add-in's API. It binds at run time to
/// the add-in's own interface types (EnoSwApiItf), so nothing of Dassault's is committed or referenced at build time,
/// and a call works whether the add-in's object is managed or COM (the CLR does the QueryInterface by GUID). It calls
/// only <see cref="PlatformMembers.Allowed"/>, each checked against the signature it was measured with. UI thread only.
/// </summary>
public sealed partial class PlatformApi
{
    readonly Assembly _api;
    readonly object _entry;
    readonly ILog _log;
    readonly Dictionary<string, object> _managers = new Dictionary<string, object>(StringComparer.Ordinal);

    PlatformApi(Assembly api, object entry, ILog log)
    {
        _api = api;
        _entry = entry;
        _log = log;
    }

    /// <summary>EnoSwApiItf and its version, for example "EnoSwApiItf 1.0.0.0".</summary>
    public string ApiVersion => $"{PlatformMembers.AssemblyName} {_api.GetName().Version}";

    /// <summary>What the add-in handed out, for the probe and the log.</summary>
    public string EntryKind => Describe(_entry);

    /// <summary>True once a call found the add-in's objects gone (a disconnected COM object, the add-in reloaded): bind again.</summary>
    public bool Broken { get; private set; }

    static readonly int[] GoneHResults =
    {
        unchecked((int)0x80010108), // RPC_E_DISCONNECTED
        unchecked((int)0x80010007), // RPC_E_SERVER_DIED
        unchecked((int)0x80010012), // RPC_E_SERVER_DIED_DNE
        unchecked((int)0x800401FD), // CO_E_OBJNOTCONNECTED
    };

    static bool IsGone(Exception e) =>
        e is InvalidComObjectException || e is ObjectDisposedException || (e is COMException com && GoneHResults.Contains(com.ErrorCode));

    public static string Describe(object o) =>
        Marshal.IsComObject(o) ? $"COM object ({o.GetType().FullName})" : $"managed {o.GetType().FullName}";

    /// <summary>True when <paramref name="o"/> is IEnoSwInterface, or one of the allowed interfaces, of <paramref name="api"/>.</summary>
    public static bool IsEntry(object o, Assembly? api) =>
        api != null && new[] { PlatformMembers.EntryInterface }.Concat(PlatformMembers.Interfaces)
            .Any(n => api.GetType(PlatformMembers.Namespace + "." + n, throwOnError: false) is Type t && t.IsInstanceOfType(o));

    /// <summary>
    /// The bridge over the add-in object <paramref name="addInObject"/> gives, using the interface types in the assembly
    /// <paramref name="findAssembly"/> finds; platform_unavailable when either is missing.
    /// </summary>
    public static PlatformApi Bind(Func<object?> addInObject, Func<Assembly?> findAssembly, ILog log)
    {
        object? entry;
        try
        {
            entry = addInObject();
        }
        catch (Exception e)
        {
            throw Unavailable("addin_not_loaded",
                $"SOLIDWORKS did not hand out the 3DEXPERIENCE PLM Services add-in ({e.Message}); start SOLIDWORKS from the 3DEXPERIENCE dashboard",
                PlatformMembers.AddInClsid);
        }
        if (entry == null)
        {
            throw Unavailable("addin_not_loaded",
                "the 3DEXPERIENCE PLM Services add-in is not loaded in SOLIDWORKS; start SOLIDWORKS from the 3DEXPERIENCE dashboard, or turn the add-in on in Tools > Add-Ins",
                PlatformMembers.AddInClsid);
        }
        var api = findAssembly();
        if (api == null)
        {
            throw Unavailable("api_missing",
                $"the 3DEXPERIENCE PLM Services add-in has no {PlatformMembers.AssemblyName} assembly beside it, so its API cannot be used",
                PlatformMembers.AssemblyName);
        }
        var bound = new PlatformApi(api, entry, log);
        log.Info($"platform: bound {bound.ApiVersion}; the add-in object is {Describe(entry)}");
        return bound;
    }

    public static SwAgentException Unavailable(string reason, string message, params string[] missing) =>
        new SwAgentException(ErrorCode.PlatformUnavailable, message, new JsonObject
        {
            ["reason"] = reason,
            ["missing"] = missing.Select(m => (object?)m).ToList(),
        });

    /// <summary>Why the members of <paramref name="iface"/> on the allow-list cannot be called now, or null when they can.</summary>
    public string? MissingFor(string iface)
    {
        try
        {
            var type = Interface(iface);
            Target(iface, type);
            foreach (var member in PlatformMembers.Allowed.Where(m => m.Interface == iface)) MethodOf(type, member);
            return null;
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.PlatformUnavailable)
        {
            return e.Message;
        }
    }

    /// <summary>
    /// Calls an allowed member; out parameters come back in <paramref name="args"/>. A member not on the allow-list is
    /// a programming error, never a call.
    /// </summary>
    public object? Call(string iface, string member, object?[] args)
    {
        var allowed = PlatformMembers.Allowed.FirstOrDefault(m => m.Interface == iface && m.Name == member)
            ?? throw new InvalidOperationException($"{iface}.{member} is not on the platform bridge's allow-list");
        var type = Interface(iface);
        var method = MethodOf(type, allowed);
        var target = Target(iface, type);
        return Invoke(method, target, args, allowed.ToString());
    }

    Type Interface(string name) =>
        _api.GetType(PlatformMembers.Namespace + "." + name, throwOnError: false)
        ?? throw Unavailable("api_changed",
            $"{ApiVersion} has no interface {name}: this SOLIDWORKS' 3DEXPERIENCE add-in differs from the one swmcp was measured with", name);

    Type? EnumType(string name) => _api.GetType(PlatformMembers.Namespace + "." + name, throwOnError: false) is Type t && t.IsEnum ? t : null;

    /// <summary>The object answering <paramref name="name"/>: the add-in object itself, or what GetManager hands out for it.</summary>
    object Target(string name, Type type)
    {
        if (type.IsInstanceOfType(_entry)) return _entry;
        var entryType = _api.GetType(PlatformMembers.Namespace + "." + PlatformMembers.EntryInterface, throwOnError: false);
        if (entryType != null && entryType.IsInstanceOfType(_entry))
        {
            var getManager = entryType.GetMethod("GetManager")
                ?? throw Unavailable("api_changed", $"{ApiVersion}'s {PlatformMembers.EntryInterface} has no GetManager", PlatformMembers.EntryInterface + ".GetManager");
            foreach (var capability in new[] { name, PlatformMember.CapabilityOf(name) }.Distinct())
            {
                if (!_managers.TryGetValue(capability, out var manager))
                {
                    object? got = Invoke(getManager, _entry, new object?[] { capability }, $"{PlatformMembers.EntryInterface}.GetManager(\"{capability}\")");
                    _log.Info($"platform: GetManager(\"{capability}\") gave {(got == null ? "nothing" : Describe(got))}");
                    if (got == null) continue;
                    _managers[capability] = manager = got;
                }
                if (type.IsInstanceOfType(manager)) return manager;
            }
        }
        throw Unavailable("capability_missing",
            $"the 3DEXPERIENCE PLM Services add-in does not offer {name} now; check that SOLIDWORKS is signed in to 3DEXPERIENCE (platform.status)", name);
    }

    /// <summary>The method of <paramref name="type"/> named and signed as <paramref name="member"/>; platform_unavailable when it differs.</summary>
    internal static MethodInfo MethodOf(Type type, PlatformMember member)
    {
        var method = type.GetMethod(member.Name, BindingFlags.Public | BindingFlags.Instance);
        if (method == null || PlatformMembers.SignatureOf(method) != member.Signature)
        {
            throw Unavailable("api_changed",
                $"{member.Interface}.{member.Name} is {(method == null ? "missing" : PlatformMembers.SignatureOf(method))}, not {member.Signature} as swmcp was measured with",
                member.ToString());
        }
        return method;
    }

    object? Invoke(MethodInfo method, object target, object?[] args, string what)
    {
        try
        {
            return method.Invoke(target, args);
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            var inner = e.InnerException;
            if (inner is SwAgentException known) throw known;
            if (IsGone(inner)) Broken = true;
            throw Failed(what, inner);
        }
        catch (Exception e) when (IsGone(e))
        {
            Broken = true;
            throw Failed(what, e);
        }
    }

    static SwAgentException Failed(string what, Exception inner) =>
        new SwAgentException(ErrorCode.ApiError, $"the 3DEXPERIENCE add-in failed in {what}: {inner.Message}", new JsonObject
        {
            ["member"] = what,
            ["hresult"] = (long)inner.HResult,
            ["exception"] = inner.GetType().FullName,
        });
}
