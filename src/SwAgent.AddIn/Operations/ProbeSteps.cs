using System;
using System.Collections.Generic;
using System.Diagnostics;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>Runs one diagnostic measurement: its value or its error, and how long it took. A failure is recorded, never thrown.</summary>
static class ProbeSteps
{
    const int MaxValue = 4000;

    public static PlatformProbeStep Run(List<PlatformProbeStep> steps, string operation, string name, Func<string?> body, IOperationContext context)
    {
        var clock = Stopwatch.StartNew();
        var step = new PlatformProbeStep { Name = name };
        try
        {
            string? value = body();
            step.Value = value != null && value.Length > MaxValue ? value.Substring(0, MaxValue) : value;
            step.Ok = true;
        }
        catch (Exception e)
        {
            step.Error = (e is SwAgentException known ? WireNames.ForEnum(known.Code) : e.GetType().Name) + ": " + e.Message;
        }
        step.Ms = clock.ElapsedMilliseconds;
        steps.Add(step);
        context.Log.Info($"{operation}: {name}: {(step.Ok ? "ok" : "failed")} in {step.Ms} ms: {step.Value ?? step.Error}");
        return step;
    }

    public static void RequireDiagnostics(AddInServices services)
    {
        if (services.Runtime.DiagnosticsEnabled) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            @"diagnostic operations are off; set HKCU\Software\solidworks-mcp\Diagnostics (DWORD) to 1 and reload the add-in to use them");
    }
}
