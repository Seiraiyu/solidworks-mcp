using System;
using System.IO;
using System.Linq;
using EnoSwApiItf.Fakes;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformProbeTests : IDisposable
{
    const string Part = "0123456789ABCDEF0123456789ABCDEF";
    const string Assembly = "FEDCBA9876543210FEDCBA9876543210";

    readonly FakeSolidWorks _sw = new FakeSolidWorks();
    readonly FakePlatform _fake = new FakePlatform();
    readonly string _target = Path.Combine(LiveScratch.Root, "probe-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_target)) Directory.Delete(_target, recursive: true);
    }

    AddInServices Services(bool diagnostics = true) =>
        new AddInServices(_sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 0, NullLog.Instance, diagnosticsEnabled: diagnostics))
        {
            PlatformAddInPath = () => null,
        };

    DiagPlatformProbeResult Probe(AddInServices services, DiagPlatformProbeRequest request)
    {
        IOperation op = new DiagPlatformProbeOperation(services);
        var result = (DiagPlatformProbeResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    void Online()
    {
        _sw.Platform = PlatformState.Online;
        _sw.PlatformObject = _fake.Entry;
        var part = FakeDocument.Part("swmcp-part.SLDPRT", @"C:\work\swmcp-part.SLDPRT");
        part.Document.Platform = new DocumentPlatform { PlmId = Part, ModelType = PlatformModelType.ThreeDExperience };
        _sw.PlatformItems[Part] = part;
    }

    PlatformProbeStep Step(DiagPlatformProbeResult result, string name) => result.Steps.Single(s => s.Name == name);

    [Fact]
    public void It_measures_every_capability_the_reads_the_open_and_the_exports()
    {
        Online();
        var result = Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, AssemblyPlmId = Assembly, BookmarkId = "BK1", Target = _target });
        Assert.True(Step(result, "bind").Ok);
        Assert.All(PlatformMembers.Interfaces, i => Assert.Equal("available", Step(result, "capability " + i).Value));
        Assert.Equal("connected", Step(result, "connection").Value);
        Assert.Equal("(set)", Step(result, "tenant").Value);
        Assert.Equal("A.1", Step(result, "revision").Value);
        Assert.Equal(new[] { (Part, true), (Assembly, true) }, _sw.OpenedByPlmId.ToArray());
        Assert.Equal(Part, result.Opened!.Platform!.PlmId);
        Assert.Contains("1 file(s)", Step(result, "export_part").Value);
        Assert.True(File.Exists(Path.Combine(_target, "export-part", "swmcp-part.SLDPRT")));
        Assert.Contains("code 0, 3 progress step(s)", Step(result, "bookmark_download").Value);
        Assert.Contains("code 2 after 1 progress step(s)", Step(result, "bookmark_download_cancelled").Value);
    }

    [Fact]
    public void A_step_that_fails_is_recorded_and_the_probe_goes_on()
    {
        Online();
        _fake.Missing.Add("IEnoSwRevisions");
        var result = Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, Target = _target });
        Assert.False(Step(result, "revisions").Ok);
        Assert.StartsWith("platform_unavailable", Step(result, "revisions").Error);
        Assert.True(Step(result, "maturity").Ok);
        Assert.DoesNotContain(result.Steps, s => s.Name == "export_assembly" || s.Name == "bookmark_download");
    }

    [Fact]
    public void Without_the_add_in_it_still_records_the_state_and_tries_the_documented_open()
    {
        _sw.PlatformItems[Part] = FakeDocument.Part("swmcp-part.SLDPRT", @"C:\work\swmcp-part.SLDPRT");
        var result = Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, Target = _target });
        Assert.False(Step(result, "bind").Ok);
        Assert.True(Step(result, "open_by_plm_id").Ok);
        Assert.DoesNotContain(result.Steps, s => s.Name == "connection");
    }

    [Fact]
    public void It_needs_diagnostics_on_and_a_new_folder_under_the_live_scratch_directory()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() =>
            Probe(Services(diagnostics: false), new DiagPlatformProbeRequest { PartPlmId = Part, Target = _target })).Code);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() =>
            Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, Target = Path.Combine(Path.GetTempPath(), "elsewhere") })).Code);
        Directory.CreateDirectory(_target);
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() =>
            Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, Target = _target })).Code);
    }

    [Fact]
    public void It_measures_Pack_and_Go_on_the_part_and_the_assembly_and_closes_the_assembly()
    {
        Online();
        var assembly = new FakeDocument("swmcp-assembly.SLDASM", @"C:\work\swmcp-assembly.SLDASM", DocumentType.Assembly);
        assembly.Document.Platform = new DocumentPlatform { PlmId = Assembly, ModelType = PlatformModelType.Standard };
        assembly.Uses.Add(@"C:\work\swmcp-part.SLDPRT");
        _sw.PlatformItems[Assembly] = assembly;
        _sw.FilePlmIds["swmcp-part.SLDPRT"] = Part;

        var result = Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, AssemblyPlmId = Assembly, Target = _target });

        var part = Step(result, "pack_and_go_part");
        Assert.True(part.Ok, part.Error);
        Assert.Contains("statuses succeed", part.Value);
        Assert.Contains("source unchanged: dirty False->False, plm_id same", part.Value);
        Assert.Contains("1/1 copies carry a PLM id", part.Value);
        Assert.True(File.Exists(Path.Combine(_target, "pack-part", "swmcp-part.SLDPRT")));
        var asm = Step(result, "pack_and_go_assembly");
        Assert.True(asm.Ok, asm.Error);
        Assert.Contains("statuses succeed,succeed", asm.Value);
        Assert.True(File.Exists(Path.Combine(_target, "pack-assembly", "swmcp-assembly.SLDASM")));
        Assert.Contains("swmcp-assembly.SLDASM", _sw.ClosedTitles);
        Assert.DoesNotContain("swmcp-part.SLDPRT", _sw.ClosedTitles);
    }

    [Fact]
    public void It_reports_a_copys_references_both_as_stored_and_as_SOLIDWORKS_resolves_them()
    {
        Online();
        var assembly = new FakeDocument("swmcp-assembly.SLDASM", @"C:\work\swmcp-assembly.SLDASM", DocumentType.Assembly);
        assembly.Document.Platform = new DocumentPlatform { PlmId = Assembly, ModelType = PlatformModelType.Standard };
        assembly.Uses.Add(@"C:\work\swmcp-part.SLDPRT");
        _sw.PlatformItems[Assembly] = assembly;
        string copy = Path.Combine(_target, "pack-assembly", "swmcp-assembly.SLDASM");
        _sw.Stored[copy] = new System.Collections.Generic.List<string> { @"C:\work\swmcp-part.SLDPRT" };
        _sw.Resolved[copy] = new System.Collections.Generic.List<string> { Path.Combine(_target, "pack-assembly", "swmcp-part.SLDPRT") };

        var result = Probe(Services(), new DiagPlatformProbeRequest { PartPlmId = Part, AssemblyPlmId = Assembly, Target = _target });

        Assert.Contains("swmcp-assembly.SLDASM: 0/1 stored references inside, 1/1 resolved inside", Step(result, "pack_and_go_assembly").Value);
    }
}
