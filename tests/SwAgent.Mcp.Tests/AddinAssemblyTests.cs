using System;
using System.IO;
using SwAgent.Contracts;
using SwAgent.Mcp.Registration;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class AddinAssemblyTests
{
    [Fact]
    public void Reads_the_addin_identity_without_loading_it()
    {
        var assembly = AddinAssembly.Read(Payload.AddinPath);
        Assert.Equal(AddInIdentity.Clsid, assembly.Clsid);
        Assert.StartsWith("SwAgent.AddIn.Loader, Version=", assembly.FullName);
        Assert.EndsWith(", Culture=neutral, PublicKeyToken=null", assembly.FullName);
        Assert.Equal(4, assembly.Version.Split('.').Length);
    }

    [Fact]
    public void Refuses_a_missing_file()
    {
        var e = Assert.Throws<SwAgentException>(() => AddinAssembly.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dll")));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
    }

    [Fact]
    public void Refuses_an_assembly_that_is_not_the_addin()
    {
        var e = Assert.Throws<SwAgentException>(() => AddinAssembly.Read(typeof(Cli).Assembly.Location));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Contains(AddInIdentity.ClassName, e.Message);
    }

    [Fact]
    public void The_built_addin_folder_registers_the_loader()
    {
        var read = SwAgent.Mcp.Registration.AddinAssembly.Read(Payload.AddinPath);
        Assert.EndsWith(@"addin\SwAgent.AddIn.Loader.dll", read.Path);
        Assert.StartsWith("SwAgent.AddIn.Loader, ", read.FullName);
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(read.Path)!, "SwAgent.AddIn.dll")),
            "the add-in must sit beside the loader");
    }
}