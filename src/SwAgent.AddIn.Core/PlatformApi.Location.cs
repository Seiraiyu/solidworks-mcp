using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace SwAgent.AddIn.Core;

public sealed partial class PlatformApi
{
    /// <summary>
    /// EnoSwApiItf: the copy already loaded (the PLM add-in loads it into SOLIDWORKS), else the file of that name beside
    /// the add-in's DLL, loaded with <paramref name="load"/>; null when there is neither.
    /// </summary>
    public static Assembly? FindAssembly(IEnumerable<Assembly> loaded, string? addinPath, Func<string, Assembly> load)
    {
        var already = loaded.FirstOrDefault(a => string.Equals(a.GetName().Name, PlatformMembers.AssemblyName, StringComparison.OrdinalIgnoreCase));
        if (already != null) return already;
        if (string.IsNullOrEmpty(addinPath)) return null;
        string file = Path.Combine(Path.GetDirectoryName(addinPath)!, PlatformMembers.AssemblyName + ".dll");
        return File.Exists(file) ? load(file) : null;
    }

    /// <summary>The PLM Services add-in's DLL from its COM registration under <paramref name="classesRoot"/>, or null.</summary>
    public static string? AddInPath(RegistryKey classesRoot)
    {
        using var key = classesRoot.OpenSubKey($@"CLSID\{PlatformMembers.AddInClsid}\InprocServer32");
        return key?.GetValue(null) as string;
    }
}
