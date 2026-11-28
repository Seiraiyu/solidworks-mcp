using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SwAgent.Client;

/// <summary>A process's elevation and mandatory integrity level (its SID's last sub-authority: 0x2000 medium, 0x3000 high).</summary>
public sealed class ProcessToken
{
    public const int Low = 0x1000;
    public const int Medium = 0x2000;
    public const int High = 0x3000;
    public const int System = 0x4000;

    public ProcessToken(bool elevated, int integrity)
    {
        Elevated = elevated;
        Integrity = integrity;
    }

    public bool Elevated { get; }
    public int Integrity { get; }

    public string IntegrityName =>
        Integrity >= System ? "system" : Integrity >= High ? "high" : Integrity >= Medium ? "medium" : Integrity >= Low ? "low" : "untrusted";

    /// <summary>True when Windows would keep the two apart: another elevation or another integrity level.</summary>
    public bool DiffersFrom(ProcessToken other) => Elevated != other.Elevated || IntegrityName != other.IntegrityName;

    public override string ToString() => (Elevated ? "elevated" : "not elevated") + ", " + IntegrityName + " integrity";
}

/// <summary>What swmcp reads about a SOLIDWORKS process without COM: its executable's version and its token.</summary>
public interface IProcessInspector
{
    /// <summary>sldworks.exe's file version for that process; null when it is not SOLIDWORKS or cannot be read.</summary>
    Version? ImageVersion(int processId);

    /// <summary>That process's token; null when it cannot be read (it usually runs higher than swmcp then).</summary>
    ProcessToken? Token(int processId);

    /// <summary>swmcp's own token; null if unreadable.</summary>
    ProcessToken? Self();
}

/// <summary>
/// The real inspector: PROCESS_QUERY_LIMITED_INFORMATION, which Windows grants across integrity levels, then
/// QueryFullProcessImageNameW and OpenProcessToken(TOKEN_QUERY). No COM, nothing SOLIDWORKS sees.
/// </summary>
public sealed class SystemProcessInspector : IProcessInspector
{
    public static readonly SystemProcessInspector Instance = new SystemProcessInspector();

    const uint ProcessQueryLimitedInformation = 0x1000;
    const uint TokenQuery = 0x0008;
    const int TokenElevationClass = 20;
    const int TokenIntegrityLevelClass = 25;

    public Version? ImageVersion(int processId)
    {
        string? path = ImagePath(processId);
        if (path == null || !string.Equals(Path.GetFileName(path), "SLDWORKS.exe", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
        }
        catch (Exception e) when (e is FileNotFoundException || e is IOException || e is UnauthorizedAccessException)
        {
            return null;
        }
    }

    public ProcessToken? Token(int processId)
    {
        IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            return Read(process);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <remarks>GetCurrentProcess returns a pseudo-handle, which needs no CloseHandle.</remarks>
    public ProcessToken? Self() => Read(GetCurrentProcess());

    static string? ImagePath(int processId)
    {
        IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            int size = buffer.Capacity;
            return QueryFullProcessImageName(process, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    static ProcessToken? Read(IntPtr process)
    {
        if (!OpenProcessToken(process, TokenQuery, out IntPtr token)) return null;
        try
        {
            if (!GetTokenInformation(token, TokenElevationClass, out int elevated, sizeof(int), out _)) return null;
            GetTokenInformation(token, TokenIntegrityLevelClass, IntPtr.Zero, 0, out int needed);
            if (needed <= 0) return null;
            IntPtr label = Marshal.AllocHGlobal(needed);
            try
            {
                if (!GetTokenInformation(token, TokenIntegrityLevelClass, label, needed, out _)) return null;
                IntPtr sid = Marshal.ReadIntPtr(label);
                int count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                int rid = Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1)));
                return new ProcessToken(elevated != 0, rid);
            }
            finally
            {
                Marshal.FreeHGlobal(label);
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length, out int returned);

    [DllImport("advapi32.dll")]
    static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

    [DllImport("advapi32.dll")]
    static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);
}
