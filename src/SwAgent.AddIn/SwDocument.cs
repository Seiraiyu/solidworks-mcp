using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>What SOLIDWORKS said when a persistent id was looked up (swPersistReferencedObjectStates_e).</summary>
public enum PersistState
{
    Ok,
    Invalid,
    Suppressed,
    Deleted,
}

/// <summary>
/// One open document, as the operations read and change it, so they can be tested without SOLIDWORKS. UI thread only.
/// Entities (faces, edges, features …) are SOLIDWORKS' own objects, passed around as object and only ever handed back
/// to the same document. Lengths are millimetres and angles degrees, as at every public boundary.
/// </summary>
public interface ISwDocument
{
    /// <summary>Title, path, type and dirty flag, read now.</summary>
    DocumentInfo Info();

    /// <summary>SOLIDWORKS' persistent id for <paramref name="entity"/>, or null when it cannot give one.</summary>
    byte[]? PersistId(object entity);

    /// <summary>The entity a persistent id names now, and what SOLIDWORKS said about it.</summary>
    object? Resolve(byte[] persistId, out PersistState state);

    /// <summary>What kind of entity this is, or null when it is none the add-in names.</summary>
    ReferenceKind? KindOf(object entity);

    /// <summary>
    /// In an assembly, the component a face, edge or vertex belongs to (IEntity.GetComponent); null for the assembly's
    /// own entities, a component itself, anything SOLIDWORKS names no component for, and every entity of a part.
    /// </summary>
    object? ComponentOf(object entity);

    /// <summary>Its kind, name or owning feature, shape and measurements; no reference (the reference service adds it).</summary>
    EntityInfo Describe(object entity);

    /// <summary>The feature (including planes, axes, points and sketches) with this exact name, or null.</summary>
    object? FeatureByName(string name);

    /// <summary>The first, second or third reference plane in the feature tree (front, top, right in every template), or null.</summary>
    object? StandardPlane(int index);

    /// <summary>The origin feature, or null.</summary>
    object? Origin();

    /// <summary>The name of the sketch the user has open for editing in this document, or null when none is (IModelDoc2.GetActiveSketch2).</summary>
    string? EditingSketch();

    /// <summary>True when the document is open read-only.</summary>
    bool ReadOnly { get; }

    /// <summary>
    /// The full paths of every document this one uses, nested ones included: for an assembly, the files of the components
    /// SOLIDWORKS holds loaded in its active configuration (not a suppressed one, unless its file is missing); for a part,
    /// its references (IModelDoc2.GetDependencies2, traversed). Empty for a part that references nothing.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<string> UsedFiles();

    /// <summary>The document as an assembly, or null when it is a part or a drawing.</summary>
    ISwAssembly? Assembly();

    /// <summary>The document as a drawing, or null when it is a part or an assembly (design 611).</summary>
    ISwDrawing? Drawing();

    /// <summary>Makes it the active document, without rebuilding it.</summary>
    void Activate();

    /// <summary>Marks it as having unsaved changes (IModelDoc2.SetSaveFlag).</summary>
    void MarkDirty();

    /// <summary>Saves it where it is, silently. SOLIDWORKS' swFileSaveError_e and swFileSaveWarning_e flags.</summary>
    SaveOutcome Save();

    /// <summary>Saves it to <paramref name="path"/> in the current version, silently; it is then that file.</summary>
    SaveOutcome SaveAs(string path);

    /// <summary>
    /// The documents Pack and Go would copy for <paramref name="spec"/>, and where each copy would go; nothing is written
    /// (IModelDocExtension.GetPackAndGo, IPackAndGo.GetDocumentNames and GetDocumentSaveToNames). Plan 12.D.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<PackAndGoName> PackAndGoNames(PackAndGoSpec spec);

    /// <summary>
    /// Copies the document and every document it uses into spec.Folder as <paramref name="spec"/> says
    /// (IModelDocExtension.GetPackAndGo and SavePackAndGo). The document itself is not saved; SOLIDWORKS 2027 marks an
    /// assembly it packs as changed (8.B route probe). Plans 8.B and 12.D.
    /// </summary>
    PackAndGoOutcome PackAndGo(PackAndGoSpec spec);

    /// <summary>
    /// Writes a copy of it to <paramref name="path"/>, in the format its extension names (STEP, Parasolid, STL, 3MF),
    /// silently, with SOLIDWORKS' export preferences as they are now; it keeps its own path and unsaved changes.
    /// </summary>
    SaveOutcome Export(string path);

    /// <summary>
    /// Writes it to <paramref name="path"/> as STEP AP242 with IModelDocExtension.PublishSTEP242File (3.E live run:
    /// SaveAs3 with swStepAP = 242 writes AP203). SOLIDWORKS' swStep242Error_e: 0 when it was written.
    /// </summary>
    int PublishStep242(string path);

    /// <summary>
    /// Writes it to <paramref name="path"/> as STEP AP242 with GetMBDSTEP242Data (its PublishFileName set to the path)
    /// and PublishSTEP242File2. swStep242Error_e: 0 when it was written; swPublishStep242_UnknownError when SOLIDWORKS
    /// gives no MBD STEP 242 data.
    /// </summary>
    int PublishStep242WithData(string path);

    /// <summary>Rebuilds what changed, or every feature when <paramref name="force"/>; false when SOLIDWORKS reports it failed.</summary>
    bool Rebuild(bool force);

    /// <summary>The features with a rebuild error or warning (SOLIDWORKS' What's Wrong list), in tree order.</summary>
    System.Collections.Generic.IReadOnlyList<RebuildItem> WhatsWrong();

    /// <summary>Every feature in tree order from the first reference plane, each followed by its sub-features (see <see cref="FeatureTree"/>).</summary>
    System.Collections.Generic.IReadOnlyList<FeatureRecord> Features();

    /// <summary>How many solid bodies the part has.</summary>
    int SolidBodyCount();

    /// <summary>Mass properties in mm and g (Document, Bodies and Material left for the caller), or null when SOLIDWORKS gives none.</summary>
    ModelMassResult? Mass();

    /// <summary>The material's name, or null when none is set.</summary>
    string? Material();

    /// <summary>The box around the solid bodies, in mm: SOLIDWORKS' quick one, or the exact one from extreme points.</summary>
    Box3? BoundingBox(bool precise);

    /// <summary>Every face, edge or vertex of the part's bodies, solid and surface.</summary>
    System.Collections.Generic.IReadOnlyList<object> Topology(TopologyKind kind);

    /// <summary>The shortest distance from <paramref name="point"/> to a face, edge or vertex, in mm.</summary>
    double DistanceMm(object entity, Point3 point);

    /// <summary>How many items are selected now.</summary>
    int SelectionCount();

    /// <summary>The first <paramref name="max"/> selected items, in order: SOLIDWORKS' select type (swSelectType_e) and the object, when it gives one.</summary>
    System.Collections.Generic.IReadOnlyList<SelectedObject> Selection(int max);

    /// <summary>Clears the selection.</summary>
    void ClearSelection();

    /// <summary>Selects <paramref name="entity"/>, adding to the selection when <paramref name="append"/>; false when SOLIDWORKS refuses.</summary>
    bool Select(object entity, bool append);

    /// <summary>
    /// Adds <paramref name="entity"/> to the selection with <paramref name="mark"/>, as SOLIDWORKS' selection-based calls
    /// and the user's own marked selections need; false when SOLIDWORKS refuses or cannot select that kind of object.
    /// </summary>
    bool SelectMarked(object entity, int mark);

    /// <summary>Opens a new sketch on a plane or planar face for drawing (an operation's own; <see cref="ISketchEditor.Close"/> ends it).</summary>
    ISketchEditor NewSketch(object planeOrFace);

    /// <summary>Opens an existing sketch for drawing (an operation's own; <see cref="ISketchEditor.Close"/> ends it).</summary>
    ISketchEditor EditSketch(object sketch);

    /// <summary>Everything in a sketch: its segments, points, relations and dimensions, solve state, and where its plane is.</summary>
    SketchContents ReadSketch(object sketch);

    /// <summary>
    /// The full paths this document uses itself (not their own references), as it holds them in memory:
    /// IModelDoc2.GetDependencies2 with traverse off and no read-only info. With <paramref name="search"/> off, the paths
    /// it names; on, where SOLIDWORKS finds them (what it has loaded). file.references and file.where_used (design 1125).
    /// </summary>
    System.Collections.Generic.IReadOnlyList<string> DirectReferences(bool search);

    /// <summary>
    /// Its external references (in-context references, derived, base, mirrored and split parts, inserted parts), each
    /// with the feature that holds it: IModelDocExtension.ListExternalFileReferences2. Empty when it has none.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<ExternalFileReference> ExternalReferences();

    /// <summary>Opens a new 3D sketch for drawing (an operation's own; <see cref="ISketchEditor.Close"/> ends it).</summary>
    ISketchEditor NewSketch3d();

    /// <summary>
    /// The curves of an edge, of a face's outer loop, or of a sketch segment (of any sketch), in model space (mm), for
    /// the convert and offset checks; invalid_argument for anything else.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<SwAgent.AddIn.Core.ModelCurve> CurvesOf(object entity);

    /// <summary>A part's bodies, solid and surface, each with the faults IBody2.Check3 finds; empty for an assembly or drawing (file.import).</summary>
    System.Collections.Generic.IReadOnlyList<BodyCheck> BodyChecks();

    /// <summary>
    /// Brings the ASCII DXF at <paramref name="path"/> into a new sketch on <paramref name="planeOrFace"/>, read in
    /// <paramref name="units"/> with the DXF's origin at the sketch origin: IFeatureManager.InsertDwgOrDxfFile2 with
    /// IImportDxfDwgData set to import to this part (sketch.import_dxf). SOLIDWORKS 2027 SP0 ignored any other position
    /// (10.B live run), so an origin is applied by moving the DXF first (<see cref="SwAgent.AddIn.Core.DxfShift"/>). The new
    /// sketch feature, or null when SOLIDWORKS made none.
    /// </summary>
    object? InsertDxf(object planeOrFace, string path, DxfUnits units);

    /// <summary>
    /// Renames a sketch feature without opening it (sketch.import_dxf): IFeature.Name, read back. On SOLIDWORKS 2027 SP0
    /// EditSketch did not open the sketch InsertDwgOrDxfFile2 made (10.B live run). api_error when the name did not take.
    /// </summary>
    void RenameSketch(object sketch, string name);

    /// <summary>Every dimension of <paramref name="feature"/> (a feature or sketch), or of every feature in tree order when null.</summary>
    System.Collections.Generic.IReadOnlyList<DimensionRecord> Dimensions(object? feature);

    /// <summary>Sets a dimension (a <see cref="DimensionRecord.Dimension"/>) in the active configuration: mm, or degrees for an angle. Does not rebuild.</summary>
    void SetDimension(object dimension, double value);

    /// <summary>Deletes a feature (a sketch an operation made), and what it absorbed; throws when SOLIDWORKS does not.</summary>
    void DeleteFeature(object feature);

    /// <summary>
    /// Deletes a feature, with its children (the features built on it) only when <paramref name="children"/>, and the
    /// features it absorbed (its sketch) only when <paramref name="absorbed"/>; throws when SOLIDWORKS does not.
    /// </summary>
    void Delete(object feature, bool children, bool absorbed);

    /// <summary>Extrudes <paramref name="sketch"/>; the new feature, or null when SOLIDWORKS made none. Selects what it needs and clears the selection.</summary>
    object? Extrude(object sketch, ExtrudeSpec spec);

    /// <summary>Revolves <paramref name="sketch"/> about <see cref="RevolveSpec.Axis"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Revolve(object sketch, RevolveSpec spec);

    /// <summary>Sweeps <paramref name="profile"/> (a sketch) along <see cref="SweepSpec.Path"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Sweep(object profile, SweepSpec spec);

    /// <summary>Lofts through <see cref="LoftSpec.Profiles"/> in order; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Loft(LoftSpec spec);

    /// <summary>A rib from an open sketch (<see cref="RibSpec"/>); the new feature, or null when SOLIDWORKS made none.</summary>
    object? Rib(object sketch, RibSpec spec);

    /// <summary>A shell of <paramref name="thicknessMm"/> leaving <paramref name="facesToRemove"/> open; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Shell(System.Collections.Generic.IReadOnlyList<object> facesToRemove, double thicknessMm, bool outward);

    /// <summary>A neutral-plane draft (<see cref="DraftSpec"/>); the new feature, or null when SOLIDWORKS made none.</summary>
    object? Draft(DraftSpec spec);

    /// <summary>Hole Wizard holes at <see cref="HoleSpec.Points"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Hole(HoleSpec spec);

    /// <summary>A linear pattern of <see cref="LinearPatternSpec.Seeds"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? LinearPattern(LinearPatternSpec spec);

    /// <summary>How many instances a pattern or mirror feature has, the seed included, as SOLIDWORKS reads its definition back.</summary>
    int PatternInstances(object feature);

    /// <summary>A circular pattern of <see cref="CircularPatternSpec.Seeds"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? CircularPattern(CircularPatternSpec spec);

    /// <summary>A mirror of features or of the body (<see cref="MirrorSpec"/>); the new feature, or null when SOLIDWORKS made none.</summary>
    object? Mirror(MirrorSpec spec);

    /// <summary>Every configuration's name, in SOLIDWORKS' order.</summary>
    System.Collections.Generic.IReadOnlyList<string> ConfigurationNames();

    /// <summary>The active configuration's name.</summary>
    string ActiveConfiguration();

    /// <summary>Adds a configuration copied from the active one (SOLIDWORKS makes it active); false when SOLIDWORKS added none.</summary>
    bool AddConfiguration(string name);

    /// <summary>Makes a configuration active, rebuilding the part as it has it; false when SOLIDWORKS refused.</summary>
    bool ShowConfiguration(string name);

    /// <summary>Deletes a configuration that is not active; false when SOLIDWORKS refused.</summary>
    bool DeleteConfiguration(string name);

    /// <summary>
    /// The custom properties of the file (<paramref name="configuration"/> "") or of one configuration, in SOLIDWORKS'
    /// order: each as written and resolved (ICustomPropertyManager.Get2, which resolves links where Get5 does not) and
    /// typed (GetType2; double reads as number, equation and unknown as text). Design 1123, Custom properties.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<CustomPropertyFacts> CustomProperties(string configuration);

    /// <summary>
    /// Writes one custom property of the file ("") or a configuration: Set2 when it has the name with the same type,
    /// otherwise Add3 with delete-and-add, so the type changes. Null when SOLIDWORKS took it, else the name of the result
    /// code it gave (swCustomInfoSetResult_e or swCustomInfoAddResult_e).
    /// </summary>
    string? WriteCustomProperty(string configuration, string name, CustomPropertyType type, string value);

    /// <summary>Deletes one custom property (Delete2); null when deleted, else the swCustomInfoDeleteResult_e name.</summary>
    string? DeleteCustomProperty(string configuration, string name);

    /// <summary>
    /// A part configuration's material (IPartDoc.GetMaterialPropertyName2), its database named as material.list names it;
    /// null with none set, or for an assembly or drawing. Design 1123, Material.
    /// </summary>
    MaterialFacts? MaterialOf(string configuration);

    /// <summary>
    /// Sets a part configuration's material (IPartDoc.SetMaterialPropertyName2) from the database at
    /// <paramref name="databasePath"/>; <paramref name="name"/> "" removes it. It returns nothing: the caller reads back.
    /// </summary>
    void SetMaterial(string configuration, string databasePath, string name);

    /// <summary>
    /// Each solid body of the active configuration's geometry, with its material in <paramref name="configuration"/> as
    /// IBody2.GetMaterialPropertyName gives it ("" when it has none of its own) and its volume in mm³.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<BodyMaterialFacts> BodyMaterials(string configuration);

    /// <summary>
    /// Gives the named solid body its own material in a configuration (IBody2.SetMaterialProperty); <paramref name="name"/>
    /// "" removes its own. Null when SOLIDWORKS took it, "no_such_body", or the swBodyMaterialApplicationError_e name.
    /// </summary>
    string? SetBodyMaterial(string configuration, string body, string databasePath, string name);

    /// <summary>
    /// The target's own appearance in a configuration: SOLIDWORKS' nine MaterialPropertyValues (red, green, blue,
    /// ambient, diffuse, specular, shininess, transparency, emission, each 0 to 1); null when it has none of its own
    /// there. A body's is read in the active configuration only. Design 1123, Appearances; plan 9.D.
    /// </summary>
    double[]? OwnAppearance(AppearanceSubject subject, string configuration);

    /// <summary>
    /// What the target shows in a configuration: its own; else what is beneath it (a face its feature's, then its body's;
    /// a feature or body the part's; a component its file's); and the document its own, else its material's.
    /// </summary>
    double[] ShownAppearance(AppearanceSubject subject, string configuration);

    /// <summary>Gives the target these nine values as its own in the configurations named (a body: the active one). It returns nothing: the caller reads back.</summary>
    void SetAppearance(AppearanceSubject subject, System.Collections.Generic.IReadOnlyList<string> configurations, double[] values);

    /// <summary>Removes the target's own appearance in the configurations named (a body: the active one); false when SOLIDWORKS refused.</summary>
    bool ClearAppearance(AppearanceSubject subject, System.Collections.Generic.IReadOnlyList<string> configurations);

    /// <summary>
    /// Every body of a part, solid then surface, hidden ones included, as the Solid Bodies and Surface Bodies folders hold
    /// them, each measured now; empty for an assembly or drawing (design 1135, Bodies).
    /// </summary>
    System.Collections.Generic.IReadOnlyList<BodyFacts> ListBodies();

    /// <summary>How many surface bodies a part has and their total area, mm²; (0, 0) for an assembly or drawing. Cheap: every model change reads it.</summary>
    (int Count, double AreaMm2) SurfaceSummary();

    /// <summary>The faces, edges or vertices of one body (a <see cref="BodyFacts.Body"/>).</summary>
    System.Collections.Generic.IReadOnlyList<object> TopologyOf(object body, TopologyKind kind);

    /// <summary>
    /// What SOLIDWORKS' modeller gives for <paramref name="op"/> on temporary copies of the bodies (IBody2.Copy and
    /// Operations2), with no change to the part: the result's total volume and how many bodies it is; null when the modeller
    /// gives nothing (add: when the bodies do not make one).
    /// </summary>
    BooleanOutcome? TryBoolean(BodyBoolean op, object main, System.Collections.Generic.IReadOnlyList<object> tools);

    /// <summary>A Combine feature; null when SOLIDWORKS made none.</summary>
    object? Combine(BodyBoolean op, object main, System.Collections.Generic.IReadOnlyList<object> tools);

    /// <summary>A Move/Copy Body feature: a translation (mm) or a rotation, one of them; null when SOLIDWORKS made none.</summary>
    object? MoveCopy(System.Collections.Generic.IReadOnlyList<object> bodies, Vector3? translateMm, BodyRotation? rotate, bool copy);

    /// <summary>A Delete/Keep Body feature; null when SOLIDWORKS made none.</summary>
    object? DeleteBodies(System.Collections.Generic.IReadOnlyList<object> bodies, bool keep);

    /// <summary>A helix or spiral on a 2D sketch holding one circle (design 1135, Curves; plan 11.C); the new feature, or null when SOLIDWORKS made none.</summary>
    object? Helix(object sketch, HelixSpec spec);

    /// <summary>A curve through points in the part, mm, in order (closed: back to the first); the new feature, or null when SOLIDWORKS made none.</summary>
    object? CurveThroughPoints(System.Collections.Generic.IReadOnlyList<Point3> points, bool closed);

    /// <summary>A sketch projected onto faces, or (faces empty) onto another sketch; the new feature, or null when SOLIDWORKS made none.</summary>
    object? ProjectedCurve(object sketch, System.Collections.Generic.IReadOnlyList<object> faces, object? ontoSketch, bool reverse);

    /// <summary>Edges, sketch segments and curve features joined into one curve; the new feature, or null when SOLIDWORKS made none.</summary>
    object? CompositeCurve(System.Collections.Generic.IReadOnlyList<object> entities);

    /// <summary>
    /// The edges a curve feature is (a helix, projected, composite or through-points curve: SOLIDWORKS' IReferenceCurve),
    /// in its order; empty for any feature that is not a curve. <see cref="CurvesOf"/> measures each.
    /// </summary>
    System.Collections.Generic.IReadOnlyList<object> CurveEdges(object feature);

    /// <summary>The cylinder a circular edge bounds (its diameter, and whether it is a hole or a shaft), for a cosmetic thread; null when the edge is not a circle on a cylindrical face.</summary>
    ThreadSite? ThreadSiteOf(object edge);

    /// <summary>A cosmetic thread; the new feature, or null when SOLIDWORKS made none.</summary>
    object? CosmeticThread(CosmeticThreadSpec spec);

    /// <summary>What a cosmetic thread's definition reads back (ICosmeticThreadFeatureData); null when the feature is not one.</summary>
    CosmeticThreadFacts? ReadCosmeticThread(object feature);

    /// <summary>A surface extrude of a 2D sketch (design 1135, Surfaces; plan 11.D); the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceExtrude(object sketch, SurfaceExtrudeSpec spec);

    /// <summary>A surface revolve of a 2D sketch about <see cref="SurfaceRevolveSpec.Axis"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceRevolve(object sketch, SurfaceRevolveSpec spec);

    /// <summary>A surface sweep of a 2D sketch along <see cref="SurfaceSweepSpec.Path"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceSweep(object profile, SurfaceSweepSpec spec);

    /// <summary>A surface loft through <see cref="SurfaceLoftSpec.Profiles"/> in order; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceLoft(SurfaceLoftSpec spec);

    /// <summary>A planar surface from a 2D sketch's closed profile, or (sketch null) from edges closing one loop; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfacePlanar(object? sketch, System.Collections.Generic.IReadOnlyList<object> edges);

    /// <summary>The edges of a body (a <see cref="BodyFacts.Body"/>) that bound only one of its faces: a surface's boundary. <see cref="CurvesOf"/> and <see cref="DistanceMm"/> measure each.</summary>
    System.Collections.Generic.IReadOnlyList<object> OpenEdges(object body);

    /// <summary>An offset surface of faces (design 1135, Surfaces; plan 11.E), a copy at distance 0; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceOffset(System.Collections.Generic.IReadOnlyList<object> faces, double distanceMm, bool reverse);

    /// <summary>A knit of surface bodies (each a <see cref="BodyFacts.Body"/>), into a solid when asked; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceKnit(System.Collections.Generic.IReadOnlyList<object> bodies, SurfaceKnitSpec spec);

    /// <summary>A filled surface in the closed loop of <paramref name="edges"/>; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceFill(System.Collections.Generic.IReadOnlyList<object> edges, SurfaceFillSpec spec);

    /// <summary>A thicken of a surface body (a <see cref="BodyFacts.Body"/>) into solid; the new feature, or null when SOLIDWORKS made none.</summary>
    object? SurfaceThicken(object body, SurfaceThickenSpec spec);

    /// <summary>Whether the part is a weldment (IPartDoc.IsWeldment); false for anything else (design 1135, Weldments; plan 11.F).</summary>
    bool IsWeldment();

    /// <summary>Structural members of one profile along the groups' segments, making the part a weldment first when it is not; the new feature, or null when SOLIDWORKS made none.</summary>
    object? StructuralMember(StructuralMemberSpec spec);

    /// <summary>A trim/extend of members (each a <see cref="BodyFacts.Body"/>) to a boundary of faces, planes or bodies; the new feature, or null when SOLIDWORKS made none.</summary>
    object? WeldmentTrim(System.Collections.Generic.IReadOnlyList<object> members, System.Collections.Generic.IReadOnlyList<object> boundary, WeldmentTrimSpec spec);

    /// <summary>End caps on members' planar end faces; the new feature, or null when SOLIDWORKS made none.</summary>
    object? EndCap(System.Collections.Generic.IReadOnlyList<object> faces, EndCapSpec spec);

    /// <summary>A gusset between two planar faces; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Gusset(object face1, object face2, GussetSpec spec);

    /// <summary>What a weldment feature's definition reads back (mm and degrees); null for any other feature.</summary>
    WeldmentDefinition? ReadWeldment(object feature);

    /// <summary>The part's cut-list items in the Solid Bodies folder's order, SOLIDWORKS' cut list updated first when <paramref name="update"/>; empty when it has none.</summary>
    System.Collections.Generic.IReadOnlyList<CutListFacts> CutList(bool update);

    /// <summary>A cut-list item's custom properties (its folder's ICustomPropertyManager), each as written and resolved, as <see cref="CustomProperties"/> reads a file's.</summary>
    System.Collections.Generic.IReadOnlyList<CustomPropertyFacts> CutListItemProperties(string item);

    /// <summary>Writes one property of a cut-list item, as <see cref="WriteCustomProperty"/> does a file's; null when SOLIDWORKS took it, else its result's name.</summary>
    string? WriteCutListItemProperty(string item, string name, CustomPropertyType type, string value);

    /// <summary>Deletes one property of a cut-list item; null when SOLIDWORKS took it, else its result's name.</summary>
    string? DeleteCutListItemProperty(string item, string name);

    /// <summary>
    /// Every equation and global variable in the equation manager's order (IEquationMgr), each read in the active
    /// configuration, with the document's length unit, the equation manager's angle unit, and the external file the
    /// equations are linked to. Design 1123, Equations.
    /// </summary>
    EquationTable Equations();

    /// <summary>
    /// Adds an equation at <paramref name="index"/> (-1 at the end) without solving (IEquationMgr.Add3), in every
    /// configuration (null) or in those named. SOLIDWORKS' answer: the new index, or -1 when it refused.
    /// </summary>
    int AddEquation(int index, string text, System.Collections.Generic.IReadOnlyList<string>? configurations);

    /// <summary>
    /// Replaces the equation at <paramref name="index"/> in every configuration (null) or in those named
    /// (IEquationMgr.SetEquationAndConfigurationOption), without solving. SOLIDWORKS' answer as it gives it: -1 is a refusal.
    /// </summary>
    int SetEquation(int index, string text, System.Collections.Generic.IReadOnlyList<string>? configurations);

    /// <summary>Deletes the equation at <paramref name="index"/> (IEquationMgr.Delete). SOLIDWORKS' answer as it gives it; the caller reads back.</summary>
    int DeleteEquation(int index);

    /// <summary>Solves every equation (IEquationMgr.EvaluateAll), without rebuilding. SOLIDWORKS' answer as it gives it.</summary>
    int SolveEquations();

    /// <summary>
    /// The dimension with this full name (IModelDoc2.Parameter, which takes a component's dimension in an assembly):
    /// its value in mm, or degrees for an angle, in the active configuration (null) or in the one named, without
    /// activating it. Null when the document has no such dimension.
    /// </summary>
    DimensionReading? DimensionNamed(string fullName, string? configuration);

    /// <summary>A constant-radius fillet on these edges and faces; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Fillet(System.Collections.Generic.IReadOnlyList<object> edgesAndFaces, double radiusMm);

    /// <summary>A chamfer on these edges; the new feature, or null when SOLIDWORKS made none.</summary>
    object? Chamfer(System.Collections.Generic.IReadOnlyList<object> edges, ChamferSpec spec);

    /// <summary>A reference plane; the new plane feature, or null when SOLIDWORKS made none.</summary>
    object? Plane(PlaneSpec spec);

    /// <summary>A reference axis on the spec's references; the new axis feature, or null when SOLIDWORKS made none.</summary>
    object? Axis(RefSpec spec);

    /// <summary>A reference point on the spec's references; the new point feature, or null when SOLIDWORKS made none.</summary>
    object? Point(RefSpec spec);

    /// <summary>Suppresses or unsuppresses a feature in the active configuration, without rebuilding; false when SOLIDWORKS refuses.</summary>
    bool Suppress(object feature, bool suppressed);

    /// <summary>The names of the features built on <paramref name="feature"/> (IFeature.GetChildren), in SOLIDWORKS' order.</summary>
    System.Collections.Generic.IReadOnlyList<string> ChildrenOf(object feature);

    /// <summary>The shortest distance between two entities, mm, and the closest point on each (IModelDoc2.ClosestDistance); ApiError when SOLIDWORKS cannot measure them.</summary>
    double ClosestDistance(object a, object b, out Point3 onA, out Point3 onB);

    /// <summary>Opens a sketch for editing as the user's Edit Sketch does, and leaves it open (diag.edit_sketch); false when SOLIDWORKS did not open it.</summary>
    bool OpenForEditing(object sketch);

    /// <summary>Exits the sketch being edited, if any, as the user's Exit Sketch does (diag.edit_sketch).</summary>
    void ExitSketch();

    /// <summary>The faces <paramref name="feature"/> made.</summary>
    System.Collections.Generic.IReadOnlyList<object> FacesOf(object feature);

    /// <summary>The document's own IModelDoc2, for api.call's document target only (the escape hatch calls it by late binding).</summary>
    object ApiObject();

    /// <summary>The part's sheet metal (design 454).</summary>
    ISwSheetMetal SheetMetal { get; }

    /// <summary>The document's window: its view's camera and display, and SOLIDWORKS' picture of it (design 1125, Screenshots).</summary>
    ISwGraphics Graphics { get; }
}

/// <summary>One selected object as SOLIDWORKS reports it.</summary>
public sealed class SelectedObject
{
    public SelectedObject(int type, object? entity, int mark = 0)
    {
        Type = type;
        Entity = entity;
        Mark = mark;
    }

    /// <summary>swSelectType_e.</summary>
    public int Type { get; }

    public object? Entity { get; }

    /// <summary>The selection mark SOLIDWORKS holds for it (ISelectionMgr.GetSelectedObjectMark): 0 for a plain selection.</summary>
    public int Mark { get; }
}

/// <summary>A feature as the tree lists it.</summary>
public sealed class FeatureRecord
{
    public FeatureRecord(object feature, string name, string type, string? parent, bool suppressed, int errorCode, bool warning)
    {
        Feature = feature;
        Name = name;
        Type = type;
        Parent = parent;
        Suppressed = suppressed;
        ErrorCode = errorCode;
        Warning = warning;
    }

    /// <summary>SOLIDWORKS' feature object, for references.</summary>
    public object Feature { get; }
    public string Name { get; }
    public string Type { get; }
    public string? Parent { get; }
    public bool Suppressed { get; }

    /// <summary>IFeature.GetErrorCode2: 0 when it rebuilt cleanly.</summary>
    public int ErrorCode { get; }
    public bool Warning { get; }
}

/// <summary>What a save reported: whether SOLIDWORKS said it succeeded, and its error and warning flags.</summary>
public sealed class SaveOutcome
{
    public SaveOutcome(bool saved, int errors, int warnings)
    {
        Saved = saved;
        Errors = errors;
        Warnings = warnings;
    }

    public bool Saved { get; }
    public int Errors { get; }
    public int Warnings { get; }
}

/// <summary>What opening a file reported: the document (null when it did not open), and SOLIDWORKS' error and warning flags.</summary>
public sealed class OpenOutcome
{
    public OpenOutcome(ISwDocument? document, int errors, int warnings)
    {
        Document = document;
        Errors = errors;
        Warnings = warnings;
    }

    public ISwDocument? Document { get; }
    public int Errors { get; }
    public int Warnings { get; }
}

/// <summary>A custom property as SOLIDWORKS holds it: its name, type, value as written and value as resolved.</summary>
public sealed class CustomPropertyFacts
{
    public CustomPropertyFacts(string name, CustomPropertyType type, string value, string resolved)
    {
        Name = name;
        Type = type;
        Value = value;
        Resolved = resolved;
    }

    public string Name { get; }

    public CustomPropertyType Type { get; }

    public string Value { get; }

    public string Resolved { get; }
}

/// <summary>A material as SOLIDWORKS names it: its name and its database's name (the .sldmat's file name without the extension).</summary>
public sealed class MaterialFacts
{
    public MaterialFacts(string name, string database)
    {
        Name = name;
        Database = database;
    }

    public string Name { get; }

    public string Database { get; }
}

/// <summary>A solid body's material in one configuration ("" when it has none of its own), and its volume in mm³.</summary>
public sealed class BodyMaterialFacts
{
    public BodyMaterialFacts(string body, string material, string database, double volumeMm3)
    {
        Body = body;
        Material = material;
        Database = database;
        VolumeMm3 = volumeMm3;
    }

    public string Body { get; }

    public string Material { get; }

    public string Database { get; }

    public double VolumeMm3 { get; }
}

/// <summary>A body as the body seams read it: SOLIDWORKS' body object and its measurements, mm, mm² and mm³ (design 1135, Bodies).</summary>
public sealed class BodyFacts
{
    public BodyFacts(object body, string name, BodyKind kind, int faces, double volumeMm3, double areaMm2, Point3 centroid, Box3? box, bool hidden, string? cutListItem)
    {
        Body = body;
        Name = name;
        Kind = kind;
        Faces = faces;
        VolumeMm3 = volumeMm3;
        AreaMm2 = areaMm2;
        Centroid = centroid;
        Box = box;
        Hidden = hidden;
        CutListItem = cutListItem;
    }

    public object Body { get; }
    public string Name { get; }
    public BodyKind Kind { get; }
    public int Faces { get; }

    /// <summary>0 for a surface body.</summary>
    public double VolumeMm3 { get; }
    public double AreaMm2 { get; }
    public Point3 Centroid { get; }
    public Box3? Box { get; }
    public bool Hidden { get; }
    public string? CutListItem { get; }

    /// <summary>What the body checks compare: volume for a solid, area for a surface.</summary>
    public Core.BodySignature Signature => new Core.BodySignature(Kind, Kind == BodyKind.Solid ? VolumeMm3 : AreaMm2, Centroid);
}

/// <summary>A cut-list item as ISwDocument.CutList reads it: its folder feature (for references), name and bodies' names.</summary>
public sealed class CutListFacts
{
    public CutListFacts(object feature, string name, System.Collections.Generic.IReadOnlyList<string> bodies)
    {
        Feature = feature;
        Name = name;
        Bodies = bodies;
    }

    public object Feature { get; }
    public string Name { get; }
    public System.Collections.Generic.IReadOnlyList<string> Bodies { get; }
}

/// <summary>
/// What a weldment feature's definition reads back (plan 11.F), mm and degrees. Numbers: rotation_deg (a member);
/// thickness_mm, inset_mm (an end cap); thickness_mm, d1_mm, d2_mm (a gusset). Texts: profile, configuration, corner
/// (a member); corner (a trim); shape (a gusset).
/// </summary>
public sealed class WeldmentDefinition
{
    public System.Collections.Generic.Dictionary<string, double> Numbers { get; } = new System.Collections.Generic.Dictionary<string, double>(System.StringComparer.Ordinal);
    public System.Collections.Generic.Dictionary<string, string> Texts { get; } = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
}

/// <summary>What the modeller gave for a boolean on temporary bodies: the total volume, mm³, and how many bodies.</summary>
public sealed class BooleanOutcome
{
    public BooleanOutcome(double volumeMm3, int pieces)
    {
        VolumeMm3 = volumeMm3;
        Pieces = pieces;
    }

    public double VolumeMm3 { get; }
    public int Pieces { get; }
}

/// <summary>An equation as the equation manager holds it, read in the active configuration (design 1123, Equations).</summary>
public sealed class EquationFacts
{
    public EquationFacts(int index, string text, bool globalVariable, double? value, bool allConfigurations, bool suppressed, string? error)
    {
        Index = index;
        Text = text;
        GlobalVariable = globalVariable;
        Value = value;
        AllConfigurations = allConfigurations;
        Suppressed = suppressed;
        Error = error;
    }

    public int Index { get; }

    public string Text { get; }

    public bool GlobalVariable { get; }

    /// <summary>IEquationMgr.Value: what it evaluates to, bare, in the document's units; null when SOLIDWORKS gives none.</summary>
    public double? Value { get; }

    /// <summary>True when it applies in every configuration (swAllConfiguration).</summary>
    public bool AllConfigurations { get; }

    /// <summary>True when it does not apply in the active configuration.</summary>
    public bool Suppressed { get; }

    /// <summary>Why SOLIDWORKS cannot solve it, or null.</summary>
    public string? Error { get; }
}

/// <summary>A document's equations, and the units their bare numbers are read in.</summary>
public sealed class EquationTable
{
    public EquationTable(System.Collections.Generic.IReadOnlyList<EquationFacts> equations, string lengthUnit, string angleUnit, string? linkedFile)
    {
        Equations = equations;
        LengthUnit = lengthUnit;
        AngleUnit = angleUnit;
        LinkedFile = linkedFile;
    }

    public System.Collections.Generic.IReadOnlyList<EquationFacts> Equations { get; }

    /// <summary>mm, cm, m, in, ft, ft_in, angstrom, nm, um, mil or uin.</summary>
    public string LengthUnit { get; }

    /// <summary>deg or rad.</summary>
    public string AngleUnit { get; }

    /// <summary>The external file the equations are linked to, or null.</summary>
    public string? LinkedFile { get; }
}

/// <summary>A dimension's value in mm, or degrees for an angle.</summary>
public sealed class DimensionReading
{
    public DimensionReading(double value, bool angle)
    {
        Value = value;
        Angle = angle;
    }

    public double Value { get; }

    public bool Angle { get; }
}

/// <summary>
/// What an appearance belongs to (design 1123, Appearances; plan 9.D): the document itself, a solid body by name, or a
/// feature, face or component object of the document.
/// </summary>
public sealed class AppearanceSubject
{
    /// <summary>The part or assembly itself.</summary>
    public static readonly AppearanceSubject Document = new AppearanceSubject(AppearanceTargetKind.Document, "", null);

    public AppearanceSubject(AppearanceTargetKind kind, string name, object? entity)
    {
        Kind = kind;
        Name = name;
        Entity = entity;
    }

    public AppearanceTargetKind Kind { get; }

    /// <summary>A body's, feature's or component's name; for a face, the feature that made it; "" for the document.</summary>
    public string Name { get; }

    /// <summary>The feature, face or component; null for the document, and for a body, which is found by name when it is read or written.</summary>
    public object? Entity { get; }
}

/// <summary>The cylinder a circular edge bounds: its diameter, mm, and whether it is a hole (material outside it) or a shaft.</summary>
public sealed class ThreadSite
{
    public ThreadSite(double diameterMm, bool hole)
    {
        DiameterMm = diameterMm;
        Hole = hole;
    }

    public double DiameterMm { get; }
    public bool Hole { get; }
}

/// <summary>A cosmetic thread as its definition reads back: standard (null for none), size, end, depth and diameter, mm.</summary>
public sealed class CosmeticThreadFacts
{
    public CosmeticThreadFacts(HoleStandard? standard, string? size, ThreadEnd end, double depthMm, double diameterMm)
    {
        Standard = standard;
        Size = size;
        End = end;
        DepthMm = depthMm;
        DiameterMm = diameterMm;
    }

    public HoleStandard? Standard { get; }
    public string? Size { get; }
    public ThreadEnd End { get; }
    public double DepthMm { get; }
    public double DiameterMm { get; }
}
