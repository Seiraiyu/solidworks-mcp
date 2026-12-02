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
        // The database comes back as a name (SOLIDWORKS Materials) or a path; NameOf makes both the file's name. Plan 9.B's live run records which.
        return name.Length == 0 ? null : new MaterialFacts(name, MaterialDatabase.NameOf(database ?? ""));
    }

    public void SetMaterial(string configuration, string databasePath, string name)
    {
        if (!(Doc is IPartDoc part)) throw new SwAgentException(ErrorCode.WrongDocumentType, $"{Info().Title} is not a part, and only a part has a material");
        // SetMaterialPropertyName2 takes the database's full path (or its name); "" for both removes the material.
        part.SetMaterialPropertyName2(configuration, databasePath, name);
    }

    public IReadOnlyList<BodyMaterialFacts> BodyMaterials(string configuration)
    {
        var list = new List<BodyMaterialFacts>();
        foreach (var body in SolidBodies().OfType<IBody2>())
        {
            string name = body.GetMaterialPropertyName(configuration, out string database) ?? "";
            // Centre of mass x, y, z (m), then volume (m³): at density 1 the volume is what matters.
            double volume = body.GetMassProperties(1.0) is double[] p && p.Length > 3 ? p[3] * 1e9 : 0;
            list.Add(new BodyMaterialFacts(body.Name ?? "", name, MaterialDatabase.NameOf(database ?? ""), volume));
        }
        return list;
    }

    public string? SetBodyMaterial(string configuration, string body, string databasePath, string name)
    {
        var target = SolidBodies().OfType<IBody2>().FirstOrDefault(b => string.Equals(b.Name, body, StringComparison.Ordinal));
        if (target == null) return "no_such_body";
        int result = target.SetMaterialProperty(configuration, databasePath, name);
        return result == (int)swBodyMaterialApplicationError_e.swBodyMaterialApplicationError_NoError ? null : ((swBodyMaterialApplicationError_e)result).ToString();
    }
}
