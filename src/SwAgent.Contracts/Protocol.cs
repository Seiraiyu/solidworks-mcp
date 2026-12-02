namespace SwAgent.Contracts;

public static class Protocol
{
    /// <summary>Bumped on any breaking change to the envelope or an existing operation.</summary>
    /// 2: busy and timeout answered by the add-in, event notifications, addin.* operations.
    /// 3: persistent references, the document, model and selection families, session.status internal.
    /// 4: the sheetmetal family.
    /// 5: assemblies: component and mate references, DocumentInfo.visible, the assembly and component families.
    /// 6: sheet-metal flanges and hems: sheetmetal.edge_flange, sheetmetal.miter_flange, sheetmetal.hem.
    /// 7: assembly-context references (payload versions 3 and 4, EntityInfo.component), model, selection and configuration operations on assemblies.
    /// 8: sheet-metal bends and flattening: sheetmetal.sketched_bend, sheetmetal.flatten, sheetmetal.unfold, sheetmetal.fold, sheetmetal.convert.
    /// 9: mates and degrees of freedom: mate.add, mate.edit, mate.delete, mate.list, assembly.dof; r1.mate references.
    /// 10: flat-pattern export: export.flat_pattern.
    /// 11: component patterns and interference: component.linear_pattern, component.circular_pattern, component.feature_pattern, assembly.interference; component.delete deletes patterns.
    /// 12: exploded views and assembly export: explode.create, explode.list, explode.show, explode.delete, export.assembly; diag.arm_dialog stops assembly changes too.
    /// 13: drawings: document.new makes drawings; the drawing, sheet and view families; sheet and view references.
    /// 14: sections, details and flat patterns: view.section, view.detail, view.flat_pattern.
    /// 15: dimensions and annotations: annotation.import, annotation.dimension, annotation.note, annotation.centre_marks, annotation.centre_lines, annotation.datum, annotation.gtol, annotation.list, annotation.set, annotation.delete, drawing.properties; annotation references.
    /// 16: assembly drawings: table.bom, table.read, table.delete, annotation.balloons; view.create and view.set show exploded views; view.entities reads assembly views; table references.
    /// 17: drawing export: export.drawing.
    /// 18: the add-in is activated through SwAgent.AddIn.Loader; addin.state reports sw_revision, interop_built and interop_loaded; sw_unsupported_version and elevation_mismatch.
    /// 19: custom properties: property.list, property.set, property.delete; drawing.properties deprecated.
    /// 20: materials: material.list, material.get, material.set.
    /// 21: screenshots: document.screenshot.
    /// 22: 3DEXPERIENCE: DocumentInfo.platform, platform.status, diag.platform_probe, the operation.progress event; platform_unavailable and platform_document.
    /// 23: equations: equation.list, equation.set, equation.delete; dimension.set refuses a dimension an equation drives.
    /// 24: bodies: r1.body references, body.list, body.combine, body.move_copy, body.delete; model.find takes body; feature.extrude, feature.revolve, feature.sweep and feature.loft take bodies (their scope); ModelChange counts surface bodies.
    /// 25: 3DEXPERIENCE export: platform.item, platform.bookmarks, platform.export, platform.bookmark_export, diag.platform_routes.
    /// 26: advanced mates: mate.symmetric, mate.profile_center; limits on mate.add and mate.edit, checked by read-back; MateInfo kind, limits and values; mate.edit suppresses any mate; changes and document.rebuild put the user's selection back (selection_lost).
    /// 27: 3DEXPERIENCE open: document.open takes plm_id (always read-only); its path is optional, one or the other.
    /// 28: sketch extras: sketch.create_3d; converts and offsets in sketch.create and sketch.modify; sketch.read and sketch.modify on 3D sketches (SketchSummary.three_d, start3, end3, center3, at3; at optional); relations along_x, along_y, along_z and on_plane; SketchCreateResult.checks.
    /// 29: appearances: appearance.list, appearance.set, appearance.clear.
    /// 30: imports: the file family, file.import, sketch.import_dxf.
    /// 31: mechanical mates: mate.gear, mate.screw and mate.slot, made and checked (screw driven through the mate solver by a temporary angle mate; gear and slot statically); mate.rack_pinion, mate.cam and mate.hinge, and slot option percent, refused as SOLIDWORKS 2027 SP0 gaps; AdvancedMateResult.drive; MateInfo pinion_diameter_mm and reverse.
    /// 32: curves and cosmetic threads: curve.helix, curve.through_points, curve.projected, curve.composite, feature.cosmetic_thread; feature.sweep and feature.loft take curves as paths and guides.
    /// 33: surfaces from sketches: the surface family, surface.extrude, surface.revolve, surface.sweep, surface.loft, surface.planar.
    /// 34: component.replace (mates kept, or the replacement put back unless allow_broken_mates); diag.mirror_components and diag.replace_component; AssemblyChangeOperation tolerates the rebuild errors a request allows. component.mirror is not offered: SOLIDWORKS 2027 SP0 mirrors nothing by selection or by object array (#76, #77).
    /// 35: surface editing: surface.offset, surface.knit, surface.fill, surface.thicken.
    /// 36: references: file.references, file.where_used.
    /// 37: document.pack_and_go (a saved document and what it uses copied into a folder, every copy and reference checked on disk, a failed check deletes the copies; marked_dirty; flatten false refused); diag.pack_and_go; ISwDocument.PackAndGo takes a spec, shared with platform.export.
    /// 38: weldments: weldment.profiles, weldment.structural_member, weldment.trim_extend, weldment.end_cap, weldment.gusset, weldment.cut_list; cut_list_item in property.*.
    /// 39: auxiliary, break and crop views: view.auxiliary, view.break, view.crop; view.set broken: false and cropped: false; ViewType auxiliary; ViewInfo broken and cropped; diag.view_extras. On SOLIDWORKS 2027 SP0 view.crop and cropped: false are refused (#94), as are view.auxiliary's label (#91) and flip (#92) and view.break's gap_mm (#93); a break is checked by its read-back line, since a broken view's drawing does not read.
    /// 40: revision and hole tables: table.revision, table.add_revision, table.hole; TableKind revision and hole, TableInfo
    /// current_revision; diag.tables. On SOLIDWORKS 2027 SP0 the Revision property is not updated by a revision table (#97),
    /// so table.add_revision checks the rows it reads back.
    public const int Version = 40;

    public const string PipeNamePrefix = "solidworks-mcp-";

    /// <summary>The add-in's pipe for the SOLIDWORKS process with this id: <c>\\.\pipe\solidworks-mcp-&lt;pid&gt;</c>.</summary>
    public static string PipeName(int processId) => PipeNamePrefix + processId;
}
