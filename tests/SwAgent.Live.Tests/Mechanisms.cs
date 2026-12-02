using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>
/// Plan 12.B's mechanisms, built through the add-in exactly as an agent builds them: one assembly, mechanisms.SLDASM.
/// Every part is sketched on the front plane and extruded along +z. By y:
/// - y 0: gear20 (Ø20 x 10) round a fixed Ø6 shaft at x 0, and gear40 (Ø40 x 10) round one at x 30; each on the front plane.
/// - y 100: a pinion (Ø20 x 10) round a fixed shaft at x 0. A 100 x 10 x 10 rack at (-50, 80) sits on a fixed
///   200 x 10 x 10 guide (top y 80) and on the front plane, so it slides only along x; its top (y 90) touches the pinion.
/// - y 200: a 20 x 20 x 10 nut with a Ø6 hole at (-10, 190, 10), beside a fixed Ø6 x 40 bolt at x 0.
/// - y 300: a Ø30 cam with its centre 5 mm along +x from its Ø6 pivot hole, round a fixed shaft at x 0, on the front
///   plane. A 10 mm cube follower at (0, 315) sits on the front plane and on the assembly's right plane, so it slides only along y.
/// - y 400: a knuckle (a nut) at (-10, 390), beside a fixed shaft at x 0.
/// - y 500: a 60 x 20 x 10 plate, fixed at (-30, 490), with a 40 mm long, 10 mm wide slot along x centred at (0, 500);
///   a Ø10 x 30 pin at (10, 500).
/// </summary>
public sealed class Mechanisms
{
    readonly LiveRun _run;

    public Mechanisms(LiveRun run)
    {
        _run = run;
    }

    public string Assembly { get; private set; } = "";

    /// <summary>Component names by role: shaft1..5, bolt, gear20, gear40, pinion, guide, rack, nut, cam, follower, knuckle, slotplate, pin.</summary>
    public Dictionary<string, string> Components { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public string this[string role] => Components[role];

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    string New(string name, string extension)
    {
        // Prefixed: a suite that runs these after its own cases shares their scratch directory (12.B's live run found
        // the extras suite's cube.SLDPRT already there).
        string path = _run.Guard.NewScratchPath("mech-" + name, extension);
        _run.Guard.Created(path);
        return path;
    }

    async Task<string> SaveAndClose(string path)
    {
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = path });
        await Call<DocumentCloseRequest, DocumentCloseResult>(new DocumentCloseRequest { Document = path });
        return path;
    }

    async Task Cut(SketchCreateRequest sketch)
    {
        var s = await Call<SketchCreateRequest, SketchCreateResult>(sketch);
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = sketch.Document, Sketch = s.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
    }

    static SketchCreateRequest Hole(string path, Point2 at) =>
        new SketchCreateRequest { Document = path, On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "h", Center = at, RadiusMm = 3 } } };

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

    async Task<string> Block(string name, double x, double y, double z, Func<string, SketchCreateRequest>? cut = null)
    {
        var block = await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New(name, ".SLDPRT"), XMm = x, YMm = y, ZMm = z });
        if (cut != null) await Cut(cut(block.Path!));
        return await SaveAndClose(block.Path!);
    }

    async Task<string> CamPart()
    {
        string path = New("cam", ".SLDPRT");
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Part, Path = path });
        var disc = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = path, On = "front", Circles = new List<SketchCircle> { new SketchCircle { Id = "d", Center = new Point2(5, 0), RadiusMm = 15 } },
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = path, Sketch = disc.Sketch.Name, DepthMm = 10 });
        await Cut(Hole(path, new Point2(0, 0)));
        return await SaveAndClose(path);
    }

    /// <summary>A cylindrical face of a role's component: the nearest to <paramref name="near"/> within <paramref name="within"/> mm (model.find's default is 1 mm).</summary>
    public async Task<string> CylinderOf(string role, Point3? near = null, double? within = null) =>
        Assert.Single((await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Assembly, Component = Components[role], Kind = TopologyKind.Face, Geometry = GeometryType.Cylinder, Near = near, MaxDistanceMm = within, Limit = 1,
        })).Entities).Reference!;

    public async Task<string> FaceOf(string role, Vector3 direction, Point3? near = null) =>
        Assert.Single((await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Assembly, Component = Components[role], Kind = TopologyKind.Face, Geometry = GeometryType.Plane, Direction = direction, Near = near, Limit = 1,
        })).Entities).Reference!;

    public async Task<string> EdgeOf(string role, Point3 near) =>
        Assert.Single((await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Assembly, Component = Components[role], Kind = TopologyKind.Edge, Geometry = GeometryType.Line, Near = near, Limit = 1,
        })).Entities).Reference!;

    public async Task<Transform> TransformOf(string role) =>
        (await Call<AssemblyComponentsRequest, AssemblyComponentsResult>(new AssemblyComponentsRequest { Document = Assembly }))
            .Components.Single(c => c.Name == Components[role]).Transform;

    async Task Mate(MateType type, string a, string b) =>
        await Call<MateAddRequest, MateAddResult>(new MateAddRequest { Document = Assembly, Type = type, Entities = { new MateEntity { Entity = a }, new MateEntity { Entity = b } } });

    public async Task BuildAsync()
    {
        string shaft = await Cylinder("shaft", 3, 40), gear20 = await Cylinder("gear20", 10, 10), gear40 = await Cylinder("gear40", 20, 10), pin = await Cylinder("pin10", 5, 30);
        string rack = await Block("rack", 100, 10, 10), guide = await Block("guide", 200, 10, 10), cube = await Block("cube", 10, 10, 10);
        string nut = await Block("nut", 20, 20, 10, p => Hole(p, new Point2(10, 10)));
        string slotted = await Block("slotplate", 60, 20, 10, p => new SketchCreateRequest
        {
            Document = p, On = "front", Slots = new List<SketchSlot> { new SketchSlot { Id = "s", Start = new Point2(10, 10), End = new Point2(50, 10), WidthMm = 10 } },
        });
        string cam = await CamPart();
        Assembly = (await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Assembly, Path = New("mechanisms", ".SLDASM") })).Document.Path!;
        async Task Put(string role, string path, double x, double y, double z, bool fix = false) =>
            Components[role] = (await Call<AssemblyInsertRequest, AssemblyInsertResult>(new AssemblyInsertRequest { Document = Assembly, Path = path, At = new Point3(x, y, z), Fixed = fix })).Component.Name;
        await Put("shaft1", shaft, 0, 0, 0, true);
        await Put("shaft2", shaft, 30, 0, 0, true);
        await Put("shaft3", shaft, 0, 100, 0, true);
        await Put("bolt", shaft, 0, 200, 0, true);
        await Put("shaft4", shaft, 0, 300, 0, true);
        await Put("shaft5", shaft, 0, 400, 0, true);
        await Put("gear20", gear20, 0, 0, 0);
        await Put("gear40", gear40, 30, 0, 0);
        await Put("pinion", gear20, 0, 100, 0);
        await Put("guide", guide, -100, 70, 0, true);
        await Put("rack", rack, -50, 80, 0);
        await Put("nut", nut, -10, 190, 10);
        await Put("cam", cam, 0, 300, 0);
        await Put("follower", cube, 0, 315, 0);
        await Put("knuckle", nut, -10, 390, 0);
        await Put("slotplate", slotted, -30, 490, 0, true);
        await Put("pin", pin, 10, 500, 0);
        // The turning parts: round their shaft (the cam by its pivot hole), on the front plane. Each point is on its part's
        // axis, up to 20 mm from the cylinder wanted, so the search reaches 25 mm and takes the nearest (the cam's 3 mm
        // pivot hole before its 15 mm side, whose axis is 5 mm away).
        foreach (var (part, axle, at) in new[] { ("gear20", "shaft1", new Point3(0, 0, 5)), ("gear40", "shaft2", new Point3(30, 0, 5)), ("pinion", "shaft3", new Point3(0, 100, 5)), ("cam", "shaft4", new Point3(0, 300, 5)) })
        {
            await Mate(MateType.Concentric, await CylinderOf(part, at, 25), await CylinderOf(axle));
            await Mate(MateType.Coincident, await FaceOf(part, new Vector3(0, 0, -1)), "front");
        }
        // The rack slides along x: on the guide's top and on the front plane.
        await Mate(MateType.Coincident, await FaceOf("rack", new Vector3(0, -1, 0)), await FaceOf("guide", new Vector3(0, 1, 0)));
        await Mate(MateType.Coincident, await FaceOf("rack", new Vector3(0, 0, -1)), "front");
        // The follower slides along y: on the front plane and on the assembly's right plane.
        await Mate(MateType.Coincident, await FaceOf("follower", new Vector3(0, 0, -1)), "front");
        await Mate(MateType.Coincident, await FaceOf("follower", new Vector3(-1, 0, 0)), "right");
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Assembly });
    }
}
