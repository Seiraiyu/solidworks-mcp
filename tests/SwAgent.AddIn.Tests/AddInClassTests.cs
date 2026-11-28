using System;
using System.Linq;
using System.Runtime.InteropServices;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class AddInClassTests
{
    [Fact]
    public void The_add_in_is_the_loaders_entry_and_not_a_COM_class()
    {
        var type = typeof(SwAgentAddIn);
        Assert.Equal(AddInEntry.ClassName, type.FullName);
        Assert.Equal(AddInEntry.AssemblyFileName, type.Assembly.ManifestModule.Name);
        Assert.True(typeof(IAddInEntry).IsAssignableFrom(type));
        Assert.Empty(type.GetCustomAttributes(typeof(GuidAttribute), false));
        Assert.Empty(type.GetCustomAttributes(typeof(ProgIdAttribute), false));
        Assert.NotNull(type.GetConstructor(Type.EmptyTypes));
    }

    [Fact]
    public void Every_contract_operation_has_exactly_one_implementation()
    {
        var registry = SwAgentAddIn.CreateRegistry(new AddInServices(new FakeSolidWorks(), "test"));
        Assert.Equal(OperationCatalog.All.Select(o => o.Name).OrderBy(n => n), registry.Names.OrderBy(n => n));
    }

    [Fact]
    public void Diagnostics_are_on_only_when_the_value_is_1()
    {
        using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\SwAgentTests\" + Guid.NewGuid().ToString("N"));
        Assert.False(DiagnosticsSetting.Enabled(root));
        using (var key = root.CreateSubKey(@"Software\solidworks-mcp")) key.SetValue("Diagnostics", 0);
        Assert.False(DiagnosticsSetting.Enabled(root));
        using (var key = root.CreateSubKey(@"Software\solidworks-mcp")) key.SetValue("Diagnostics", 1);
        Assert.True(DiagnosticsSetting.Enabled(root));
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root.Name.Substring(@"HKEY_CURRENT_USER\".Length));
    }

    [Fact]
    public void The_interop_the_add_in_references_is_a_supported_major()
    {
        var interop = typeof(SwAgentAddIn).Assembly.GetReferencedAssemblies().Single(a => a.Name == "SolidWorks.Interop.sldworks");
        Assert.True(SupportedSolidWorks.IsSupported(interop.Version.Major),
            $"the add-in is built against {interop.FullName}, whose major {interop.Version.Major} is not in SupportedSolidWorks.Majors");
    }
}