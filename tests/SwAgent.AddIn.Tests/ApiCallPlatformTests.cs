using System.Collections.Generic;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class ApiCallPlatformTests
{
    sealed class PlatformBinder : LateBinder
    {
        public override bool OnPlatform(object target) => true;
    }

    public sealed class Saver
    {
        public bool Called { get; private set; }

        public bool Save3(int options, ref int errors, ref int warnings)
        {
            Called = true;
            return true;
        }

        public string GetPLMID() => "0123456789ABCDEF0123456789ABCDEF";
    }

    [Theory]
    [InlineData("SaveTo3DExperience")]
    [InlineData("Make3DExperienceCompatible")]
    [InlineData("Set3DExperienceType")]
    public void Platform_writes_are_refused_on_any_object(string member)
    {
        var e = Assert.Throws<SwAgentException>(() => ApiCallGuard.Check(member, ApiObjectKind.Other, member, "Extension." + member));
        Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        Assert.Equal("writes_platform", e.Error.Details!["reason"]);
    }

    [Fact]
    public void A_save_on_a_platform_document_is_refused_and_never_called()
    {
        var saver = new Saver();
        var e = Assert.Throws<SwAgentException>(() =>
            ApiCaller.Call(new PlatformBinder(), saver, "Save3", new object?[] { 1L, 0L, 0L }, new Dictionary<string, object>()));
        Assert.Equal("writes_platform", e.Error.Details!["reason"]);
        Assert.False(saver.Called);
    }

    [Fact]
    public void Reading_a_platform_document_is_allowed()
    {
        var result = ApiCaller.Call(new PlatformBinder(), new Saver(), "GetPLMID", new object?[0], new Dictionary<string, object>());
        Assert.NotNull(result);
    }

    [Fact]
    public void A_save_on_a_local_document_is_not_the_platform_guards_business()
    {
        ApiCallGuard.CheckPlatform("Save3", () => false, "Save3", "Save3");
    }

    [Theory]
    [InlineData("0123456789ABCDEF0123456789ABCDEF", false, true)]
    [InlineData("", true, true)]
    [InlineData(null, true, true)]
    [InlineData("", false, false)]
    public void A_save_writes_the_platform_when_the_document_is_on_it_or_uses_a_dirty_platform_document(string? plmId, bool usesDirty, bool expected)
    {
        Assert.Equal(expected, SolidWorksBinder.SavesPlatform(plmId, () => usesDirty));
    }
}
