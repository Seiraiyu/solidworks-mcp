using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>A body as file.import checks it: its name, whether it is solid (else a surface body), and its faults.</summary>
public sealed class BodyCheck
{
    public BodyCheck(string name, bool solid, int faults)
    {
        Name = name;
        Solid = solid;
        Faults = faults;
    }

    public string Name { get; }
    public bool Solid { get; }

    /// <summary>What IBody2.Check3 finds wrong with it: 0 for a sound body.</summary>
    public int Faults { get; }
}

/// <summary>What file.import and sketch.import_dxf need of a part (design 1125, Import and DXF into a sketch).</summary>
internal sealed partial class SolidWorksDocument
{
    public IReadOnlyList<BodyCheck> BodyChecks()
    {
        var list = new List<BodyCheck>();
        if (!(Doc is IPartDoc part) || !(part.GetBodies2((int)swBodyType_e.swAllBodies, false) is object[] bodies)) return list;
        foreach (var body in bodies)
        {
            if (!(body is IBody2 b)) continue;
            int faults = b.Check3 is IFaultEntity found ? found.Count : 0;
            list.Add(new BodyCheck(b.Name, b.GetType() == (int)swBodyType_e.swSolidBody, faults));
        }
        return list;
    }

    public object? InsertDxf(object planeOrFace, string path, DxfUnits units)
    {
        if (!(_sw.GetImportFileData(path) is IImportDxfDwgData data)) return null;
        // Sheet "" is the DXF's model space (a DXF has no sheets of its own): 10.B live run, 2027 SP0, the plate's lines,
        // arcs and circle all came in with it, in 3.3 s.
        data.set_ImportMethod("", (int)swImportDxfDwg_ImportMethod_e.swImportDxfDwg_ImportToExistingPart);
        data.set_LengthUnit("", LengthUnit(units));
        // The DXF's origin at the sketch origin. 10.B live run (2027 SP0): a position of (5, 5) mm was ignored, the DXF
        // came in at 0, 0, so the operation moves the DXF itself for an origin (DxfShift) and asks for 0, 0 here.
        data.SetPosition("", (int)swDwgImportEntitiesPositioning_e.swDwgEntitiesSpecifyPosition, 0, 0);
        data.set_ImportDimensions("", false);
        data.set_ImportHatch("", false);
        Doc.ClearSelection2(true);
        bool selected = planeOrFace switch
        {
            IFeature plane => plane.Select2(false, 0),
            IEntity face => face.Select4(false, null),
            _ => false,
        };
        if (!selected) throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS did not select the plane or face to bring the DXF in on");
        try
        {
            return Doc.FeatureManager.InsertDwgOrDxfFile2(path, data);
        }
        finally
        {
            Doc.ClearSelection2(true);
        }
    }

    public void RenameSketch(object sketch, string name)
    {
        var feature = (IFeature)sketch;
        feature.Name = name;
        if (feature.Name != name) throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS did not rename {feature.Name} to {name}");
    }

    static int LengthUnit(DxfUnits units) => units switch
    {
        DxfUnits.Cm => (int)swLengthUnit_e.swCM,
        DxfUnits.M => (int)swLengthUnit_e.swMETER,
        DxfUnits.In => (int)swLengthUnit_e.swINCHES,
        DxfUnits.Ft => (int)swLengthUnit_e.swFEET,
        _ => (int)swLengthUnit_e.swMM,
    };
}
