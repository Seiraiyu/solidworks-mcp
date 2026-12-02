using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>
/// Plan 12.F's models, built through the add-in as an agent builds them; every file is prefixed tb- so that a suite running
/// them after its own cases shares the scratch directory safely:
/// - tb-plate: an 80 x 60 x 10 plate from the origin (diag.scratch_block) with four Ø6 holes cut through it at (20, 15),
///   (60, 15), (20, 45) and (60, 45): a 40 x 30 pattern.
/// - tb-tables.SLDDRW (the default template, Letter: 279.4 x 215.9 mm): the plate's front at (90, 120) at 1:1, drawing
///   (50, 90)..(130, 150), with room right of it for hole tables and the top right corner free for the revision table.
/// The plate's corner (0, 0, 10), its front face (z 10) and the holes' circles on it are found with model.find.
/// </summary>
public sealed class TableModels
{
    readonly LiveRun _run;

    public TableModels(LiveRun run)
    {
        _run = run;
    }

    public static readonly (double X, double Y)[] Centres = { (20, 15), (60, 15), (20, 45), (60, 45) };

    public string Plate { get; private set; } = "";

    public string Drawing { get; private set; } = "";

    /// <summary>The plate's front view.</summary>
    public string Front { get; private set; } = "";

    /// <summary>The corner vertex (0, 0, 10), the front face (z 10), and each hole's circle on it, by reference.</summary>
    public string Corner { get; private set; } = "";

    public string Face { get; private set; } = "";

    public List<string> HoleEdges { get; } = new List<string>();

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    string New(string name, string extension)
    {
        string path = _run.Guard.NewScratchPath("tb-" + name, extension);
        _run.Guard.Created(path);
        return path;
    }

    async Task<string> Find(TopologyKind kind, GeometryType? geometry, Point3 near)
    {
        var found = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest { Document = Plate, Kind = kind, Geometry = geometry, Near = near, MaxDistanceMm = 0.001 });
        return Assert.Single(found.Entities).Reference!;
    }

    public async Task BuildAsync()
    {
        Plate = (await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("plate", ".SLDPRT"), XMm = 80, YMm = 60, ZMm = 10 })).Path!;
        var sketch = await Call<SketchCreateRequest, SketchCreateResult>(new SketchCreateRequest
        {
            Document = Plate, On = "front",
            Circles = Centres.Select((c, i) => new SketchCircle { Id = "h" + i, Center = new Point2(c.X, c.Y), RadiusMm = 3 }).ToList(),
        });
        await Call<FeatureExtrudeRequest, FeatureResult>(new FeatureExtrudeRequest { Document = Plate, Sketch = sketch.Sketch.Name, Mode = FeatureMode.Cut, End = ExtrudeEnd.ThroughAll });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Plate });
        Corner = await Find(TopologyKind.Vertex, null, new Point3(0, 0, 10));
        Face = await Find(TopologyKind.Face, GeometryType.Plane, new Point3(40, 30, 10));
        HoleEdges.Clear();
        foreach (var (x, y) in Centres) HoleEdges.Add(await Find(TopologyKind.Edge, GeometryType.Circle, new Point3(x + 3, y, 10)));
        Drawing = New("tables", ".SLDDRW");
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Drawing, Path = Drawing });
        Front = (await Call<ViewCreateRequest, ViewResult>(new ViewCreateRequest { Document = Drawing, Model = Plate, Orientation = "front", At = new SheetPoint(90, 120) })).View.Name;
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Drawing });
    }

    /// <summary>An entity of the plate as the front view shows it.</summary>
    public ViewEntity On(string reference) => new ViewEntity { View = Front, Reference = reference };
}
