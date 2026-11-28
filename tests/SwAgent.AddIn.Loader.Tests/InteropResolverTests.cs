using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SolidWorks.Interop.sldworks;
using Xunit;

namespace SwAgent.AddIn.Loader.Tests;

public class InteropResolverTests : IDisposable
{
    readonly string _base = Path.Combine(Path.GetTempPath(), "swagent-resolver-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _log = new List<string>();
    readonly List<string> _loadedFrom = new List<string>();
    static readonly Assembly Sldworks = typeof(ISldWorks).Assembly;

    public InteropResolverTests() => Directory.CreateDirectory(_base);

    public void Dispose() => Directory.Delete(_base, true);

    InteropResolver Resolver(int hostMajor, bool anyMajor = false, params Assembly[] loaded) =>
        new InteropResolver(hostMajor, anyMajor, _base, () => loaded, path => { _loadedFrom.Add(path); return Sldworks; }, _log.Add);

    static string Name(string name, string version) => $"{name}, Version={version}, Culture=neutral, PublicKeyToken=940cd2bc4d5cf8a6";

    [Fact]
    public void A_loaded_copy_of_the_same_major_answers_first()
    {
        var resolved = Resolver(35, false, Sldworks).Resolve(Name("SolidWorks.Interop.sldworks", "35.0.0.5115"));
        Assert.Same(Sldworks, resolved);
        Assert.Empty(_loadedFrom);
        Assert.Contains(_log, l => l.Contains("resolved to") && l.Contains("already loaded"));
    }

    [Fact]
    public void Otherwise_the_file_in_the_application_base_is_loaded()
    {
        string file = Path.Combine(_base, "SolidWorks.Interop.swconst.dll");
        File.WriteAllText(file, "stand-in");
        var resolved = Resolver(35).Resolve(Name("SolidWorks.Interop.swconst", "35.0.0.5115"));
        Assert.Same(Sldworks, resolved);
        Assert.Equal(new[] { file }, _loadedFrom);
        Assert.Contains(_log, l => l.Contains(file));
    }

    [Fact]
    public void Another_major_is_declined_unless_diagnostics_allow_it()
    {
        Assert.Null(Resolver(35, false, Sldworks).Resolve(Name("SolidWorks.Interop.sldworks", "34.4.0.78")));
        Assert.Contains(_log, l => l.Contains("declined") && l.Contains("34.4.0.78"));
        Assert.Same(Sldworks, Resolver(35, true, Sldworks).Resolve(Name("SolidWorks.Interop.sldworks", "34.4.0.78")));
    }

    [Theory]
    [InlineData("SolidWorks.Interop.swdocumentmgr, Version=35.0.0.5115, Culture=neutral, PublicKeyToken=940cd2bc4d5cf8a6")]
    [InlineData("Newtonsoft.Json, Version=13.0.0.0, Culture=neutral, PublicKeyToken=30ad4fe6b2a6aeed")]
    [InlineData("not an assembly name ,,,=")]
    public void Anything_else_is_left_to_fail(string requested)
    {
        Assert.Null(Resolver(35, true, Sldworks).Resolve(requested));
        Assert.Empty(_loadedFrom);
    }

    [Fact]
    public void A_missing_file_is_declined_and_said()
    {
        Assert.Null(Resolver(35).Resolve(Name("SolidWorks.Interop.swpublished", "35.0.0.5115")));
        Assert.Contains(_log, l => l.Contains("no ") && l.Contains("SolidWorks.Interop.swpublished.dll"));
    }

    [Fact]
    public void Each_redirect_is_logged_once()
    {
        var resolver = Resolver(35, false, Sldworks);
        resolver.Resolve(Name("SolidWorks.Interop.sldworks", "35.1.0.1"));
        resolver.Resolve(Name("SolidWorks.Interop.sldworks", "35.1.0.1"));
        Assert.Single(_log);
    }

    [Fact]
    public void The_loader_references_no_SOLIDWORKS_assembly()
    {
        var names = typeof(InteropResolver).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Assert.DoesNotContain(names, n => n.StartsWith("SolidWorks.", StringComparison.OrdinalIgnoreCase));
        var core = Assembly.Load("SwAgent.AddIn.Core").GetReferencedAssemblies().Select(a => a.Name);
        Assert.DoesNotContain(core, n => n.StartsWith("SolidWorks.", StringComparison.OrdinalIgnoreCase));
    }
}
