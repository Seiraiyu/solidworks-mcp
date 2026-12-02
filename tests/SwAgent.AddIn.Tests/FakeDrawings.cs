using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

sealed partial class FakeDocument
{
    /// <summary>What Drawing returns: set for a drawing made with <see cref="NewDrawing"/>.</summary>
    public FakeDrawing? Drw { get; set; }

    public ISwDrawing? Drawing() => Drw;

    /// <summary>A drawing as the default template makes one: Sheet1, A3 landscape, 1:1, third angle, the template's format, no view.</summary>
    public static FakeDocument NewDrawing(string title, string? path = null)
    {
        var doc = new FakeDocument(title, path, DocumentType.Drawing);
        doc.Drw = new FakeDrawing(doc);
        doc.Drw.Sheets.Add(new FakeSheet(new SheetFacts { Name = "Sheet1", WidthMm = 420, HeightMm = 297, Scale = new ScaleRatio(1, 1), Format = @"C:\formats\a3 - iso.slddrt" }));
        doc.Drw.Active = "Sheet1";
        return doc;
    }
}

/// <summary>A sheet of a <see cref="FakeDrawing"/>: its values and its views, in order.</summary>
sealed class FakeSheet
{
    public FakeSheet(SheetFacts facts)
    {
        Facts = facts;
    }

    public SheetFacts Facts { get; set; }

    public List<FakeView> Views { get; } = new List<FakeView>();
}

/// <summary>A view of a <see cref="FakeDrawing"/>: what ReadView reports, the model it shows, and how it draws it.</summary>
sealed class FakeView
{
    public FakeView(ViewFacts facts, FakeDocument? model, ViewTransform? transform)
    {
        Facts = facts;
        Model = model;
        Transform = transform;
    }

    public ViewFacts Facts { get; }

    public FakeDocument? Model { get; set; }

    /// <summary>Its model-to-sheet transform; the fake keeps it consistent with its position and scale.</summary>
    public ViewTransform? Transform { get; set; }

    /// <summary>When set, Polylines returns these numbers instead of the model's box drawn through the transform.</summary>
    public List<double>? Drawn { get; set; }

    /// <summary>When true, the view is not redrawn when its sheet's scale changes, although it says it follows it.</summary>
    public bool KeepsScale { get; set; }

    /// <summary>The model's entities the view shows (VisibleEntities), with whether each is a vertex or a silhouette.</summary>
    public List<VisibleEntity> Visible { get; } = new List<VisibleEntity>();

    /// <summary>The model's faces the view shows (VisibleFaces).</summary>
    public List<object> Faces { get; } = new List<object>();

    /// <summary>The components an assembly view shows (VisibleComponents), when a test names them; else those of its visible entities.</summary>
    public List<string> ShownComponents { get; } = new List<string>();

    /// <summary>Components the view draws none of (hidden behind others): ComponentImages leaves them out.</summary>
    public HashSet<string> HiddenComponents { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>A section view's section, or null.</summary>
    public SectionFacts? Section { get; set; }

    /// <summary>A section view's cutting plane: the model direction square to it and its level along that direction, model mm.</summary>
    public (Vector3 Normal, double Level)? Plane { get; set; }

    /// <summary>A detail view's detail, or null.</summary>
    public DetailFacts? Detail { get; set; }

    /// <summary>A detail view's circle in its parent's own sketch (model mm about the parent's position), as SOLIDWORKS keeps it: it moves with the parent.</summary>
    public Point2? Circle { get; set; }

    /// <summary>The section lines and detail circles it holds, by label: the views cut or detailed from it.</summary>
    public List<string> Cuts { get; } = new List<string>();

    /// <summary>A flat-pattern view's bend lines and whether it shows its bend notes.</summary>
    public int BendLines { get; set; }

    public bool BendNotes { get; set; }

    /// <summary>An auxiliary view's arrow, flip and alignment, or null.</summary>
    public AuxiliaryFacts? Auxiliary { get; set; }

    /// <summary>The breaks it holds, each as SOLIDWORKS gives its line.</summary>
    public List<BreakLineFacts> Breaks { get; } = new List<BreakLineFacts>();

    /// <summary>Its break-line gap as SOLIDWORKS holds it, metres; the template's when null.</summary>
    public double? BreakGapRaw { get; set; }

    /// <summary>The profile it is cropped to, sheet mm, or null.</summary>
    public CropProfile? Crop { get; set; }
}

/// <summary>
/// A drawing for operation tests. It behaves as SOLIDWORKS is expected to (and the live suite proves): a model view is
/// drawn through a transform for its orientation and centred where it was put; a projected view is the parent turned 90°
/// toward the side it was put on (as the sheet's projection says) and aligned with it; a view following the sheet's scale
/// is redrawn when the sheet's scale changes; deleting a sheet deletes its views. Each way SOLIDWORKS can fail or answer
/// wrongly is a flag the tests set.
/// </summary>
sealed partial class FakeDrawing : ISwDrawing
{
    readonly FakeDocument _doc;
    int _views;

    public FakeDrawing(FakeDocument doc)
    {
        _doc = doc;
    }

    public List<FakeSheet> Sheets { get; } = new List<FakeSheet>();

    public string? Active { get; set; }

    /// <summary>Every call that changed something, in order.</summary>
    public List<string> Calls { get; } = new List<string>();

    /// <summary>The models a view can show, by full path; when <see cref="Sw"/> is set a model not open is loaded there, hidden.</summary>
    public Dictionary<string, FakeDocument> Models { get; } = new Dictionary<string, FakeDocument>(StringComparer.OrdinalIgnoreCase);

    public FakeSolidWorks? Sw { get; set; }

    /// <summary>True while the user edits a sheet format.</summary>
    public bool EditingFormat { get; set; }

    public IEnumerable<FakeView> AllViews => Sheets.SelectMany(s => s.Views);

    public FakeSheet Sheet(string name) => Sheets.Single(s => s.Facts.Name == name);

    public FakeView View(string name) => AllViews.Single(v => v.Facts.Name == name);

    public IReadOnlyList<string> SheetNames() => Sheets.Select(s => s.Facts.Name).ToList();

    public string? ActiveSheet() => Active;

    /// <summary>
    /// A sheet as SolidWorksDrawing.ReadSheet reads it: <see cref="FakeSheet.Facts"/>'s Format holds the name SOLIDWORKS
    /// gives (ISheet.GetTemplateName, "*.drt" for a template's own format), read through the same rule.
    /// </summary>
    public SheetFacts? ReadSheet(string name)
    {
        var facts = Sheets.FirstOrDefault(s => s.Facts.Name == name)?.Facts.Copy();
        if (facts != null) facts.Format = SheetSetups.FormatOf(facts.Format);
        return facts;
    }

    public bool EditingSheetFormat() => EditingFormat;

    /// <summary>When true, AddSheet makes nothing.</summary>
    public bool AddSheetFails { get; set; }

    /// <summary>When set, a new sheet reads back with this scale whatever was asked (SOLIDWORKS ignoring it).</summary>
    public ScaleRatio? SheetScaleIgnored { get; set; }

    public bool AddSheet(SheetFacts sheet)
    {
        Calls.Add($"add sheet {sheet.Name}");
        if (AddSheetFails) return false;
        var facts = sheet.Copy();
        if (facts.Name.Length == 0) facts.Name = "Sheet" + (Sheets.Count + 1);
        if (SheetScaleIgnored != null) facts.Scale = SheetScaleIgnored;
        if (TemplateFormatNotRestored && SheetSetups.InTemplate(facts.Format)) facts.Format = null;
        Sheets.Add(new FakeSheet(facts));
        Active = facts.Name;
        return true;
    }

    /// <summary>
    /// When true, a template's own format ("*.drt") cannot be given to a sheet that does not have it: AddSheet makes the
    /// sheet with none, and SetSheet leaves the format the sheet has.
    /// </summary>
    public bool TemplateFormatNotRestored { get; set; }

    /// <summary>When true, SetSheet changes nothing.</summary>
    public bool SetSheetIgnored { get; set; }

    public void SetSheet(string name, SheetFacts sheet)
    {
        Calls.Add($"set sheet {name}");
        if (SetSheetIgnored) return;
        var target = Sheet(name);
        var old = target.Facts;
        target.Facts = sheet.Copy();
        if (TemplateFormatNotRestored && SheetSetups.InTemplate(sheet.Format) && !string.Equals(old.Format, sheet.Format, StringComparison.OrdinalIgnoreCase)) target.Facts.Format = old.Format;
        if (target.Facts.Name.Length == 0) target.Facts.Name = name;
        foreach (var v in target.Views) v.Facts.Sheet = target.Facts.Name;
        if (Active == name) Active = target.Facts.Name;
        double was = old.Scale.Numerator / old.Scale.Denominator, now = sheet.Scale.Numerator / sheet.Scale.Denominator;
        if (Math.Abs(was - now) > 1e-12)
        {
            foreach (var v in target.Views.Where(v => v.Facts.SheetScale && !v.KeepsScale)) Rescale(v, new ScaleRatio(sheet.Scale.Numerator, sheet.Scale.Denominator));
        }
    }

    /// <summary>When true, ActivateSheet shows nothing and says so.</summary>
    public bool ActivateFails { get; set; }

    public bool ActivateSheet(string name)
    {
        Calls.Add($"activate {name}");
        if (ActivateFails || !Sheets.Any(s => s.Facts.Name == name)) return false;
        Active = name;
        return true;
    }

    /// <summary>When true, DeleteSheet and DeleteViews delete nothing and say so.</summary>
    public bool DeleteFails { get; set; }

    public bool DeleteSheet(string name)
    {
        Calls.Add($"delete sheet {name}");
        if (DeleteFails) return false;
        var sheet = Sheets.FirstOrDefault(s => s.Facts.Name == name);
        if (sheet == null) return false;
        Sheets.Remove(sheet);
        Annotated.RemoveAll(a => a.Sheet == name);
        if (Active == name) Active = Sheets.FirstOrDefault()?.Facts.Name;
        return true;
    }

    public IReadOnlyList<string> ViewNames(string sheet) =>
        Sheets.FirstOrDefault(s => s.Facts.Name == sheet)?.Views.Select(v => v.Facts.Name).ToList() ?? new List<string>();

    /// <summary>A view as SOLIDWORKS reads it, with as many annotations as it holds.</summary>
    public ViewFacts? ReadView(string name)
    {
        var facts = AllViews.FirstOrDefault(v => v.Facts.Name == name)?.Facts.Copy();
        if (facts != null) facts.Annotations = Annotated.Count(a => a.View == name);
        if (facts != null) facts.Tables = Tabled.Count(t => t.View == name);
        return facts;
    }

    public ViewTransform? Transform(string view) => View(view).Transform;

    public IReadOnlyList<double> Polylines(string view)
    {
        var v = View(view);
        if (v.Drawn != null) return v.Drawn;
        if (v.Transform == null || v.Model?.ExactBox == null) return new double[0];
        // The model box's outline as one closed polyline, about the view's position at its scale, in metres.
        var box = ViewGeometry.Project(v.Transform, v.Model.ExactBox);
        var corners = new[] { box.Min, new SheetPoint(box.Max.X, box.Min.Y), box.Max, new SheetPoint(box.Min.X, box.Max.Y), box.Min };
        var numbers = new List<double> { 1, 0, 0, 1, 2, 3, 4, 5, corners.Length };
        foreach (var c in corners)
        {
            numbers.Add((c.X - v.Facts.Position.X) / v.Transform.Scale / 1000);
            numbers.Add((c.Y - v.Facts.Position.Y) / v.Transform.Scale / 1000);
            numbers.Add(0);
        }
        return numbers;
    }

    /// <summary>When true, CreateModelView and ProjectView make nothing.</summary>
    public bool CreateFails { get; set; }

    /// <summary>When set, a new view lands this far (sheet mm, x) from where it was put.</summary>
    public double LandsOffByMm { get; set; }

    /// <summary>When set, a new model view faces this orientation whatever was asked.</summary>
    public string? FacesInstead { get; set; }

    /// <summary>Called with each view CreateModelView or ProjectView makes (a test's way to make SOLIDWORKS draw it wrongly).</summary>
    public Action<FakeView>? AfterCreate { get; set; }

    /// <summary>When true, making a view marks its model as having unsaved changes.</summary>
    public bool DirtiesModel { get; set; }

    public string? CreateModelView(string modelPath, string orientation, SheetPoint at)
    {
        Calls.Add($"model view {System.IO.Path.GetFileName(modelPath)} {orientation}");
        if (CreateFails || Active == null) return null;
        var model = Load(modelPath);
        if (model == null) return null;
        var sheet = Sheet(Active);
        var (right, up, facing) = Axes(FacesInstead ?? orientation);
        var scale = new ScaleRatio(sheet.Facts.Scale.Numerator, sheet.Facts.Scale.Denominator);
        var facts = new ViewFacts
        {
            Name = "Drawing View" + ++_views, Sheet = sheet.Facts.Name, Type = ViewType.Model, Model = model.Document.Path, Configuration = "Default",
            Orientation = orientation, Scale = scale, SheetScale = true,
            Display = orientation == "front" || orientation == "top" || orientation == "right" ? ViewDisplay.HiddenLinesVisible : ViewDisplay.HiddenLinesRemoved,
        };
        var view = new FakeView(facts, model, null);
        Place(view, right, up, facing, new SheetPoint(at.X + LandsOffByMm, at.Y), Ratio(scale));
        sheet.Views.Add(view);
        if (DirtiesModel) model.Document.Dirty = true;
        AfterCreate?.Invoke(view);
        return facts.Name;
    }

    public string? ProjectView(string parent, SheetPoint at)
    {
        Calls.Add($"project {parent}");
        if (CreateFails) return null;
        var p = View(parent);
        var sheet = Sheets.Single(s => s.Views.Contains(p));
        if (p.Transform == null) return null;
        double dx = at.X - p.Facts.Position.X, dy = at.Y - p.Facts.Position.Y;
        bool horizontal = Math.Abs(dx) >= Math.Abs(dy);
        int sign = sheet.Facts.Projection == Projection.ThirdAngle ? 1 : -1;
        var direction = horizontal ? (dx * sign > 0 ? ProjectDirection.Right : ProjectDirection.Left) : (dy * sign > 0 ? ProjectDirection.Above : ProjectDirection.Below);
        var facing = ViewGeometry.ProjectedFacing(p.Transform, direction);
        Vector3 right, up;
        if (horizontal)
        {
            up = ViewGeometry.Up(p.Transform);
            right = Cross(up, facing);
        }
        else
        {
            right = ViewGeometry.Right(p.Transform);
            up = Cross(facing, right);
        }
        var facts = new ViewFacts
        {
            Name = "Drawing View" + ++_views, Sheet = sheet.Facts.Name, Type = ViewType.Projected, Model = p.Facts.Model, Configuration = p.Facts.Configuration,
            Parent = parent, Scale = new ScaleRatio(p.Facts.Scale.Numerator, p.Facts.Scale.Denominator), SheetScale = p.Facts.SheetScale, Display = p.Facts.Display,
        };
        var view = new FakeView(facts, p.Model, null);
        Place(view, right, up, facing, new SheetPoint(at.X + LandsOffByMm, at.Y), p.Transform.Scale);
        // Aligned as SOLIDWORKS aligns a projected view: the model's origin on the parent's centre line.
        var origin = ViewGeometry.ToSheet(p.Transform, new Point3(0, 0, 0));
        var mine = ViewGeometry.ToSheet(view.Transform!, new Point3(0, 0, 0));
        Shift(view, horizontal ? 0 : origin.X - mine.X, horizontal ? origin.Y - mine.Y : 0);
        sheet.Views.Add(view);
        AfterCreate?.Invoke(view);
        return facts.Name;
    }

    /// <summary>When true, SetPosition, SetScale, SetDisplay and SetConfiguration change nothing.</summary>
    public bool ViewSetIgnored { get; set; }

    public void SetPosition(string view, SheetPoint at)
    {
        Calls.Add($"move {view}");
        if (ViewSetIgnored) return;
        var v = View(view);
        double dx = at.X - v.Facts.Position.X, dy = at.Y - v.Facts.Position.Y;
        // SOLIDWORKS keeps an aligned view on its parent's centre line (CADapter measured).
        if ((v.Facts.Type == ViewType.Projected || v.Facts.Type == ViewType.Section) && v.Facts.Parent != null)
        {
            var parent = View(v.Facts.Parent);
            var origin = new Point3(0, 0, 0);
            if (Math.Abs(ViewGeometry.ToSheet(v.Transform!, origin).Y - ViewGeometry.ToSheet(parent.Transform!, origin).Y) < 1e-9) dy = 0;
            else dx = 0;
        }
        // Views projected or cut from it move with it the whole way, as SOLIDWORKS drags them (5.A live run: the front moved
        // 10 mm along x and its right view moved 10 mm along x too), so they stay aligned.
        foreach (var child in AllViews.Where(c => c.Facts.Parent == view && (c.Facts.Type == ViewType.Projected || c.Facts.Type == ViewType.Section) && c.Transform != null && v.Transform != null).ToList())
            Shift(child, dx, dy);
        Shift(v, dx, dy);
        AfterMove?.Invoke(view);
    }

    /// <summary>Called with the name of each view SetPosition moved.</summary>
    public Action<string>? AfterMove { get; set; }

    public void SetScale(string view, ScaleRatio? scale)
    {
        Calls.Add($"scale {view}");
        if (ViewSetIgnored) return;
        var v = View(view);
        v.Facts.SheetScale = scale == null;
        var sheet = Sheets.Single(s => s.Views.Contains(v));
        var to = scale ?? new ScaleRatio(sheet.Facts.Scale.Numerator, sheet.Facts.Scale.Denominator);
        Rescale(v, to);
        // Views projected or cut from it are drawn at its scale, and stay on its centre lines.
        foreach (var child in AllViews.Where(c => c.Facts.Parent == view && (c.Facts.Type == ViewType.Projected || c.Facts.Type == ViewType.Section) && c.Transform != null).ToList())
        {
            var origin = new Point3(0, 0, 0);
            var before = (Parent: ViewGeometry.ToSheet(v.Transform!, origin), Child: ViewGeometry.ToSheet(child.Transform!, origin));
            bool horizontal = Math.Abs(before.Parent.Y - before.Child.Y) <= 1e-9;
            Rescale(child, to);
            var p = ViewGeometry.ToSheet(v.Transform!, origin);
            var c = ViewGeometry.ToSheet(child.Transform!, origin);
            Shift(child, horizontal ? 0 : p.X - c.X, horizontal ? p.Y - c.Y : 0);
        }
    }

    public void SetDisplay(string view, ViewDisplay display)
    {
        Calls.Add($"display {view}");
        if (!ViewSetIgnored) View(view).Facts.Display = display;
    }

    /// <summary>The configurations a model has, by path; a configuration not listed is not taken.</summary>
    public Dictionary<string, List<string>> Configurations { get; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

    public void SetConfiguration(string view, string configuration)
    {
        Calls.Add($"configuration {view}");
        var v = View(view);
        if (ViewSetIgnored || v.Facts.Model == null) return;
        if (Configurations.TryGetValue(v.Facts.Model, out var names) && names.Contains(configuration)) v.Facts.Configuration = configuration;
    }

    /// <summary>When true, DeleteViews deletes the first sheet's views and then refuses the second sheet's, as SOLIDWORKS may part-way.</summary>
    public bool SecondSheetDeleteFails { get; set; }

    public bool DeleteViews(IReadOnlyList<string> views)
    {
        Calls.Add($"delete {string.Join(", ", views)}");
        if (DeleteFails) return false;
        // A sheet's views at a time, as SolidWorksDrawing deletes them.
        var groups = views.GroupBy(n => AllViews.FirstOrDefault(v => v.Facts.Name == n)?.Facts.Sheet).ToList();
        for (int g = 0; g < groups.Count; g++)
        {
            if (g == 1 && SecondSheetDeleteFails) return false;
            DeleteGroup(groups[g]);
        }
        return true;
    }

    void DeleteGroup(IEnumerable<string> views)
    {
        foreach (var name in views)
        {
            var gone = AllViews.FirstOrDefault(v => v.Facts.Name == name);
            string? label = gone?.Section?.Label ?? gone?.Detail?.Label;
            if (DeleteTakesCuts && label != null && gone!.Facts.Parent != null) AllViews.FirstOrDefault(v => v.Facts.Name == gone.Facts.Parent)?.Cuts.Remove(label);
            foreach (var s in Sheets) s.Views.RemoveAll(v => v.Facts.Name == name);
            Annotated.RemoveAll(a => a.View == name);
        }
    }

    public ISwDocument? ModelOf(string view) => AllViews.FirstOrDefault(v => v.Facts.Name == view)?.Model;

    /// <summary>How many times what a view shows was listed (VisibleEntities), by view name.</summary>
    public Dictionary<string, int> VisibleReads { get; } = new Dictionary<string, int>();

    public IReadOnlyList<VisibleEntity> VisibleEntities(string view, bool edges, bool vertices, string? component = null)
    {
        VisibleReads[view] = VisibleReads.TryGetValue(view, out int n) ? n + 1 : 1;
        return Swept(view, component, SweepKind.Entities, () => View(view).Visible.Where(e => (e.Vertex ? vertices : edges) && Of(e.Entity, component)).ToList());
    }

    /// <summary>True when <paramref name="entity"/> is one of <paramref name="component"/>'s, or no component is asked for.</summary>
    static bool Of(object entity, string? component) =>
        component == null || string.Equals((entity as FakeEntity)?.Component?.Info.Name, component, StringComparison.OrdinalIgnoreCase);

    /// <summary>Each line and circle drawn in a view's sketch, sheet mm: "line (x1, y1) (x2, y2)" or "circle (x, y) r".</summary>
    public List<string> Sketched { get; } = new List<string>();

    /// <summary>When true, a section's hatches come with no face (SOLIDWORKS giving IFaceHatch.Face nothing).</summary>
    public bool HatchesWithoutFaces { get; set; }

    /// <summary>When set, a section is cut this far (model mm) along its normal from where its line was drawn.</summary>
    public double CutOffByMm { get; set; }

    /// <summary>When true, deleting a section or detail view deletes its line or circle too; otherwise the parent keeps it.</summary>
    public bool DeleteTakesCuts { get; set; }

    /// <summary>When true, DeleteSectionLine and DeleteDetailCircle delete nothing and say so.</summary>
    public bool CutDeleteFails { get; set; }

    /// <summary>When true, DeleteSectionLine and DeleteDetailCircle answer success but leave the line or circle in the parent (5.B live run: the circle stayed).</summary>
    public bool CutDeleteLeaves { get; set; }

    public string? CutSection(string parent, SheetPoint from, SheetPoint to, SheetPoint at, string label, bool reversed)
    {
        Calls.Add($"section {parent} {label}");
        Sketched.Add($"line {from} {to}");
        if (CreateFails) return null;
        var p = View(parent);
        var sheet = Sheets.Single(s => s.Views.Contains(p));
        if (p.Transform == null) return null;
        bool horizontal = Math.Abs(from.Y - to.Y) < 1e-9;
        // The plane through the line: its level along the parent's up (a horizontal line) or right (a vertical one).
        var axis = horizontal ? ViewGeometry.Up(p.Transform) : ViewGeometry.Right(p.Transform);
        double level = horizontal ? (from.Y - p.Transform.TyMm) / p.Transform.Scale : (from.X - p.Transform.TxMm) / p.Transform.Scale;
        var facing = reversed ? new Vector3(-axis.X, -axis.Y, -axis.Z) : axis;
        Vector3 right, up;
        if (horizontal)
        {
            right = ViewGeometry.Right(p.Transform);
            up = Cross(facing, right);
        }
        else
        {
            up = ViewGeometry.Up(p.Transform);
            right = Cross(up, facing);
        }
        var facts = new ViewFacts
        {
            Name = "Section View " + label + "-" + label, Sheet = sheet.Facts.Name, Type = ViewType.Section, Model = p.Facts.Model, Configuration = p.Facts.Configuration,
            Parent = parent, Scale = new ScaleRatio(p.Facts.Scale.Numerator, p.Facts.Scale.Denominator), SheetScale = p.Facts.SheetScale, Display = p.Facts.Display,
        };
        var view = new FakeView(facts, p.Model, null)
        {
            Section = new SectionFacts { Label = label, Reversed = reversed, Line = "Section Line" + (_views + 1) },
            Plane = (axis, level + CutOffByMm),
        };
        _views++;
        Place(view, right, up, facing, new SheetPoint(at.X + LandsOffByMm, at.Y), p.Transform.Scale);
        var origin = ViewGeometry.ToSheet(p.Transform, new Point3(0, 0, 0));
        var mine = ViewGeometry.ToSheet(view.Transform!, new Point3(0, 0, 0));
        Shift(view, horizontal ? origin.X - mine.X : 0, horizontal ? 0 : origin.Y - mine.Y);
        p.Cuts.Add(label);
        sheet.Views.Add(view);
        AfterCreate?.Invoke(view);
        return facts.Name;
    }

    public SectionFacts? ReadSection(string view) => AllViews.FirstOrDefault(v => v.Facts.Name == view)?.Section;

    /// <summary>The faces the section cuts from its model's box: one, square to its plane, when the plane passes inside the box.</summary>
    public IReadOnlyList<CutFace> CutFaces(string view)
    {
        var v = View(view);
        var box = v.Model?.ExactBox;
        if (v.Plane == null || box == null) return new List<CutFace>();
        var (n, level) = v.Plane.Value;
        double Along(Point3 p) => p.X * n.X + p.Y * n.Y + p.Z * n.Z;
        double lo = Math.Min(Along(box.Min), Along(box.Max)), hi = Math.Max(Along(box.Min), Along(box.Max));
        if (level <= lo || level >= hi) return new List<CutFace>();
        if (HatchesWithoutFaces) return new List<CutFace> { new CutFace(null, null, 0) };
        var point = new Point3(
            Math.Abs(n.X) > 0.5 ? level * n.X : box.Min.X,
            Math.Abs(n.Y) > 0.5 ? level * n.Y : box.Min.Y,
            Math.Abs(n.Z) > 0.5 ? level * n.Z : box.Min.Z);
        return new List<CutFace> { new CutFace(n, point, 100) };
    }

    public IReadOnlyList<string> CutLabels(string view) => AllViews.FirstOrDefault(v => v.Facts.Name == view)?.Cuts.ToList() ?? new List<string>();

    public bool DeleteSectionLine(string parent, string label)
    {
        Calls.Add($"delete section line {label}");
        if (CutDeleteFails) return false;
        if (CutDeleteLeaves) return true;
        AllViews.FirstOrDefault(v => v.Facts.Name == parent)?.Cuts.Remove(label);
        return true;
    }

    /// <summary>When true, a detail view draws nothing (the empty detail CADapter saw).</summary>
    public bool DetailEmpty { get; set; }

    public string? DetailView(string parent, SheetPoint centre, double radiusMm, SheetPoint at, ScaleRatio scale, string label)
    {
        Calls.Add($"detail {parent} {label}");
        Sketched.Add(FormattableString.Invariant($"circle {centre} {radiusMm:0.###}"));
        if (CreateFails) return null;
        var p = View(parent);
        var sheet = Sheets.Single(s => s.Views.Contains(p));
        if (p.Transform == null) return null;
        double k = Ratio(scale) / p.Transform.Scale;
        // The circle's centre lands at at (and LandsOffByMm along x); its Position is its own origin, as SOLIDWORKS 2026
        // SP4 gives it (5.B live run): where it draws what the parent draws at the parent's position, off the centre.
        var drawnAt = new SheetPoint(at.X + LandsOffByMm, at.Y);
        var facts = new ViewFacts
        {
            Name = "Detail View " + label + " (" + scale + ")", Sheet = sheet.Facts.Name, Type = ViewType.Detail, Model = p.Facts.Model, Configuration = p.Facts.Configuration,
            Parent = parent, Scale = new ScaleRatio(scale.Numerator, scale.Denominator), Display = p.Facts.Display,
            Position = new SheetPoint(drawnAt.X + (p.Facts.Position.X - centre.X) * k, drawnAt.Y + (p.Facts.Position.Y - centre.Y) * k),
        };
        var t = p.Transform;
        var view = new FakeView(facts, p.Model, new ViewTransform(t.Rotation, drawnAt.X + (t.TxMm - centre.X) * k, drawnAt.Y + (t.TyMm - centre.Y) * k, t.TzMm, Ratio(scale)))
        {
            Detail = new DetailFacts { Label = label, Circle = "Detail Circle" + (_views + 1) },
            Circle = ViewCutGeometry.ToViewSketch(p.Facts.Position, p.Transform.Scale, centre),
        };
        _views++;
        // What it draws: a square inside its circle about the circle's centre, in metres about its position at its scale, or nothing.
        double half = radiusMm / p.Transform.Scale * 0.7 / 1000;
        double cx = (drawnAt.X - facts.Position.X) / Ratio(scale) / 1000, cy = (drawnAt.Y - facts.Position.Y) / Ratio(scale) / 1000;
        view.Drawn = DetailEmpty ? new List<double>() : new List<double> { 1, 0, 0, 1, 2, 3, 4, 5, 5, cx - half, cy - half, 0, cx + half, cy - half, 0, cx + half, cy + half, 0, cx - half, cy + half, 0, cx - half, cy - half, 0 };
        p.Cuts.Add(label);
        sheet.Views.Add(view);
        AfterCreate?.Invoke(view);
        return facts.Name;
    }

    public DetailFacts? ReadDetail(string view)
    {
        var v = AllViews.FirstOrDefault(x => x.Facts.Name == view);
        if (v?.Detail == null) return null;
        var parent = v.Facts.Parent == null ? null : AllViews.FirstOrDefault(x => x.Facts.Name == v.Facts.Parent);
        return new DetailFacts
        {
            Label = v.Detail.Label, Circle = v.Detail.Circle,
            Centre = v.Circle == null || parent?.Transform == null ? null : ViewCutGeometry.FromViewSketch(parent.Facts.Position, parent.Transform.Scale, v.Circle),
        };
    }

    public bool DeleteDetailCircle(string parent, string label)
    {
        Calls.Add($"delete detail circle {label}");
        if (CutDeleteFails) return false;
        if (CutDeleteLeaves) return true;
        AllViews.FirstOrDefault(v => v.Facts.Name == parent)?.Cuts.Remove(label);
        return true;
    }

    /// <summary>When true, making a flat-pattern view adds its derived configuration (…SM-FLAT-PATTERN) to the part and marks it as changed.</summary>
    public bool FlatPatternChangesPart { get; set; }

    /// <summary>When set, a flat-pattern view draws this many bend lines rather than one per bend.</summary>
    public int? BendLinesDrawn { get; set; }

    public string? FlatPatternView(string modelPath, string configuration, SheetPoint at)
    {
        Calls.Add($"flat pattern {System.IO.Path.GetFileName(modelPath)} {configuration}");
        if (CreateFails || Active == null) return null;
        // CADapter: SOLIDWORKS makes no flat-pattern view of a part that is not open.
        var model = Sw?.Docs.FirstOrDefault(d => string.Equals(d.Document.Path, modelPath, StringComparison.OrdinalIgnoreCase));
        if (model == null) return null;
        Use(model);
        var sheet = Sheet(Active);
        string derived = configuration + "SM-FLAT-PATTERN";
        if (FlatPatternChangesPart && !model.Configurations.Contains(derived))
        {
            model.Configurations.Add(derived);
            model.Document.Dirty = true;
        }
        var scale = new ScaleRatio(sheet.Facts.Scale.Numerator, sheet.Facts.Scale.Denominator);
        var facts = new ViewFacts
        {
            Name = "Drawing View" + ++_views, Sheet = sheet.Facts.Name, Type = ViewType.FlatPattern, Model = model.Document.Path, Configuration = model.Configurations.Contains(derived) ? derived : configuration,
            Scale = scale, SheetScale = true, Display = ViewDisplay.HiddenLinesRemoved, Position = new SheetPoint(at.X + LandsOffByMm, at.Y),
        };
        var view = new FakeView(facts, model, new ViewTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, at.X, at.Y, 0, Ratio(scale)))
        {
            BendLines = BendLinesDrawn ?? model.FakeBends.Count,
        };
        // What it draws: the cut list's flat size, centred on its position, in metres at its scale.
        var size = SheetMetalParts.FlatSize(model.CutList(), model.MmPerUnit()) ?? (0.0, 0.0);
        double l = size.LengthMm / 2000, w = size.WidthMm / 2000;
        view.Drawn = new List<double> { 1, 0, 0, 1, 2, 3, 4, 5, 5, -l, -w, 0, l, -w, 0, l, w, 0, -l, w, 0, -l, -w, 0 };
        sheet.Views.Add(view);
        AfterCreate?.Invoke(view);
        return facts.Name;
    }

    public int BendLines(string view) => View(view).BendLines;

    public bool BendNotes(string view) => View(view).BendNotes;

    /// <summary>When true, SetBendNotes changes nothing.</summary>
    public bool BendNotesIgnored { get; set; }

    public void SetBendNotes(string view, bool show)
    {
        Calls.Add($"bend notes {view} {show}");
        if (!BendNotesIgnored) View(view).BendNotes = show;
    }

    /// <summary>The drawing's own document settings; a name listed in <see cref="SettingsIgnored"/> keeps its value.</summary>
    public Dictionary<string, bool> Toggles { get; } = DrawingSettings.All.ToDictionary(n => n, _ => true);

    public HashSet<string> SettingsIgnored { get; } = new HashSet<string>();

    public IReadOnlyDictionary<string, bool> Settings() => new Dictionary<string, bool>(Toggles);

    public void SetSetting(string name, bool value)
    {
        Calls.Add($"setting {name}");
        if (!SettingsIgnored.Contains(name)) Toggles[name] = value;
    }

    /// <summary>A view added as if it were already on a sheet: a model view of <paramref name="model"/> in <paramref name="orientation"/>.</summary>
    public FakeView AddView(string sheet, FakeDocument model, string orientation, SheetPoint at, ScaleRatio? scale = null)
    {
        string? before = Active;
        Active = sheet;
        Models[model.Document.Path!] = model;
        string name = CreateModelView(model.Document.Path!, orientation, at)!;
        Calls.Clear();
        Active = before;
        var view = View(name);
        if (scale != null)
        {
            view.Facts.SheetScale = false;
            Rescale(view, scale);
        }
        return view;
    }

    FakeDocument? Load(string path)
    {
        var open = Sw?.Docs.FirstOrDefault(d => string.Equals(d.Document.Path, path, StringComparison.OrdinalIgnoreCase));
        if (open != null) return Use(open);
        if (!Models.TryGetValue(path, out var model)) return null;
        if (Sw != null && !Sw.Docs.Contains(model))
        {
            model.Document.Visible = false;
            Sw.Track(model);
        }
        return Use(model);
    }

    FakeDocument Use(FakeDocument model)
    {
        if (!_doc.Uses.Contains(model.Document.Path!, StringComparer.OrdinalIgnoreCase)) _doc.Uses.Add(model.Document.Path!);
        return model;
    }

    /// <summary>Gives a view its transform: the model's box centred at <paramref name="at"/>.</summary>
    static void Place(FakeView view, Vector3 right, Vector3 up, Vector3 facing, SheetPoint at, double scale)
    {
        var rotation = new[] { right.X, up.X, facing.X, right.Y, up.Y, facing.Y, right.Z, up.Z, facing.Z };
        var untranslated = new ViewTransform(rotation, 0, 0, 0, scale);
        var box = view.Model?.ExactBox ?? new Box3();
        var centre = ViewGeometry.Centre(ViewGeometry.Project(untranslated, box));
        view.Transform = new ViewTransform(rotation, at.X - centre.X, at.Y - centre.Y, 0, scale);
        view.Facts.Position = new SheetPoint(at.X, at.Y);
    }

    static void Shift(FakeView view, double dx, double dy)
    {
        var t = view.Transform;
        view.Facts.Position = new SheetPoint(view.Facts.Position.X + dx, view.Facts.Position.Y + dy);
        if (t != null) view.Transform = new ViewTransform(t.Rotation, t.TxMm + dx, t.TyMm + dy, t.TzMm, t.Scale);
    }

    /// <summary>Redraws a view at another scale about its centre.</summary>
    static void Rescale(FakeView view, ScaleRatio scale)
    {
        view.Facts.Scale = new ScaleRatio(scale.Numerator, scale.Denominator);
        var t = view.Transform;
        if (t == null) return;
        double s = Ratio(scale);
        var p = view.Facts.Position;
        view.Transform = new ViewTransform(t.Rotation, p.X - (p.X - t.TxMm) * s / t.Scale, p.Y - (p.Y - t.TyMm) * s / t.Scale, t.TzMm, s);
    }

    static double Ratio(ScaleRatio scale) => scale.Numerator / scale.Denominator;

    static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>The sheet's right, up and toward-the-reader as model directions, for each standard orientation (any other is front).</summary>
    static (Vector3 Right, Vector3 Up, Vector3 Facing) Axes(string orientation)
    {
        double a = 1 / Math.Sqrt(2), b = 1 / Math.Sqrt(6), c = 1 / Math.Sqrt(3);
        return orientation switch
        {
            "back" => (new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, -1)),
            "top" => (new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 1, 0)),
            "bottom" => (new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, -1, 0)),
            "right" => (new Vector3(0, 0, -1), new Vector3(0, 1, 0), new Vector3(1, 0, 0)),
            "left" => (new Vector3(0, 0, 1), new Vector3(0, 1, 0), new Vector3(-1, 0, 0)),
            "isometric" => (new Vector3(a, 0, -a), new Vector3(-b, 2 * b, -b), new Vector3(c, c, c)),
            _ => (new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1)),
        };
    }
}
