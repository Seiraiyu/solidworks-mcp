using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>
/// Plan 12.E's models, built through the add-in as an agent builds them; every file is prefixed ve- so that a suite running
/// them after its own cases shares the scratch directory safely:
/// - ve-incline: a 60 x 40 x 20 block from the origin (diag.scratch_block) whose edge along z at (60, 40) is chamfered
///   10 mm at 30° (feature.chamfer): an inclined face the front view draws edge on, as a line neither level nor upright.
/// - ve-bar: a 200 x 20 x 20 bar from the origin.
/// - ve-views.SLDDRW (the default template, Letter: 279.4 x 215.9 mm): the incline's front at (60, 70) at the sheet's scale (the auxiliary
///   view's parent, drawing (30, 50)..(90, 90) at 1:1, with room above and right for its auxiliary views); the bar's front at (210, 40) at 1:2 (to break, drawing
///   (160, 35)..(260, 45)); the incline's front again at (220, 170) (to crop, drawing (190, 150)..(250, 190)).
/// Both parts are saved and left open; the drawing is saved. The bar is at 1:2 so that a gap in sheet mm and one in model
/// mm, and the three break frames, all read differently.
/// </summary>
public sealed class ViewExtrasModels
{
    readonly LiveRun _run;

    public ViewExtrasModels(LiveRun run)
    {
        _run = run;
    }

    /// <summary>Where the auxiliary view's parent is centred, sheet mm.</summary>
    public static readonly SheetPoint ParentAt = new SheetPoint(60, 70);

    public string Incline { get; private set; } = "";

    public string Bar { get; private set; } = "";

    public string Drawing { get; private set; } = "";

    /// <summary>The incline's first front view: the auxiliary view's parent.</summary>
    public string Parent { get; private set; } = "";

    /// <summary>The bar's front view at 1:2.</summary>
    public string BarView { get; private set; } = "";

    /// <summary>The incline's second front view, to crop.</summary>
    public string CropView { get; private set; } = "";

    /// <summary>The chamfer's front edge as the parent shows it: its reference, where the parent draws its ends, and its length (model mm).</summary>
    public string Edge { get; private set; } = "";

    public SheetPoint EdgeStart { get; private set; } = new SheetPoint();

    public SheetPoint EdgeEnd { get; private set; } = new SheetPoint();

    public double EdgeLengthMm { get; private set; }

    Task<TResult> Call<TRequest, TResult>(TRequest request)
        where TRequest : class
        where TResult : class =>
        _run.Supervisor.CallAsync<TRequest, TResult>(request, TimeSpan.FromSeconds(120));

    string New(string name, string extension)
    {
        string path = _run.Guard.NewScratchPath("ve-" + name, extension);
        _run.Guard.Created(path);
        return path;
    }

    public async Task BuildAsync()
    {
        Incline = (await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("incline", ".SLDPRT"), XMm = 60, YMm = 40, ZMm = 20 })).Path!;
        var corner = await Call<ModelFindRequest, ModelFindResult>(new ModelFindRequest
        {
            Document = Incline, Kind = TopologyKind.Edge, Geometry = GeometryType.Line, Direction = new Vector3(0, 0, 1), Near = new Point3(60, 40, 10), Limit = 1,
        });
        await Call<FeatureChamferRequest, FeatureResult>(new FeatureChamferRequest { Document = Incline, Edges = { Assert.Single(corner.Entities).Reference! }, DistanceMm = 10, AngleDeg = 30 });
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Incline });
        Bar = (await Call<DiagScratchBlockRequest, DocumentInfo>(new DiagScratchBlockRequest { Path = New("bar", ".SLDPRT"), XMm = 200, YMm = 20, ZMm = 20 })).Path!;
        Drawing = New("views", ".SLDDRW");
        await Call<DocumentNewRequest, DocumentNewResult>(new DocumentNewRequest { Type = DocumentType.Drawing, Path = Drawing });
        Parent = (await Front(Incline, ParentAt, null)).View.Name;
        BarView = (await Front(Bar, new SheetPoint(210, 40), new ScaleRatio(1, 2))).View.Name;
        CropView = (await Front(Incline, new SheetPoint(220, 170), null)).View.Name;
        await Call<DocumentSaveRequest, DocumentSaveResult>(new DocumentSaveRequest { Document = Drawing });
        var shown = await Call<ViewEntitiesRequest, ViewEntitiesResult>(new ViewEntitiesRequest { Document = Drawing, View = Parent, Kinds = new List<ViewEntityKind> { ViewEntityKind.Edge } });
        var inclined = shown.Entities.First(e => e.Shape == DrawnShape.Line && e.Reference != null && e.Start != null && e.End != null
            && Math.Abs(e.Start.X - e.End.X) > 0.01 && Math.Abs(e.Start.Y - e.End.Y) > 0.01);
        Edge = inclined.Reference!;
        EdgeStart = inclined.Start!;
        EdgeEnd = inclined.End!;
        EdgeLengthMm = inclined.Entity?.LengthMm ?? 0;
    }

    Task<ViewResult> Front(string model, SheetPoint at, ScaleRatio? scale) =>
        Call<ViewCreateRequest, ViewResult>(new ViewCreateRequest { Document = Drawing, Model = model, Orientation = "front", At = at, Scale = scale });

    /// <summary>A point <paramref name="distance"/> sheet mm off the edge's drawn midpoint, square to it, away from <paramref name="parentCentre"/>.</summary>
    public SheetPoint Beside(double distance, SheetPoint parentCentre)
    {
        var (nx, ny) = Off(parentCentre);
        return new SheetPoint((EdgeStart.X + EdgeEnd.X) / 2 + nx * distance, (EdgeStart.Y + EdgeEnd.Y) / 2 + ny * distance);
    }

    /// <summary>The unit sheet direction square to the edge, away from <paramref name="parentCentre"/>: in a front view, also the model direction (x, y, 0) toward that side.</summary>
    public (double X, double Y) Off(SheetPoint parentCentre)
    {
        double mx = (EdgeStart.X + EdgeEnd.X) / 2, my = (EdgeStart.Y + EdgeEnd.Y) / 2;
        double ex = EdgeEnd.X - EdgeStart.X, ey = EdgeEnd.Y - EdgeStart.Y, length = Math.Sqrt(ex * ex + ey * ey);
        double nx = -ey / length, ny = ex / length;
        return (parentCentre.X - mx) * nx + (parentCentre.Y - my) * ny > 0 ? (-nx, -ny) : (nx, ny);
    }
}
