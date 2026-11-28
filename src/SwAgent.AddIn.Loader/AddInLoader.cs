using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Loader;

/// <summary>
/// The class SOLIDWORKS activates (design 1000). It logs first, refuses an unsupported SOLIDWORKS, installs the interop
/// resolver, then loads SwAgent.AddIn beside it and forwards to it. It never lets an exception reach SOLIDWORKS and never
/// answers false, which would make SOLIDWORKS show a modal "failed to load" box.
/// </summary>
[ComVisible(true)]
[Guid(AddInIdentity.Clsid)]
[ProgId(AddInIdentity.ProgId)]
[ClassInterface(ClassInterfaceType.None)]
public sealed class AddInLoader : ISwAddin
{
    IAddInEntry? _entry;

    public static string Version =>
        typeof(AddInLoader).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(AddInLoader).Assembly.GetName().Version!.ToString();

    public bool ConnectToSW(object ThisSW, int Cookie)
    {
        FileLog? log = null;
        try
        {
            var first = new FileLog(FileLog.DefaultDirectory, "addin");
            log = first;
            using var host = Process.GetCurrentProcess();
            var module = host.MainModule!;
            var version = module.FileVersionInfo;
            log.Info($"loader: ConnectToSW (process {host.Id}, sldworks {version.FileVersion}, loader {Version})");
            if (!SupportedSolidWorks.IsSupported(version.FileMajorPart))
                return Refuse(host.Id, version.FileMajorPart, version.FileVersion ?? "unknown", line => first.Error(line));

            bool diagnostics = DiagnosticsSetting.Enabled(Registry.CurrentUser);
            var resolver = new InteropResolver(version.FileMajorPart, diagnostics, Path.GetDirectoryName(module.FileName)!,
                AppDomain.CurrentDomain.GetAssemblies, Assembly.LoadFrom, ResolverLog(FileLog.DefaultDirectory));
            resolver.Install(AppDomain.CurrentDomain);

            string here = Path.GetDirectoryName(typeof(AddInLoader).Assembly.Location)!;
            var type = Assembly.LoadFrom(Path.Combine(here, AddInEntry.AssemblyFileName)).GetType(AddInEntry.ClassName, throwOnError: true)!;
            _entry = (IAddInEntry)Activator.CreateInstance(type)!;
            // The add-in opens its own log on the same file; close this one first so their lines do not interleave.
            log.Dispose();
            log = null;
            if (!_entry.Connect(ThisSW, Cookie)) Write(l => l.Error("loader: the add-in did not start; its log above says why"));
            return true;
        }
        catch (Exception e)
        {
            Write(l => l.Error("loader: the add-in could not be started", e), log);
            return true;
        }
        finally
        {
            log?.Dispose();
        }
    }

    public bool DisconnectFromSW()
    {
        try
        {
            _entry?.Disconnect();
        }
        catch (Exception e)
        {
            Write(l => l.Error("loader: the add-in's DisconnectFromSW failed", e));
        }
        _entry = null;
        return true;
    }

    /// <summary>Logs why this SOLIDWORKS is refused; the supervisor reads the line (AddinLogEvidence). Answers true.</summary>
    internal static bool Refuse(int processId, int major, string found, Action<string> log)
    {
        log($"loader: refused (process {processId}): {SupportedSolidWorks.Refusal(major, found)}");
        return true;
    }

    /// <summary>
    /// Where the resolver writes. The add-in's SOLIDWORKS references bind only as its code runs, after the loader has
    /// closed its own log (a closed FileLog drops what it is given), so each line goes through a short-lived log of its own.
    /// </summary>
    internal static Action<string> ResolverLog(string directory) => line =>
    {
        try
        {
            using var log = new FileLog(directory, "addin");
            log.Info(line);
        }
        catch (Exception)
        {
            // Nothing may reach SOLIDWORKS.
        }
    };

    /// <summary>Writes through <paramref name="open"/> if given, else a log of its own; a log that fails is dropped.</summary>
    static void Write(Action<ILog> write, FileLog? open = null)
    {
        try
        {
            if (open != null)
            {
                write(open);
                return;
            }
            using var log = new FileLog(FileLog.DefaultDirectory, "addin");
            write(log);
        }
        catch (Exception)
        {
            // Nothing may reach SOLIDWORKS.
        }
    }
}
