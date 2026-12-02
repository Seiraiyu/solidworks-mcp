using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Every member of the referenced interop whose name suggests it ends SOLIDWORKS, closes, reloads or replaces a document,
/// or runs code has a reviewed verdict in api-call-guard-sweep.txt (design 1000): "refused" (and ApiCallGuard refuses it)
/// or "allowed: why". A retarget that brings a new such member fails here until it is reviewed.
/// </summary>
public class ApiCallGuardSweepTests
{
    static readonly Regex Suspect = new Regex(
        "Close|Quit|Exit|Reload|Replace|Macro|Journal|Callback|CallBack|AddIn|Addin|Batch|ReleaseLock|ReadOnly|^Run|Shutdown|Kill|3DExperience|PLM",
        RegexOptions.CultureInvariant);

    static string[] SuspectMembers() =>
        typeof(ISldWorks).Assembly.GetTypes()
            .Where(t => t.IsInterface && t.IsPublic)
            .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance))
            .Where(m => m is MethodInfo method ? !method.IsSpecialName : m is PropertyInfo)
            .Select(m => m.Name)
            .Where(n => Suspect.IsMatch(n))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

    static (string Name, string Verdict)[] Reviewed() =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "api-call-guard-sweep.txt"))
            .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal))
            .Select(l => l.Split(new[] { '\t' }, 2))
            .Select(p => (p[0], p[1]))
            .ToArray();

    [Fact]
    public void Every_suspect_member_of_the_interop_has_a_verdict()
    {
        var reviewed = Reviewed().Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var missing = SuspectMembers().Where(n => !reviewed.Contains(n)).ToArray();
        Assert.True(missing.Length == 0,
            $"review these members of {typeof(ISldWorks).Assembly.GetName().Version} and add each to api-call-guard-sweep.txt " +
            $"as 'name<TAB>refused' or 'name<TAB>allowed: why':{System.Environment.NewLine}{string.Join(System.Environment.NewLine, missing)}");
    }

    [Fact]
    public void Every_member_marked_refused_is_refused()
    {
        foreach (var (name, verdict) in Reviewed().Where(r => r.Verdict == "refused"))
        {
            var e = Assert.Throws<SwAgentException>(() => ApiCallGuard.Check(name, ApiObjectKind.Document, name, name));
            Assert.Equal(ErrorCode.InvalidArgument, e.Code);
        }
    }

    [Fact]
    public void Every_verdict_is_refused_or_says_why_it_is_allowed()
    {
        Assert.All(Reviewed(), r => Assert.True(r.Verdict == "refused" || r.Verdict.StartsWith("allowed: ", StringComparison.Ordinal) && r.Verdict.Length > 12,
            $"{r.Name}: '{r.Verdict}' is neither 'refused' nor 'allowed: <why>'"));
    }
}
