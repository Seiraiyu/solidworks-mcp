using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>The fake's 3D sketches, curves, converts and offsets (plan 11.B).</summary>
sealed partial class FakeDocument
{
    /// <summary>The model-space curves of edges and faces, as SOLIDWORKS' curves would give them; sketch segments need no entry.</summary>
    public Dictionary<object, List<ModelCurve>> Curves { get; } = new Dictionary<object, List<ModelCurve>>();

    /// <summary>A convert or offset makes nothing (SOLIDWORKS refusing it).</summary>
    public bool ConvertMakesNothing { get; set; }
    public bool OffsetMakesNothing { get; set; }

    /// <summary>A convert's first segment reads this much longer than its source.</summary>
    public double ConvertLengthError { get; set; }

    /// <summary>An offset lands this much farther than asked.</summary>
    public double OffsetError { get; set; }

    /// <summary>A 3D line's start lands this far along x from where it was asked (the solver moving it).</summary>
    public double Sketch3dMisplaces { get; set; }

    public ISketchEditor NewSketch3d()
    {
        var feature = AddFeature("3DSketch" + (Sketches.Count(s => s.ThreeD) + 1), "3DProfileFeature", ReferenceKind.Sketch);
        var sketch = new FakeSketch(this, feature, FakeSketch.Space) { ThreeD = true };
        Sketches.Add(sketch);
        var editor = new FakeSketchEditor(sketch);
        Editors.Add(editor);
        return editor;
    }

    public IReadOnlyList<ModelCurve> CurvesOf(object entity)
    {
        if (Curves.TryGetValue(entity, out var curves)) return curves;
        foreach (var sketch in Sketches)
        {
            var record = sketch.Segments.FirstOrDefault(s => ReferenceEquals(s.Entity, entity));
            if (record != null) return new[] { sketch.ToModel(record) };
        }
        throw new SwAgentException(ErrorCode.InvalidArgument, "only edges, faces and sketch segments have curves to convert or offset");
    }
}
