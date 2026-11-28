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
}
