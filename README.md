# solidworks-mcp

Lets an AI agent drive SOLIDWORKS through the [Model Context Protocol](https://modelcontextprotocol.io). It has three parts:

- **`SwAgent.AddIn`** runs inside SOLIDWORKS (.NET Framework 4.8). It serves JSON-RPC on `\\.\pipe\solidworks-mcp-<pid>` and runs every request on SOLIDWORKS' UI thread.
- **`SwAgent.Client`** is the one library that talks to that pipe.
- **`swmcp`** is the MCP server (`swmcp serve`, the default) and the command line (`swmcp call`, `swmcp addin ...`).

It offers these tools:

- `sw_status` says what SOLIDWORKS is doing: whether it runs, what the add-in is running and has queued, any open dialog, the open documents and, when SOLIDWORKS is idle, the active document. It always answers, even while SOLIDWORKS is busy, stopped in a dialog, starting or absent.
- `sw_dialog_respond` presses a button on the modal dialog SOLIDWORKS is showing.
- `sw_events` returns what happened since a cursor: documents opened, saved, closed and changed, the user's selection, dialogs, and the late outcomes of operations.
- `sw_reconnect` connects again, to a named SOLIDWORKS when several run.
- Documents: `sw_document_new` (a part, an assembly or a drawing from your default template, saved at once when given a path), `sw_document_open`, `sw_document_save`, `sw_document_save_as`, `sw_document_close`, `sw_document_pack_and_go` (copies a saved document with everything it uses into a folder; see Pack and Go) and `sw_document_rebuild`.
- Inspection of parts: `sw_model_tree`, `sw_model_mass`, `sw_model_bounding_box`, `sw_model_rebuild_status` and `sw_model_find`.
- Custom properties: `sw_property_list`, `sw_property_set` and `sw_property_delete` read and write the typed custom properties of parts, assemblies and drawings, the file's own and each configuration's. See **Custom properties**.
- Materials: `sw_material_list` lists the materials of SOLIDWORKS' material databases with their densities, `sw_material_get` reads a part's material per configuration and per body, and `sw_material_set` sets it, checked by the mass it gives. See **Materials**.
- Equations: `sw_equation_list` lists a part's or an assembly's equations and global variables with what they evaluate to, `sw_equation_set` adds or changes them in every configuration or in those named, and `sw_equation_delete` deletes them. Each change is checked by the dimensions it drives. See **Equations**.
- Appearances: `sw_appearance_list` reads the colour and transparency of a part or assembly and of each body, feature, face or component with its own, `sw_appearance_set` sets them per configuration, and `sw_appearance_clear` removes them. See **Appearances**.
- Bodies: `sw_body_list` lists a part's solid and surface bodies with references, volumes and centres; `sw_body_combine` (add, subtract, common), `sw_body_move_copy` and `sw_body_delete` change them, each checked by the bodies' measured volumes and centres. Extrudes, revolves, sweeps and lofts take `bodies`, the bodies they act on. See **Bodies**.
- Curves: `sw_curve_helix` (helices and spirals), `sw_curve_through_points`, `sw_curve_projected` and `sw_curve_composite`, each checked by measuring the curve; sweeps take curves as paths and guides, lofts as guides. `sw_feature_cosmetic_thread` threads holes and shafts by ISO or ANSI metric size. See **Curves**.
- Surfaces: `sw_surface_extrude`, `sw_surface_revolve`, `sw_surface_sweep`, `sw_surface_loft` and `sw_surface_planar` make surfaces from sketches (a planar one from edges too), each checked by its area and its open edges, with the solid bodies left as they were; `sw_surface_offset`, `sw_surface_knit`, `sw_surface_fill` and `sw_surface_thicken` edit them, knitting or thickening them into solids. See **Surfaces**.
- Weldments: `sw_weldment_profiles` lists SOLIDWORKS' weldment profiles with their areas; `sw_weldment_structural_member` builds members along straight sketch segments, checked against each profile's area; `sw_weldment_trim_extend`, `sw_weldment_end_cap` and `sw_weldment_gusset` finish them; `sw_weldment_cut_list` reads the cut list, and `sw_property_*` write its items' properties. See **Weldments**.
- Assemblies: `sw_assembly_insert` puts a part or subassembly in as a component, `sw_assembly_components` lists them with their placement and state, `sw_component_place` moves one, `sw_component_set` fixes, floats, suppresses, resolves, hides it or changes its configuration, and `sw_component_delete` deletes components (and component patterns). `sw_model_find`, `sw_model_measure`, `sw_model_mass`, `sw_model_bounding_box`, `sw_model_rebuild_status`, `sw_selection_get` and the configuration tools take assemblies too. See **Assemblies**.
- `sw_selection_get` reads what is selected in a part.
- Sketches: `sw_sketch_create` draws a whole sketch in one call (lines, centerlines, arcs, circles, rectangles, polygons, slots, splines and points, then relations, then named driving dimensions), `sw_sketch_read` reads one back and `sw_sketch_modify` adds to or removes from one.
- Dimensions: `sw_model_dimensions` lists them and `sw_dimension_set` changes a driving one.
- Features: `sw_feature_extrude` (a boss or a cut, blind, through all, up to next, up to a vertex or surface, or mid-plane, with an optional draft, second direction and thin wall), `sw_feature_revolve`, `sw_feature_fillet` (constant radius, on edges or faces), `sw_feature_chamfer` (distance and angle, or two distances), `sw_feature_suppress` and `sw_feature_delete`.
- More features: `sw_feature_sweep` (a profile along a path, with guide curves), `sw_feature_loft` (through two or more profiles, with guide curves), `sw_feature_rib`, `sw_feature_shell`, `sw_feature_draft` (about a neutral plane), `sw_feature_hole` (Hole Wizard: simple, counterbore, countersink and tapped holes to ISO or ANSI metric, at points on a face), `sw_feature_linear_pattern` and `sw_feature_circular_pattern` (of features, or of faces as a geometry pattern), and `sw_feature_mirror` (features, or the whole body).
- Configurations: `sw_configuration_list`, `sw_configuration_add` and `sw_configuration_activate`. `sw_feature_suppress` and `sw_dimension_set` act in the active configuration.
- Reference geometry: `sw_refgeom_plane` (offset, angle, three points, parallel through a point, normal to a curve), `sw_refgeom_axis` and `sw_refgeom_point`.
- `sw_model_measure` gives the distance, closest points, centre distance and angle between two faces, edges, vertices, planes, axes or points.
- `sw_export_part` writes a copy of a part as STEP (AP214 or AP242), Parasolid (`.x_t`), binary STL or 3MF.
- Sheet metal: `sw_sheetmetal_base_flange` starts a sheet-metal part from a sketch, `sw_sheetmetal_set_parameters` changes its thickness, bend radius, bend allowance and relief, and `sw_sheetmetal_read` reads it as a sheet-metal designer does (every bend, and the flat size). `sw_sheetmetal_edge_flange`, `sw_sheetmetal_miter_flange`, `sw_sheetmetal_hem` and `sw_sheetmetal_sketched_bend` add flanges, hems and bends; `sw_sheetmetal_flatten` flattens and folds the part; `sw_sheetmetal_unfold` and `sw_sheetmetal_fold` unfold chosen bends to cut across them; `sw_sheetmetal_convert` turns an L or U solid into sheet metal. `sw_export_flat_pattern` writes the flat pattern as DXF or DWG for the shop. See **Sheet metal**.
- Mates: `sw_mate_add` (coincident, parallel, perpendicular, tangent, concentric, lock, distance and angle), `sw_mate_edit`, `sw_mate_delete` and `sw_mate_list`. Each new or edited mate is checked by measuring the geometry it constrains, and rolled back with every moved component put back when it does not hold. `sw_assembly_dof` gives each component's constrained state (fixed, fully, under or over defined). **Known gap:** it does not report free motion for a component with mates, because SOLIDWORKS' `GetRemainingDOFs` answers `unavailable` for every mated component (2026 SP4 and 2027 SP0). Counts are given only for fixed, fully defined and unmated components, and `note` says so otherwise.
- Component patterns: `sw_component_linear_pattern`, `sw_component_circular_pattern` and `sw_component_feature_pattern` (one fastener onto every hole of a part's pattern or Hole Wizard feature). Each instance is checked where it landed, and the pattern is deleted again when one is off. `sw_component_delete` deletes a pattern by its name or reference, and refuses its seed or a single instance on their own.
- `sw_assembly_interference` lists each pair of components that overlap, with the volume (mm³) and box of the overlap; touching faces count only when asked. SOLIDWORKS' interference session is always closed. The check changes nothing in the model, but on SOLIDWORKS (2026 SP4 and 2027 SP0) the session can mark a saved assembly as having unsaved changes, and the API cannot clear that flag: the result then says `marked_dirty: true`, and the assembly is not saved behind you. Since the flag then no longer shows a change, the add-in compares where every component is and the mate count before and after, and fails `document_unchanged` if any moved. Save it with `sw_document_save`, or close it with `discard: true`, if you want it clean. An assembly that already had unsaved changes keeps them and is not marked.
- Exploded views: `sw_explode_create` makes a whole exploded view in one call, each step checked where it moved its components; `sw_explode_list`, `sw_explode_show` (explode or collapse) and `sw_explode_delete` (which empties a view: see **Assemblies** for what SOLIDWORKS allows).
- `sw_export_assembly` writes a copy of an assembly as STEP, Parasolid, STL (one file) or 3MF.
- Drawings: `sw_drawing_read` reads a drawing as a drafter does; `sw_sheet_add`, `sw_sheet_set`, `sw_sheet_activate` and `sw_sheet_delete` manage its sheets; `sw_view_create`, `sw_view_project`, `sw_view_section`, `sw_view_detail`, `sw_view_flat_pattern`, `sw_view_set` and `sw_view_delete` place and change views, and `sw_view_entities` lists what a view shows; `sw_annotation_import`, `sw_annotation_dimension`, `sw_annotation_note`, `sw_annotation_centre_marks`, `sw_annotation_centre_lines`, `sw_annotation_datum`, `sw_annotation_gtol`, `sw_annotation_balloons`, `sw_annotation_list`, `sw_annotation_set` and `sw_annotation_delete` annotate it; `sw_table_bom`, `sw_table_revision`, `sw_table_add_revision`, `sw_table_hole`, `sw_table_read` and `sw_table_delete` make and read bills of materials, revision tables and hole tables; `sw_property_set` fills the title block through the drawing's custom properties (`sw_drawing_properties` still does, and is deprecated); and `sw_export_drawing` writes its sheets as PDF, DXF or DWG. See **Drawings**.
- `sw_document_screenshot` takes a PNG picture of a part, an assembly or a drawing sheet and returns it to the agent as an image, so it can see what it built. See **Screenshots**.
- `sw_file_import` imports a STEP or IGES file as a new part or assembly, and `sw_sketch_import_dxf` brings a DXF profile into a sketch; each is checked against what the file holds. See **Import**.
- `sw_file_references` lists the files a document or a file on disk uses, each found, substituted or missing, and `sw_file_where_used` finds the assemblies, drawings and parts in given folders that use a file. Both only read. See **References and where-used**.
- `sw_api_call`, the escape hatch, calls any member of SOLIDWORKS' API the other tools do not cover yet. It can be turned off (see **The escape hatch**).

There is one tool per add-in operation, named `sw_` and the operation with underscores (`document.save_as` is `sw_document_save_as`).

Lengths are millimetres and angles degrees everywhere except in `sw_api_call`, which speaks SOLIDWORKS' own metres and radians.

### References

Faces, edges, vertices, bodies, features, planes, sketches, sketch entities and dimensions are named by references: strings such as `r1.face.AQAAAB…`, given in results (`sw_model_find`, `sw_model_tree`, `sw_selection_get`, `sw_sketch_create`, `sw_body_list`). The part after `r1.` says what kind of thing it names; the rest is opaque. A reference survives rebuilds, saving under a new name, and closing and opening the part again. When the thing it named is gone (deleted, suppressed, or in another part), the operation answers `reference_unresolved` with what the thing was, and never picks something nearby instead. Feature names (`Boss-Extrude1`) work too, and `front`, `top`, `right` and `origin` name the template's own planes and origin in any language.

### Changing a part

Every tool that changes a part (the sketch, dimension, feature, reference geometry and sheet-metal tools) works the same way:

- It does not start while you are editing a sketch in the part or have a command's PropertyManager open: it answers `busy` with `user_editing` and changes nothing. It never closes your sketch or command. A command open anywhere in SOLIDWORKS counts, not only one in that part: SOLIDWORKS reports the open command for the whole application.
- It checks its own result against what was asked, by the part's geometry rather than SOLIDWORKS' return value (a sketch holds what was drawn, every dimension reads back at its value, nothing new fails to rebuild), and if anything is wrong it takes the change back, so the part is as it was. If taking it back fails too, it says so (`rollback_failed`) and leaves the part open with its changes for you to look at.
- It returns the evidence: what it made and edited, the part's rebuild errors, and its volume and body count before and after.

### Sketches

`sw_sketch_create` draws, relates and dimensions a whole sketch and closes it in one call, so SOLIDWORKS is never left editing a sketch between calls. Each entity has the agent's own short id; relations and dimensions name entities by id, with `.start`, `.end` or `.center` for their points (`l1.end`), a rectangle's sides as `.bottom`, `.right`, `.top` and `.left`, `origin` for the sketch's origin, or a reference to one of the part's edges or vertices. Coordinates are millimetres in the sketch's own plane; the result says where that plane is in the part. An under-defined sketch is allowed and reported; an over-defined one is taken back.

#### 3D sketches, converts and offsets

- `sw_sketch_create_3d` draws a 3D sketch in one call: lines, centerlines, splines and points anywhere in the part
  (mm), with relations (coincident, tangent, parallel, perpendicular, equal, midpoint, collinear, fix, along_x,
  along_y, along_z, on_plane) and dimensions (a line's length, the distance between two points, the angle between two
  lines). Every point must land where it was asked, to 1e-6 mm, or the sketch is rolled back. Arcs, rectangles and
  the other planar shapes need a 2D sketch.
- `sw_sketch_read` reads a 3D sketch with `three_d: true` and its coordinates in the part (`start3`, `end3`,
  `center3`, `at3`); `sw_sketch_modify` adds `lines3`, `center_lines3`, `splines3` and `points3` to one.
- `converts` in `sw_sketch_create`, `sw_sketch_modify` and `sw_sketch_create_3d` bring the part's edges, faces' outer
  loops and other sketches' entities into a sketch (projected onto a 2D sketch's plane), checked by length.
- `offsets` in 2D sketches offset those, or the sketch's own entities, by a distance: chained, no caps. Each segment's
  middle must lie at the distance from what it offset, and no end nearer. A positive distance goes outside a closed
  loop; `reverse` goes inside. A face is offset by converting it first, then offsetting what the convert made.
- Relations and dimensions name what a convert or offset made as `id.1`, `id.2` … in the order of its references in
  the result.
- A 3D sketch can be `sw_feature_sweep`'s path or guide and `sw_feature_loft`'s guide, never a profile.
- `on_plane` is SOLIDWORKS' coincident relation between the entity and the plane or face: SOLIDWORKS 2027 adds no
  separate on-plane relation through its API, so `sw_sketch_read` reads it back as `coincident`.
- On SOLIDWORKS 2027, closing a 3D sketch with the 3D-sketch command a second time crashed SOLIDWORKS. The add-in
  closes every sketch with the ordinary sketch command, so avoid that call through the escape hatch (`sw_api_call`)
  as well.

### Features

Each feature tool checks the geometry it made, as well as the checks every change makes:

- Extrudes and revolves: the part's volume grows (boss) or shrinks (cut). A blind or mid-plane boss without draft on a part with no body yet must add exactly the profile's area times its depth, and a boss revolved about a line in its own sketch exactly Pappus' volume (angle × area × the centroid's distance from the axis). Profiles of lines and circles are measured; arcs and splines get the sign check only.
- Fillets and chamfers: every edge named is gone afterwards (its reference no longer resolves), the feature made a face for each, and the volume changed.
- Reference planes, axes and points: they are where the request put them (a plane's normal and offset, the angle to its plane, the points on it; an axis on its planes' line or its cylinder's axis; a point at a circle's centre or on its edges), and the volume is unchanged.
- Sweeps and lofts: the part has a body and its volume grew (boss) or shrank (cut); a boss swept along one straight line on an empty part must be exactly the profile's area times the line's length along the profile's normal.
- Ribs grow the part; shells open the faces named (their references no longer resolve) and shrink the part (inward) or grow it (outward); a draft leaves every face it tilted at 90° less the draft angle to the neutral plane's normal.
- Hole Wizard holes: the add-in sketches a point at each position on the face first; afterwards there must be one hole (a cylinder, or a counterbore's or countersink's coaxial cylinders) on each position's axis, and the part shrank. Sizes are the Hole Wizard's own names (`M5`, `Ø5.0`).
- Cosmetic threads: `sw_feature_cosmetic_thread` puts a thread on a hole or a shaft at a circular edge, by ISO or ANSI metric size (`M8x1.25`, or `M8` for the coarse pitch), or by its other diameter. A hole must be the size's tap drill and a shaft its major diameter, to 0.01 mm (M8x1.25: a 6.8 mm hole, an 8 mm shaft); otherwise the request is refused naming the size the cylinder fits, or the nearest. The thread must read back with the standard, size, end and depth asked. Sizes are the ISO 261 coarse sizes from M1.6 to M36 and the common fine ones.
- Patterns and mirrors: a pattern has the instances asked, and the volume changed by the seeds' own volume once for each new instance (a face pattern: only that it changed). The add-in measures the seeds by suppressing them for a moment and putting them back before it makes the pattern; it skips that, and checks only that the volume changed, when another feature is built on a seed. An instance that runs off the part or into another changes the volume by a different amount, and the pattern is taken back. A mirrored body must grow the part and at most double it.
- Configurations: the configuration added or activated is the active one afterwards; otherwise the one before is active again.
- `sw_feature_suppress` checks each feature reads as asked after the rebuild, and puts them back otherwise. `sw_feature_delete` refuses a feature that others are built on (at any depth) unless `children: delete`, and a deleted feature cannot be made again, so a check that fails afterwards is `rollback_failed`.

A feature SOLIDWORKS does not make (a fillet too big for its edge, a cut that misses the part) answers `operation_failed` with SOLIDWORKS' rebuild errors, and nothing is left of it. The sketch an extrude or revolve used is kept.

### Sheet metal

A sheet-metal part is a part with a `Sheet-Metal` feature: `sw_sheetmetal_base_flange` makes one from a sketch, and `sw_sheetmetal_convert` from a solid of constant thickness. The sheet-metal tools answer `wrong_document_type` (with `needs: sheet_metal`) on any other part. A part has one sheet-metal body: its thickness belongs to the part, so a second base flange or a convert on a sheet-metal part is refused.

- **Folded to change.** Flanges, hems, bends, convert and parameter changes refuse a flattened part (`invalid_argument`); fold it with `sw_sheetmetal_flatten {flat: false}` first. Nothing is folded or flattened on the agent's behalf. `sw_feature_extrude` cuts work in either state.
- **Checked by the bend arithmetic.** A bend of angle θ, inner radius R and thickness T holds `w · θ/2 · ((R+T)² − R²)` of material folded and develops to the bend allowance `θ · (R + K·T)` flat (or the allowance or deduction given). Every flange, hem and bend is checked against the volume, box and bend count that gives, and flattening must change the volume by exactly `Σ w · T · (BA − θ·(R + T/2))`, which is nothing at K = 0.5. A hem's volume is checked within a band, not exactly.
- **Bend allowance** is a K-factor, an allowance or a deduction, exactly one of them. It is written into each flange where SOLIDWORKS does not carry the part's default to it. Bend tables and gauge tables are not read.
- **Flattening** is the `Flat-Pattern` feature's suppression, and `sw_sheetmetal_read` reports the state from it. The flat size is the cut list's `Bounding Box Length` and `Width`, which SOLIDWORKS rounds to the part's display precision (136.57 for 136.5664).
- **Unfold, cut and fold.** `sw_sheetmetal_unfold` unfolds the bends named with a fixed face kept put, a cut is made with `sw_feature_extrude`, and `sw_sheetmetal_fold` folds them back. A cut may reach past a bend into the side that turns on SOLIDWORKS 2027 (2026 SP4 made no Fold there); a hole folded in a bend lands a fraction of a cubic millimetre off the bend arithmetic (0.755 mm³ for a 4 mm hole), and the fold's checks allow for it. A Fold SOLIDWORKS does not make answers `operation_failed` and changes nothing.
- **Hems** are closed or open. Teardrop and rolled hems are refused (`invalid_argument` at `kind`). SOLIDWORKS 2027 SP0 makes no teardrop hem through its API, though it does by hand. It does make a rolled one, and a later release adds it (#42).

`sw_export_flat_pattern` writes the flat pattern as DXF or DWG, with the bend lines unless `bend_lines: false`, and the part's visible sketches only with `sketches: true`. The part must be saved to disk: a part never saved is refused before SOLIDWORKS is asked (`invalid_argument`; save it with `sw_document_save_as` first), because SOLIDWORKS then opens a Save As box that waits for you. A part with unsaved changes is exported as it is now. The part need not be flattened, and keeps its state and path. On SOLIDWORKS 2027 SP0, as on 2026 SP4, every export marks a saved part as having unsaved changes: `ExportToDWG2` writing a DXF, `ExportFlatPatternView` writing a DXF, and either writing a DWG. The API cannot clear that flag, so the result says `marked_dirty: true` and the part is not saved behind you. Since the flag then no longer shows a change, the part's volume, bend count and cut-list flat size are measured before and after the call, and the export fails `document_unchanged` if any of them moved. Save it with `sw_document_save` if you want it clean. A part that already had unsaved changes keeps them and is not marked. On a part with unsaved changes only `ExportToDWG2` is asked: it writes the part as it is now, where `ExportFlatPatternView` wrote the saved base alone. With bend lines or sketches the add-in asks SOLIDWORKS with `ExportToDWG2` first: on SOLIDWORKS 2027 SP0, as on 2026 SP4, `ExportFlatPatternView` draws no bend lines even when asked, so it is tried only after `ExportToDWG2` writes nothing, and its file then fails the bend-line check. Without either, `ExportFlatPatternView` is asked first and `ExportToDWG2` after it. The result says which wrote it. The file is then checked on disk: a DXF must parse, the extents of its entities must be the flat size from the cut list within 0.01 mm beyond the cut list's rounding (the header's `$EXTMIN`/`$EXTMAX` is reported, not compared: `ExportFlatPatternView` writes the drawing sheet there), and it must hold a bend line for each bend when bend lines were asked for, and none when they were not. Bend lines are found by their geometry, not their layer (SOLIDWORKS 2027 SP0, as 2026 SP4, draws them on layer 0, like the outline): a line that stands on its own, outside the chain of the outline and its cut-outs. A visible sketch's free lines look the same, so with `sketches: true` and `bend_lines: false` the count is reported, not checked. A DWG must start with its `AC10xx` version and be at least 1 KB; its extents are not read. `sw_view_flat_pattern` puts the same flat pattern on a drawing sheet as a view, checked against the same flat size with one bend line per bend; SOLIDWORKS adds a derived configuration (…SM-FLAT-PATTERN) to the part to draw it, which the result lists in `configurations_added`. When that marks a saved part as having unsaved changes, the result says `marked_dirty: true`, the part's volume, bends and flat size are measured unchanged, and the part is not saved behind you.

### Assemblies

An assembly is changed the way a part is (see **Changing a part**): a change does not start while you edit a sketch, have a command open, or edit a component in the assembly's context (`busy`, `user_editing`); it is checked against the geometry; and a change that does not hold is taken back. Solving moves components a change never named, so every change records where every component was, and taking it back puts back every one that moved. The evidence lists what moved, from where to where, and each touched component's constrained state.

Components are named by reference (`r1.component.…`) or by name (`bracket-1`, and `sub-1/pin-1` inside a subassembly). Faces, edges, planes and axes of a component are named in the assembly three ways, all resolving to the same entity:

- an **assembly reference** from `sw_model_find` with `component` (or from `sw_selection_get`), which resolves only in that assembly;
- **`{component, entity}`**: a reference issued in the component's own part, with the component it is in, so "the hole I just made" in the part needs no new lookup;
- **`name@component`**: `front@bracket-1`, `Axis1@sub-1/pin-1`, `Boss-Extrude1@bracket-1`. `front`, `top`, `right` and `origin` alone are the assembly's own.

A suppressed, lightweight or missing component's entity answers `reference_unresolved` with `component_suppressed`, `component_lightweight` or `component_missing`, never a nearby entity. `sw_document_open` lists the component files that are not there in `missing`. SOLIDWORKS 2027 then asks to locate them (2026 SP4 did not); the add-in cancels that prompt, so they stay missing, and adds `missing_references_prompt_cancelled` to `warnings`.

- **Mates** are checked by measuring what they constrain (0.001 mm, 0.01°), and an over-defining mate is taken back with every component where it was.
- `sw_mate_symmetric` and `sw_mate_profile_center`: advanced mates, each checked by measuring its condition after the solve (0.001 mm, 0.01°) and deleted with the components put back if it does not hold.
- `sw_mate_gear`, `sw_mate_screw` and `sw_mate_slot`: mechanical mates. Each is made by selection, has its values read back (a value SOLIDWORKS does not hold fails the check, and the mate is deleted with the components put back) and has its conditions measured. A screw is also driven: a temporary angle mate turns the driving component 10° and then 5° back, solved by rebuilding; the nut's advance is measured at each step to 0.001 mm; then the temporary mate is deleted and both components are put back. SOLIDWORKS 2027's `IDragOperator` ignores mates (#60), so dragging cannot do it. The result's `drive` says how the mate was checked. `sw_mate_rack_pinion`, `sw_mate_cam` and `sw_mate_hinge` exist but refuse on SOLIDWORKS 2027 SP0 (see Known gaps).
- Limit mates: `sw_mate_add` and `sw_mate_edit` take `min_mm`/`max_mm` or `min_deg`/`max_deg`; limit mates are checked by their limits and value (the limits read back, the value within them), and the result's `drive` says why nothing is driven: SOLIDWORKS 2027 did not move a mated component through IDragOperator while respecting its mates (12.A's live run). A failed `sw_mate_edit` that gave a plain mate limits leaves it plain again.
- `sw_mate_list` reads every mate in full: its kind (including advanced and mechanical ones), its limits and its values. `sw_mate_edit` suppresses and unsuppresses any mate, including one swmcp cannot otherwise edit.
- `sw_component_replace` replaces components' file with another part or assembly, with mates re-attached. Each mate that used them is listed `kept` or `broken`. A broken mate puts the old file back unless `allow_broken_mates` is true, so broken mates are never left silently. **On SOLIDWORKS 2027 SP0 a replace usually breaks mates**, even with a part of the same shape. In 12.C's live measurement, a concentric and a coincident mate both broke when a pin was replaced by a pin of the same diameter, with mates re-attached. Expect `verification_failed`, and pass `allow_broken_mates` only when you will fix or re-add the mates yourself. SOLIDWORKS renames a replaced component after its new file, and one replaced back gets a new instance number (`pin-1` comes back as `pin-2`). The result says which old component became which.

Every change puts back what the user had selected (SOLIDWORKS 2027 clears the selection on rebuild); anything the change deleted is listed as `selection_lost`. `sw_document_rebuild` does the same.

- **Patterns** are checked instance by instance; SOLIDWORKS chooses which way along a direction it goes, and `sense` says which.
- **Exploded views** are made whole, in one call, like sketches. After each step the add-in shows the view exploded and reads every component: the step's components must have moved `distance_mm` along the direction, and nothing else may have moved. A step's direction can be `x`, `y` or `z` (the assembly's own axes) as well as an edge, axis or face. `sense` says which way SOLIDWORKS went. Then the assembly is collapsed (or shows the view it showed before) with every component back. Views are made, shown and emptied in the active configuration; `sw_explode_list` lists the others' views without their steps, and marks an empty view `empty`.

**Known gaps**, measured on SOLIDWORKS 2027 SP0:

- `sw_assembly_dof` gives free-motion counts only for fixed, fully defined and unmated components (`GetRemainingDOFs` answers `unavailable` for every mated component).
- `sw_assembly_interference`'s `components` narrows the report, not the detection: the whole assembly is always checked.
- A component pattern's seeds are read from the pattern's parents, because SOLIDWORKS gives none in its definition (2026 SP4 and 2027 SP0). Those parents also hold the components whose entities gave the pattern's direction or axis. For a linear pattern, SOLIDWORKS says which components gave its directions, and those are left out. For a circular pattern it does not say which component gave the axis, so nothing is left out: a component that gave the axis is left out only when it is not a copy of a seed's part. When it is another copy of that part, it is read as a seed too, and `sw_component_delete` refuses to delete it unless the pattern is deleted in the same request.
- Exploded views, measured on 2027 SP0: SOLIDWORKS' API cannot select an exploded view, so it cannot delete or rename one. `sw_explode_delete` deletes every step of a view and leaves the view itself, empty, and says so (`view_left_empty`); a failed `sw_explode_create` likewise leaves an empty view, reported as a partial rollback (`rollback_failed`, `remaining`), never a clean one. Delete an empty view by hand in the ConfigurationManager. `name` is refused, and SOLIDWORKS names each view (Exploded View1).
- A step cannot be turned: with an angle, SOLIDWORKS 2026 SP4 turned the components about their own origins, never about the axis asked (not re-measured on 2027), so `rotate_about` and `angle_deg` are refused. Turn components with `sw_component_place`.
- Limit mates are checked by their limits and value; SOLIDWORKS 2027 did not move a mated component through IDragOperator while respecting its mates, so a limit is not driven to prove it stops the component (#60).
- Advanced mates: 12.A's live run (SOLIDWORKS 2027 SP0) pinned the `AddMate5` selection for symmetric (marks 1/2) and profile-centre (mark 0) mates.
- Width mates: SOLIDWORKS 2027 SP0 refused AddMate5 for every selection tried (12.A live run, #61); sw_mate_list reads existing width mates.
- Mechanical mates, measured by 12.B's diagnostic passes:
  - A gear's ratio is read as SOLIDWORKS holds it: the second gear's size over the first's (`ratio_b / ratio_a`). A gear is checked statically and not driven, because the solve drive's second step does not couple a gear mated to its shaft (#70).
  - A screw's advance is taken only through the mate's own dimension (`IDimension.SetSystemValue3`); its definition's setter returns true and changes nothing.
  - A slot's percentage is held at 0 whatever is set, so `option: percent` is refused (#72); free, centred and distance work.
  - Rack and pinion (#69) and hinge (#68): SOLIDWORKS refused `AddMate5` for every selection tried. Cam (#67): SOLIDWORKS crashed making one, twice. All three operations refuse before anything is selected.
  - The sense of a screw's coupled motion is not checked, only its size and, when both steps turn the driver, that they agree; `reverse` is read back. Where along a slot a pin sits is not measured from one face.
- Mirror and replace, measured by 12.C's diagnostic pass and probe (2026-12-02):
  - Mirroring components is not offered (`sw_component_mirror` does not exist). SOLIDWORKS 2027 SP0's `MirrorComponents3` made nothing, neither copies (#76) nor opposite-hand parts (#77), for every selection tried: the plane and the components marked 1/2 or 2/1, or the plane passed as its argument with the components marked 0 or 1. Each call returned null in under 0.1 s. The object-array probe (Q1564), with the components passed as the call's argument, made nothing at its first copy, so the opposite-hand probe was not run. Mirror by hand in SOLIDWORKS.
  - Replace takes the components marked 0 (`ReplaceComponents2`, mates re-attached). The replaced component keeps its identity (the same `IComponent2`), and SOLIDWORKS renames it after its new file. Its mates usually break, even with a part of the same shape (see `sw_component_replace` above).
- Forming or dissolving subassemblies is not offered; `sw_api_call` reaches it (it refuses `ReplaceComponents`: use `sw_component_replace`).

### Drawings

A drawing shows saved files: a part or assembly never saved is refused before SOLIDWORKS is asked (`invalid_argument`; save it with `sw_document_save_as` first), because SOLIDWORKS would open a Save As box that waits for you. A model with unsaved changes is drawn as it is in memory, and the result says so (`model_unsaved`). `sw_document_save` of a drawing saves every model it shows that has unsaved changes first; `sw_document_close` of a drawing refuses, unless `discard`, when a model only it shows has unsaved changes.

Positions on a sheet are **sheet millimetres** from the sheet's lower-left corner (`at`, a view's centre, its drawn extents); points in a model (a section's `through`, a detail's `centre`) are the **model's millimetres**. Sheets, views, annotations and tables are named by reference (`r1.sheet.…`, `r1.view.…`, `r1.annotation.…`, `r1.table.…`) or by name (`Sheet1`, `Drawing View1`). SOLIDWORKS gives none of them a persistent id (2026 SP4 and 2027 SP0), so each reference names its object by name: one renamed or deleted answers `reference_unresolved`.

An entity of a model as a view shows it is a `ViewEntity`: the view, and the entity in exactly one of the forms the model tools take: a reference issued in the view's model (`sw_model_find`, or `sw_view_entities` for what the view draws), a `{component, entity}` pair in an assembly view, or a name (`Boss-Extrude1`, `Axis1@pin-1`). It is resolved in the view's model and selected through that view; nothing is ever picked by sheet coordinates. An entity the view does not show is `invalid_argument`, naming the view and the entity.

What each change is checked against, by measuring what SOLIDWORKS drew rather than what it answered:

- **Views**: each view's drawn extents (its edges as drawn, not its border) must be the model's box projected through the view's own transform at its scale, within 0.01 mm; a projected view must share its parent's centre line. A section must hatch faces in the plane through `through`; a detail's edges must lie inside its circle at its scale; a flat-pattern view must be `sw_sheetmetal_read`'s flat size, with one bend line per bend.
- **Dimensions**: an imported one must be one of the model's with the model's value (0.001 mm); a reference dimension must equal the same quantity measured on the model between its entities (0.001 mm, 0.01°).
- **Notes, centre marks and lines, datums and tolerance frames**: each must read back attached to the entity it was given, and a tolerance frame its symbol, tolerance, datums and material condition. A tolerance frame's datums must already be on the drawing.
- **Bills of materials**: one row per component file and configuration, with the quantity `sw_assembly_components` counts; a bill with no rows is refused. **Balloons**: one per item, each numbered as the view's bill numbers its row.
- **Revision and hole tables**: a revision table (`sw_table_revision`, one per sheet) must read back as the sheet's revision table. Each revision `sw_table_add_revision` adds (the next letter or number when none is given) must read back in one new row, with its description, date and approval as written. On SOLIDWORKS 2027 SP0 a revision table does not update the drawing's Revision custom property (#97), so the property is reported but not checked, and the table's current revision is not relied on. A hole table (`sw_table_hole`, of a view of a part) must have one row per hole asked, from an origin vertex and either the holes or a face: tags unique, each row's X and Y the hole centre's offset from the origin along the view's right and up, and its size the hole's diameter, all worked out from the model and compared as numbers in the drawing's unit to the precision each cell shows. SOLIDWORKS can leave a command open after a table call; the add-in ends it, and the check fails, rolling back, if one stays open.
- **Exploded views**: each component's drawn image must lie inside its exploded box projected through the view.
- **Auxiliary and broken views**: an auxiliary view (`sw_view_auxiliary`) must face square to its edge and lie in its parent's view plane within 0.01°, on the side it went on, sharing its parent's projection line when aligned (or centred where asked when not), and draw within its model's box projected through its transform. SOLIDWORKS 2027 SP0 leaves its Auxiliary View command open after making one; the add-in ends it (the selection cleared and the sheet activated again) and the check fails, deleting the view, if a command stays open. A break (`sw_view_break`, one per view) must read broken, with one break line whose two positions read back as the band asked within 0.01 mm and in the style asked; every dimension in the view must keep its value. `sw_view_set` with `broken: false` takes a break out and checks the view draws its whole box again.

Drawing changes (sheets, views, annotations, `sw_drawing_properties`) are guarded as part changes are: each one waits, changing nothing, while you are in the middle of something in the drawing. It answers `busy` with `reason: user_editing` while you edit a view's sketch or have a command open, and adds `sheet_format: true` while you edit the sheet format; finish what you are doing, then the agent tries again. After you exit a view's sketch, SOLIDWORKS 2026 SP4 kept that view activated (its border stayed highlighted; 2027 SP0 did not when tried by hand), and while a view stays activated drawing changes keep answering `busy` until you let go of it: double-click the sheet outside every view. A view the add-in activates for its own work (a note in a view, a line in its sketch) is let go of when the change ends; if SOLIDWORKS keeps it activated anyway, or letting go of it fails, the result says so in `change.not_at_rest` (or a failed change in its error's `not_at_rest`), and the change itself stands. A drawing change never edits, rebuilds or marks a model as changed; one that does is rolled back. A centre mark sits on its circle's centre and cannot be moved: SOLIDWORKS keeps it there whatever position it is given (measured on 2026 SP4; the same refusal on 2027 SP0), so `sw_annotation_set` refuses `at` for one (`invalid_argument`).

**Known gaps**, measured on SOLIDWORKS 2027 SP0:

- References to sheets, views, annotations and tables name them by name (SOLIDWORKS gives them no persistent id: 2026 SP4 and 2027 SP0), so a renamed one no longer resolves.
- A bill of materials with a component the user excluded from it is refused as a row short: exclusions are not read.
- Projected, section and detail views are not shown exploded, and which of several exploded views a drawing view shows is not chosen (the API names none).
- A DWG's contents are not read: it is checked by its header and size only. A DXF is checked against its sheet and its largest view.
- A view takes one break (take it out with `sw_view_set` `broken: false` and break once across the wider band; #95). A broken view is not cropped, nor a cropped view broken. On SOLIDWORKS 2027 SP0 a broken view's drawn edges do not read (neither its polylines nor its outline show the band left out), so a break is checked by its read-back line and the view's dimensions, and its drawn length is the one it should draw, not a measured one. Its gap's unit cannot be measured either, so `gap_mm` is refused and the view keeps its own gap (#93).
- On SOLIDWORKS 2027 SP0 an auxiliary view's arrow label does not read back as asked, so `label` is refused and SOLIDWORKS' own next label is used (#91); a flipped view does turn, but `FlipView` does not read back, so `flip` is refused (#92).
- On SOLIDWORKS 2027 SP0 nothing takes a crop off again (deleting its profile and undo leave it cropped, and cropping with nothing selected opens the interactive Crop View command), so a failed crop could not be rolled back: `sw_view_crop` and `sw_view_set` `cropped: false` are refused with `operation_failed` (#94).
- On SOLIDWORKS 2027 SP0 adding a revision does not update the drawing's Revision custom property, and a revision table's current revision lags after a row is deleted (#97): `sw_table_add_revision` checks the rows it reads back and reports the property without checking it.
- A hole table is made for a view of a part, not of an assembly (#98). Editing or deleting a revision row, revision clouds, hole callouts and general, bend and weldment cut-list tables are not offered.
- Sheet formats and title-block geometry, automatic dimensioning, broken-out, half and aligned sections, weldment tables, and surface-finish and weld symbols are not offered; `sw_api_call` reaches them.

### Custom properties

`sw_property_list` reads a part's, an assembly's or a drawing's custom properties. By default it reads the file's own, as SOLIDWORKS' Custom tab shows them. With `configuration` it reads one configuration's (the Configuration Specific tab), and with `all_configurations` both. Each property comes with its type (`text`, `number`, `date`, `yes_no`), its value as written, and its value as SOLIDWORKS resolves it: `$PRP:"PartNo" block` resolves to `BLK-001 block`, and `"SW-Mass@block.SLDPRT"` to the part's mass.

`sw_property_set` writes properties to the file or to one configuration, without making that configuration active. Write numbers with a point (`12.5`), dates as `yyyy-mm-dd` and yes/no as `yes` or `no`. A value that is not of its type is refused before anything is written. Each property must read back with its value and type, and a link must resolve to something. A link to a property that does not exist is refused, and everything the call wrote is rolled back. `sw_property_delete` deletes properties by name. A name the scope does not have is refused, with the names it has. Neither tool rebuilds or saves the document, and both are refused for another document they would mark as changed.

`cut_list_item` reads and writes a part's cut-list item instead (a weldment's or a sheet-metal part's, by the name or reference `sw_weldment_cut_list` gives), with the same types, checks and rollback.

A drawing has only its own properties, which its title block shows. `sw_drawing_properties` still writes them as text, but it is deprecated and will be removed in a later release: use `sw_property_set`.

### Materials

`sw_material_list` lists the materials SOLIDWORKS offers, read from the material databases it uses (the install's first, then those under Tools > Options > File Locations > Material Databases). Each material comes with its database, classification, name and density in kg/m³. Filter by `database`, `classification` or `match` (part of the name). A database that cannot be read is listed under `unreadable`, and the others are still listed.

`sw_material_get` reads a part's material in each configuration, and each solid body's, with the body's volume. A body shows its own material when it has one, and its configuration's otherwise.

`sw_material_set` sets a part's material in every configuration, or in those named in `configurations`, without changing which configuration is active. With `bodies` it gives the named bodies their own material instead. An empty `material` removes it. A material must be in one of SOLIDWORKS' databases: a name in none is refused with the nearest names, and a name in two needs `database`. Each configuration and body must read its material back. In the active configuration the mass must also equal each body's volume times its material's density from the database. SOLIDWORKS gives mass properties for the active configuration only, so a configuration that is not active is checked by its material's name and database: activate it and call `sw_model_mass` to weigh it. On any failure every old material is put back. The part is rebuilt, not saved.

A material belongs to a part. An assembly is refused with its part files: open one with `sw_document_open` and set its material there. Making or editing materials and databases, overriding mass properties, and changing the appearance a material brings are not offered.

### Equations

`sw_equation_list` lists a part's or an assembly's equations and global variables in SOLIDWORKS' order. Each comes with its text, its kind (`global_variable`, `dimension` or `suppression`), its target and expression, and what it evaluates to in the active configuration. A dimension's value is in mm or degrees, whatever the document's units. A global variable's value is SOLIDWORKS' bare number in the document's units, which the list gives as `length_unit` and `angle_unit`. `all_configurations` says whether an equation applies in every configuration. SOLIDWORKS' API does not say which configurations a configuration-specific equation applies in, so its text and value are the active configuration's.

`sw_equation_set` adds or replaces equations by target. A target is a global variable's name (`Width`) or a dimension's full name as `sw_model_dimensions` gives it (`D1@Boss-Extrude1`). The expression is SOLIDWORKS' own (`40mm`, `"Width" * 2`, `iif("Width" > 50, 5mm, 3mm)`), and the tool writes the quoted left side itself. Write units in it: a bare number is in the document's units. Every configuration takes the change, or only those named in `configurations`, and the active configuration stays active. SOLIDWORKS writes an equation only in a list of configurations that includes the active one, so a list without it is refused: make the configuration active with `sw_configuration_activate` first. An equation SOLIDWORKS cannot read, such as one naming a global variable that does not exist, is refused when it is written, and nothing is changed. An equation that already applies in some configurations only is changed only in the active configuration. The equations are solved once and the model rebuilt once. Each equation must read back as written and still solve, and each dimension an equation drives in the active configuration must read the value its equation gives. Otherwise every equation is put back. A configuration that is not active is checked by scope only: activate it to see its values.

`sw_equation_delete` deletes equations by target. A global variable that another equation uses is refused, naming those equations, unless they are deleted in the same call. A dimension keeps its value when its equation is deleted.

`sw_dimension_set` refuses a dimension an equation drives and names the equation: change the equation instead. Equations linked to an external file are listed and not changed, and design tables are not offered. Neither tool saves the document.

### Appearances

`sw_appearance_list` reads the colour (`#RRGGBB`) and transparency (0 to 1) of a part or assembly in one configuration, the active one unless `configuration` names another. The document comes first, then each target with an appearance of its own, as SOLIDWORKS stacks them: a face over its feature over its body over the part, and a component over its file. `source` says where a colour comes from: `own`, `inherited` from what is beneath it, or `material` for a part's colour from its material.

`sw_appearance_set` sets the colour and/or transparency of the part or assembly, or of a `target`: `{kind: "body", name}`, `{kind: "feature", name or reference}`, `{kind: "face", reference}` or, in an assembly, `{kind: "component", name or reference}`. Give the colour only and the transparency is kept, or the other way round; ambient, diffuse, specular, shininess and emission are always kept. Every configuration takes it, or only those in `configurations`, and the active configuration stays active. SOLIDWORKS gives a body an appearance in the active configuration only, so for a body only that one can be named. Each configuration must read the new values back within 1/255 per channel. Otherwise every old appearance is put back, and one that was new is removed again.

`sw_appearance_clear` removes a target's own appearance, so it shows what is beneath it again. It is checked and rolled back the same way.

A known limit on SOLIDWORKS 2027: a part's own colour is per configuration, but SOLIDWORKS only says whether a part has one in any configuration, and in a configuration without one it reads the material's colour. So once a part has its own colour in one configuration, `sw_appearance_list` shows the others' material colour with `source: own`, and `sw_appearance_clear` on one of them fails (`operation_failed` or `verification_failed`) and is rolled back, which can leave that configuration holding the material's colour as its own: it looks the same (#65). Bodies, features, faces, components and assemblies are not affected.

In an assembly the targets are the assembly and its components: a component's bodies, features and faces belong to its file, so open the file with `sw_document_open`. Appearance files (`.p2m`), textures, decals, scenes and display states other than through configurations are not offered. Neither tool rebuilds or saves the document.

### Bodies

A part can hold several bodies: a boss extruded with `merge: false`, a copy. `sw_body_list` lists them, solid then surface, hidden ones included, each with its name, reference, kind, faces, volume, area, centre, exact box and cut-list item. SOLIDWORKS names a body after the feature that last changed it, so names change; references do not. `sw_model_find` takes `body` to search one body's faces, edges or vertices.

`sw_feature_extrude`, `sw_feature_revolve`, `sw_feature_sweep` and `sw_feature_loft` take `bodies`: a cut cuts only those bodies, a merging boss merges only into those. Every other body must keep its volume, or the feature is rolled back.

`sw_body_combine` adds bodies into one, subtracts bodies from `main`, or keeps what they share. Its volume is checked against what SOLIDWORKS' modeller gives for the same boolean on temporary copies of the bodies, and against the boolean's bounds. `sw_body_move_copy` moves or copies bodies by a translation, or by a rotation about the part's x, y or z axis through a point, one per call; each body must land where the transform puts it. `sw_body_delete` deletes bodies, or with `keep` every other body. Each makes one feature, which `sw_feature_delete` takes back.

### Curves

Curves are features: `sw_model_tree` lists them, `sw_feature_delete` takes them back, and `sw_feature_sweep` takes one as its path or a guide (`sw_feature_loft` as a guide). A feature that is not a curve is refused there.

- `sw_curve_helix` winds a helix, or a flat spiral, from a sketch holding one circle: by pitch and revolutions, height and revolutions, height and pitch, or a spiral's pitch and revolutions, with a start angle, clockwise, a taper and reverse. Start angle 0 is along the sketch's x axis, and the helix winds counterclockwise about the sketch's normal unless clockwise. Its ends must be where the numbers put them, to 1e-6 mm, and a helix without taper must be revolutions × √((2πr)² + pitch²) long, to 5e-5 relative: SOLIDWORKS 2027 builds a helix a few parts in 100,000 shorter than the formula (3.4e-5 for 4 turns of a 10 mm radius at pitch 5).
- `sw_curve_through_points` runs a curve through points in the part, open or closed; every point must lie on it, to 1e-6 mm.
- `sw_curve_projected` projects a sketch onto faces (every point of the curve must lie on one of them) or onto another sketch on a plane at an angle (the curve must lie over both).
- `sw_curve_composite` joins edges, sketch segments and curves whose ends meet into one curve, as long as they are together. Entities that do not meet are refused before anything is made.
- Split lines are not offered yet: on SOLIDWORKS 2027 no call shape of its API made one (issue #73).

A curve or cosmetic thread never changes the part's volume; if it does, it is rolled back.

### Surfaces

Surfaces are features that make surface bodies: `sw_body_list` lists them with their area, every change's evidence counts them, and `sw_feature_delete` takes one back. A surface never changes the part's solid bodies; if it does, it is rolled back. Profiles may be open.

- `sw_surface_extrude` extrudes a sketch blind, mid-plane, up to a vertex or surface, or both ways. Blind, its area must be the profile's length × the depth, to 1e-6 relative.
- `sw_surface_revolve` revolves a sketch about a line of its own, a reference axis or a straight edge. Its area must be Pappus' (the angle × each piece's length × its centroid's distance from the axis) for a profile of lines, arcs and circles.
- `sw_surface_sweep` sweeps a sketch along a sketch, a curve or an edge, with guides. Along one line normal to the profile, its area must be the profile's length × the line's.
- `sw_surface_loft` lofts through sketches in order, with guides.
- `sw_surface_planar` fills a closed sketch, or a closed loop of edges, with a flat surface of the region's area.

Except where the surface closes on itself (a full turn, a closed path), the profile must lie on the new surface's open edges, to 1e-6 mm. On SOLIDWORKS 2027 the areas match the formulas to every digit reported.

- Capping a surface extrude's ends is not offered yet: on SOLIDWORKS 2027 its API caps only one end (issue #78). Close the other with `sw_surface_planar`.

Surfaces are edited by four more tools. Each is rolled back when its check fails:

- `sw_surface_offset` offsets faces of solids or surfaces by a distance, or copies them (distance 0). Every point along the new surface's open edges must lie that distance from the faces, to 1e-6 mm; one planar face, or a copy, keeps its area.
- `sw_surface_knit` knits surface bodies that meet edge to edge into one, of their area together, to 1e-6 relative. The surface bodies it was not given must keep their names, areas and centres. With `form_solid`, a set that closes becomes a solid of their area, and one that does not is refused, naming its open edges.
- `sw_surface_fill` patches a closed loop of edges with contact, tangent or curvature continuity. `sw_model_find` finds a surface's edges, as it finds a solid's. The new surface must be bounded by exactly those edges. Merged, the patch is knitted in, so those edges are no longer open.
- `sw_surface_thicken` thickens a surface body into solid to one side, the other or both (the thickness to each side). For a single planar face, the solid volume must grow by area × thickness, to 1e-6 relative; for a single cylindrical face, within area × thickness × (1 ± thickness / (2 × radius)). A surface of several faces is measured, not predicted: where they meet at a sharp edge, the solid overlaps itself inside the corner or fills it outside. A closed surface can be filled instead (`form_solid_from_enclosed`). The new solid must not overlap the part's solids.
- Trimming surfaces is not offered yet: on SOLIDWORKS 2027 its API trims only a side SOLIDWORKS picks itself, never the piece asked for (issue #81).

### Weldments

`sw_weldment_profiles` lists the profiles SOLIDWORKS offers: the standards and types in your weldment profile folders (Options > File Locations > Weldment Profiles), and with `standard` each type's sizes with the profile's area, width and height from SOLIDWORKS' own `weldment_profiles_data.json`. A folder the setting names that does not exist is listed as missing. When none exists, as after an upgrade that kept the last version's folders, the running version's own folder (`C:\ProgramData\SOLIDWORKS\SOLIDWORKS 2027\weldment profiles`) is read instead and named. The setting itself is never changed. (On a machine upgraded from 2026, the setting still named `C:\ProgramData\SolidWorks\SOLIDWORKS 2026\weldment profiles`, which no longer existed, and the 2027 folder was read: 9 standards, 111 types.)

`sw_weldment_structural_member` builds members of one profile along one group of straight lines of 2D or 3D sketches per call (a second group is refused: make it with its own call, issue #86), and makes the part a weldment when it is not. `corner` mitres or butts members where lines meet, and `rotation_deg` turns the profile about its line. Each member is checked against the profile: its volume must lie between the profile's area × its shortest and × its longest straight edge along its line, to 1e-4 relative, which is exact for butted and free ends. It must reach its line's ends and be in the cut list. Arcs are not followed yet.

`sw_weldment_trim_extend` ends members at faces, planes or other members; an edge of each must lie on the boundary. `sw_weldment_end_cap` closes members' end faces. Each cap is its face's outline × its thickness, to 1e-6 relative, with the outline's rounded corners made square (SOLIDWORKS 2027 caps a 40 × 40 tube's rounded end as a 40 × 40 square), and inset if asked. `sw_weldment_gusset` joins two faces with a triangular plate: its legs × the sine of the angle between the faces / 2 × its thickness. Each is rolled back when its check fails, and the part's other bodies must keep their volume and centre.

`sw_weldment_cut_list` reads a part's cut list (a weldment's or a sheet-metal part's): each item's name, reference, quantity, bodies and properties. SOLIDWORKS names a member's item for its profile (`TUBE, SQUARE 40.00 X 40.00 X 4.00<1>`). Write an item's properties with `sw_property_set` and `cut_list_item`, as you write the file's.

Not offered yet, because SOLIDWORKS 2027 does not take them through its API:

- A gap at a member's corners, a mirrored profile, and an alignment (issue #86).
- A weld gap at a trim's boundary (issue #87).
- Chamfered end caps (issue #88).
- Polygonal and chamfered gussets (issue #89).

### Closing documents

`sw_document_close` closes only a document the agent opened or created (with `sw_document_new` or `sw_document_open`) since it connected. Any other document is yours: closing it needs `users_document: true`, which an agent should pass only when you asked. A document with unsaved changes needs `discard: true` as well.

### Pack and Go

`sw_document_pack_and_go` copies a saved part, assembly or drawing, with every document it uses, into a folder with SOLIDWORKS' Pack and Go. `include_drawings` adds the drawings beside the models, and `prefix` and `suffix` rename the copies. Every copy goes in the folder itself: `flatten` must be true or left out. Pack and Go copies what SOLIDWORKS holds in memory, not the file (measured: an unsaved cut was in the copy), so a document with unsaved changes is refused, and so is one never saved; save it first. A file already in the folder is never written over: the call is refused, naming it, and so is the document's own folder with no prefix or suffix. Toolbox parts stay where they are (`kept_outside`). The copies are not opened. Checked on disk: every copy is there and not empty. Every reference a copy stores names a copy that SOLIDWORKS finds in the folder before the original (`found_at`): SOLIDWORKS 2027 keeps the original paths inside the copies, but looks in the copy's own folder first. The originals' sizes and times are unchanged. A failed check deletes every file the call wrote. If Pack and Go does not list the document itself, the call fails before anything is written: SOLIDWORKS 2027 SP0 listed nothing for an assembly while its open drawing held a view `sw_view_create` had rolled back. On SOLIDWORKS 2027 SP0, packing an assembly marks it, and its drawing with `include_drawings`, as having unsaved changes, and the API cannot clear that flag: the result lists them in `marked_dirty`, nothing is saved behind you, and discarding them loses nothing.

Known gap: `flatten: false` is refused (`invalid_argument`). SOLIDWORKS 2027 SP0 does not keep the folders below the document's own: it puts each copy under the folder at its full source path without the drive (`<folder>\Users\...\part.SLDPRT`), with the minimal-folders option too, and naming each copy needs an object array, which swmcp never sets.

### Export

`sw_export_part` writes a copy: the part keeps its own path and its unsaved changes. A part that is not the active document is made active for the export, and the document that was active is made active again afterwards. The path's extension must be the format's (`.step` or `.stp`, `.x_t`, `.stl`, `.3mf`), in a folder that exists, and an existing file is replaced only with `overwrite: true`.

`sw_export_assembly` writes an assembly the same way, through the same code. STEP and Parasolid keep the assembly's structure: a STEP file must hold one `NEXT_ASSEMBLY_USAGE_OCCURRENCE` for each resolved component, nested ones included (a Parasolid file's structure is not read). STL is written as one file of the whole assembly (`swSTLComponentsIntoOneFile`, set for the call and put back); 3MF always is. A lightweight component is refused, because its geometry is not loaded: resolve it with `sw_component_set` first. `sw_export_part` on an assembly answers `wrong_document_type`, naming `sw_export_assembly`.

- STEP is AP214 unless `options.step_schema` is `ap242`.
- STL and 3MF are written in mm. Without `options.resolution` they use your own mesh settings (Tools > Options > Export, STL/3MF/AMF), untouched; `coarse` or `fine` is set for the call. STL is binary, in the part's own coordinates (not moved to positive space).
- Parasolid takes no options.

The options are SOLIDWORKS preferences (Tools > Options > Export). The add-in sets the ones the export needs for the call and puts them back afterwards, reading each one back to be sure SOLIDWORKS took it; one it did not take keeps the journal, is logged as an error, and blocks the next export until it is back. It writes them to `%LOCALAPPDATA%\solidworks-mcp\export-preferences-journal.json` first, so if SOLIDWORKS stops mid-export, the next load restores them.

**Known gaps and workarounds**, measured on SOLIDWORKS 2027 SP0:

- **No custom mesh resolution.** SOLIDWORKS ignores `swSTLQuality = 3` (custom) when it is set through its API: the call returns and the value stays where it was. A custom resolution changed for an export could never be put back, so `export.part` offers only `coarse` and `fine`, and refuses either (`invalid_argument`, `options.resolution`) when your own resolution is custom; leave `resolution` out to export with your own mesh settings. Custom can be chosen only by hand, in Tools > Options > Export with a document open.
- **AP242 depends on SOLIDWORKS MBD.** `SaveAs3` with `swStepAP = 242`, which SOLIDWORKS keeps, writes STEP AP203 (`FILE_DESCRIPTION 'STEP AP203'`, `FILE_SCHEMA CONFIG_CONTROL_DESIGN`), so `ap242` is published instead, by a chain that stops at the first attempt that writes: `PublishSTEP242File` with the path, the same with its extension in upper case, then `GetMBDSTEP242Data` with `PublishSTEP242File2`. On a seat without the SOLIDWORKS MBD product (the Save As dialog offers only STEP AP203 and AP214, and there is no Publish STEP 242 command) every attempt answers `swPublishStep242_InvalidPath` (the same on 2027 SP0 and 2026 SP4), and the call answers `operation_failed` listing each attempt and SOLIDWORKS' answer in `details.attempts`. `ap214` works everywhere.

`sw_export_drawing` writes a drawing's sheets: every sheet, or the ones named in `sheets` (by reference or name), in the drawing's order. PDF is one file with a page per sheet. DXF and DWG are one file per sheet: the path itself for one sheet, and for several `<name>-<sheet>.dxf` (or `.dwg`) beside it, each sheet shown in turn and the sheet you had shown put back. A drawing never saved is refused before SOLIDWORKS is asked (`invalid_argument`). For the call it sets: no PDF viewer opened after saving; for DXF and DWG, the shown sheet only, at sheet scale (not 1:1 model scale), views as plain entities (not blocks), no mapping file and no hidden-layer warning; all put back afterwards, through the same journal. Each file is then checked on disk: a PDF must start `%PDF-` and have one page per sheet, each its sheet's size within 0.1 mm (turned or not); a DXF's entities must lie on the sheet (within 0.1 mm), and the largest view's drawn extents, as `sw_drawing_read` gives them, must be found among them within 0.01 mm; a DWG must start with its `AC10xx` version and be at least 1 KB. The drawing's sheets, views, annotations and tables are measured before and after and must be unchanged, and no model it shows may be marked as changed. When the export marks a saved drawing as having unsaved changes, the result says `marked_dirty: true` and the drawing is not saved behind you. A part or assembly given to `sw_export_drawing`, or a drawing given to `sw_export_part`, `sw_export_assembly` or `sw_export_flat_pattern`, answers `wrong_document_type` naming the tool to use.

The file is then checked on disk. It must have been written by this call and not be empty, and it must start with its format's header: `ISO-10303-21;` with the schema asked for (STEP), the Parasolid transmit header, a binary STL whose size matches its triangle count, or a 3MF zip holding `3D/3dmodel.model`. The part's path and unsaved-changes flag must also be unchanged. Otherwise the call answers `verification_failed`, naming the check.

### Screenshots

`sw_document_screenshot` takes SOLIDWORKS' own picture of a document (`SaveBMP`), writes it as PNG, and returns it in the tool's result as an image (`image/png`) beside the JSON, so the agent looks at it directly. With `inline: false` only the path comes back, for a picture meant for a report; a picture over 4 MB is named instead of returned.

- A part or an assembly is shown from `orientation` (`front`, `back`, `left`, `right`, `top`, `bottom`, `isometric`, `dimetric`, `trimetric`, a named view the model has, or `current` for the view you have), in `display` (`shaded`, `shaded_with_edges`, `hidden_lines_removed`, `hidden_lines_visible`, `wireframe`), zoomed to fit. The defaults are isometric, shaded with edges and zoomed; with `current` your view and display are kept and nothing is zoomed unless asked.
- A drawing shows `sheet` (your shown sheet by default), zoomed to fit. `orientation`, `display` and `highlight` are refused for a drawing, and `sheet` for a model.
- `highlight` selects faces, edges, features or components (references or names) for the picture, so they show in SOLIDWORKS' selection colour: a quick way to see which entity a reference names.
- `width_px` and `height_px` are 64 to 4096 pixels; the default is 1280 x 960.
- `path` is a `.png` in an existing folder (replaced only with `overwrite: true`). Without it, the picture goes to `%LOCALAPPDATA%\solidworks-mcp\screenshots\<title>-<utc time>.png`; that folder keeps its newest 200 pictures.

The document is made active for the picture. Afterwards the view (orientation, zoom and position), the display style, the sheet shown, your selection and the active document are put back, and read back to prove it; nothing is saved. The picture is checked on disk: a PNG of the size asked, written by this call, and not blank: enough of its pixels must differ from the background (read down the picture's left edge, so SOLIDWORKS' gradient background counts as background), and, zoomed to fit, they must span enough of it. A drawing sheet, thin lines on white, has lower limits of its own than a model. SaveBMP pictures SOLIDWORKS' whole document window, the strip behind the FeatureManager tree included, which cut wide models off on the right; so for a zoomed picture the tree is hidden, then shown again, which is proven by the visible graphics area narrowing back (a tree you had hidden stays hidden). A zoomed picture of a model still off the middle is re-centred on what it shows, and its checks say by how much; a drawing sheet is never re-centred, because where each view sits on the sheet is what its picture shows. A blank picture answers `verification_failed` (`picture_blank`) and is left for you to look at. A minimised SOLIDWORKS draws nothing, so the call is refused until its window is restored; the add-in never moves, restores or resizes SOLIDWORKS' window. While you are editing a sketch or have a command open, the call waits (`busy`, `user_editing`), because it changes the view and the selection.

### 3DEXPERIENCE

swmcp works with documents stored on the 3DEXPERIENCE platform through the session your SOLIDWORKS already has. It never signs in, never handles a password, token or cookie, and never calls the platform's web services. **It never writes to the platform**: it never saves, uploads, deletes, reserves, revises or promotes anything there. It reads, opens read-only and exports.

What works, measured on SOLIDWORKS 2027 SP0 with the R2027x 3DEXPERIENCE PLM Services add-in:

- **Platform awareness.** A document that lives on the platform has `platform` in its info (in `sw_status`, and in every result that returns a document): its PLM id and model type. A local file has none. `sw_platform_status` says whether SOLIDWORKS is `online`, `offline` or has no platform session (`none`).
- **Guards.** `sw_document_save` and `sw_document_save_as` refuse a platform document, and an assembly or drawing whose save would save one first, with `platform_document` (exit 33). The escape hatch refuses `SaveTo3DExperience`, `Make3DExperienceCompatible`, `Set3DExperienceType` and `ShowBatchSaveTo3DExperienceDlg` on anything, any save of a platform document, and any save of a local document that uses a platform document with unsaved changes. `sw_document_close` with `discard` closes a platform document: closing uploads nothing.
- **Opening by PLM id.** `sw_document_open` with `plm_id` (32 hexadecimal characters) opens an item from SOLIDWORKS' work folder. It is **always read-only**, so an agent cannot edit a platform document by accident: `read_only: false` is refused. An assembly opens with every component resolved. SOLIDWORKS must be online, unless the item is open already, when it is made active. To change an item, export it and open the local copy.
- **Export.** `sw_platform_export` with `plm_ids` and a `target` folder that does not exist or is empty copies each item, with every document it uses and the drawings beside it, into its own subfolder as native `.sldprt`, `.sldasm` and `.slddrw` files, through SOLIDWORKS' Pack and Go. It opens each item read-only, packs it and closes it without saving. Every copied assembly's and drawing's references, as SOLIDWORKS resolves them, must be inside the subfolder. The result lists every file written and each item's outcome: `exported`, `skipped`, `failed` (with the reason) or `not_started`. The copies carry no PLM id and open with no platform: the live suite opens them from a copied folder with nothing missing.
  - An item that is open in SOLIDWORKS already, or that uses a document open already, is `skipped`: close it and export again. Pack and Go marks an assembly as changed, so swmcp packs only what it opened itself.
  - A part used by two exported assemblies is copied into both subfolders.
  - Items left when the deadline nears are `not_started`: export them in another call, into a new empty target. An export never merges into or overwrites a folder.

What does not work on R2027x:

- **Whole-bookmark download is unavailable.** It needs the PLM Services add-in's own API, and no route to that API binds on R2027x (#58). `sw_platform_bookmark_export` answers `platform_unavailable` (exit 23) and points to `sw_platform_export`: export the bookmark's items by their PLM ids instead.
- For the same reason, `sw_platform_status` reports the connection, tenant and work folder as unknown and lists every capability of that API as missing; `sw_platform_item` gives only what SOLIDWORKS itself knows (title, type, local file, model type, whether it is open), with no revision, maturity, bookmarks or drawings; and `sw_platform_bookmarks` answers `platform_unavailable`. Each says why.
- There is no platform search, and no listing of the bookmark tree or of a bookmark's contents: those need the platform's web services, which swmcp does not call.

**Backing up a bookmark** (issue #40):

1. Start SOLIDWORKS from the 3DEXPERIENCE dashboard and sign in. `sw_platform_status` must say `online`.
2. Find the PLM ids of the bookmark's top-level items: its assemblies, and each part or drawing no assembly uses. Open them by hand from the bookmark in the 3DEXPERIENCE task pane, and read each one's `platform.plm_id` from `sw_status`'s open documents.
3. Close them, since an export skips items that are open.
4. Call `sw_platform_export` with those `plm_ids` and a new folder as `target`.
5. Read the outcomes. Every item should be `exported`. Export the `not_started` ones again into another new folder, and close and retry the `skipped` ones.
6. To prove the backup stands alone, copy the folder somewhere else and open its assemblies and drawings with `sw_document_open` by `path`: `missing` must be empty.

Errors: `platform_unavailable` (exit 23) when SOLIDWORKS is offline or has no platform session, or a capability is missing, with `details.reason`; `platform_document` (exit 33) when a call would write a platform document, naming `platform.export` in `details.use`; `invalid_argument` for a malformed PLM id or a `target` that is not empty. A 3DEXPERIENCE sign-in or licence window is `needs_person` and is never answered.

### Import

`sw_file_import` imports a STEP (`.step`, `.stp`) or IGES (`.igs`, `.iges`) file as a new SOLIDWORKS document, made active. The file is read first: a STEP file with assembly structure becomes an assembly whose components are new parts, anything else becomes a part (multi-body when the file has several bodies). A file that is not the format its extension says is refused before SOLIDWORKS is called. So is an assembly file that names a part after a part open in SOLIDWORKS: SOLIDWORKS would use the open document for those components instead of the file's geometry, so save and close it first.

- The result is native: SOLIDWORKS' own part or assembly with Imported features, which you can model on and save, never a 3D Interconnect link to the file. For the call, 3D Interconnect is turned off, the default templates are used without asking, the file's own length unit is used (not the template's), import diagnostics are neither run nor offered, and surfaces that close are knitted into solids; those preferences are put back afterwards, also on failure.
- `save_as` saves the new document at once, to a new `.SLDPRT` (a part) or `.SLDASM` (an assembly). An assembly's parts are saved first, each as `<component>.SLDPRT` in `folder` (default: `save_as`'s folder); if any of those files exists the call is refused before anything is imported. Without `save_as` nothing is saved. `sw_document_save_as` of an imported assembly is refused while its parts have never been saved, naming them: save each part first.
- Checked against the file: the document is of the type the file implies, with no rebuild errors; its solid bodies equal the file's (STEP `MANIFOLD_SOLID_BREP` and `BREP_WITH_VOIDS`, IGES type 186; an IGES of surfaces only must give at least one body); an assembly's components, nested ones included, equal the file's `NEXT_ASSEMBLY_USAGE_OCCURRENCE` entities, each part with a body, and a part that several components use counts its bodies once, as the file holds them once. Surface bodies and faulty bodies are warnings, since the geometry is the file's. A STEP part's box must hold every vertex of the file, in the unit of the file's solids, so a unit SOLIDWORKS did not take fails the import. The result gives the bounding box (mm), the volume (mm³) and the file's own units. A count that does not match answers `verification_failed`, and the new document is closed without saving. The file is never written.

`sw_sketch_import_dxf` brings an ASCII DXF's lines, arcs, circles, polylines, splines and ellipses into a new sketch on a plane or a planar face of a part, ready for `sw_feature_extrude`. `INSERT`ed blocks come in where the `INSERT` puts them.

- Units: the DXF's `$INSUNITS`. A DXF without units is refused unless `units` (`mm`, `cm`, `m`, `in` or `ft`) is given, so a part never comes out 25.4 times too big; `units` given override the file's, and the result says so.
- `origin` is where the DXF's own origin lands in the sketch (mm, default 0, 0).
- Checked against swmcp's own reading of the DXF: the sketch is on the plane or face asked; its lines, arcs and circles are as many as the DXF's (a polyline counts as its segments) and their extents equal the DXF's within 0.01 mm. Splines and ellipses are counted, not compared, since SOLIDWORKS may refit them; text, dimensions, hatches and points are reported as skipped. The result gives the closed contours, which is what an extrude needs.
- It is a model change: it waits while you edit a sketch or have a command open, and on any failure the new sketch is deleted. DWG and binary DXF are refused (they cannot be read to check them).

### References and where-used

`sw_file_references` lists the files a document uses: an open document (`document`, or the active one) or a `.SLDPRT`, `.SLDASM` or `.SLDDRW` on disk (`path`), which is read without opening it. Each reference gives:

- `kind`: `component` (an assembly's), `drawing_model` (a drawing's), or `external` (a derived, base, mirrored or split part, an inserted part, an in-context reference);
- `stored`, the path the document stores, and `resolved`, where SOLIDWORKS finds it now;
- `state`: `found` (at the stored path), `substituted` (SOLIDWORKS loads another file of the same name in its place, by its search rules: for example one beside the assembly), `missing` (nowhere), or `unsaved` (a document open in this session that has never been saved, such as an imported assembly's part, named by its title: the path SOLIDWORKS reports for it is not to be trusted);
- `loaded`, `dirty` and `read_only` for a file open in this session;
- for an external reference of an open document, the feature that holds it, its status (`in_context`, `out_of_context`, `locked`, `broken`, `dangling`) and its configuration. A file on disk lists its derived and base parts but not those details (`external_note` says so): open it for them;
- `level` and `used_by`: with `nested` (the default), the references of references follow, level 2 and down.

An open document is read in memory: once a document is open, SOLIDWORKS 2027 answers the paths it loaded, even for what the file stores, so a component it substituted when it opened shows as found at the file it loaded (`sw_document_open` reports the substitution as it opens; read the file on disk, with the document closed, to see it again). Checked: every found and substituted file is on disk and every missing one is not; an open assembly's components are the files `sw_assembly_components` names, and an open drawing's models those `sw_drawing_read` names. Reading a file on disk opens nothing.

`sw_file_where_used` finds the assemblies, drawings and parts under `folders` (default: the file's own folder; `recursive` for their subfolders) that use the file at `path`:

- Open documents in those folders are read first, in memory, so their unsaved changes count; then every `.SLDASM`, `.SLDDRW` and `.SLDPRT` (assemblies first, then drawings, then parts), each read without opening it.
- Each user gives its `file`, the path it `stored`, `match` (`stored_path`, or `same_name`: another path with this file name, which SOLIDWORKS would load this file for if that path were missing), and `via` (`direct`, or `through` another scanned file, with the `chain` down to the file).
- It never times out. It stops at `max_files` (default 1000, at most 10 000) or at 80% of the deadline, whichever comes first, and answers with what it found, `complete: false`, `stopped_by`, and how many files it read and did not reach. Each user found is then read again (the check below), which takes about as long per user as the scan per file; that stops at 95% of the deadline, and users it had no time to read again stay listed with `complete: false`, `stopped_by: deadline`, and `checks` saying how many were read again. On SOLIDWORKS 2027 SP0 a file took 2.69 to 3.04 ms to read (about 4 ms rounded up; `ms_per_file` gives the scan's own figure), so even 10 000 files, each a user read again, take about 80 s against the default deadline of 120 s; a slower disk or larger files take longer, and are cut short rather than timed out.
- A file it cannot read (damaged, locked by another program, not a SOLIDWORKS file) is listed under `unreadable` with the reason, and the scan goes on.
- Checked: the file is there, and every user read again still names the next file of its chain.

Both only read. Changing references (pointing a component or a view at another file, renaming or moving files with their references) is not in this release, and Pack and Go and PDM where-used are not either.

#### What model I/O does not cover

Screenshots, imports and references (`sw_document_screenshot`, `sw_file_import`, `sw_sketch_import_dxf`, `sw_file_references`, `sw_file_where_used`) leave these out:

- renders (RealView, PhotoView 360, Visualize), perspective and section views, backgrounds, lighting and animation; a picture of a drawing view alone;
- importing into an existing part, keeping a 3D Interconnect link, formats other than STEP, IGES and DXF (DWG included), repairing imported geometry, and DXF as a new drawing or by layer;
- changing references, Pack and Go, and PDM where-used; the external references of a file on disk come without their feature, status or configuration, and an in-context reference of a closed assembly is listed as a component;
- telling a file saved by a newer SOLIDWORKS from a damaged one: both are `unreadable`.

### The escape hatch

`sw_api_call` calls a member of SOLIDWORKS' API by late binding, for what the other tools do not cover yet.

- **Its units are SOLIDWORKS' own: metres and radians.**
- `target` is `app` (SOLIDWORKS' `ISldWorks`), `document` (the document's `IModelDoc2`), or an entity of the document: a reference such as a face from `sw_model_find`, or the name of a feature, plane, axis or point.
- `member` is a dotted path (`Extension.GetMassProperties2`). Every part but the last is a property or a method without arguments; the last is called with `args`.
- `args` are JSON. `{"ref": "r1..."}` passes the entity a reference (or a feature's name) names. Give a placeholder (`0`, `null`) for each out argument; its value after the call comes back in `out`.
- A returned object comes back as its reference when SOLIDWORKS can persist it, otherwise only as its interface's name. There are no handles, so a chain of calls has to be one dotted `member`.
- For `document` and reference targets the document is rebuilt afterwards (unless `rebuild: false`) and its rebuild errors returned. A call that rebuilds waits, like any change, while you are editing a sketch or have a command open (`busy`). A call with `rebuild: false`, or on `app`, does not wait.
- Nothing is checked and nothing is taken back: it does what it is told.

It refuses every member that ends SOLIDWORKS, closes a document or runs code: `ExitApp`, `CloseAllDocuments`, `CloseDoc`, `QuitDoc`, `CloseAndReopen`, every other `Close` or `Quit` member of `ISldWorks` and `IModelDoc2`, `RunMacro`, `RunMacro2`, `RunCommand`, `LoadAddIn` and `UnloadAddIn`. It also refuses the members that close a document under another name: every member whose name contains `Reload` (`ReloadOrReplace`, `ReloadWithReferences`, `FileReload`, ...), `ForceReleaseLocks`, `SetReadOnlyState`, the members that replace a document (`ReplaceReferencedDocument`, `ReplaceComponents`, `ReplaceComponents2`, `ReplacePLMComponents`, `ReplaceReference`, `ReplaceViewModel`), and an add-in's own `ConnectToSW` and `DisconnectFromSW`. It also refuses every other member that runs code: `RunAttachedMacro`, `RunJournalCmd`, `RunBatchSaveProcess`, `CallBack`, `AddCallback`, `SetAddinCallbackInfo` and `SetAddinCallbackInfo2`, `InsertMacroFeature` (and `2`, `3` and the `IInsertMacroFeature` forms), `ToolsMacro`, `RunXMLCommand`, `WriteJournalToMacro`, `EmbedMacroFile` and `GetAddInObject`. These are refused whatever their case and wherever they appear in the path. Documents close only through `sw_document_close`.

Every call is logged in full to `api-calls.log` (see **Logs**), so its use shows which tools to add.

The escape hatch is on by default. Turn it off with `swmcp serve --no-api-call` or the environment variable `SWMCP_API_CALL=0`. The server then does not offer `sw_api_call` at all, and `swmcp call api.call` is refused.

Every tool takes an optional `deadline_ms`.

## Install

You need Windows and SOLIDWORKS 2027 (any service pack), started from the 3DEXPERIENCE dashboard, and nothing else. SOLIDWORKS 2026 SP4 is supported by solidworks-mcp 0.4.0; this release answers `sw_unsupported_version` on it. The release carries its own .NET, and installing needs no administrator rights.

1. Download `solidworks-mcp-<version>-win-x64.zip` from the [releases](https://github.com/Seiraiyu/solidworks-mcp/releases), and check it against the `.sha256` file beside it:

   ```powershell
   (Get-FileHash .\solidworks-mcp-0.6.0-win-x64.zip -Algorithm SHA256).Hash
   ```

2. Unzip it anywhere, such as your Downloads folder.
3. In PowerShell, in the unzipped folder:

   ```powershell
   .\swmcp.exe install
   ```

`install` copies the release to `%LOCALAPPDATA%\solidworks-mcp\app\<version>\`, one folder per version, so a SOLIDWORKS still holding an earlier add-in does not block it. It then:

- removes the Mark of the Web that Windows puts on downloaded files (SOLIDWORKS cannot load an add-in from a blocked DLL);
- registers the add-in for you alone, under `HKCU`;
- writes the version to `app\current.txt`.

It prints a JSON document. `path` is where it installed, `swmcp` is the `swmcp.exe` to use from now on, and `claude_code` is the line that adds the server to Claude Code. If SOLIDWORKS is running with an add-in loaded, `next` says the new one loads after you close SOLIDWORKS and start it again from the dashboard.

The binaries are not signed. Run `swmcp.exe` from PowerShell rather than by double-clicking it, which makes Windows SmartScreen ask about it.

Below, `$app` is the installed folder:

```powershell
$app = "$env:LOCALAPPDATA\solidworks-mcp\app\$(Get-Content "$env:LOCALAPPDATA\solidworks-mcp\app\current.txt")"
```

## Load the add-in

SOLIDWORKS does not load add-ins registered only for the current user at startup, so `swmcp serve`, `swmcp call` and `swmcp status` load it themselves. On the first call after SOLIDWORKS starts, they wait until SOLIDWORKS has finished starting, then attach to it (they never start one) and ask it to load the registered add-in. While SOLIDWORKS is still starting, including while it waits at a 3DEXPERIENCE sign-in or update prompt, calls answer `sw_starting` and `sw_status` says `starting`. swmcp never touches that prompt.

SOLIDWORKS loads `SwAgent.AddIn.Loader.dll`, which writes its first line to the add-in's log before anything else; when an error says SOLIDWORKS did not activate the add-in, that line is missing. A load whose `LoadAddIn` never returns, or whose pipe never appears, ends in `addin_not_loaded` within about a minute.

If the add-in fails to load, the error names the add-in's log. swmcp does not retry for that SOLIDWORKS until `sw_reconnect` (or a new `swmcp`), so a broken add-in is reported rather than reloaded in a loop. To load it explicitly:

```powershell
& "$app\swmcp.exe" addin load
```

Name an instance with `--pid` when more than one is running.

## Use it from Claude Code

Run the `claude_code` line `install` printed, which adds the server for every project:

```powershell
claude mcp add --scope user solidworks -- "$app\swmcp.exe" serve
```

Or in a project's `.mcp.json`:

```json
{
  "mcpServers": {
    "solidworks": {
      "command": "C:\\Users\\<you>\\AppData\\Local\\solidworks-mcp\\app\\0.6.0\\swmcp.exe",
      "args": ["serve"]
    }
  }
}
```

Do not run the MCP client as administrator: SOLIDWORKS started from the dashboard is not elevated, Windows hides it from an elevated program, and calls answer `elevation_mismatch`.

Then ask Claude for the SOLIDWORKS status, and it calls `sw_status`. A failure comes back as an error result whose JSON body has a stable `code` (`sw_not_running`, `addin_not_loaded`, `busy`, `timeout`, ...), a `message` saying what to do next, and `details`. Only a bug in the server itself comes back as an MCP protocol error (internal error); its detail is in the server log.

`sw_status` answers while another call waits on SOLIDWORKS. When SOLIDWORKS is not running, starting, or ambiguous, it says so as its `state` (`not_running`, `starting`, `multiple`, ...), with a `message` saying what to do.

If SOLIDWORKS crashes, the calls in flight get `sw_crashed` within about a second. The error names those calls and the documents that had unsaved changes. When no call was in flight, the next call gets it. Start SOLIDWORKS again from the 3DEXPERIENCE dashboard in the browser, and the next call reattaches by itself: it loads the add-in again. A SOLIDWORKS closed normally gives `sw_not_running`, not `sw_crashed`. swmcp never starts, restarts or ends SOLIDWORKS.

The add-in serves one client at a time. While an MCP client is connected, `swmcp call` from a terminal answers `busy`.

To run without the escape hatch, add `--no-api-call` after `serve` (or set `SWMCP_API_CALL=0` in the server's environment).

## From a terminal

```powershell
swmcp call session.status
```

`call` prints the result, or the typed error, as JSON. It exits 0 on success and with a code per error otherwise (`swmcp --help`).

`swmcp status` prints what `sw_status` answers, and always exits 0. `swmcp events` prints the events the add-in still holds. Add `--after-seq N` to see only those after event N, or `--follow` to print each new event as a line of JSON until Ctrl+C:

```powershell
& "$app\swmcp.exe" status
& "$app\swmcp.exe" events --follow
```

`addin.state` answers even while SOLIDWORKS is busy with another request, and shows what is running, what waits, the open documents and whether the automation preferences are applied:

```powershell
& "$app\swmcp.exe" call addin.state
```

A call that names no `--deadline-ms` gets its operation family's default (10 s for `session.*`, 5 s for `addin.*`, 60 s for `document.*`, 30 s for `model.*`, `selection.*`, `sketch.*` and `dimension.*`). Any deadline must be between 1 ms and one hour.

A request whose deadline passes before SOLIDWORKS can start it is answered `busy` (it never ran; retrying is safe). One that started but ran past its deadline is answered `timeout`; it keeps running, and its outcome is raised as an `operation.completed` event.

While a client is connected, the add-in turns off three SOLIDWORKS preferences that stall automation: the dimension value box on creation, the save reminder, and the prompt to close an open sketch. Your values come back when the client disconnects or SOLIDWORKS closes. If SOLIDWORKS crashes first, they come back the next time the add-in loads, from `%LOCALAPPDATA%\solidworks-mcp\preferences-journal.json`.

When SOLIDWORKS shows a modal dialog, a request that raised it is answered `dialog_open` with the dialog's id, title, text and buttons, instead of hanging; the request goes on waiting on the dialog, and its outcome follows as an `operation.completed` event. While a dialog is open nothing else starts on SOLIDWORKS' UI thread: new requests are answered `dialog_open` with `started: false`. `addin.state` shows the open dialog, and `dialog.respond` presses one of its buttons, by text or control id, or closes it:

```powershell
& "$app\swmcp.exe" call addin.state
& "$app\swmcp.exe" call dialog.respond '{"dialog":"d3-1a2b","button":"Cancel"}'
```

Each `swmcp call` opens a new connection, and a new connection's hello waits for SOLIDWORKS' UI thread. So from a terminal this answers a dialog that no request is waiting on (one opened by hand). A dialog that a request raised is answered on the connection that sent the request: an agent does it with `sw_dialog_respond`, over the server's one connection.

The add-in presses a button only when asked, or for a prompt on its built-in allow-list of measured, always-safe answers (empty in this release).

## Logs

Logs are in `%LOCALAPPDATA%\solidworks-mcp\logs\` and are kept 14 days:

- `addin-<yyyyMMdd>.log` is the add-in's log: load, unload, and every request with its thread. Its loader writes first: `loader: ConnectToSW (process N, sldworks …)` when SOLIDWORKS activates it, `loader: … resolved to …` when it binds the add-in to the running SOLIDWORKS' API libraries, and `loader: refused (process N): …` for a SOLIDWORKS this release does not support.
- `api-calls.log` holds every `sw_api_call`, one JSON line each: the target, member, arguments, result or error, and duration. Past 10 MB it becomes `api-calls.1.log` and a new one starts.
- `server-<yyyyMMdd>.log` is the MCP server's log. It records every tool call with its outcome code and duration, every change in what the server sees (`not_running`, `starting`, `loading`, `ready`, `crashed`, ...), every `LoadAddIn` with its result and how long the add-in's pipe took, and how each connection ended (crash, close, add-in turned off), with its evidence. The server also logs to stderr.

`SWMCP_LOG_LEVEL` (`trace`, `debug`, `information`, `warning`, `error`) sets the server's minimum level; the default is `information`. At `debug` the server also logs each call's parameters.

## Upgrading and uninstalling

To upgrade, install the new release the same way. Its `swmcp.exe` is in a new version folder, so run `claude mcp remove --scope user solidworks` and then the `claude_code` line it prints. The add-in and `swmcp.exe` of one release speak the same protocol version (each release's CHANGELOG entry names it), and a SOLIDWORKS that still has an older add-in loaded answers `addin_incompatible`. Close SOLIDWORKS and start it again from the 3DEXPERIENCE dashboard, and the next call loads the new add-in. The earlier version's folder stays until you uninstall.

```powershell
& "$app\swmcp.exe" uninstall
claude mcp remove --scope user solidworks
```

`uninstall` removes the add-in's registration and every version folder except the one it runs from, which it lists under `kept` for you to delete once it has exited. A folder that SOLIDWORKS still holds files in is kept too, with the reason: close SOLIDWORKS and run `uninstall` again. If SOLIDWORKS was running with the add-in loaded, run `uninstall` once more after closing SOLIDWORKS, which writes the add-in's `AddInsStartup` entry back as it exits. The preferences the add-in changes are put back whenever a client disconnects. Upgrading in place and a fuller uninstall are planned.

## What it can and cannot do

In your running SOLIDWORKS, an agent can:

- create, open, save and close parts and assemblies, and insert, place, mate, pattern, replace and explode components;
- Pack and Go a saved document into a folder, its copies checked to refer to each other (see **Pack and Go**);
- draw fully specified sketches in one call;
- add and edit the features listed above, each checked against the geometry it made and taken back when it is wrong;
- name faces, edges and features by references that survive rebuilds and reopening;
- read the feature tree, dimensions, mass properties, bounding box and rebuild errors, and measure;
- export parts and assemblies as STEP, Parasolid, STL and 3MF, and find interference between components;
- make sheet-metal parts with flanges, hems and bends, change their thickness, radius and allowance, flatten them, cut across bends, and write their flat patterns as DXF or DWG checked against the flat size;
- make drawings of parts and assemblies: sheets, model, projected, section, detail, auxiliary and flat-pattern views, broken views, exploded assembly views, dimensions, notes, centre marks and lines, datums and tolerance frames, bills of materials, revision and hole tables, and balloons, and the drawing's custom properties (see **Drawings**);
- export drawings as PDF, DXF and DWG, each file checked on disk;
- see a part, an assembly or a drawing sheet as a picture, with chosen entities highlighted (`sw_document_screenshot`);
- import STEP and IGES files as native parts and assemblies, and DXF profiles into sketches, each checked against the file (see **Import**);
- list the files a document or a file on disk uses, found, substituted or missing, and find which assemblies, drawings and parts in given folders use a file (see **References and where-used**);
- open 3DEXPERIENCE items read-only by their PLM id, and export them to a local folder as native files with every document they use (see **3DEXPERIENCE**);
- see what you have selected;
- reach the rest of SOLIDWORKS' API through `sw_api_call`.

In this release it cannot:

- mirror components (SOLIDWORKS 2027 SP0 makes no mirror through its API, #76 and #77), edit a component in the assembly's context, or use the mates listed under Known gaps (see **Assemblies**);
- make teardrop or rolled hems: `sw_sheetmetal_hem` makes closed and open hems and refuses the other two kinds (SOLIDWORKS 2027 makes a rolled hem through its API, and a later release adds it, #42);
- make sheet-metal corners, jogs, lofted bends, cross breaks, rips, gussets, tabs and slots, vents or forming tools, use bend or gauge tables, or put more than one sheet-metal body in a part;
- edit sheet formats or title blocks' geometry, dimension a drawing automatically, or make broken-out, half or aligned sections, cropped views (SOLIDWORKS 2027 SP0 gives no way to take a crop off again, #94), or weldment tables (see **Drawings**); a DWG's contents are not checked;
- set materials, appearances, equations, design tables or custom properties, except through `sw_api_call`;
- make variable-radius fillets or chamfers other than distance-angle and distance-distance, or do surface, multibody, weldment or direct-editing work;
- set a custom STL or 3MF mesh resolution, or write STEP AP242 on a seat without SOLIDWORKS MBD (see **Export**);
- start, restart or end SOLIDWORKS, or answer a 3DEXPERIENCE sign-in or licence prompt;
- write anything to the 3DEXPERIENCE platform, edit a platform document in place, search the platform, or download a whole bookmark at once, which is unavailable on R2027x (see **3DEXPERIENCE**);
- serve more than one client at a time;
- load a new add-in into a running SOLIDWORKS: an upgrade needs SOLIDWORKS started again.

It runs on Windows only and is tested on SOLIDWORKS 2027 SP0, every live suite and the canary; a later 2027 service pack loads through the same build (see Install).

## Development

### Requirements

- The .NET 10 SDK, to build. A per-user install works: `dotnet-install.ps1 -Channel 10.0` puts it in `%LOCALAPPDATA%\Microsoft\dotnet`. Then set `DOTNET_ROOT` to that folder, because `swmcp.exe` needs it to find the runtime.

### Build and test

```powershell
dotnet build SolidWorksMcp.slnx -c Release
dotnet test SolidWorksMcp.slnx -c Release --no-build
```

The build needs no SOLIDWORKS: the interop assemblies it compiles against are in `lib/solidworks/2027-sp0/` (SOLIDWORKS 2027 SP0, 35.0.0.5115). At run time the loader binds the add-in to the running SOLIDWORKS' own copies, whatever its service pack; `SupportedSolidWorks` in the contracts names the supported versions.

### Run from a build

```powershell
$dev = "$env:LOCALAPPDATA\solidworks-mcp\dev"
dotnet publish src/SwAgent.Mcp -c Release -o $dev
& "$dev\swmcp.exe" addin register
claude mcp add solidworks -e "DOTNET_ROOT=$env:LOCALAPPDATA\Microsoft\dotnet" -- "$dev\swmcp.exe" serve
```

A build is not self-contained, so `swmcp.exe` needs `DOTNET_ROOT`. `addin register` writes the add-in's COM registration and SOLIDWORKS' add-in keys under `HKCU`. `swmcp addin status` shows them, and `swmcp addin unregister` removes them.

### Releases

`.github/workflows/release.yml` builds a release from a `v*` tag. It builds, tests, packs the zip with `build/release/pack.ps1`, and checks it with `build/release/smoke.ps1`, which installs and uninstalls it on the runner. It then publishes the zip and its SHA-256 as a GitHub Release, whose notes carry the version's `CHANGELOG.md` section and link the pull request that carries the commit's live-suite report. A pull request that changes the workflow or `build/`, and a run started by hand (`dry_run` is on by default), do everything but the release and upload the zip as an artifact. To build the same zip here:

```powershell
./build/release/pack.ps1 -Version 0.1.0-local.1 -Output dist
```

`smoke.ps1` installs into your own `%LOCALAPPDATA%` and `HKCU`, so it runs only on a GitHub-hosted runner.

### Live fault suite

`tests/SwAgent.Live.Tests` drives a real SOLIDWORKS through the client library, exactly as `swmcp serve` does. It covers:

- the add-in loaded by the first call;
- preferences applied per connection and restored;
- `sw_status` answering while SOLIDWORKS is busy;
- `busy`, `timeout` and the late `operation.completed`;
- dialogs during an operation and with nothing running;
- a second client;
- the client dropping the pipe;
- SOLIDWORKS killed mid-operation (`sw_crashed`);
- SOLIDWORKS closed normally (`sw_not_running`);
- reattaching after each restart;
- a reference to a face that a dimension change removed (a pocket deepened through the block: `reference_unresolved`, nothing changed);
- a change while a sketch is open for editing (`busy` with `user_editing`; the suite opens the sketch itself);
- a dialog in the middle of a feature (`dialog_open`, answered with `sw_dialog_respond`: OK completes the fillet, Cancel takes it back). SOLIDWORKS' feature calls raise no prompt through the API, so the suite has the add-in show one (`diag.arm_dialog`).

A 3DEXPERIENCE sign-in or licence window is never answered: `sw_status` and `addin.state` mark it `needs_person`, `sw_dialog_respond` refuses it, and the suite stops for you.

Every case is skipped unless `SWMCP_LIVE=1`, so a plain `dotnet test` and CI never touch SOLIDWORKS.

Run it with SOLIDWORKS closed, or started from the 3DEXPERIENCE tab with no documents open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.FaultSuite"
Remove-Item env:SWMCP_LIVE
```

A run looks after the two switches the add-in's diagnostic operations depend on, so it does not matter how SOLIDWORKS was last started:

- It sets `HKCU\Software\solidworks-mcp\Diagnostics` to 1 when it starts and deletes it at the end. The add-in reads it when it loads.
- `swmcp addin register` makes SOLIDWORKS load the add-in as it starts (`HKCU\Software\SolidWorks\AddInsStartup`), before a run can turn diagnostics on. If SOLIDWORKS is not running, the run turns that off before it asks for SOLIDWORKS to be started, so the add-in loads on the run's first call with diagnostics on, and puts it back as it was at the end. If SOLIDWORKS is running with the add-in loaded without diagnostics, the run asks you (`ACTION`) to close it, waits for it to exit, and then asks for it to be started again.

It writes to `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>\`:

- `progress.log`, which you follow while it runs. A line starting `ACTION` asks for something only you can do: close SOLIDWORKS, start it from the 3DEXPERIENCE tab, open Tools > Options, edit a sketch or open a PropertyManager. A line starting `STOP` ends the run.
- `client.log`.
- `report.md`, with the SOLIDWORKS revision, the versions, and a result per case.

The suite ends SOLIDWORKS twice. Each time it first reads the open documents again through its own connection, and it refuses if a document it did not create is open, or a dialog is open. It ends SOLIDWORKS only by process id. It creates documents only under `%LOCALAPPDATA%\solidworks-mcp\live-scratch\`.

#### Parts suite

`PartsSuite` checks documents, references, inspection, selection, sketches, dimensions and features against exact geometry: a 40 x 20 x 10 mm block must measure 8000 mm³, its top face must be the one face whose normal is +Z, a reference to it must survive a rebuild, a save as and a close and reopen, a fully dimensioned plate sketch must read back fully defined, setting the block's depth to 15 mm must make it 12000 mm³, a change that over-defines a sketch must leave it as it was, a 5 mm radius hole through the block must take 785.398 mm³, a 2 mm fillet on a 10 mm edge 8.584 mm³ and a 2 mm chamfer 20 mm³, a tube revolved from a 10 x 30 profile must be 28274.334 mm³, extrudes up to next, mid-plane, reversed, both ways, drafted and thin-walled must make exactly the box and volume asked for, a fillet too big for its edge or a cut that misses the part must leave it as it was, a circle swept 30 mm along a line must be 2356.194 mm³, a loft from a 20 mm square to a 10 mm one 10 mm above it 2333.333 mm³, the block shelled open at the top with 2 mm walls 3392 mm³, its side drafted 5° must change by 87.489 mm³, two Ø5.0 holes through it must take 392.699 mm³, patterns and a mirror of holes must take each hole's volume once per instance, the block mirrored about its side must be 16000 mm³, and a hole suppressed in one configuration must be there in the other, each export format (STEP AP214 and AP242, Parasolid, STL coarse, fine and custom, 3MF) must be written with its header while the part keeps its path and unsaved changes and the export preferences read back as they were, and `sw_api_call`'s `GetMassProperties2` must agree with `sw_model_mass` in SI units, suppress a hole with its rebuild status, and refuse `CloseDoc`. Two cases ask you to edit a sketch and to open a PropertyManager by hand, and are skipped after 3 minutes if nobody does. It never ends SOLIDWORKS. It needs the add-in loaded with diagnostics on, as the fault suite does (it looks after that the same way), and stops if any document it did not create is open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.PartsSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-parts-suite\report.md`.

Its case 33 is the build-a-part scenario. It plays `tests/SwAgent.Live.Tests/Scenarios/bracket.transcript.json` through the MCP server's own tools, as an agent would: a 60 x 50 x 40 mm L-bracket of 6 mm stock with a 5 mm inside fillet and two 5 mm holes. The bracket must come out at 24938.982 mm³ with its centre of mass at (18.276, 13.621, 0) mm, and its STEP copy must be written. The calls and their answers are kept in the run's `bracket-transcript.jsonl`.

#### Sheet-metal suite

`SheetMetalSuite` checks the sheet-metal tools against the bend arithmetic and against the sizes CADapter measured on SOLIDWORKS 2026: a 100 x 60 x 2 mm tab must be 12000 mm³ and flat 100 x 60; a 25 mm flange at R 3 must flatten to 83.2832 mm across at K 0.5, 82.0265 at K 0.1 and 84.5398 at K 0.9; four 20 mm flanges must make a 100 x 60 x 22 mm box that flattens to 136.5664 x 96.5664 mm at the same volume; an L of 60 x 40 x 50 mm with a 2 mm wall must convert and flatten to 96.2832 x 50 mm; a hole cut across an unfolded bend must fold with it, and one reaching into the side that turns must be refused; the flat pattern's DXF must have the flat size, with and without bend lines, whether the part is folded, flattened or has unsaved changes; and a part never saved must be refused with no dialog opened. One case asks you to open a PropertyManager by hand, and is skipped after 3 minutes if nobody does. It needs the add-in loaded with diagnostics on, as the parts suite does, and stops if any document it did not create is open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.SheetMetalSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-sheet-metal-suite\report.md`.

Its case 23 is the build-an-enclosure scenario. It plays `tests/SwAgent.Live.Tests/Scenarios/enclosure.transcript.json` through the MCP server's own tools: a 100 x 60 mm blank of 2 mm sheet, a 25 mm flange, a 10 mm closed hem, and a 4 mm relief hole cut across the flange's unfolded bend where it meets the base, folded back. Its flat must be 100 mm by 60 + 23.2832 mm plus the hem's share (measured on a tab with that hem alone), and its DXF must be that size. The calls and their answers are kept in the run's `enclosure-transcript.jsonl`.

#### Assemblies suite

`AssembliesSuite` checks assemblies against exact positions: a component inserted at a point must read back there within 0.001 mm; a face named three ways must be one face; a concentric pin must sit on its hole's axis and an over-defining mate must leave every component where it was; a 3 x 2 grid of cubes 20 and 15 mm apart and pins round a hole must land where the spacing puts them; two blocks overlapping 10 x 20 x 10 mm must interfere by 2000 mm³; an exploded view's three steps must move their components by exactly the distance asked, with the assembly collapsed after, and deleting it must leave it empty; a STEP export must hold an occurrence per component; a mate stopped by a dialog and answered Cancel must be taken back with the pin where it was. It never ends SOLIDWORKS. It needs the add-in loaded with diagnostics on, as the parts suite does, and stops if any document it did not create is open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.AssembliesSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-assemblies-suite\report.md`.

Its case 32 is the build-an-assembly scenario. It plays `tests/SwAgent.Live.Tests/Scenarios/stand.transcript.json` through the MCP server's own tools: an 80 x 40 x 10 mm plate, a 40 x 20 x 10 mm bracket and a Ø10 x 20 mm pin, each sketched and extruded, then assembled with the bracket pinned to the plate. The plate must end at (0, 0, 0), the bracket at (10, 10, 10) and the pin at (20, 20, 0), every component fixed or fully defined, with no interference, an exploded view, and a STEP file holding three occurrences. The calls and their answers are kept in the run's `stand-transcript.jsonl`.

#### Assembly and drawing extras suite

`AssemblyDrawingExtrasSuite` builds its own blocks and one assembly of them, checks that a rebuild, a part change and a mate put the user's selection back, makes a limit, a symmetric and a profile-centre mate and measures each, reads every mate back with `sw_mate_list`, and records the `AddMate5` selection each advanced mate took from the add-in log. For 12.B it also builds a set of mechanisms and makes each mechanical mate, driven where SOLIDWORKS allows, and checks that the kinds SOLIDWORKS 2027 cannot make are refused with their issue. For 12.C it checks that `sw_component_mirror` is not offered, and replaces a pin with a pin of the same diameter (mates kept, or refused and put back) and with a block (refused and put back; then kept with `allow_broken_mates`, and replaced back):

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.AssemblyDrawingExtrasSuite"
Remove-Item env:SWMCP_LIVE
```

For 12.D it packs the mechanisms with their drawing into a new folder, refuses unsaved changes, `flatten: false` and an existing target, and opens the copies with the originals closed. For 12.E it builds a chamfered block and a bar, makes an auxiliary view of the inclined face and measures it at true size, breaks the bar's view with a dimension across the break and takes the break out again, and checks that crops, `label`, `flip` and `gap_mm` are refused naming their issues. For 12.F it puts a revision table on a sheet, adds revisions A and B and checks each row reads back (the Revision property is reported, not checked: #97), makes hole tables of a plate with four Ø6 holes by its face and by two named holes, each row checked against the model, and deletes the tables.

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-assembly-drawing-extras-suite\report.md`.

`MechanicalMateDiagnostics` (needs diagnostics on, which the run sets) tries every `AddMate5` selection the add-in knows for each mechanical kind, reads each mate's values back raw, sets values through the mate's dimensions where its definition does not take them, and drives the first that worked. It is how 12.B's selections, units and gaps were found:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.MechanicalMateDiagnostics"
Remove-Item env:SWMCP_LIVE
```

`ComponentDiagnostics` (needs diagnostics on) asks `ReplaceComponents2` and `MirrorComponents3` one selection recipe at a time and reads back what each made. `MirrorArrayProbe` is Q1564's object-array probe: it runs only for a kind every selection failed for, and never once that kind is a gap. They are how 12.C's selections and gaps were found:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.ComponentDiagnostics"
Remove-Item env:SWMCP_LIVE
```

`PackAndGoDiagnostics` (needs diagnostics on) packs 12.C's models four ways through `diag.pack_and_go` and opens the copies, and `PackAndGoFolderDiagnostics` packs an assembly whose parts sit beside it, below it and outside its folder with `flatten` off; they are how 12.D's findings were measured:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.PackAndGoDiagnostics|FullyQualifiedName~SwAgent.Live.Tests.PackAndGoFolderDiagnostics"
Remove-Item env:SWMCP_LIVE
```

`ViewExtrasDiagnostics` (needs diagnostics on) asks `diag.view_extras` for auxiliary views, breaks, crops and uncrops one recipe at a time; it is how 12.E's findings were measured:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.ViewExtrasDiagnostics"
Remove-Item env:SWMCP_LIVE
```

`TableDiagnostics` (needs diagnostics on) asks `diag.tables` for revision tables, revisions and hole tables one recipe at a time; it is how 12.F's findings were measured:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.TableDiagnostics"
Remove-Item env:SWMCP_LIVE
```

#### Drawings suite

`DrawingsSuite` checks drawings against exact values on a 60 x 40 x 20 mm block with a Ø10 mm hole at (20, 20), drawn on an A3 sheet at 1:1: every view's drawn extents must be the block's projected box to 0.01 mm, a section through the hole must hatch (60 - 10) x 20 = 1000 mm², a detail must draw the hole at 2:1 inside its circle, the tab's flat pattern must be drawn 100 x 83.2832 mm with one bend line, imported dimensions must equal the model's, reference dimensions must read 60.000 mm, 10.000 mm and 90.00°, a datum and a position tolerance must attach to their edges, an assembly of the block and a pin must be drawn exploded with the pin 40 mm out, its bill must have two rows and its balloons be numbered to it, and the drawing's PDF must have a page per sheet of its size, its DXF the largest view where the drawing draws it, and its DWG an `AC10xx` header. Two cases ask you to edit the sheet format and a view's sketch by hand, and are skipped after 3 minutes if nobody does. It never ends SOLIDWORKS. It needs the add-in loaded with diagnostics on, as the parts suite does, and stops if any document it did not create is open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.DrawingsSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-drawings-suite\report.md`.

Its case 40 is the make-a-drawing scenario. It plays `tests/SwAgent.Live.Tests/Scenarios/drawing.transcript.json` through the MCP server's own tools: the block and a Ø10 x 30 mm pin, sketched, extruded and assembled with an exploded view; a drawing with the block's front, top and right views and section A, its dimensions imported, its width and the hole's diameter dimensioned, datum A and a position tolerance of Ø0.1 to A; an Assembly sheet with the assembly exploded, a bill of materials and balloons; then the drawing saved and written as PDF. The width must read 60.000 mm, the diameter 10.000 mm, the bill two rows, and the PDF two A3 pages. The calls and their answers are kept in the run's `drawing-transcript.jsonl`.

#### Model-data suite

`ModelDataSuite` checks custom properties, materials, equations and appearances. A 40 x 20 x 10 mm block takes typed properties on its file and on two configurations. They read back typed, and the active configuration does not change. `$PRP:"PartNo" block` resolves to `BLK-001 block`, and `"SW-Mass@block.SLDPRT"` resolves to the mass `sw_model_mass` gives. A property deleted is gone, and an unknown name deletes nothing. An assembly takes file and configuration properties. A drawing's properties written through `sw_property_set` read the same through `sw_drawing_properties`. The material cases list AISI 1020 at 7900 kg/m³. On a second block they set it on the configuration Long only: 63.2 g, while Default keeps its material. They set 6061 Alloy on Default without activating it, and it weighs 21.6 g once Default is active. A two-body part's 10 mm cube takes Copper as its own (72.1 g in all), then the part's material again. `AISI 102` is refused with the nearest names, and an assembly is refused naming its part file. `"SW-Mass@mblock.SLDPRT"` follows the material, from 63.20 to 21.60. The equation cases drive a third block's width with the global variable `Width`: 8000 mm³ at 40 mm and 12000 mm³ at 60 mm. A value written in the configuration Long while it is active gives Long 16000 mm³ and leaves Default at 12000 mm³, and a list of configurations without the active one is refused. An equation that does not solve is rolled back. `sw_dimension_set` on the driven dimension is refused, and so is deleting a global variable in use. A part in inches still answers in mm, and an assembly's equation drives a component's dimension. The appearance cases give a fourth block `#3366CC` at 0.25 in both configurations and `#CC3333` in Long only, while Default stays active and keeps its colour. A feature takes `#33CC33` and one of its faces `#FFCC00` in Default only, and the face cleared shows the feature's colour again. A two-body part's cube takes its own colour in the active configuration, and naming another configuration for a body is refused. In an assembly the component and the assembly take their own, and the part's file keeps its colour. A bad colour, a face named by name and an unknown body are refused with nothing written. It never ends SOLIDWORKS. It needs the add-in loaded with diagnostics on, as the other suites do, and stops if any document it did not create is open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.ModelDataSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-model-data-suite\report.md`.

#### Model I/O suite

`ModelIoSuite` makes the same 60 x 40 x 20 mm block with its Ø10 mm hole, an assembly of two of them and an A3 drawing of the block, and pictures each with `sw_document_screenshot`: the block isometric into the screenshots folder, front in wireframe at 400 x 300 to a path (refused a second time without `overwrite`), from your current view, with the hole's cut highlighted (the selection must come back empty), the assembly, and the drawing's sheet while the block stays the active document. Every PNG is read back by the suite as well as by the add-in, and a zoomed one must not run off either side. Case 8 calls the tool through the MCP server and expects an `image/png` block holding the file's bytes. Case 9 reports the smallest share of non-background pixels and the smallest span seen, for the models and for the sheet apart, which is what `PictureFile`'s blank thresholds (the models' and the drawings') are set below, and which pictures were re-centred. Cases 10 to 19 import: the block written as STEP by `sw_export_part` and imported back must have the block's volume and box; its IGES (written through `sw_api_call`) must come back as one solid; the same STEP with its length unit made inches must come in 25.4 times bigger; the assembly's STEP must come back as an assembly of two, which `sw_document_save_as` refuses until its parts are saved; and imports with `save_as` are saved where asked, an assembly's parts first, a second one into the same folder refused. A DXF plate (a rectangle, a hole and a slot) comes in on Front with its counts, extents and three closed contours, and extrudes to the plate's volume; the inch DXF comes in on the plate's face at an origin, and one without units is refused until `units` is given. The import preferences must read the same before and after every import, and no dialog may be left open. Cases 20 to 27 make their own files in `refs\` (a plate, an assembly of it, an assembly of that, a drawing of the plate, a part derived from it, and an assembly whose part sits in a subfolder) and close them: `sw_file_references` must read the closed top assembly by level without opening it, the open assembly's and drawing's files as `sw_assembly_components` and `sw_drawing_read` name them, and the derived part's plate as external; the subfolder's part renamed away must be missing, and moved beside the assembly substituted. `sw_file_where_used` must find the plate's three direct users and the top assembly through the sub-assembly, a part by its file name, and a text file named `.SLDASM` as unreadable; over 1000 copies of the sub-assembly it must stop at `max_files` with `complete: false`, then read them all and report its time per file. It never ends SOLIDWORKS, and stops if any document it did not create is open:

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.ModelIoSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-model-io-suite\report.md`.

#### Platform suite

`PlatformSuite` checks swmcp's 3DEXPERIENCE support against the owner's tenant. It checks that SOLIDWORKS is online to the platform (`sw_platform_status`), and that a local part has no platform identity and still saves. It runs `diag.platform_probe` on a fixture: the PLM Services add-in's API where it binds, an open by PLM id (read-only), and Pack and Go of the fixture part and assembly. On the platform part the probe opened, `document.save`, `document.save_as` and the escape hatch's saves must all be refused. It exports the fixture assembly and part with `platform.export` and opens the copies from another folder with nothing missing, checks `platform.item`, `platform.bookmarks` and `platform.bookmark_export` (or that they say they are unavailable), and opens the fixture part and assembly with `document.open` by `plm_id`: read-only, components resolved, saves refused. It never writes to the platform.

It needs SOLIDWORKS signed in to 3DEXPERIENCE, and a fixture the owner makes by hand: a bookmark `swmcp-suites` holding `swmcp-part`, `swmcp-pin` (two revisions, one released), `swmcp-assembly` of both, and a drawing of the assembly. The fixture's ids go in `%LOCALAPPDATA%\solidworks-mcp\platform-fixture.json`, which is never committed:

```json
{ "part": "<PLM id>", "assembly": "<PLM id>", "bookmark": "<bookmark id>" }
```

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.PlatformSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-platform-suite\report.md`. It gives the probe's results by shape, with ids, tenant and addresses replaced. The probe's raw result, `platform-probe.raw.json` beside it, holds the tenant's data. It stays on the machine and is never attached to a pull request.

#### Advanced-modelling suite

`AdvancedModellingSuite` checks multibody parts (and, from plans 11.B to 11.F, 3D sketches, curves, threads, surfaces and weldments). Its part holds two 20 mm cubes overlapping by 10 mm. Their references survive a forced rebuild. A 3 mm hole through both, scoped to one cube, takes 565.487 mm³ from it and nothing from the other. Adding the cubes gives 12000 mm³, subtracting one from the other 4000 mm³, their common part 4000 mm³. A copy moved 50 mm along x is centred at x 70, and a cube turned 90° about z is centred at (-10, 10, 10). Deleting a cube leaves the other, keeping one deletes the other, and wrong requests change nothing. Every change is deleted again before the next case. Its sketch cases (13 to 18) work on a 40 × 20 × 10 block of their own: a fully defined 3D sketch of a 100 × 60 × 40 box's edges, read back in the part's coordinates; the block's top face converted onto front (120 mm) and offset 5 mm outward (160 mm); a 2 mm circle swept along a 3D-sketch line (π × 50 mm³); and refusals that leave the box untouched. Its surface cases (29 to 36 without 31, capped ends: #78) work on a block of their own: an open 30 mm line extruded 20 mm (600 mm²), a half circle of radius 10 mm extruded 20 mm (200π mm²), a 10 mm line 20 mm from its axis revolved a full turn (400π mm²) and a quarter turn (100π mm²), a 10 mm line swept 50 mm along its normal (500 mm²), a loft between two lines bounded by both, planar surfaces in a 40 × 40 square (1600 mm²) and in the block's top edges (800 mm²), and refusals that make nothing. Its surface-editing cases (37 to 43 without 40, trimming: #81) work on the same block. They cover: the block's top face offset 5 mm (800 mm²), and the top and a side copied (1200 mm²); a 20 mm cube's walls and floor knitted into one (2000 mm²), and with its lid into a solid (8000 mm³); a tube's top filled and then merged; a 40 × 40 planar surface thickened 2 mm (3200 mm³); and refusals that make nothing. Its weldment cases (44 to 50) work on a part of their own: the profile library's ISO square tube 40 x 40 x 4 (534.796 mm²); a 400 × 300 frame of it in a 3D sketch, mitred, four members of their lengths × 534.796 mm² in two cut-list items of two; a 100 mm member capped at both ends and trimmed to a plane at 80 mm; a 50 × 50 gusset in the frame's corner (6250 mm³), and a 40 × 20 one at the edge's start (2000 mm³); a property written on a cut-list item; and refusals that make nothing. Each surface case first deletes anything an earlier one left, so one failure does not fail the next.

```powershell
$env:SWMCP_LIVE = "1"
dotnet test tests/SwAgent.Live.Tests -c Release --filter "FullyQualifiedName~SwAgent.Live.Tests.AdvancedModellingSuite"
Remove-Item env:SWMCP_LIVE
```

Its report is in `%LOCALAPPDATA%\solidworks-mcp\live-runs\<run>-advanced-modelling-suite\report.md`.

The canary, `Canary`, checks that a sketch call made through COM from outside SOLIDWORKS still crashes it. It is expected to crash SOLIDWORKS. It crashed SOLIDWORKS 2027 SP0 as it did 2026 SP4 (7.C). It never runs by default: it needs `SWMCP_CANARY=1` as well, and is run on its own with `--filter "FullyQualifiedName~Canary"`, after a SOLIDWORKS update.
