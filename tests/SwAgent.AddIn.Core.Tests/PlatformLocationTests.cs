using System;
using System.IO;
using System.Reflection;
using EnoSwApiItf;
using Microsoft.Win32;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PlatformLocationTests
{
    [Fact]
    public void A_loaded_API_assembly_is_used_as_it_is()
    {
        var stub = typeof(IEnoSwApi).Assembly;
        Assert.Same(stub, PlatformApi.FindAssembly(new[] { typeof(object).Assembly, stub }, null,
            _ => throw new InvalidOperationException("nothing should be loaded")));
    }

    [Fact]
    public void Otherwise_it_is_loaded_from_beside_the_add_in()
    {
        string dir = Path.Combine(Path.GetTempPath(), "swmcp-plm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "EnoSwApiItf.dll"), "");
            string? asked = null;
            var found = PlatformApi.FindAssembly(new[] { typeof(object).Assembly }, Path.Combine(dir, "PDMSWV6.dll"),
                f => { asked = f; return typeof(object).Assembly; });
            Assert.Equal(Path.Combine(dir, "EnoSwApiItf.dll"), asked);
            Assert.Same(typeof(object).Assembly, found);
            Assert.Null(PlatformApi.FindAssembly(new[] { typeof(object).Assembly }, Path.Combine(dir, "sub", "PDMSWV6.dll"), f => typeof(object).Assembly));
            Assert.Null(PlatformApi.FindAssembly(new[] { typeof(object).Assembly }, null, f => typeof(object).Assembly));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void The_add_ins_file_is_read_from_its_COM_registration()
    {
        string root = @"Software\solidworks-mcp-tests\" + Guid.NewGuid().ToString("N");
        using (var key = Registry.CurrentUser.CreateSubKey(root + @"\CLSID\" + PlatformMembers.AddInClsid + @"\InprocServer32"))
            key.SetValue(null, @"C:\x\PDMSWV6.dll");
        try
        {
            using var classes = Registry.CurrentUser.OpenSubKey(root)!;
            Assert.Equal(@"C:\x\PDMSWV6.dll", PlatformApi.AddInPath(classes));
            using var empty = Registry.CurrentUser.CreateSubKey(root + @"\empty");
            Assert.Null(PlatformApi.AddInPath(empty));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root);
        }
    }

    /// <summary>
    /// On seiraiyu2 (SOLIDWORKS 2027 installed) this checks the allow-list against the real EnoSwApiItf.dll, by
    /// reflection only. A machine without SOLIDWORKS, such as CI, has nothing to compare, and the test ends there.
    /// </summary>
    [Fact]
    public void The_allow_list_matches_the_installed_add_in_where_there_is_one()
    {
        string? addin = PlatformApi.AddInPath(Registry.ClassesRoot);
        string? file = addin == null ? null : Path.Combine(Path.GetDirectoryName(addin)!, PlatformMembers.AssemblyName + ".dll");
        if (file == null || !File.Exists(file)) return;
        var real = Assembly.ReflectionOnlyLoadFrom(file);
        foreach (var member in PlatformMembers.Allowed)
        {
            var type = real.GetType(PlatformMembers.Namespace + "." + member.Interface);
            Assert.True(type != null, $"{file} has no {member.Interface}");
            var method = type!.GetMethod(member.Name);
            Assert.True(method != null && PlatformMembers.SignatureOf(method) == member.Signature,
                $"{member.Interface}.{member.Name} is {(method == null ? "missing" : PlatformMembers.SignatureOf(method))} in {file}, not {member.Signature}");
        }
        var progress = real.GetType(PlatformMembers.Namespace + "." + PlatformMembers.ProgressInterface)!.GetMethod("Step")!;
        Assert.Equal("Step(Int32,Int32):Boolean", PlatformMembers.SignatureOf(progress));
    }
}
