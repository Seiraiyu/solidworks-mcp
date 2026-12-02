using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>A part's bodies and the features that change them (design 1135, Bodies; plan 11.A). Covered by the advanced-modelling live suite.</summary>
internal sealed partial class SolidWorksDocument
{
    /// <summary>The part's solid bodies, then its surface bodies, hidden ones included.</summary>
    IEnumerable<(IBody2 Body, BodyKind Kind)> AllBodies()
    {
        if (!(Doc is IPartDoc part)) yield break;
        foreach (var (type, kind) in new[] { ((int)swBodyType_e.swSolidBody, BodyKind.Solid), ((int)swBodyType_e.swSheetBody, BodyKind.Surface) })
        {
            if (!(part.GetBodies2(type, false) is object[] bodies)) continue;
            foreach (var body in bodies.OfType<IBody2>()) yield return (body, kind);
        }
    }

    public IReadOnlyList<BodyFacts> ListBodies()
    {
        var items = CutListItems();
        return AllBodies().Select(b => Facts(b.Body, b.Kind, items)).ToList();
    }

    BodyFacts Facts(IBody2 body, BodyKind kind, Dictionary<string, string> cutList)
    {
        // IBody2.GetMassProperties(density): centre of mass x, y, z (m), volume (m³), area (m²), mass, … At density 1 the
        // centre and the volume are what matter; a surface body has no volume, and its centre is its area's (measured in 11.A's live run).
        var p = body.GetMassProperties(1.0) as double[] ?? new double[6];
        var lo = new double[3];
        var hi = new double[3];
        for (int axis = 0; axis < 3; axis++)
        {
            lo[axis] = Extreme(body, axis, -1);
            hi[axis] = Extreme(body, axis, 1);
        }
        string name = body.Name ?? "";
        return new BodyFacts(body, name, kind, body.GetFaceCount(), kind == BodyKind.Solid ? p[3] * 1e9 : 0, p[4] * Mm2,
            new Point3(p[0] * Mm, p[1] * Mm, p[2] * Mm), Box(new[] { lo[0], lo[1], lo[2], hi[0], hi[1], hi[2] }), !body.Visible,
            cutList.TryGetValue(name, out var item) ? item : null);
    }

    /// <summary>Each body's cut-list item, by body name: the CutListFolder sub-features of the Solid Bodies folder.</summary>
    Dictionary<string, string> CutListItems()
    {
        var items = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var top in TopFeatures().Where(f => f.GetTypeName2() == "SolidBodyFolder"))
        {
            for (var sub = top.GetFirstSubFeature() as IFeature; sub != null; sub = sub.GetNextSubFeature() as IFeature)
            {
                if (sub.GetTypeName2() != "CutListFolder") continue;
                foreach (var b in ((sub.GetSpecificFeature2() as IBodyFolder)?.GetBodies() as object[] ?? new object[0]).OfType<IBody2>())
                    items[b.Name ?? ""] = sub.Name;
            }
        }
        return items;
    }

    public (int Count, double AreaMm2) SurfaceSummary()
    {
        if (!(Doc is IPartDoc part) || !(part.GetBodies2((int)swBodyType_e.swSheetBody, false) is object[] sheets)) return (0, 0);
        double area = sheets.OfType<IBody2>().Sum(b => b.GetMassProperties(1.0) is double[] p && p.Length > 4 ? p[4] * Mm2 : 0);
        return (sheets.Length, area);
    }

    public IReadOnlyList<object> TopologyOf(object body, TopologyKind kind)
    {
        var b = (IBody2)body;
        object? items = kind switch
        {
            TopologyKind.Edge => b.GetEdges(),
            TopologyKind.Vertex => b.GetVertices(),
            _ => b.GetFaces(),
        };
        return items is object[] array ? array.ToList() : new List<object>();
    }

    public bool SetFeatureScope(object feature, IReadOnlyList<object> bodies)
    {
        var f = (IFeature)feature;
        object scope = bodies.Select(FolderBody).Cast<object>().ToArray();
        switch (f.GetDefinition())
        {
            case IExtrudeFeatureData2 d:
                if (!d.AccessSelections(Doc, null)) return false;
                d.FeatureScope = true;
                d.AutoSelect = false;
                d.FeatureScopeBodies = scope;
                return Modified(f, d, d.ReleaseSelectionAccess);
            case IRevolveFeatureData2 d:
                if (!d.AccessSelections(Doc, null)) return false;
                d.FeatureScope = true;
                d.AutoSelect = false;
                d.FeatureScopeBodies = scope;
                return Modified(f, d, d.ReleaseSelectionAccess);
            case ISweepFeatureData d:
                if (!d.AccessSelections(Doc, null)) return false;
                d.FeatureScope = true;
                d.AutoSelect = false;
                d.FeatureScopeBodies = scope;
                return Modified(f, d, d.ReleaseSelectionAccess);
            case ILoftFeatureData d:
                if (!d.AccessSelections(Doc, null)) return false;
                d.FeatureScope = true;
                d.AutoSelect = false;
                d.FeatureScopeBodies = scope;
                return Modified(f, d, d.ReleaseSelectionAccess);
            default:
                return false;
        }
    }

    /// <summary>ModifyDefinition, releasing the selections it accessed when SOLIDWORKS refuses (a definition taken is released by ModifyDefinition itself).</summary>
    bool Modified(IFeature f, object definition, Action release)
    {
        bool done = f.ModifyDefinition(definition, Doc, null);
        if (!done) release();
        return done;
    }

    /// <summary>
    /// The body of the Solid Bodies or Surface Bodies folder with this body's name, else the body itself. 9.B's live run
    /// on 2027 SP0 found a body from IPartDoc.GetBodies2 ignored where the folder's body was taken, so every feature that
    /// selects or takes bodies is given the folder's.
    /// </summary>
    IBody2 FolderBody(object body)
    {
        var b = (IBody2)body;
        string name = b.Name ?? "";
        var folder = TopFeatures().Where(f => f.GetTypeName2() == "SolidBodyFolder" || f.GetTypeName2() == "SurfaceBodyFolder")
            .SelectMany(f => (f.GetSpecificFeature2() as IBodyFolder)?.GetBodies() as object[] ?? new object[0]).OfType<IBody2>();
        return folder.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal)) ?? b;
    }

    static int BooleanCode(BodyBoolean op) => op switch
    {
        BodyBoolean.Add => (int)swBodyOperationType_e.SWBODYADD,
        BodyBoolean.Subtract => (int)swBodyOperationType_e.SWBODYCUT,
        _ => (int)swBodyOperationType_e.SWBODYINTERSECT,
    };

    public BooleanOutcome? TryBoolean(BodyBoolean op, object main, IReadOnlyList<object> tools)
    {
        // Temporary bodies only (IBody2.Copy): Operations2 on them makes no feature and leaves the part as it is.
        if (!(((IBody2)main).Copy() is IBody2 first)) return null;
        var pieces = new List<IBody2> { first };
        foreach (var t in tools)
        {
            var next = new List<IBody2>();
            foreach (var piece in pieces)
            {
                if (!(((IBody2)t).Copy() is IBody2 tool)) return null;
                int error;
                var made = piece.Operations2(BooleanCode(op), tool, out error) as object[];
                if (error != 0) return null;
                if (made != null) next.AddRange(made.OfType<IBody2>());
            }
            // Add folds each tool into one body; bodies that do not make one are not what SOLIDWORKS' combine adds.
            if (op == BodyBoolean.Add && next.Count != 1) return null;
            pieces = next;
        }
        double volume = pieces.Sum(b => b.GetMassProperties(1.0) is double[] p && p.Length > 3 ? p[3] * 1e9 : 0);
        return new BooleanOutcome(volume, pieces.Count);
    }

    public object? Combine(BodyBoolean op, object main, IReadOnlyList<object> tools)
    {
        Doc.ClearSelection2(true);
        try
        {
            object toolArray = tools.Select(FolderBody).Cast<object>().ToArray();
            return Doc.FeatureManager.InsertCombineFeature(BooleanCode(op), (Body2)FolderBody(main), toolArray);
        }
        finally
        {
            Doc.ClearSelection2(true);
        }
    }

    public object? Split(IReadOnlyList<object> tools)
    {
        Doc.ClearSelection2(true);
        int before = TopFeatures().Count();
        try
        {
            bool first = true;
            foreach (var tool in tools)
            {
                Pick(tool is IBody2 b ? FolderBody(b) : tool, append: !first, mark: 0);
                first = false;
            }
            // PreSplitBody2 splits every body the selected tools cross and returns the pieces; PostSplitBody2 keeps them all
            // in the part (no files saved). Its return is measured by 11.A's live run (case 8): a feature, or an array.
            if (!(Doc.FeatureManager.PreSplitBody2() is object[] pieces) || pieces.Length == 0) return null;
            var made = Doc.FeatureManager.PostSplitBody2(pieces, false, null, null, "");
            return made as IFeature ?? (made as object[])?.OfType<IFeature>().FirstOrDefault() ?? NewestFeature(before);
        }
        finally
        {
            Doc.ClearSelection2(true);
        }
    }

    /// <summary>The last top-level feature when there are more than <paramref name="before"/>, else null.</summary>
    IFeature? NewestFeature(int before) => TopFeatures().Count() > before ? TopFeatures().Last() : null;

    public object? MoveCopy(IReadOnlyList<object> bodies, Vector3? translateMm, BodyRotation? rotate, bool copy)
    {
        double tx = (translateMm?.X ?? 0) / Mm, ty = (translateMm?.Y ?? 0) / Mm, tz = (translateMm?.Z ?? 0) / Mm;
        var point = rotate?.Point ?? new Point3(0, 0, 0);
        double angle = (rotate?.AngleDeg ?? 0) * Rad;
        double ax = rotate?.Axis == BodyAxis.X ? angle : 0, ay = rotate?.Axis == BodyAxis.Y ? angle : 0, az = rotate?.Axis == BodyAxis.Z ? angle : 0;
        // Which mark InsertMoveCopyBody2 reads its bodies with is measured by 11.A's live run (cases 9 and 10): 1, else 0.
        foreach (int mark in new[] { 1, 0 })
        {
            Doc.ClearSelection2(true);
            try
            {
                bool first = true;
                foreach (var body in bodies)
                {
                    Pick(FolderBody(body), append: !first, mark: mark);
                    first = false;
                }
                var made = Doc.FeatureManager.InsertMoveCopyBody2(tx, ty, tz, 0, point.X / Mm, point.Y / Mm, point.Z / Mm, ax, ay, az, copy, copy ? 1 : 0);
                if (made != null) return made;
            }
            finally
            {
                Doc.ClearSelection2(true);
            }
        }
        return null;
    }

    public object? DeleteBodies(IReadOnlyList<object> bodies, bool keep)
    {
        // As for MoveCopy, the mark is measured by the live run (case 11): 0, else 1.
        foreach (int mark in new[] { 0, 1 })
        {
            Doc.ClearSelection2(true);
            try
            {
                bool first = true;
                foreach (var body in bodies)
                {
                    Pick(FolderBody(body), append: !first, mark: mark);
                    first = false;
                }
                var made = Doc.FeatureManager.InsertDeleteBody2(keep);
                if (made != null) return made;
            }
            finally
            {
                Doc.ClearSelection2(true);
            }
        }
        return null;
    }
}
