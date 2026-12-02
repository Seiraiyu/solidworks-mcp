using System;
using System.Reflection;
using SwAgent.AddIn.Core;

namespace SwAgent.AddIn;

/// <summary>What every UI-thread operation is constructed with: the registry passes it to each operation's constructor.</summary>
public sealed class AddInServices
{
    public AddInServices(ISolidWorksApplication solidWorks, string addinVersion, AgentRuntime? runtime = null)
    {
        SolidWorks = solidWorks;
        AddinVersion = addinVersion;
        Runtime = runtime ?? new AgentRuntime(addinVersion, 0, NullLog.Instance);
        QueuedRequests = () => Runtime.Ledger.QueuedCount;
        References = new ReferenceService(Runtime.Renames);
        ShowBox = box => DiagBoxes.Show(Runtime.MainWindow, box);
        CancelMissingReferencesPrompt = path => MissingReferencesPrompt.WaitAndCancel(Runtime.Dialogs, path, Runtime.UtcNow);
        PlatformApiAssembly = () => PlatformApi.FindAssembly(AppDomain.CurrentDomain.GetAssemblies(), PlatformAddInPath(), Assembly.LoadFrom);
        PlatformRoutes = construct => PlatformEntryRoutes.All(SolidWorks.AddInObject, Microsoft.Win32.Registry.ClassesRoot,
            () => AppDomain.CurrentDomain.GetAssemblies(), PlatformAddInPath(), Assembly.LoadFrom, construct);
        Platform = () =>
        {
            if (_platform != null) return _platform;
            var bound = PlatformApi.Bind(SolidWorks.PlatformAddInObject,
                () => PlatformApi.FindAssembly(AppDomain.CurrentDomain.GetAssemblies(), PlatformAddInPath(), Assembly.LoadFrom),
                Runtime.Log);
            Runtime.PlatformApiVersion = bound.ApiVersion;
            return _platform = bound;
        };
        SolidWorksMinimised = () => WindowState.Minimised(Runtime.MainWindow);
    }

    PlatformApi? _platform;

    /// <summary>
    /// The PLM Services add-in's API (design 1124), bound on first use on the UI thread and kept for the add-in's load;
    /// platform_unavailable when it cannot be bound, and tried again on the next call. Replaced by tests.
    /// </summary>
    public Func<PlatformApi> Platform { get; set; }

    /// <summary>The PLM Services add-in's DLL from its COM registration, or null. Replaced by tests.</summary>
    public Func<string?> PlatformAddInPath { get; set; } = () => PlatformApi.AddInPath(Microsoft.Win32.Registry.ClassesRoot);

    /// <summary>EnoSwApiItf: the loaded copy, or the file beside the PLM add-in; null when there is neither. Replaced by tests.</summary>
    public Func<Assembly?> PlatformApiAssembly { get; set; }

    /// <summary>Every route to the PLM add-in's entry object (<see cref="PlatformEntryRoutes.All"/>); true adds construction. Replaced by tests.</summary>
    public Func<bool, System.Collections.Generic.IReadOnlyList<PlatformEntryRoute>> PlatformRoutes { get; set; }

    /// <summary>True while SOLIDWORKS' main window is minimised, when it draws nothing (document.screenshot refuses then); replaced by tests.</summary>
    public Func<bool> SolidWorksMinimised { get; set; }

    /// <summary>Where document.screenshot writes a picture no path was given for (<see cref="ScreenshotFolder.Default"/>); replaced by tests.</summary>
    public string ScreenshotsFolder { get; set; } = ScreenshotFolder.Default;

    /// <summary>
    /// After an open that listed missing files: waits for SOLIDWORKS 2027's "Unable to locate references" prompt and
    /// closes it with Cancel; true when it did (<see cref="MissingReferencesPrompt"/>). Replaced by tests.
    /// </summary>
    public Func<string, bool> CancelMissingReferencesPrompt { get; set; }

    /// <summary>Shows diag.arm_dialog's message box and waits for its answer (ok, cancel, yes, no); replaced by tests.</summary>
    public Func<SwAgent.Contracts.DiagDialogRequest, string> ShowBox { get; set; }

    public ISolidWorksApplication SolidWorks { get; }

    public string AddinVersion { get; }

    public AgentRuntime Runtime { get; }

    /// <summary>Issues and resolves references, following documents saved under a new name.</summary>
    public ReferenceService References { get; }

    /// <summary>Applied on session.hello; null when preferences are not managed (tests).</summary>
    public PreferenceGuard? Preferences { get; set; }

    /// <summary>Sets export.part's preferences for the call and puts them back, journalled; null when not set up (tests that do not export), and export.part then answers api_error.</summary>
    public ScopedPreferences? ExportPreferences { get; set; }

    /// <summary>How api.call reaches SOLIDWORKS' members: SolidWorksBinder in the add-in, the plain late binder in tests.</summary>
    public LateBinder ApiBinder { get; set; } = new LateBinder();

    /// <summary>Where api.call logs every call (api-calls.log); null when not logged (tests that do not look).</summary>
    public ApiCallLog? ApiCalls { get; set; }

    /// <summary>Requests waiting on the UI thread.</summary>
    public Func<int> QueuedRequests { get; set; }
}
