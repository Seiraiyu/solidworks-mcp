using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>An entity of a <see cref="FakeDocument"/>: what it is, its persistent id, and what SOLIDWORKS says when that id is looked up.</summary>
sealed class FakeEntity
{
    static int _next;

    public FakeEntity(ReferenceKind kind, EntityInfo info)
    {
        Kind = kind;
        info.Kind = kind;
        Info = info;
        Id = BitConverter.GetBytes(System.Threading.Interlocked.Increment(ref _next));
    }

    public ReferenceKind Kind { get; set; }
    public EntityInfo Info { get; }
    public byte[]? Id { get; set; }

    /// <summary>What looking up the id reports; anything but Ok returns no entity.</summary>
    public PersistState State { get; set; } = PersistState.Ok;

    /// <summary>When set, the id now finds this entity instead (SOLIDWORKS resolving to something else).</summary>
    public FakeEntity? ResolvesTo { get; set; }

    /// <summary>In an assembly, the component it belongs to (plan 4.B); null for the document's own entities.</summary>
    public FakeComponent? Component { get; set; }
}

/// <summary>A document for operation tests: a title, path and type, and entities the reference code can name.</summary>
sealed partial class FakeDocument : ISwDocument
{
    public FakeDocument(string title, string? path = null, DocumentType type = DocumentType.Part)
    {
        Document = new DocumentInfo { Title = title, Path = path, Type = type };
    }

    public DocumentInfo Document { get; }

    public List<FakeEntity> Entities { get; } = new List<FakeEntity>();

    /// <summary>A part with the template's planes (named in German, to prove names are not relied on) and its origin.</summary>
    public static FakeDocument Part(string title, string? path = null)
    {
        var doc = new FakeDocument(title, path);
        doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "Ebene vorne", Geometry = GeometryType.Plane, Normal = new Vector3(0, 0, 1) });
        doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "Ebene oben", Geometry = GeometryType.Plane, Normal = new Vector3(0, 1, 0) });
        doc.Add(ReferenceKind.Plane, new EntityInfo { Name = "Ebene rechts", Geometry = GeometryType.Plane, Normal = new Vector3(1, 0, 0) });
        doc.Add(ReferenceKind.Point, new EntityInfo { Name = "Ursprung", Geometry = GeometryType.Point, Origin = new Point3(0, 0, 0) });
        return doc;
    }

    public FakeEntity Add(ReferenceKind kind, EntityInfo info)
    {
        var e = new FakeEntity(kind, info);
        Entities.Add(e);
        return e;
    }

    /// <summary>When true, Info throws, as for a document closed meanwhile.</summary>
    public bool InfoFails { get; set; }

    public DocumentInfo Info() => InfoFails ? throw new InvalidOperationException($"{Document.Title} is gone") : new DocumentInfo { Title = Document.Title, Path = Document.Path, Type = Document.Type, Dirty = Document.Dirty, Visible = Document.Visible, Platform = Document.Platform };

    /// <summary>The full paths UsedFiles reports: an assembly's components, nested ones included.</summary>
    public List<string> Uses { get; } = new List<string>();

    public IReadOnlyList<string> UsedFiles() => Uses.ToList();

    public byte[]? PersistId(object entity) => ((FakeEntity)entity).Id;

    /// <summary>SOLIDWORKS reports a suppressed feature but returns no object for it.</summary>
    public bool SuppressedResolvesToNothing { get; set; }

    /// <summary>
    /// SOLIDWORKS reports a suppressed component as suppressed; when this is set it also hands back the component, when
    /// not it returns no object (the 4.A live run saw the reference refused, so one of the two).
    /// </summary>
    public bool SuppressedComponentResolves { get; set; }

    public object? Resolve(byte[] persistId, out PersistState state)
    {
        var e = Entities.FirstOrDefault(x => x.Id != null && x.Id.SequenceEqual(persistId));
        if (e == null)
        {
            state = PersistState.Invalid;
            return null;
        }
        state = e.State;
        // An entity of a component that is not loaded: SOLIDWORKS has nothing to hand back (plan 4.B).
        if (e.Component != null && e.State == PersistState.Ok && e.Component.Info.State != ComponentState.Resolved)
        {
            state = e.Component.Info.State == ComponentState.Lightweight ? PersistState.Invalid : PersistState.Suppressed;
            return null;
        }
        // A suppressed feature is still an object SOLIDWORKS can hand back; the live run (3.E, round 3) checks that.
        if (e.State == PersistState.Suppressed && e.Kind == ReferenceKind.Feature && !SuppressedResolvesToNothing) return e;
        if (e.State == PersistState.Suppressed && e.Kind == ReferenceKind.Component && SuppressedComponentResolves) return e;
        return e.State == PersistState.Ok ? e.ResolvesTo ?? e : null;
    }

    public ReferenceKind? KindOf(object entity) => (entity as FakeEntity)?.Kind;

    /// <summary>As SOLIDWORKS' IEntity.GetComponent: a face's, edge's or vertex's component; never a feature's (plan 4.B does not rely on it).</summary>
    public object? ComponentOf(object entity) =>
        entity is FakeProxy p ? p.Reported?.Entity :
        entity is FakeEntity e && (e.Kind == ReferenceKind.Face || e.Kind == ReferenceKind.Edge || e.Kind == ReferenceKind.Vertex) ? e.Component?.Entity : null;

    public EntityInfo Describe(object entity)
    {
        var e = (FakeEntity)entity;
        string json = SwAgent.Contracts.Serialization.JsonCodec.Serialize(e.Info);
        var copy = SwAgent.Contracts.Serialization.JsonCodec.Deserialize<EntityInfo>(json)!;
        copy.Kind = e.Kind;
        copy.Reference = null;
        copy.DistanceMm = null;
        return copy;
    }

    static readonly ReferenceKind[] FeatureKinds = { ReferenceKind.Feature, ReferenceKind.Plane, ReferenceKind.Axis, ReferenceKind.Point, ReferenceKind.Sketch };

    public object? FeatureByName(string name) =>
        Entities.FirstOrDefault(e => FeatureKinds.Contains(e.Kind) && e.Info.Name == name);

    public object? StandardPlane(int index) => Entities.Where(e => e.Kind == ReferenceKind.Plane).ElementAtOrDefault(index);

    public object? Origin() => Entities.FirstOrDefault(e => e.Kind == ReferenceKind.Point && e.Info.Name == "Ursprung");

    public bool ReadOnly { get; set; }

    /// <summary>Set by FakeSolidWorks.Track: makes this the active document.</summary>
    public Action? Activated { get; set; }

    public int Activations { get; private set; }

    /// <summary>When true, Activate does not make it active (SOLIDWORKS refusing).</summary>
    public bool ActivateIgnored { get; set; }

    public void Activate()
    {
        Activations++;
        if (!ActivateIgnored) Activated?.Invoke();
    }

    /// <summary>How many times MarkDirty was called.</summary>
    public int SaveFlagsSet { get; private set; }

    /// <summary>When true, MarkDirty leaves the document clean (SOLIDWORKS ignoring SetSaveFlag).</summary>
    public bool SaveFlagIgnored { get; set; }

    public void MarkDirty()
    {
        SaveFlagsSet++;
        if (!SaveFlagIgnored) Document.Dirty = true;
    }

    /// <summary>When set, the next save reports this instead of saving.</summary>
    public SaveOutcome? FailNextSave { get; set; }

    /// <summary>When true, a save reports success but writes nothing (SOLIDWORKS' silent SaveAs failure).</summary>
    public bool SaveWritesNothing { get; set; }

    public List<string> Saves { get; } = new List<string>();

    public SaveOutcome Save()
    {
        if (Document.Path == null) throw new InvalidOperationException("a document never saved cannot be saved in place");
        return Write(Document.Path);
    }

    public SaveOutcome SaveAs(string path)
    {
        var outcome = Write(path);
        if (outcome.Saved)
        {
            Document.Path = path;
            Document.Title = System.IO.Path.GetFileName(path);
        }
        return outcome;
    }

    /// <summary>The rebuild errors and warnings WhatsWrong reports.</summary>
    public List<RebuildItem> Problems { get; } = new List<RebuildItem>();

    /// <summary>What Rebuild returns.</summary>
    public bool RebuildSucceeds { get; set; } = true;

    /// <summary>Each Rebuild call's force flag.</summary>
    public List<bool> Rebuilds { get; } = new List<bool>();

    /// <summary>Rebuild errors the next rebuild adds to <see cref="Problems"/>.</summary>
    public List<RebuildItem> ProblemsAfterRebuild { get; } = new List<RebuildItem>();

    /// <summary>Run by each Rebuild, as SOLIDWORKS redraws what a rebuild redraws.</summary>
    public Action? OnRebuild { get; set; }

    public bool Rebuild(bool force)
    {
        Rebuilds.Add(force);
        OnRebuild?.Invoke();
        Problems.AddRange(ProblemsAfterRebuild);
        ProblemsAfterRebuild.Clear();
        return RebuildSucceeds;
    }

    public IReadOnlyList<RebuildItem> WhatsWrong() => Problems.ToList();

    /// <summary>What Features returns.</summary>
    public List<FeatureRecord> Tree { get; } = new List<FeatureRecord>();

    public IReadOnlyList<FeatureRecord> Features() => Tree.ToList();

    /// <summary>Removes a feature added with <see cref="AddFeature"/>, as deleting it in SOLIDWORKS would.</summary>
    public void RemoveFeature(FakeEntity feature)
    {
        Entities.Remove(feature);
        Tree.RemoveAll(f => ReferenceEquals(f.Feature, feature));
    }

    /// <summary>Renames a feature added with <see cref="AddFeature"/>.</summary>
    public void RenameFeature(FakeEntity feature, string name)
    {
        feature.Info.Name = name;
        int i = Tree.FindIndex(f => ReferenceEquals(f.Feature, feature));
        var old = Tree[i];
        Tree[i] = new FeatureRecord(feature, name, old.Type, old.Parent, old.Suppressed, old.ErrorCode, old.Warning);
    }

    /// <summary>Every sketch NewSketch opened, and the editor for each.</summary>
    public List<FakeSketch> Sketches { get; } = new List<FakeSketch>();
    public List<FakeSketchEditor> Editors { get; } = new List<FakeSketchEditor>();

    /// <summary>A relation of this type is not added (SOLIDWORKS refusing it).</summary>
    public SketchRelationType? SketchRefuses { get; set; }

    /// <summary>A relation of this type is refused with the editor's own reason (what SOLIDWORKS selected and why).</summary>
    public SketchRelationType? SketchRefusesSaying { get; set; }

    /// <summary>No dimension is added.</summary>
    public bool SketchRefusesDimensions { get; set; }

    /// <summary>Dimensions are added as driven.</summary>
    public bool SketchDimensionsDriven { get; set; }

    /// <summary>Dimensions read back this much off what they were set to.</summary>
    public double SketchDimensionError { get; set; }

    /// <summary>Adding a dimension over-defines the sketch.</summary>
    public bool SketchOverDefines { get; set; }

    /// <summary>Circles are drawn but not in the sketch read back.</summary>
    public bool SketchLosesCircles { get; set; }

    /// <summary>DeleteFeature fails (a rollback that fails).</summary>
    public bool DeleteFails { get; set; }

    public ISketchEditor NewSketch(object planeOrFace)
    {
        var feature = AddFeature("Sketch" + (Sketches.Count(s => !s.ThreeD) + 1), "ProfileFeature", ReferenceKind.Sketch);
        var sketch = new FakeSketch(this, feature, planeOrFace);
        Sketches.Add(sketch);
        var editor = new FakeSketchEditor(sketch);
        Editors.Add(editor);
        return editor;
    }

    public ISketchEditor EditSketch(object sketch)
    {
        if (EditSketchFails) throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS did not open the sketch for editing");
        var editor = new FakeSketchEditor(Sketches.Single(s => ReferenceEquals(s.Feature, sketch)));
        Editors.Add(editor);
        return editor;
    }

    public SketchContents ReadSketch(object sketch) => Sketches.Single(s => ReferenceEquals(s.Feature, sketch)).Read();

    public void DeleteFeature(object feature)
    {
        if (DeleteFails) throw new InvalidOperationException("SOLIDWORKS did not delete it");
        var e = (FakeEntity)feature;
        RemoveFeature(e);
        Sketches.RemoveAll(s => ReferenceEquals(s.Feature, e));
    }

    /// <summary>Features' own dimensions (a boss's depth), added with <see cref="AddFeatureDimension"/>.</summary>
    public List<FakeDimension> FeatureDimensions { get; } = new List<FakeDimension>();

    /// <summary>SetDimension does nothing (a value SOLIDWORKS does not take).</summary>
    public bool DimensionsIgnoreSet { get; set; }

    public FakeDimension AddFeatureDimension(FakeEntity feature, string fullName, double value, bool angle, bool driving = true)
    {
        var entity = Add(ReferenceKind.Dimension, new EntityInfo { Name = fullName, Geometry = GeometryType.Other });
        var d = new FakeDimension(entity, fullName, angle ? DimensionKind.Angle : DimensionKind.Linear, value) { Driving = driving, Feature = feature.Info.Name };
        FeatureDimensions.Add(d);
        return d;
    }

    public IReadOnlyList<DimensionRecord> Dimensions(object? feature)
    {
        var list = new List<DimensionRecord>();
        foreach (var f in Tree.Where(t => feature == null || ReferenceEquals(t.Feature, feature)))
        {
            var sketch = Sketches.FirstOrDefault(s => ReferenceEquals(s.Feature, f.Feature));
            var dims = sketch != null ? sketch.Dimensions : FeatureDimensions.Where(d => d.Feature == f.Name).ToList();
            list.AddRange(dims.Select(d => new DimensionRecord(d.Entity, d.FullName, d.Value, d.Kind == DimensionKind.Angle, d.Driving, f.Name)));
        }
        if (DimensionsChangeAfterRead && ++_dimensionReads > 1) list.Add(new DimensionRecord(new object(), "D9@Extra", 1, false, true, "Extra"));
        return list;
    }

    public void SetDimension(object dimension, double value)
    {
        if (DimensionsIgnoreSet) return;
        Sketches.SelectMany(s => s.Dimensions).Concat(FeatureDimensions).Single(d => ReferenceEquals(d.Entity, dimension)).Value = value;
    }

    /// <summary>The sketch the user has open for editing, or null.</summary>
    public string? EditingSketchName { get; set; }

    public string? EditingSketch() => EditingSketchName;

    /// <summary>Adds a top-level feature (with an entity for its reference) and returns its entity.</summary>
    public FakeEntity AddFeature(string name, string type, ReferenceKind kind = ReferenceKind.Feature, string? parent = null, bool suppressed = false, int errorCode = 0, bool warning = false)
    {
        var e = Add(kind, new EntityInfo { Name = name, Geometry = GeometryType.Other });
        Tree.Add(new FeatureRecord(e, name, type, parent, suppressed, errorCode, warning));
        return e;
    }

    public int Bodies { get; set; }

    public int SolidBodyCount() =>
        Shapes.Any(s => s.Kind == BodyKind.Solid) ? Shapes.Count(s => s.Kind == BodyKind.Solid) : SolidBodyList.Count > 0 ? SolidBodyList.Count : Bodies;

    /// <summary>What Mass returns.</summary>
    public ModelMassResult? MassProperties { get; set; }

    public ModelMassResult? Mass() => MaterialMass() ?? (MassProperties == null ? null : SwAgent.Contracts.Serialization.JsonCodec.Deserialize<ModelMassResult>(SwAgent.Contracts.Serialization.JsonCodec.Serialize(MassProperties)));

    public string? MaterialName { get; set; }

    public string? Material() => MaterialName;

    /// <summary>What BoundingBox returns, by precise flag.</summary>
    public Box3? QuickBox { get; set; }
    public Box3? ExactBox { get; set; }

    public Box3? BoundingBox(bool precise) => precise ? ExactBox : QuickBox;

    public IReadOnlyList<object> Topology(TopologyKind kind)
    {
        var want = kind == TopologyKind.Edge ? ReferenceKind.Edge : kind == TopologyKind.Vertex ? ReferenceKind.Vertex : ReferenceKind.Face;
        return Entities.Where(e => e.Kind == want).Cast<object>().ToList();
    }

    /// <summary>Points DistanceMm was asked about.</summary>
    public List<Point3> DistanceAsked { get; } = new List<Point3>();

    /// <summary>The distance from any point is the entity's Info.DistanceMm, as SOLIDWORKS would measure it.</summary>
    public double DistanceMm(object entity, Point3 point)
    {
        DistanceAsked.Add(point);
        return ((FakeEntity)entity).Info.DistanceMm ?? 1e9;
    }

    /// <summary>What Selection reports.</summary>
    public List<SelectedObject> Selected { get; } = new List<SelectedObject>();

    public int SelectionCount() => Selected.Count;

    /// <summary>How many items Selection was asked to read, call by call.</summary>
    public List<int> SelectionReads { get; } = new List<int>();

    public IReadOnlyList<SelectedObject> Selection(int max)
    {
        SelectionReads.Add(max);
        return Selected.Take(max).ToList();
    }

    public void ClearSelection() => Selected.Clear();

    public bool Select(object entity, bool append)
    {
        if (!append) Selected.Clear();
        var kind = ((FakeEntity)entity).Kind;
        int type = kind switch
        {
            ReferenceKind.Edge => 1,
            ReferenceKind.Face => 2,
            ReferenceKind.Vertex => 3,
            ReferenceKind.Plane => 4,
            ReferenceKind.Axis => 5,
            ReferenceKind.Point => 6,
            ReferenceKind.Sketch => 9,
            ReferenceKind.Component => 20,
            _ => 22,
        };
        Selected.Add(new SelectedObject(type, entity));
        return true;
    }

    public bool SelectMarked(object entity, int mark)
    {
        if (entity is FakeEntity f && f.State == PersistState.Deleted) return false;
        Select(entity, append: true);
        var last = Selected[Selected.Count - 1];
        Selected[Selected.Count - 1] = new SelectedObject(last.Type, last.Entity, mark);
        return true;
    }

    SaveOutcome Write(string path)
    {
        Saves.Add(path);
        if (FailNextSave != null)
        {
            var failed = FailNextSave;
            FailNextSave = null;
            return failed;
        }
        if (!SaveWritesNothing) System.IO.File.WriteAllText(path, "part");
        Document.Dirty = false;
        return new SaveOutcome(true, 0, 0);
    }
}
