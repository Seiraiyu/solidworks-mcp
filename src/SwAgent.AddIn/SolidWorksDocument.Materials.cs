using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>A part's material, per configuration and per body (design 1123, Material; plan 9.B).</summary>
internal sealed partial class SolidWorksDocument
{
    public MaterialFacts? MaterialOf(string configuration)
    {
        if (!(Doc is IPartDoc part)) return null;
        string name = part.GetMaterialPropertyName2(configuration, out string database) ?? "";
        // 9.B live run on 2027 SP0: the database comes back as its name, SOLIDWORKS Materials; NameOf takes a path too.
        return name.Length == 0 ? null : new MaterialFacts(name, MaterialDatabase.NameOf(database ?? ""));
    }

    public void SetMaterial(string configuration, string databasePath, string name)
    {
        if (!(Doc is IPartDoc part)) throw new SwAgentException(ErrorCode.WrongDocumentType, $"{Info().Title} is not a part, and only a part has a material");
        // SetMaterialPropertyName2 takes the database's full path (9.B live run, case 8); "" for both removes the material.
        // A configuration written while not active weighs right once activated, with no rebuild of its own.
        part.SetMaterialPropertyName2(configuration, databasePath, name);
    }

    public IReadOnlyList<BodyMaterialFacts> BodyMaterials(string configuration)
    {
        var list = new List<BodyMaterialFacts>();
        foreach (var body in SolidBodies().OfType<IBody2>())
        {
            // 9.B live run: a body with no material of its own reads back its configuration's, not ""; MaterialScopes.IsOwn tells them apart.
            string name = body.GetMaterialPropertyName(configuration, out string database) ?? "";
            // Centre of mass x, y, z (m), then volume (m³): at density 1 the volume is what matters.
            double volume = body.GetMassProperties(1.0) is double[] p && p.Length > 3 ? p[3] * 1e9 : 0;
            list.Add(new BodyMaterialFacts(body.Name ?? "", name, MaterialDatabase.NameOf(database ?? ""), volume));
        }
        return list;
    }

    public string? SetBodyMaterial(string configuration, string body, string databasePath, string name)
    {
        // 9.B live run on 2027 SP0: SetMaterialProperty on a body from IPartDoc.GetBodies2 (or IFace2.GetBody) answers
        // NoError and changes nothing, whatever the database is given as. The body from the Solid Bodies folder
        // (IBodyFolder.GetBodies), selected first, takes it: case 9 weighs 72.1 g. Which of the two matters was not split, so both
        // are done, and the user's selection is put back afterwards. The rebuild a model change ends with clears it again,
        // as it does for every model change (9.B live run; to be fixed in the shared model-change path).
        var target = FolderBody(body);
        if (target == null) return "no_such_body";
        var kept = KeepSelection();
        int result;
        try
        {
            target.Select2(false, null);
            result = target.SetMaterialProperty(configuration, databasePath, name);
        }
        finally
        {
            RestoreSelection(kept);
        }
        return result == (int)swBodyMaterialApplicationError_e.swBodyMaterialApplicationError_NoError ? null : ((swBodyMaterialApplicationError_e)result).ToString();
    }

    /// <summary>
    /// The solid body named <paramref name="name"/> as the Solid Bodies folder gives it (IBodyFolder.GetBodies), else as
    /// IPartDoc.GetBodies2 gives it; null with none. 9.B live run on 2027 SP0: only the folder's body takes a write.
    /// </summary>
    IBody2? FolderBody(string name)
    {
        var folder = TopFeatures().Where(f => f.GetTypeName2() == "SolidBodyFolder")
            .SelectMany(f => (f.GetSpecificFeature2() as IBodyFolder)?.GetBodies() as object[] ?? new object[0]).OfType<IBody2>();
        return folder.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.Ordinal))
            ?? SolidBodies().OfType<IBody2>().FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.Ordinal));
    }

    /// <summary>What is selected now, in order, with each item's mark: <see cref="RestoreSelection"/> puts it back.</summary>
    List<(object Item, int Mark)> KeepSelection()
    {
        var kept = new List<(object, int)>();
        if (!(Doc.SelectionManager is ISelectionMgr manager)) return kept;
        int count = manager.GetSelectedObjectCount2(-1);
        for (int i = 1; i <= count; i++)
        {
            if (manager.GetSelectedObject6(i, -1) is object item) kept.Add((item, manager.GetSelectedObjectMark(i)));
        }
        return kept;
    }

    /// <summary>
    /// Selects again what <see cref="KeepSelection"/> kept, in its order and with its marks, after clearing what a material
    /// write selected: selecting a body to give it a material must not change the user's selection.
    /// </summary>
    void RestoreSelection(List<(object Item, int Mark)> kept)
    {
        Doc.ClearSelection2(true);
        if (kept.Count == 0 || !(Doc.SelectionManager is ISelectionMgr manager)) return;
        foreach (var (item, mark) in kept)
        {
            var data = manager.CreateSelectData();
            data.Mark = mark;
            switch (item)
            {
                case IEntity entity: entity.Select4(true, data); break;
                case IFeature feature: feature.Select2(true, mark); break;
                case IBody2 body: body.Select2(true, data); break;
                default: Doc.Extension.MultiSelect2(new[] { item }, true, data); break;
            }
        }
    }
}
