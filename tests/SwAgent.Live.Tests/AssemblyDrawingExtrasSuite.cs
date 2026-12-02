using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Client;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>The assembly and drawing extras suite's run: its own id (…-assembly-drawing-extras-suite), directory, scratch directory and report.</summary>
public sealed class AssemblyDrawingExtrasSuiteRun : LiveRun
{
    public AssemblyDrawingExtrasSuiteRun()
        : base("assembly-drawing-extras-suite")
    {
    }
}

/// <summary>
/// The assembly and drawing extras live suite (design 1142; plan 12.A covers the user's selection kept across changes and
/// the advanced mates): every case drives seiraiyu2's SOLIDWORKS through SwAgent.Client exactly as swmcp serve does, in
/// [Step] order. It builds its own blocks and one assembly of them, checks that a model change, an assembly change and a
/// rebuild put the user's selection back (issue #52), and makes a limit, a symmetric, a width and a profile-centre mate,
/// each measured. It never ends SOLIDWORKS, stops the run if a document it did not create is open, and closes everything
/// it made at the end. Skipped unless SWMCP_LIVE=1.
/// </summary>
[TestCaseOrderer(StepOrderer.TypeName, StepOrderer.AssemblyName)]
public sealed class AssemblyDrawingExtrasSuite : IClassFixture<AssemblyDrawingExtrasSuiteRun>
{
    readonly LiveRun _run;

    static readonly Dictionary<string, string> Made = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>When the suite started, for reading the add-in log's recipe lines (case 8).</summary>
    static readonly DateTime Started = DateTime.UtcNow;

    public AssemblyDrawingExtrasSuite(AssemblyDrawingExtrasSuiteRun run)
    {
        _run = run;
    }

    Supervisor Sw => _run.Supervisor;

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        Sw.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    string New(string name, string extension)
    {
        string path = _run.Guard.NewScratchPath(name, extension);
        _run.Guard.Created(path);
        return path;
    }

    /// <summary>A block part saved in the scratch directory and closed again, so inserting it loads it as SOLIDWORKS does (hidden).</summary>
    async Task<string> ClosedBlock(string name, double x, double y, double z)
    {
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New(name, ".SLDPRT"), XMm = x, YMm = y, ZMm = z });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = block.Path });
        return block.Path!;
    }

    async Task<string> NewAssembly(string name)
    {
        var made = await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New(name, ".SLDASM") });
        return made.Document.Path!;
    }

    string Extras => Made["assembly"];

    /// <summary>The face of a component that faces <paramref name="direction"/> nearest <paramref name="near"/> (assembly mm), by model.find.</summary>
    async Task<string> FaceOf(string component, Vector3 direction, Point3 near)
    {
        var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Extras, Component = component, Kind = TopologyKind.Face, Geometry = GeometryType.Plane, Direction = direction, Near = near, Limit = 1,
        });
        return Assert.Single(found.Entities).Reference!;
    }

    [SkippableFact, Step(1)]
    public Task SOLIDWORKS_is_ready_with_nothing_of_the_owners_open() => _run.CaseAsync(1, "SOLIDWORKS ready, only the suite's documents open, diagnostics on, protocol as built", async () =>
    {
        await _run.PrepareSolidWorksAsync();
        var clock = Stopwatch.StartNew();
        SessionStatusResult status;
        while (true)
        {
            try
            {
                status = await Sw.CallAsync<SessionStatusRequest, SessionStatusResult>(new SessionStatusRequest(), TimeSpan.FromSeconds(60));
                break;
            }
            catch (SwAgentException e) when ((e.Code == ErrorCode.SwStarting || e.Code == ErrorCode.Busy) && clock.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(2000);
            }
        }
        await _run.RequireOnlyOwnDocumentsAsync();
        _run.SwRevision = status.SwRevision;
        _run.AddinVersion = status.AddinVersion;
        Assert.Equal(Protocol.Version, status.ProtocolVersion);
        return $"SOLIDWORKS {status.SwRevision}, add-in {status.AddinVersion}, protocol {status.ProtocolVersion}";
    });

    [SkippableFact, Step(2)]
    public Task The_extras_assembly_is_built() => _run.CaseAsync(2, "extras.SLDASM: base 100 x 60 x 10 fixed; slider 20 x 20 x 20 at (40, 20, 10); cubes 10 mm at (-30, 80, 0) and (25, 80, 0); walls 10 x 60 x 30 fixed at x 0 and x 40, y 200; tab 10 x 20 x 20 at (12, 210, 0); pads 20 x 20 x 10 fixed at (0, 300, 0) and at (40, 300, 30)", async () =>
    {
        await _run.RequireOnlyOwnDocumentsAsync();
        string baseBlock = await ClosedBlock("base", 100, 60, 10);
        string slider = await ClosedBlock("slider", 20, 20, 20);
        string cube = await ClosedBlock("cube", 10, 10, 10);
        string wall = await ClosedBlock("wall", 10, 60, 30);
        string tab = await ClosedBlock("tab", 10, 20, 20);
        string pad = await ClosedBlock("pad", 20, 20, 10);
        Made["assembly"] = await NewAssembly("extras");
        async Task<string> Insert(string path, Point3 at, bool fix)
        {
            var r = await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = Extras, Path = path, At = at, Fixed = fix });
            return r.Component.Name;
        }
        Made["base"] = await Insert(baseBlock, new Point3(0, 0, 0), true);
        Made["slider"] = await Insert(slider, new Point3(40, 20, 10), false);
        Made["cube1"] = await Insert(cube, new Point3(-30, 80, 0), false);
        Made["cube2"] = await Insert(cube, new Point3(25, 80, 0), false);
        Made["wall1"] = await Insert(wall, new Point3(0, 200, 0), true);
        Made["wall2"] = await Insert(wall, new Point3(40, 200, 0), true);
        Made["tab"] = await Insert(tab, new Point3(12, 210, 0), false);
        Made["pad1"] = await Insert(pad, new Point3(0, 300, 0), true);
        Made["pad2"] = await Insert(pad, new Point3(40, 300, 30), false);
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Extras });
        return string.Join(", ", Made.Select(m => $"{m.Key} {Path.GetFileName(m.Value)}"));
    });
}
