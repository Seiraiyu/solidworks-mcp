using System;
using System.Linq;
using System.Runtime.InteropServices;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Loader.Tests;

public class AddInLoaderTests
{
    [Fact]
    public void The_COM_identity_matches_the_contracts()
    {
        var type = typeof(AddInLoader);
        Assert.Equal("SwAgent.AddIn.Loader.AddInLoader", type.FullName);
        Assert.Equal("SwAgent.AddIn.Loader.dll", type.Assembly.ManifestModule.Name);
        Assert.Equal(new Guid(AddInIdentity.Clsid), type.GUID);
        Assert.Equal(AddInIdentity.ProgId, ((ProgIdAttribute)type.GetCustomAttributes(typeof(ProgIdAttribute), false).Single()).Value);
        Assert.True(((ComVisibleAttribute)type.GetCustomAttributes(typeof(ComVisibleAttribute), false).Single()).Value);
    }

    [Fact]
    public void Its_ISwAddin_is_SOLIDWORKS_interface()
    {
        Assert.Equal(typeof(SolidWorks.Interop.swpublished.ISwAddin).GUID, typeof(ISwAddin).GUID);
        Assert.True(typeof(ISwAddin).IsImport);
        Assert.Equal(ComInterfaceType.InterfaceIsIUnknown,
            ((InterfaceTypeAttribute)typeof(ISwAddin).GetCustomAttributes(typeof(InterfaceTypeAttribute), false).Single()).Value);
        Assert.Equal(new[] { "ConnectToSW", "DisconnectFromSW" }, typeof(ISwAddin).GetMethods().Select(m => m.Name).ToArray());
    }

    [Fact]
    public void A_refused_version_is_logged_and_still_answers_true()
    {
        var lines = new System.Collections.Generic.List<string>();
        Assert.True(AddInLoader.Refuse(4242, 34, "34.4.0.78", lines.Add));
        Assert.Equal("loader: refused (process 4242): " + SupportedSolidWorks.Refusal(34, "34.4.0.78"), Assert.Single(lines));
    }

    [Fact]
    public void Disconnect_without_a_connection_answers_true() => Assert.True(new AddInLoader().DisconnectFromSW());

    [Fact]
    public void The_resolvers_lines_reach_the_add_in_log_after_the_loaders_own_log_is_closed()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "swagent-loader-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = new SwAgent.AddIn.Core.FileLog(dir, "addin");
            first.Info("loader: ConnectToSW (process 1, sldworks 35.0.0.5115, loader test)");
            first.Dispose();
            AddInLoader.ResolverLog(dir)("loader: SolidWorks.Interop.sldworks, Version=34.4.0.78 resolved to 35.0.0.5115 (already loaded)");
            string text = System.IO.File.ReadAllText(System.IO.Directory.GetFiles(dir, "addin-*.log").Single());
            Assert.Contains("loader: ConnectToSW", text);
            Assert.Contains("resolved to 35.0.0.5115", text);
        }
        finally
        {
            if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
        }
    }
}