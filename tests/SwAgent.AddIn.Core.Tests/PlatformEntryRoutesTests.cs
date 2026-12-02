using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using Microsoft.Win32;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PlatformEntryRoutesTests
{
    static readonly Assembly Stub = typeof(IEnoSwApi).Assembly;

    static string Registered(string? progId, string? independent)
    {
        string root = @"Software\solidworks-mcp-tests\" + Guid.NewGuid().ToString("N");
        string clsid = root + @"\CLSID\" + PlatformMembers.AddInClsid;
        using (Registry.CurrentUser.CreateSubKey(clsid)) { }
        if (progId != null) using (var k = Registry.CurrentUser.CreateSubKey(clsid + @"\ProgID")) k.SetValue(null, progId);
        if (independent != null) using (var k = Registry.CurrentUser.CreateSubKey(clsid + @"\VersionIndependentProgID")) k.SetValue(null, independent);
        return root;
    }

    [Theory]
    [InlineData("EnoviaSW2.EnoviaSWAddIn.1", "EnoviaSW2.EnoviaSWAddIn")]
    [InlineData("EnoviaSW2.EnoviaSWAddIn.1", null)]
    public void The_add_ins_ProgIDs_are_read_with_and_without_their_version(string progId, string? independent)
    {
        string root = Registered(progId, independent);
        try
        {
            using var classes = Registry.CurrentUser.OpenSubKey(root)!;
            Assert.Equal(new[] { "EnoviaSW2.EnoviaSWAddIn.1", "EnoviaSW2.EnoviaSWAddIn" }, PlatformEntryRoutes.ProgIds(classes));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root);
        }
    }

    [Fact]
    public void Routes_are_the_CLSID_then_each_ProgID_then_construction_when_asked()
    {
        string root = Registered("EnoviaSW2.EnoviaSWAddIn.1", null);
        try
        {
            using var classes = Registry.CurrentUser.OpenSubKey(root)!;
            var asked = new List<string>();
            var routes = PlatformEntryRoutes.All(id => { asked.Add(id); return null; }, classes, () => new Assembly[0], null,
                _ => throw new InvalidOperationException("nothing is loaded"), construct: true);
            Assert.Equal(new[] { "addin_clsid", "addin_progid:EnoviaSW2.EnoviaSWAddIn.1", "addin_progid:EnoviaSW2.EnoviaSWAddIn", "task_pane_infra" },
                routes.Select(r => r.Name));
            foreach (var r in routes) Assert.Null(r.Get());
            Assert.Equal(new[] { PlatformMembers.AddInClsid, "EnoviaSW2.EnoviaSWAddIn.1", "EnoviaSW2.EnoviaSWAddIn" }, asked);
            Assert.DoesNotContain(PlatformEntryRoutes.All(_ => null, classes, () => new Assembly[0], null, _ => Stub, construct: false),
                r => r.Name == "task_pane_infra");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root);
        }
    }

    [Fact]
    public void Construct_makes_a_public_type_from_a_loaded_assembly_or_the_file_beside_the_add_in()
    {
        var made = PlatformEntryRoutes.Construct("EnoSwApiItf", "EnoSwApiItf.Fakes.FakePlatform", () => new[] { Stub }, null, _ => throw new InvalidOperationException());
        Assert.IsType<FakePlatform>(made);
        Assert.Null(PlatformEntryRoutes.Construct("EnoSwApiItf", "EnoSwApiItf.Nope", () => new[] { Stub }, null, _ => Stub));
        Assert.Null(PlatformEntryRoutes.Construct("TaskPaneInfra", "TaskPaneInfra.EnoSwInterfaceImpl", () => new[] { Stub }, null, _ => Stub));

        string dir = Path.Combine(Path.GetTempPath(), "swmcp-routes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "EnoSwApiItf.dll"), "");
            string? loaded = null;
            var fromFile = PlatformEntryRoutes.Construct("EnoSwApiItf", "EnoSwApiItf.Fakes.FakePlatform", () => new Assembly[0],
                Path.Combine(dir, "PDMSWV6.dll"), f => { loaded = f; return Stub; });
            Assert.Equal(Path.Combine(dir, "EnoSwApiItf.dll"), loaded);
            Assert.IsType<FakePlatform>(fromFile);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void First_passes_over_nothing_failures_and_objects_that_are_not_the_API()
    {
        var fake = new FakePlatform();
        var routes = new[]
        {
            new PlatformEntryRoute("nothing", () => null),
            new PlatformEntryRoute("throws", () => throw new System.Runtime.InteropServices.COMException("no")),
            new PlatformEntryRoute("other", () => new object()),
            new PlatformEntryRoute("entry", () => fake.Entry),
        };
        Assert.Same(fake.Entry, PlatformEntryRoutes.First(routes, NullLog.Instance, o => PlatformApi.IsEntry(o, Stub)));
        Assert.Null(PlatformEntryRoutes.First(routes.Take(3), NullLog.Instance, o => PlatformApi.IsEntry(o, Stub)));
    }

    [Fact]
    public void An_object_is_an_entry_when_it_is_IEnoSwInterface_or_an_allowed_interface()
    {
        var fake = new FakePlatform();
        Assert.True(PlatformApi.IsEntry(fake.Entry, Stub));
        Assert.True(PlatformApi.IsEntry(fake, Stub));
        Assert.False(PlatformApi.IsEntry(new object(), Stub));
        Assert.False(PlatformApi.IsEntry(fake.Entry, null));
    }
}
