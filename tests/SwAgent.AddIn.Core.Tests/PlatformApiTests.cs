using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class PlatformApiTests
{
    static readonly Assembly Stub = typeof(IEnoSwApi).Assembly;

    static PlatformApi Bound(object entry) => PlatformApi.Bind(() => entry, () => Stub, new MemoryLog());

    static SwAgentException Unavailable(Action action)
    {
        var e = Assert.Throws<SwAgentException>(action);
        Assert.Equal(ErrorCode.PlatformUnavailable, e.Code);
        return e;
    }

    /// <summary>An add-in object that is IEnoSwApi itself, with no GetManager.</summary>
    sealed class DirectApi : IEnoSwApi
    {
        public bool GetTenant(out string tenantName) { tenantName = "direct"; return true; }
        public string GetPlatformUrl() => "https://direct.example";
        public string GetWorkFolder() => @"C:\direct";
        public string GetPhidForFile(string path) => "";
        public FileStatus GetFileStatus(string path) => FileStatus.UnknownByServer;
        public string IsFileInWorkFolder(string phid) => "";
    }

    [Fact]
    public void Binding_needs_the_add_in()
    {
        var e = Unavailable(() => PlatformApi.Bind(() => null, () => Stub, new MemoryLog()));
        Assert.Equal("addin_not_loaded", e.Error.Details!["reason"]);
    }

    [Fact]
    public void Binding_needs_the_API_assembly()
    {
        var e = Unavailable(() => PlatformApi.Bind(() => new FakePlatform().Entry, () => null, new MemoryLog()));
        Assert.Equal("api_missing", e.Error.Details!["reason"]);
    }

    [Fact]
    public void Calls_go_to_the_manager_the_entry_hands_out()
    {
        var fake = new FakePlatform();
        var api = Bound(fake.Entry);
        Assert.Equal(fake.Url, api.Call("IEnoSwApi", "GetPlatformUrl", new object?[0]));
        Assert.Equal("IEnoSwApi", fake.Asked.First());
        Assert.Equal("EnoSwApiItf " + Stub.GetName().Version, api.ApiVersion);
    }

    [Fact]
    public void An_entry_that_is_the_interface_itself_is_called_directly()
    {
        Assert.Equal("https://direct.example", Bound(new DirectApi()).Call("IEnoSwApi", "GetPlatformUrl", new object?[0]));
    }

    [Fact]
    public void Out_parameters_come_back_in_the_arguments()
    {
        var args = new object?[] { null };
        Assert.Equal(true, Bound(new FakePlatform { Tenant = "acme" }.Entry).Call("IEnoSwApi", "GetTenant", args));
        Assert.Equal("acme", args[0]);
    }

    [Fact]
    public void GetManager_is_asked_for_the_versioned_name_and_then_the_plain_one()
    {
        var fake = new FakePlatform();
        fake.Missing.Add("IEnoSwOpen3");
        Bound(fake.Entry).Call("IEnoSwOpen3", "GetWorkFolder", new object?[0]);
        Assert.Equal(new[] { "IEnoSwOpen3", "IEnoSwOpen" }, fake.Asked.ToArray());
    }

    [Fact]
    public void A_missing_capability_is_platform_unavailable_naming_it()
    {
        var fake = new FakePlatform();
        fake.Missing.Add("IEnoSwOpen3");
        fake.Missing.Add("IEnoSwOpen");
        var e = Unavailable(() => Bound(fake.Entry).Call("IEnoSwOpen3", "Export", new object?[] { "P", @"C:\x" }));
        Assert.Equal("capability_missing", e.Error.Details!["reason"]);
        Assert.Equal(new object?[] { "IEnoSwOpen3" }, ((List<object?>)e.Error.Details["missing"]!).ToArray());
    }

    [Fact]
    public void MissingFor_reports_without_throwing()
    {
        var fake = new FakePlatform();
        fake.Missing.Add("IEnoSwRevisions");
        var api = Bound(fake.Entry);
        Assert.Null(api.MissingFor("IEnoSwApi3"));
        Assert.Contains("IEnoSwRevisions", api.MissingFor("IEnoSwRevisions"));
    }

    [Fact]
    public void A_member_off_the_allow_list_is_never_called()
    {
        var fake = new FakePlatform();
        Assert.Throws<InvalidOperationException>(() => Bound(fake.Entry).Call("IEnoSwAuthoring", "Delete", new object?[] { new[] { "P" } }));
        Assert.DoesNotContain("Delete", fake.Calls);
    }

    [Fact]
    public void Nothing_that_writes_or_opens_UI_is_on_the_allow_list()
    {
        Assert.Empty(PlatformMembers.Allowed.Select(m => m.Name).Intersect(PlatformMembers.NeverCalled));
    }

    [Fact]
    public void The_allow_list_matches_the_stand_in()
    {
        foreach (var member in PlatformMembers.Allowed)
        {
            var type = Stub.GetType(PlatformMembers.Namespace + "." + member.Interface);
            Assert.True(type != null, member.Interface);
            var method = type!.GetMethod(member.Name);
            Assert.True(method != null, member.ToString());
            Assert.Equal(member.Signature, PlatformMembers.SignatureOf(method!));
        }
    }

    [Fact]
    public void A_changed_signature_is_platform_unavailable()
    {
        var type = Stub.GetType("EnoSwApiItf.IEnoSwOpen3")!;
        var e = Unavailable(() => PlatformApi.MethodOf(type, new PlatformMember("IEnoSwOpen3", "Export", "Export(String):String")));
        Assert.Equal("api_changed", e.Error.Details!["reason"]);
    }

    [Fact]
    public void An_exception_inside_the_add_in_is_an_api_error_with_its_HRESULT()
    {
        var fake = new FakePlatform { ThrowNext = new COMException("boom", unchecked((int)0x80004005)) };
        var e = Assert.Throws<SwAgentException>(() => Bound(fake.Entry).Call("IEnoSwApi", "GetWorkFolder", new object?[0]));
        Assert.Equal(ErrorCode.ApiError, e.Code);
        Assert.Equal((long)unchecked((int)0x80004005), e.Error.Details!["hresult"]);
        Assert.Contains("boom", e.Message);
    }
}
