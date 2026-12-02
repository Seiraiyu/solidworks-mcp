using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>
/// Plan 12.C's models, built through the add-in as an agent builds them, in one assembly, mir-mirrors.SLDASM. Every part
/// is sketched on the front plane and extruded along +z:
/// - bracket: a 40 x 20 x 10 block (symmetric about its own mid-planes) at (30, 0, 0); 8000 mm³, centre (50, 10, 5).
/// - lbracket: the same block with a 10 x 10 corner cut away at its +x +y end (an L, not symmetric) at (30, 100, 0); 7000 mm³.
/// - plate: a 60 x 60 x 10 block with a Ø10 hole through it at its centre, fixed at (-30, 270, 0), so the hole's axis is
///   x 0, y 300.
/// - pin: a Ø10 x 30 cylinder at (0, 300, 0), concentric with the hole and its bottom on the front plane.
/// - longpin (Ø10 x 50) and stub (a 10 x 10 x 30 block, no cylinder) are saved but not inserted: the replacements.
/// The mirror plane is the assembly's right plane (x = 0).
/// </summary>
public sealed class MirrorModels
{
    readonly LiveRun _run;

    public MirrorModels(LiveRun run)
    {
        _run = run;
    }

    public string Assembly { get; private set; } = "";

    public string LongPin { get; private set; } = "";

    public string Stub { get; private set; } = "";

    /// <summary>Component names by role: bracket, lbracket, plate, pin.</summary>
    public Dictionary<string, string> Components { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public string this[string role] => Components[role];

    /// <summary>The scratch directory, where opposite-hand files go by default.</summary>
    public string Folder => Path.GetDirectoryName(Assembly)!;

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    string New(string name, string extension)
    {
        // Prefixed, as 12.B's mechanisms are: a suite that runs these after its own cases shares the scratch directory.
        string path = _run.Guard.NewScratchPath("mir-" + name, extension);
        _run.Guard.Created(path);
        return path;
    }

    async Task<string> SaveAndClose(string path)
    {
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = path });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = path });
        return path;
    }

    async Task<string> Block(string name, double x, double y, double z, Func<string, SketchCreateRequest>? cut = null)
    {
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New(name, ".SLDPRT"), XMm = x, YMm = y, ZMm = z });
        if (cut != null)
        {
            var s = await Call<SketchCreateRequest, SketchCreateResult>(cut(block.Path!));
            await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = block.Path, Sketch = s.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
        }
        return await SaveAndClose(block.Path!);
    }

    async Task<string> Cylinder(string name, double radius, double length)
    {
        string path = New(name, ".SLDPRT");
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Part, Path = path });
        var sketch = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = path, On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "c", Center = new Point2(0, 0), RadiusMm = radius } },
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = path, Sketch = sketch.Sketch.Name, DepthMm = length });
        return await SaveAndClose(path);
    }

    public async Task<string> CylinderOf(string role) =>
        Assert.Single((await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Assembly, Component = Components[role], Kind = TopologyKind.Face, Geometry = GeometryType.Cylinder, Limit = 1,
        })).Entities).Reference!;

    public async Task<string> FaceOf(string role, Vector3 direction) =>
        Assert.Single((await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Assembly, Component = Components[role], Kind = TopologyKind.Face, Geometry = GeometryType.Plane, Direction = direction, Limit = 1,
        })).Entities).Reference!;

    public async Task BuildAsync()
    {
        string bracket = await Block("bracket", 40, 20, 10);
        string lbracket = await Block("lbracket", 40, 20, 10, p => new SketchCreateRequest
        {
            Document = p, On = "front", Rectangles = new List<SketchRectangle> { new SketchRectangle { Id = "n", Corner1 = new Point2(30, 10), Corner2 = new Point2(45, 25) } },
        });
        string plate = await Block("plate", 60, 60, 10, p => new SketchCreateRequest
        {
            Document = p, On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "h", Center = new Point2(30, 30), RadiusMm = 5 } },
        });
        string pin = await Cylinder("pin", 5, 30);
        LongPin = await Cylinder("longpin", 5, 50);
        Stub = await Block("stub", 10, 10, 30);
        Assembly = (await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New("mirrors", ".SLDASM") })).Document.Path!;
        async Task Put(string role, string path, double x, double y, double z, bool fix = false) =>
            Components[role] = (await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = Assembly, Path = path, At = new Point3(x, y, z), Fixed = fix })).Component.Name;
        await Put("bracket", bracket, 30, 0, 0);
        await Put("lbracket", lbracket, 30, 100, 0);
        await Put("plate", plate, -30, 270, 0, true);
        await Put("pin", pin, 0, 300, 0);
        await Call<MateAddRequest, MateAddResult>(new MateAddRequest { Document = Assembly, Type = MateType.Concentric, Entities = { new MateEntity { Entity = await CylinderOf("pin") }, new MateEntity { Entity = await CylinderOf("plate") } } });
        await Call<MateAddRequest, MateAddResult>(new MateAddRequest { Document = Assembly, Type = MateType.Coincident, Entities = { new MateEntity { Entity = await FaceOf("pin", new Vector3(0, 0, -1)) }, new MateEntity { Entity = "front" } } });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Assembly });
    }
}
