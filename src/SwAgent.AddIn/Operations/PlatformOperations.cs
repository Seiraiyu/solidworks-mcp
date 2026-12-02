using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// platform.status (design 1124): SOLIDWORKS' platform state, and the PLM add-in's connection, tenant and work folder
/// when its API can be bound. It never fails because the platform is unavailable: it says why instead.
/// </summary>
public sealed class PlatformStatusOperation : Operation<PlatformStatusRequest, PlatformStatusResult>
{
    readonly AddInServices _services;

    public PlatformStatusOperation(AddInServices services)
    {
        _services = services;
    }

    protected override PlatformStatusResult Run(PlatformStatusRequest request, IOperationContext context)
    {
        var result = new PlatformStatusResult { State = _services.SolidWorks.ReadPlatformState() };
        string? path = _services.PlatformAddInPath();
        if (path != null && File.Exists(path)) result.AddinVersion = FileVersionInfo.GetVersionInfo(path).FileVersion;
        PlatformApi api;
        try
        {
            api = _services.Platform();
        }
        catch (SwAgentException e) when (e.Code == ErrorCode.PlatformUnavailable)
        {
            result.Unavailable = e.Message;
            result.Capabilities = PlatformMembers.Interfaces.Select(i => new PlatformCapability { Name = i, Missing = e.Message }).ToList();
            return result;
        }
        result.Api = api.ApiVersion;
        result.Capabilities = PlatformMembers.Interfaces.Select(i =>
        {
            string? missing = api.MissingFor(i);
            return new PlatformCapability { Name = i, Available = missing == null, Missing = missing };
        }).ToList();
        result.Connection = ConnectionOf(Read(api.ConnectionStatus, "the connection", context));
        result.Tenant = Read(api.Tenant, "the tenant", context);
        result.PlatformUrl = Read(api.PlatformUrl, "the platform address", context);
        result.WorkFolder = Read(api.WorkFolder, "the work folder", context);
        return result;
    }

    static string? Read(Func<string?> read, string what, IOperationContext context)
    {
        try
        {
            return read();
        }
        catch (SwAgentException e)
        {
            context.Log.Warn($"platform.status: could not read {what}: {e.Message}");
            return null;
        }
    }

    internal static PlatformConnection? ConnectionOf(string? status) => status switch
    {
        "notConnected" => PlatformConnection.NotConnected,
        "connecting" => PlatformConnection.Connecting,
        "connected" => PlatformConnection.Connected,
        "disconnecting" => PlatformConnection.Disconnecting,
        _ => null,
    };

    /// <summary>SOLIDWORKS still says the same platform state.</summary>
    protected override void Verify(PlatformStatusRequest request, PlatformStatusResult result, IOperationContext context)
    {
        var now = _services.SolidWorks.ReadPlatformState();
        if (now != result.State)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"SOLIDWORKS' 3DEXPERIENCE state changed while it was read (reported {result.State}, now {now}); ask again");
        }
    }
}
