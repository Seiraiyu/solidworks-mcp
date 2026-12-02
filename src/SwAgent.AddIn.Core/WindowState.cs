using System;
using System.Runtime.InteropServices;

namespace SwAgent.AddIn.Core;

/// <summary>A window's state as Win32 reads it, without changing it.</summary>
public static class WindowState
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsIconic(IntPtr window);

    /// <summary>True when <paramref name="window"/> is minimised (IsIconic); false for no window (zero).</summary>
    public static bool Minimised(IntPtr window) => window != IntPtr.Zero && IsIconic(window);
}
