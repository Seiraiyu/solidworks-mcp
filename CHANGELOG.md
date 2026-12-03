# Changelog

Each release of solidworks-mcp. The version numbers follow semantic versioning; until 1.0.0 a minor version may change
tools and their parameters.

## 0.6.0

The 3DEXPERIENCE and API gaps release. solidworks-mcp now knows which documents live on the 3DEXPERIENCE platform and
never writes to them; it opens platform items read-only by PLM id and exports them as local files. It adds custom
properties, materials, equations and appearances; screenshots, import, references and where-used, and Pack and Go;
bodies, 3D sketches, curves and cosmetic threads, surfaces and weldments; advanced and mechanical mates and component
replacement; auxiliary and break views; and revision and hole tables. Every change is checked by measuring what
SOLIDWORKS built and rolled back on failure. Where SOLIDWORKS 2027 SP0's API cannot do something, the tool refuses it
and names its issue (see Known limits). Still SOLIDWORKS 2027, any service pack. The add-in and swmcp speak protocol 40
(0.5.0 spoke 18). Install 0.6.0, then close SOLIDWORKS and start it again from the 3DEXPERIENCE dashboard so it loads
the new add-in.

### 3DEXPERIENCE awareness and guards

- Every document says whether it lives on the 3DEXPERIENCE platform: `platform` (its PLM id and model type) in each
  document's info, read with SOLIDWORKS' documented `GetPLMID`.
- `sw_platform_status`: whether SOLIDWORKS is online to the platform, and which calls of the PLM Services add-in's API
  swmcp can use now.
- swmcp never writes to the platform: `sw_document_save` and `sw_document_save_as` refuse a platform document, and an
  assembly that would save one first, with the new `platform_document` (exit 33). The escape hatch refuses
  `SaveTo3DExperience`, `Make3DExperienceCompatible`, `Set3DExperienceType` and any save of a platform document.
- `platform_unavailable` (exit 23) and the `operation.progress` event, for the platform calls to come.
- On SOLIDWORKS R2027x the PLM Services add-in does not hand out its API object, so its calls are reported
  unavailable; no other route binds it (#58).

### 3DEXPERIENCE export

- `sw_platform_export`: exports 3DEXPERIENCE items to a local folder as native SOLIDWORKS files with every document
  they use, through Pack and Go, each in its own subfolder; references, as SOLIDWORKS resolves them, are checked to
  stay inside it. It opens and closes each item itself, and skips an item already open.
- `sw_platform_item` and `sw_platform_bookmarks`: what swmcp can read of an item and its bookmarks.
- `sw_platform_bookmark_export`: downloads a whole bookmark when the PLM Services add-in's API can be used. That API
  is unavailable on R2027x (#58), so it says so and points to `sw_platform_export`.
- The escape hatch refuses Save members on a document that uses a platform document with unsaved changes, and the
  platform bridge binds again after a sign-out or a lost add-in (#54).

### 3DEXPERIENCE: open from the platform

- `sw_document_open` takes `plm_id`: it opens a 3DEXPERIENCE item from SOLIDWORKS' work folder, always read-only,
  with an assembly's components resolved. `path` is now optional: give one or the other. `read_only: false` with
  `plm_id` is refused.
- `sw_platform_export` marks an item `failed` when SOLIDWORKS raises a COM error while packing it or checking its
  references, and keeps the other items' outcomes. Until now the whole call failed.
- The README's new **3DEXPERIENCE** section says what works on R2027x (awareness, guards, open by PLM id, export) and
  what does not (whole-bookmark download, revisions, maturity and bookmarks: #58), with the backup workflow.

### Custom properties

- `sw_property_list`, `sw_property_set` and `sw_property_delete`: typed custom properties (text, number, date,
  yes/no) of parts, assemblies and drawings, the file's own and each configuration's, with links resolved. Every
  write is checked and rolled back on failure.
- `sw_drawing_properties` is deprecated: use `sw_property_list` and `sw_property_set`. It still works, and is
  removed in a later release.

### Materials

- `sw_material_list`, `sw_material_get` and `sw_material_set`: materials from SOLIDWORKS' material databases, with
  their densities, set on a part's configurations or on its bodies. Each change is checked by reading it back and by
  the mass it gives, and rolled back on failure. An assembly is refused with its part files.

### Equations

- `sw_equation_list`, `sw_equation_set` and `sw_equation_delete`: equations and global variables of parts and
  assemblies. They are listed with what they evaluate to (dimensions in mm and degrees), added or changed in every
  configuration or in those named, and deleted. Each change is solved, rebuilt, checked by the dimensions it drives,
  and rolled back on failure.
- `sw_dimension_set` refuses a dimension an equation drives and names the equation. Until now it set the value, and
  the next rebuild undid it.

### Appearances

- `sw_appearance_list`, `sw_appearance_set` and `sw_appearance_clear`: the colour and transparency of a part or
  assembly, and of a body, feature, face or component, per configuration (a body's in the active configuration).
  Each change is read back within 1/255 and rolled back on failure.
- A known limit on SOLIDWORKS 2027: once a part has its own colour in one configuration, the others show their
  material's colour as their own (README, **Appearances**).

### Bodies

- `sw_body_list`, `sw_body_combine`, `sw_body_move_copy` and `sw_body_delete`: a part's solid and surface bodies
  listed with references, volumes and centres, and combined, moved, copied and deleted, each
  checked by the bodies' measured volumes and centres and rolled back on failure.
- Bodies are references (`r1.body.…`). `sw_model_find` takes `body`; `sw_feature_extrude`, `sw_feature_revolve`,
  `sw_feature_sweep` and `sw_feature_loft` take `bodies`, the bodies they act on.
- Every model change reports surface bodies before and after, and their area.

### 3D sketches, convert and offset

- `sw_sketch_create_3d`: 3D sketches of lines, centerlines, splines and points, with along-x/y/z and on-plane
  relations and dimensions, checked point by point. `sw_sketch_read` and `sw_sketch_modify` read and change them, and
  sweeps and lofts take them as paths and guides.
- `converts` and `offsets` in sketches: the part's edges, faces' loops and other sketches' entities brought into a
  sketch, as they are or offset by a distance, checked by length and distance and rolled back on failure.

### Curves and cosmetic threads

- `sw_curve_helix`, `sw_curve_through_points`, `sw_curve_projected` and `sw_curve_composite`: helices and
  spirals, curves through points, and projected and composite curves, each checked by
  measuring what SOLIDWORKS built and rolled back on failure. Sweeps take curves as paths and guides, lofts as guides.
- `sw_feature_cosmetic_thread`: cosmetic threads on holes and shafts by ISO or ANSI metric size, the cylinder checked
  against the size before anything is made, and the thread read back after.
- Split lines are not offered yet: on SOLIDWORKS 2027 no call shape of its API made one (#73).

### Surfaces from sketches

- `sw_surface_extrude`, `sw_surface_revolve`, `sw_surface_sweep`, `sw_surface_loft` and `sw_surface_planar`:
  extruded, revolved, swept, lofted and planar surfaces from sketches (planar from edges too), each checked by
  measuring the surface bodies SOLIDWORKS built (their area against the profile's, their open edges against the
  profile) and rolled back on failure. Surfaces leave the solid bodies as they were.
- Capped surface-extrude ends are not offered yet: on SOLIDWORKS 2027 the API caps only one end (#78).

### Surface editing

- `sw_surface_offset`, `sw_surface_knit`, `sw_surface_fill` and `sw_surface_thicken`: faces offset or copied into
  surfaces, surfaces knitted together (into a solid where they close), patched and thickened into solids. Each is
  checked by measuring what SOLIDWORKS built (areas, open edges, distances and volumes) and rolled back on failure.
- Trimming surfaces is not offered yet: on SOLIDWORKS 2027 the API trims only a side it picks itself (#81).
- `sw_model_find` without `body` searches every body of a part, surface bodies too (it searched the solid bodies
  only, so a surface's edges could be found only by naming its body).

### Weldments

- `sw_weldment_profiles`: SOLIDWORKS' weldment profiles, with each size's area from its own data file. When none of
  the profile folders the setting names exists, the running version's own folder is read; the setting is never changed.
- `sw_weldment_structural_member`, `sw_weldment_trim_extend`, `sw_weldment_end_cap` and `sw_weldment_gusset`:
  structural members along straight 2D and 3D sketch lines, checked against the profile's area, trimmed and extended,
  capped and gusseted, each checked by measuring what SOLIDWORKS built and rolled back on failure.
- `sw_weldment_cut_list` reads a part's cut list; `sw_property_list`, `sw_property_set` and `sw_property_delete` take
  `cut_list_item` for an item's properties.
- Not offered yet, because SOLIDWORKS 2027 does not take them through its API: a member's corner gap, mirror and
  alignment, or several groups of segments in one call (#86: a second group is refused; make it with its own call),
  a trim's weld gap (#87), chamfered end caps (#88), and polygonal or chamfered gussets (#89).

### Import

- `sw_file_import`: a STEP or IGES file as a new native part or assembly (never a 3D Interconnect link), checked
  against the file's own solids and assembly occurrences, with its box, volume and units; saved with its parts when
  asked. The preferences it needs are set for the call and put back. A check that fails closes the import unsaved.
- `sw_sketch_import_dxf`: a DXF profile in a new sketch on a plane or planar face, its INSERTed blocks expanded,
  checked against the DXF's counts and extents within 0.01 mm, with the closed contours an extrude needs. A DXF
  without units needs `units`. Rolled back on failure.
- `sw_document_save_as` refuses an assembly whose parts have never been saved, naming them, instead of letting
  SOLIDWORKS ask where to save them.

### References and where-used

- `sw_file_references`: the files an open document or a file on disk uses (components, drawing models, external
  references), each with the path it stores, where SOLIDWORKS finds it, and found, substituted, missing or unsaved;
  nested by level; an open document's external references with their feature, status and configuration. Checked
  against the disk, `sw_assembly_components` and `sw_drawing_read`. A file on disk is read without opening it.
- `sw_file_where_used`: the assemblies, drawings and parts in given folders that use a file, directly or through
  another, by stored path or by file name. Stops at `max_files` or 80% of the deadline with `complete: false`
  instead of timing out, and reading the users again stops at 95%; unreadable files are listed and skipped.

### Pack and Go

- `sw_document_pack_and_go` copies a saved part, assembly or drawing, with every document it uses, into a folder with SOLIDWORKS' Pack and Go: `include_drawings`, `prefix` and `suffix`; Toolbox parts stay where they are (`kept_outside`).
- Refused before anything is written: a document never saved (an imported part counts, whatever its path), unsaved changes (Pack and Go copies what SOLIDWORKS holds in memory), a 3DEXPERIENCE document (use `sw_platform_export`), a target file that exists, the document's own folder with no prefix or suffix, and `flatten: false` (a known gap: SOLIDWORKS 2027 SP0 keeps each copy's full source path instead of the folders below the document's).
- Checked on disk: every copy is there and not empty, every reference a copy stores is found in the folder before the original (`found_at`), and the originals are unchanged; a failed check deletes every file the call wrote. A Pack and Go that does not list the document itself fails before anything is written. An assembly it packs, and its drawing with `include_drawings`, are listed in `marked_dirty` and never saved behind you.

### Screenshots

- `sw_document_screenshot`: SOLIDWORKS' own picture of a part, an assembly or a drawing sheet, as a PNG returned to
  the agent as an image and kept on disk, checked not to be blank. The view, display style, sheet, selection and
  active document are put back afterwards and read back to prove it; nothing is saved. A drawing sheet keeps its
  layout; only a model is re-centred.

### Advanced mates

- `sw_mate_symmetric` and `sw_mate_profile_center`: advanced mates, each checked by measuring its
  condition after the solve (0.001 mm, 0.01°) and deleted with the components put back if it does not hold.
- Limit mates: `sw_mate_add` and `sw_mate_edit` take `min_mm`/`max_mm` or `min_deg`/`max_deg`. Limits are checked by
  reading them back and the value within them; `drive` in the result says why nothing is driven (SOLIDWORKS 2027's
  IDragOperator moves a component without respecting its mates, #60). `sw_mate_list` reads every mate's kind, limits and values, and `sw_mate_edit` suppresses any mate.
- Width mates are not made: SOLIDWORKS 2027 SP0 refused AddMate5 for every selection tried (#61); `sw_mate_list`
  reads existing width mates.
- Every change, and `sw_document_rebuild`, puts back what the user had selected (SOLIDWORKS 2027 clears the selection
  on rebuild); anything the change deleted is listed as `selection_lost` (issue #52).

### Mechanical mates

- `sw_mate_gear`, `sw_mate_screw` and `sw_mate_slot`: mechanical mates made by selection, with their values read back
  and their conditions measured. A value SOLIDWORKS does not hold fails the check, and the mate is deleted with the
  components put back. A screw is driven through the mate solver: a temporary angle mate turns the driver 10° and then
  5° back, solved by rebuilding, with the advance measured at each step. `IDragOperator` ignores mates on SOLIDWORKS
  2027 (#60). The result's `drive` says how each mate was checked. If the driver turns on the first step but is held
  on the second, the first step is still measured, so a wrong advance fails. A driver that does not turn at all is
  checked statically, and `drive` says why.
- A gear's ratio reads as SOLIDWORKS holds it, `ratio_b / ratio_a`. A gear is checked statically (#70).
- A screw's advance is set through the mate's own dimension: its definition's setter does not take it on 2027 SP0.
- `sw_mate_rack_pinion` (#69), `sw_mate_hinge` (#68) and `sw_mate_cam` (#67), and a slot's `option: percent` (#72),
  refuse on SOLIDWORKS 2027 SP0 before anything is selected: no selection tried made them hold.
- `sw_mate_list` reads a mate's `pinion_diameter_mm` and `reverse`.

### Mirror and replace components

- `sw_component_replace` replaces components' file with another part or assembly by selection, with mates
  re-attached, in the configuration given or the file's active one. `all_instances` replaces every top-level instance of
  the same file. Each mate that used them is listed `kept` or `broken`. A broken mate puts the old file back unless
  `allow_broken_mates` is true, so broken mates are never left silently. The result says which old component became
  which: SOLIDWORKS renames a replaced component after its new file, and one replaced back gets a new instance number.
- **On SOLIDWORKS 2027 SP0 a replace usually breaks mates**, even with a part of the same shape. In testing, a
  concentric and a coincident mate both broke when a pin was replaced by a pin of the same diameter. Expect
  `verification_failed`, and pass `allow_broken_mates` only when you will fix the mates yourself.
- Mirroring components is not offered. SOLIDWORKS 2027 SP0's `MirrorComponents3` made nothing, neither copies (#76) nor
  opposite-hand parts (#77), by any selection tried.
- Assembly changes tolerate the rebuild errors a request allows.

### Auxiliary, break and crop views

- `sw_view_auxiliary` makes an auxiliary view square to a straight edge a view shows, aligned on its projection line or placed freely; checked by its facing (square to the edge, in its parent's view plane, 0.01°), its place, what it draws and no command left open (SOLIDWORKS 2027 leaves its Auxiliary View command open; the add-in ends it). On SOLIDWORKS 2027 SP0 `label` (#91) and `flip` (#92) do not read back and are refused.
- `sw_view_break` breaks a model, projected or auxiliary view across a band of its model, in a style; checked by the break's positions and style read back and its dimensions keeping their values. A broken view's drawn edges do not read on 2027, so its drawn length is not measured; `gap_mm` is refused (#93). One break per view (#95). `sw_view_set` takes a break out (`broken: false`).
- `sw_view_crop` and `sw_view_set` `cropped: false` are refused on SOLIDWORKS 2027 SP0: nothing takes a crop off again, so a failed crop could not be rolled back (#94).
- A view's type reads `auxiliary`, and views read `broken` and `cropped`. The default drawing template is Letter (279.4 x 215.9 mm); views are placed against the sheet's real size.

### Revision and hole tables

- `sw_table_revision` puts a revision table on a sheet (one per sheet). `sw_table_add_revision` adds a revision (the next letter or number when none is given) with its description, date and approval, each read back from its new row. A failed row is deleted with its symbols.
- `sw_table_hole` makes a hole table of a view of a part from an origin vertex and its holes or a face. Each row's X, Y and size is checked against the model as numbers in the drawing's unit, to the precision the cell shows. Same-size holes are not combined.
- `sw_table_read` and `sw_table_delete` read and delete revision and hole tables (`kind: revision`, `kind: hole`; a revision table's `current_revision`).
- Any command SOLIDWORKS leaves open after a table call is ended, and the call fails if one stays open.
- On SOLIDWORKS 2027 SP0 a revision table does not update the drawing's Revision property, and its current revision lags after a row is deleted (#97): `sw_table_add_revision` reports the property but does not check it.
- `sw_table_hole` refuses a view of an assembly (#98).

### Known limits

- 3DEXPERIENCE: on R2027x no route binds the PLM Services add-in's API (#58), so whole-bookmark download, revisions,
  maturity and bookmark listing are unavailable. Platform items open read-only by PLM id and export one at a time with
  `sw_platform_export`. swmcp never writes to the platform.
- Refused on SOLIDWORKS 2027 SP0, each naming its issue: width (#61), rack-and-pinion (#69), hinge (#68) and cam (#67)
  mates; driving limit mates (#60) and gear mates (#70); a slot mate's percent (#72); mirrored components, copies
  (#76) and opposite hand (#77); split lines (#73); capped surface-extrude ends (#78); surface trims (#81); a weldment
  member's gap, mirror and alignment, and a second group of segments in one call (#86); a trim's weld gap (#87);
  chamfered end caps (#88); polygonal or chamfered gussets (#89); an auxiliary view's label (#91) and flip (#92); a
  break's gap (#93) and a second break in a view (#95); crops (#94); hole tables of assembly views (#98); Pack and Go's
  `flatten: false`.
- A revision table does not drive the drawing's Revision property on SOLIDWORKS 2027 SP0, and its current revision
  lags after a row is deleted (#97).
- Appearances: once a part has its own colour in one configuration, the others show their material's colour as their
  own (#65).
- A component replace usually breaks mates on SOLIDWORKS 2027 SP0; broken mates put the old file back unless
  `allow_broken_mates` is true.
- Drawings: sheets, views, annotations and tables are named by name (SOLIDWORKS gives them no persistent id), so a
  renamed one no longer resolves; no sheet-format or title-block geometry editing, automatic dimensioning,
  broken-out, half or aligned sections, or weldment tables (`sw_api_call` reaches them); a bill with a component
  excluded by hand is refused; projected, section and detail views are not shown exploded; a DWG is checked by its
  header and size only.
- Assemblies: no editing a component in the assembly's context, or subassembly forming or dissolving (`sw_api_call`
  reaches them); `sw_assembly_dof` counts free motion only for fixed, fully defined and unmated components; an
  exploded view cannot be renamed or deleted through SOLIDWORKS' API, so `sw_explode_delete` leaves it empty, and a
  step cannot be turned.
- Sheet metal: teardrop and rolled hems stay refused (#42); no corners, jogs, lofted bends, cross breaks, rips,
  gussets, tabs and slots, vents, forming tools, bend or gauge tables, or more than one sheet-metal body.
- SOLIDWORKS 2027 (any service pack), started from the 3DEXPERIENCE dashboard; tested on 2027 SP0. swmcp never
  starts SOLIDWORKS.
- The binaries are not signed.
- The dialog watcher can match a 3DEXPERIENCE sign-in window that opens while it is looking for another dialog,
  and close it (#10). Sign in before you start an agent.
- Right after SOLIDWORKS starts, wait for the "connected to your 3DEXPERIENCE platform" notice before platform calls
  (#103, #106).
- For contributors: some tests fail now and then in CI (#34, #48, #84); a rerun passes. The released binaries are not
  affected.

### Fixed before release

- `sw_view_auxiliary` ends the Auxiliary View command SOLIDWORKS can leave open on every path, also when SOLIDWORKS
  makes no view, so a failed call no longer leaves later calls refused as the user's; a command that stays open is
  named in the error (`command_open`) (#100).
- `sw_view_entities` names the edges and vertices of a projected top (or any non-front) view that SOLIDWORKS has
  activated, so `sw_table_hole`, dimensions and notes accept them; SOLIDWORKS shifts an activated view's entities by
  the view's place on the sheet, which was matched only for views facing the front (#102).
- `sw_platform_export` logs each SOLIDWORKS step of each item (open by PLM id, the documents it uses, Pack and Go,
  close, the reference check) before it starts and when it returns, and checks the deadline before each step rather
  than only between items, so an item that runs long is stopped with a reason and the next is not started. A single
  SOLIDWORKS call that never returns still cannot be interrupted; the log now names it (#101).
- A call that could not start because SOLIDWORKS' UI thread stopped taking requests after the last one finished (a
  dialog, a hang, or SOLIDWORKS closing after a crash) now says so, and that nothing of swmcp's was running, instead of
  naming the finished call as still busy (#104).
- Right after a start from the 3DEXPERIENCE dashboard, SOLIDWORKS reads as online but answers "not found" to every
  open by PLM id until its connection to the platform completes. In SOLIDWORKS' first 5 minutes, `sw_document_open`
  with `plm_id` and `sw_platform_export` now answer `platform_unavailable` (reason `connecting`, safe to retry) instead
  of blaming the id. This is judged by how long SOLIDWORKS has run, as no API says when the connection is ready, so a
  wrong PLM id in those minutes reads as connecting too; the message says to check the id if it persists (#103).

## 0.5.0 (2026-11-28)

The SOLIDWORKS 2027 release: solidworks-mcp now runs on SOLIDWORKS 2027, on any service pack, and no longer on
SOLIDWORKS 2026 SP4 (stay on 0.4.0 for that; this release answers `sw_unsupported_version` there). Every live suite
passes on SOLIDWORKS 2027 SP0, and every behaviour 0.4.0 measured on 2026 SP4 was measured again. No tool was added
or removed. The add-in and swmcp speak protocol 18 (0.4.0 spoke 17). Upgrade SOLIDWORKS to 2027, install 0.5.0, then
close SOLIDWORKS and start it again from the 3DEXPERIENCE dashboard so it loads the new add-in.

### SOLIDWORKS 2027

- SOLIDWORKS 2027 is supported, on any service pack; SOLIDWORKS 2026 SP4 is not (use 0.4.0). The add-in is now
  started by a small loader (`SwAgent.AddIn.Loader.dll`) that binds it to the running SOLIDWORKS' own API
  libraries (#39).
- `sw_unsupported_version` (exit 16) when SOLIDWORKS is a version this release does not support; `sw_status` says
  `unsupported`.
- `elevation_mismatch` (exit 17) instead of `sw_starting` forever when swmcp runs elevated and SOLIDWORKS does not (#38).
- A load that never brings up the add-in's pipe now ends in `addin_not_loaded` within about a minute, and says
  whether SOLIDWORKS activated the add-in at all (#39).
- `addin.state` reports `sw_revision`, `interop_built` and `interop_loaded`.
- Behaviours measured on 2026 SP4 were measured again on 2027 SP0, and messages, tool descriptions and the README
  say what 2027 showed.

### Changed

- `sw_api_call` also refuses `AddIns`, the macro feature's `MacroFileName`, `PropertyManagerHandleMacroFileName` and
  `SecurityHandleMacroFileName`, and `ShowBatchSaveTo3DExperienceDlg` (they run code), found by sweeping the 2027 API.
- `sw_api_call` passes a JSON `null` for an interface-typed argument as a null object, which SOLIDWORKS takes (it
  refused an empty value, for example `SelectByID2`'s `Callout`).
- `sw_sheetmetal_fold` folds a cut that reaches past a bend into the side that turns: SOLIDWORKS 2027 makes that Fold,
  and the fold's checks hold for it.
- `sw_document_open` of an assembly with missing component files: SOLIDWORKS 2027 then asks to locate them, which
  2026 SP4 did not. The add-in cancels that prompt, so the components stay missing as before, and adds
  `missing_references_prompt_cancelled` to `warnings`.

### Known limits

- Drawings: sheets, views, annotations and tables are named by name (SOLIDWORKS gives them no persistent id), so a
  renamed one no longer resolves; no sheet-format or title-block geometry editing, automatic dimensioning,
  broken-out, half or aligned sections, auxiliary, crop or break views, or hole, revision or weldment tables
  (`sw_api_call` reaches them); a bill with a component excluded by hand is refused; projected, section and detail
  views are not shown exploded; a DWG is checked by its header and size only.
- Assemblies: no editing a component in the assembly's context; no advanced or mechanical mates, mirrored components,
  subassembly forming or dissolving, component replacement or Pack and Go (`sw_api_call` reaches them);
  `sw_assembly_dof` counts free motion only for fixed, fully defined and unmated components; an exploded view cannot
  be renamed or deleted through SOLIDWORKS' API, so `sw_explode_delete` leaves it empty, and a step cannot be turned.
- Sheet metal: teardrop and rolled hems stay refused (SOLIDWORKS 2027 makes a rolled hem through its API, and a later
  release adds it, #42); no corners, jogs, lofted bends, cross breaks, rips, gussets, tabs and slots, vents, forming
  tools, bend or gauge tables, or more than one sheet-metal body.
- SOLIDWORKS 2027 (any service pack), started from the 3DEXPERIENCE dashboard; tested on 2027 SP0. swmcp never
  starts SOLIDWORKS.
- The binaries are not signed.
- The dialog watcher can match a 3DEXPERIENCE sign-in window that opens while it is looking for another dialog,
  and close it (#10). Sign in before you start an agent.
- For contributors: some MCP handshake tests fail now and then in CI (#34); a rerun passes. The released binaries are
  not affected.
- SOLIDWORKS 2027 SP0 crashed once while making a flat-pattern view (`sw_view_flat_pattern`) in testing; on its next
  start it reported a graphics issue in the last session. It did not happen again on demand (#46).

### Fixed before release

- `sw_view_flat_pattern`: a view SOLIDWORKS 2027 once drew off the part's flat size (100 x 60 for a 100 x 83.28 flat)
  is now rebuilt and read again once before it is refused, and a part the call opened is closed without saving when
  SOLIDWORKS keeps the `DefaultSM-FLAT-PATTERN` configuration it added, so the part is never left changed. Why
  SOLIDWORKS drew it so is not known (#45).

## 0.4.0 (2026-11-14)

The drawings release: an agent can now make a drawing of a saved part or assembly, from its sheets and views to its
dimensions, notes, tolerances, bill of materials and balloons, and write it as PDF, DXF or DWG. Every change to a
drawing is checked by measuring what SOLIDWORKS drew, and one that does not hold leaves the drawing as it was. There
is no 0.3.0. The add-in and swmcp speak protocol 17 (0.2.0 spoke 12). After upgrading, close SOLIDWORKS and start it
again from the 3DEXPERIENCE dashboard so it loads the new add-in; until then every call answers `addin_incompatible`.

### Drawings

- Drawing documents: `sw_document_new` with `type: drawing` makes a drawing, with its first sheet set up if asked;
  `sw_drawing_read` lists its sheets, views and the models it shows. A drawing shows saved files: a model never saved
  is refused before SOLIDWORKS is asked, and one with unsaved changes is drawn as it is in memory (`model_unsaved`).
- Sheets: `sw_sheet_add`, `sw_sheet_set`, `sw_sheet_activate` and `sw_sheet_delete`.
- Views: `sw_view_create` (model views, exploded for an assembly) and `sw_view_project`, `sw_view_set` (move,
  rescale, restyle) and `sw_view_delete`. Each view's drawn extents must be the model's box projected through the
  view at its scale, within 0.01 mm. `sw_view_entities` lists what a view draws, with references the model tools take.
- `sw_view_section` (a full section through a point or entity of the model, its hatched faces checked in the cut
  plane), `sw_view_detail` (a circular detail, checked at its scale inside its circle) and `sw_view_flat_pattern` (a
  sheet-metal part's flat pattern, checked against its flat size, one bend line per bend).
- Dimensions and annotations: `sw_annotation_import` (the model's own dimensions, each equal to the model's value),
  `sw_annotation_dimension` (reference dimensions, each equal to the same quantity measured on the model),
  `sw_annotation_note`, `sw_annotation_centre_marks`, `sw_annotation_centre_lines`, `sw_annotation_datum`,
  `sw_annotation_gtol`, and `sw_annotation_list`, `sw_annotation_set` and `sw_annotation_delete`. Everything an
  annotation attaches to is selected through its view, never picked by sheet coordinates.
- `sw_drawing_properties` fills the title block through the drawing's own custom properties.
- Assembly drawings: `sw_table_bom` (a bill of materials, its rows checked against the assembly's components),
  `sw_table_read`, `sw_table_delete`, and `sw_annotation_balloons` (one balloon per item, numbered as the bill numbers
  its row).
- `sw_export_drawing`: a drawing's sheets as one PDF (a page per sheet, each its sheet's size) or as a DXF or DWG per
  sheet, each file checked on disk; the drawing must have been saved, and your export preferences are left as they
  were.
- A drawing change waits (`busy`, `user_editing`) while you edit a view's sketch or the sheet format, and never edits,
  rebuilds or marks a model as changed.

### Changed

- `sw_document_open` of a drawing lists the models it could not find or found elsewhere; `sw_document_save` of a
  drawing saves the models it shows that have unsaved changes first; `sw_document_close` of a drawing refuses, unless
  `discard`, when a model only it shows has unsaved changes.
- `wrong_document_type` from `sw_export_part`, `sw_export_assembly` and `sw_export_flat_pattern` names
  `sw_export_drawing` for a drawing.

### Known limits

- Drawings: sheets, views, annotations and tables are named by name (SOLIDWORKS gives them no persistent id), so a
  renamed one no longer resolves; no sheet-format or title-block geometry editing, automatic dimensioning,
  broken-out, half or aligned sections, auxiliary, crop or break views, or hole, revision or weldment tables
  (`sw_api_call` reaches them); a bill with a component excluded by hand is refused; projected, section and detail
  views are not shown exploded; a DWG is checked by its header and size only.
- Assemblies: no editing a component in the assembly's context; no advanced or mechanical mates, mirrored components,
  subassembly forming or dissolving, component replacement or Pack and Go (`sw_api_call` reaches them);
  `sw_assembly_dof` counts free motion only for fixed, fully defined and unmated components; an exploded view cannot
  be renamed or deleted through SOLIDWORKS' API, so `sw_explode_delete` leaves it empty, and a step cannot be turned.
- Sheet metal: no teardrop or rolled hems, corners, jogs, lofted bends, cross breaks, rips, gussets, tabs and slots,
  vents, forming tools, bend or gauge tables, or more than one sheet-metal body; a cut that reaches past a bend into
  the side that turns cannot be folded back on SOLIDWORKS 2026 SP4.
- SOLIDWORKS 2026 SP4 or later, started from the 3DEXPERIENCE dashboard. swmcp never starts SOLIDWORKS.
- The binaries are not signed.
- The dialog watcher can match a 3DEXPERIENCE sign-in window that opens while it is looking for another dialog,
  and close it (#10). Sign in before you start an agent.
- For contributors: some MCP handshake tests fail now and then in CI (#34); a rerun passes. The released binaries are
  not affected.

### Fixed before release

- A document named by its file name with an extension (`plate.SLDDRW`) now names only a document of that type: a
  drawing named so is no longer taken for its part, so `sw_document_close` no longer closes the part instead. A name
  without an extension that fits more than one open document, such as a part and its drawing, is refused with the
  candidates in `details.candidates` (#36).

## 0.2.0 (2026-11-13)

The assemblies release: an agent can now mate, pattern, check, explode and export assemblies, and sheet metal goes
from the base flange to flanges, hems, bends, flattening and flat-pattern export. The add-in and swmcp speak protocol
12 (0.1.0 spoke 5). After upgrading, close SOLIDWORKS and start it again from the 3DEXPERIENCE dashboard so it loads the
new add-in; until then every call answers `addin_incompatible`.

### Assemblies

- References into components: a component's faces, edges, planes and axes are named in the assembly by an assembly
  reference (`sw_model_find` with `component`, or `sw_selection_get`), by `{component, entity}` with a reference
  from the part, or by `name@component` (`front@bracket-1`, `Axis1@sub-1/pin-1`), all resolving to the same entity.
  A suppressed, lightweight or missing component's entity answers `reference_unresolved` with
  `component_suppressed`, `component_lightweight` or `component_missing`, never a nearby entity.
- Mates: `sw_mate_add`, `sw_mate_edit`, `sw_mate_delete` and `sw_mate_list` for the standard mates, each checked by
  measuring what it constrains (0.001 mm, 0.01°). An over-defining mate is taken back with every component where it
  was. `sw_assembly_dof` reports how far each component is defined.
- Component patterns: `sw_component_linear_pattern`, `sw_component_circular_pattern` and
  `sw_component_feature_pattern`, checked instance by instance.
- `sw_assembly_interference`: each pair of components that overlap, with the volume and box of the overlap.
- Exploded views: `sw_explode_create` makes a view whole in one call and checks that each step moved its components
  by exactly the distance asked and nothing else; `sw_explode_show`, `sw_explode_list` and `sw_explode_delete`.
- `sw_export_assembly`: STEP (one occurrence per component, checked), Parasolid, STL and 3MF, leaving your export
  preferences as they were.
- Every change to an assembly records where every component was, and taking a change back puts back every component
  that moved.

### Sheet metal

- `sw_sheetmetal_edge_flange`, `sw_sheetmetal_miter_flange`, `sw_sheetmetal_hem` (closed and open) and
  `sw_sheetmetal_sketched_bend`, each checked against the bend arithmetic (volume, box and bend count; a hem's volume within a band).
- `sw_sheetmetal_convert`: a sheet-metal part from a solid of constant thickness.
- `sw_sheetmetal_flatten` flattens and folds a part, checked by the flatten volume identity; `sw_sheetmetal_unfold`
  and `sw_sheetmetal_fold` unfold named bends for a cut across them and fold them back.
- `sw_export_flat_pattern`: the flat pattern as DXF or DWG, with or without bend lines; a DXF is checked against the
  flat size from the cut list and its bend-line count. The part must have been saved; on SOLIDWORKS 2026 SP4 the
  export leaves it marked as changed (`marked_dirty`).

### Changed

- `sw_model_find`, `sw_model_mass`, `sw_model_bounding_box`, `sw_model_measure`, `sw_selection_get`,
  `sw_document_rebuild`, `sw_model_rebuild_status` and the configuration tools work on assemblies too.
- `sw_model_find` takes `component`, its entities carry their `component`, and it answers `skipped` with the
  components it could not search (suppressed, lightweight or missing).
- `sw_model_measure` takes `a_component` and `b_component` for a reference issued in a component's own part.
- `sw_model_mass` on an assembly answers each top-level component's share in `components`, and `skipped`.
- An assembly's rebuild errors include its mates' errors, each named by its mate.
- `sw_selection_get` reports a selected component as a `component` item, and a face, edge or vertex with its
  component.
- `sw_document_open` answers `substituted` with each component file SOLIDWORKS loaded from another folder; a reference
  issued earlier into that component answers `reference_unresolved` with `component_file_changed`.
- `sw_component_delete` also deletes component patterns with their instances, refuses a pattern's seed unless the
  pattern goes too, refuses a single instance, and answers `patterns_deleted` and `instances_deleted`.
- Sheet-metal results, `sw_sheetmetal_base_flange`'s included, carry `features` when one call made more than one
  feature (an edge flange makes one per edge).

### Known limits

- No drawings yet.
- Assemblies: no editing a component in the assembly's context; no advanced or mechanical mates, mirrored components, subassembly forming or dissolving, component
  replacement or Pack and Go (`sw_api_call` reaches them); `sw_assembly_dof` counts free motion only for fixed, fully
  defined and unmated components; an exploded view cannot be renamed or deleted through SOLIDWORKS' API, so
  `sw_explode_delete` leaves it empty, and a step cannot be turned.
- Sheet metal: no teardrop or rolled hems, corners, jogs, lofted bends, cross breaks, rips, gussets, tabs and slots,
  vents, forming tools, bend or gauge tables, or more than one sheet-metal body; a cut that reaches past a bend into
  the side that turns cannot be folded back on SOLIDWORKS 2026 SP4.
- SOLIDWORKS 2026 SP4 or later, started from the 3DEXPERIENCE dashboard. swmcp never starts SOLIDWORKS.
- The binaries are not signed.
- The dialog watcher can match a 3DEXPERIENCE sign-in window that opens while it is looking for another dialog,
  and close it (#10). Sign in before you start an agent.

### Fixed before release

- `sw_assembly_interference` now says when SOLIDWORKS' interference session marks a saved assembly as having unsaved
  changes (`marked_dirty: true`), and checks that no component moved and no mate came or went; the assembly is not
  saved behind you (#29).

## 0.1.0 (2026-11-11)

The first release: an agent can model parts, sheet-metal parts and assemblies in a running SOLIDWORKS 2026 SP4 on
Windows, through MCP. The add-in and swmcp speak protocol 5, and swmcp refuses an add-in at any other version
(`addin_incompatible`).

### Parts

- Documents: new part from your templates, open, save, save as, close (refusing to discard unsaved changes unless
  asked), rebuild, list open documents.
- Sketches in one call: lines, centre lines, arcs, circles, rectangles, polygons, slots, splines and points, with
  relations and named driving dimensions, read back with their solve state; a change that over-defines a sketch is
  taken back.
- Features: extrude and cut (blind, through all, up to next, mid-plane, both directions, drafted, thin), revolve,
  sweep, loft, fillet, chamfer, Hole Wizard holes, shell, draft, rib, linear and circular patterns, mirror, reference
  planes, axes and points, suppress, delete, dimension edits and configurations. Each is checked against the geometry
  it made, and taken back when the check fails.
- Inspection: feature tree, dimensions, mass properties, bounding box, measure, rebuild errors and warnings, selection.
- References to faces, edges and features that survive rebuilds, save as and reopening, and say
  `reference_unresolved` rather than guess.
- Export: STEP, Parasolid, STL and 3MF, leaving the part and your export preferences as they were.
- `sw_api_call`, a logged escape hatch to the rest of SOLIDWORKS' API, with the members that close documents, end
  SOLIDWORKS or run code refused. `--no-api-call` or `SWMCP_API_CALL=0` turns it off.

### Sheet metal

- `sw_sheetmetal_base_flange`: a sheet-metal part from a sketch, a closed profile as a flat tab or an open chain
  bent at each corner, with its thickness, bend radius, allowance (K-factor 0.5 by default) and relief.
- `sw_sheetmetal_read`: whether a part is sheet metal, folded or flattened, its thickness, defaults, bodies, every
  bend with its angle, radius, allowance and width, its base face and the flat pattern's size.
- `sw_sheetmetal_set_parameters`: change the thickness, default bend radius, allowance or relief of a folded part.
- Each is checked against the part, and rolled back when the check fails.

### Assemblies

- Documents: `sw_document_new` makes assemblies; `sw_document_open` opens them with every component resolved and
  lists missing component files; `sw_document_save` saves the changed documents an assembly uses first;
  `sw_document_close` refuses to lose a component's unsaved changes, and a part an open assembly uses keeps them.
- `sw_assembly_insert`: a part or assembly as a component, at a point and orientation; the first one is fixed.
- `sw_assembly_components`: the components in tree order, top level or the whole tree, with their state, position,
  box and how far each is defined.
- `sw_component_place`, `sw_component_set` (fixed, suppressed, configuration, rigid or flexible, hidden) and
  `sw_component_delete` (with the mates that use the component).

### Reliability

- Every model change runs inside SOLIDWORKS, on its UI thread, one at a time.
- Typed errors with stable codes: `sw_not_running`, `sw_starting`, `sw_crashed`, `sw_multiple_instances`,
  `addin_not_loaded`, `addin_incompatible`, `timeout`, `busy` (including `user_editing` while you edit a sketch or a
  PropertyManager is open), `dialog_open`, `invalid_argument`, `reference_unresolved`, `wrong_document_type`,
  `operation_failed`, `verification_failed`, `api_error`.
- A deadline on every call; a dead or closed SOLIDWORKS is reported within a second, with what was in flight.
- Modal dialogs are reported with their title, text and buttons, and pressed only when the agent asks
  (`sw_dialog_respond`). 3DEXPERIENCE sign-in and licence windows are never answered.
- The preferences the add-in changes are put back when a client disconnects.
- `sw_status`, `sw_events` and `sw_reconnect`.

### Install

- A self-contained zip for win-x64 with its SHA-256. `swmcp install` installs it per user (no administrator rights)
  under `%LOCALAPPDATA%\solidworks-mcp\app\<version>\` and prints the `claude mcp add` line; `swmcp uninstall` removes
  it.

### Known limits

- No drawings yet. Assemblies have no mates yet, and sheet metal has only the base flange; flanges, hems and the
  rest come in later releases.
- SOLIDWORKS 2026 SP4 or later, started from the 3DEXPERIENCE dashboard. swmcp never starts SOLIDWORKS.
- The binaries are not signed.
- The dialog watcher can match a 3DEXPERIENCE sign-in window that opens while it is looking for another dialog,
  and close it (#10). Sign in before you start an agent.

### Fixed before release

- The `dialog_open` error and the `sw_status` message for a 3DEXPERIENCE sign-in or licence window no longer tell
  the agent to answer it with `sw_dialog_respond`, which refuses those windows; they say only a person can answer it
  (#16).
