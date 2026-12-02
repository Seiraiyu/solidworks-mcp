using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>The holes a hole table of a view lists (plan 12.F), found from the model: never from what SOLIDWORKS puts in the table.</summary>
public static class TableHoles
{
    /// <summary>
    /// The holes of a planar face a view shows: each circular edge the view shows (IView.GetVisibleEntities2, as the
    /// model's own) centred in the face's plane and box, its axis along the face's normal, with its description.
    /// </summary>
    public static List<(object Entity, EntityInfo Info)> OnFace(ReferenceService references, ISwDrawing drawing, string view, ISwDocument model, EntityInfo face)
    {
        if (face.Origin == null || face.Normal == null) return new List<(object, EntityInfo)>();
        var circles = drawing.VisibleEntities(view, edges: true, vertices: false)
            .Select(v => (v.Entity, Info: references.Describe(model, v.Entity)))
            .Where(c => c.Info.Geometry == GeometryType.Circle && c.Info.Origin != null && c.Info.Axis != null && c.Info.RadiusMm != null)
            .ToList();
        return HoleTableGeometry.OnFace(face.Origin, face.Normal, face.Box, circles.Select(c => (c.Info.Origin!, c.Info.Axis!)).ToList())
            .Select(i => (circles[i].Entity, circles[i].Info)).ToList();
    }
}
