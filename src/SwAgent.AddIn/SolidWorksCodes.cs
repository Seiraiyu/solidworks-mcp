using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>SOLIDWORKS' error and warning bit flags as the names agents see (the roadmap's error model: SOLIDWORKS' own enum names).</summary>
public static class SolidWorksCodes
{
    public static IReadOnlyList<string> SaveErrors(int flags) => Names<swFileSaveError_e>(flags);

    public static IReadOnlyList<string> SaveWarnings(int flags) => Names<swFileSaveWarning_e>(flags);

    /// <summary>PublishSTEP242File's answer (a value, not flags) as its swStep242Error_e name, or the number when it has none.</summary>
    public static string Step242Error(int code) =>
        Enum.IsDefined(typeof(swStep242Error_e), code) ? ((swStep242Error_e)code).ToString() : code.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static IReadOnlyList<string> LoadErrors(int flags) => Names<swFileLoadError_e>(flags);

    public static IReadOnlyList<string> LoadWarnings(int flags) => Names<swFileLoadWarning_e>(flags);

    /// <summary>The swMateType_e of a standard mate type.</summary>
    public static int MateType(SwAgent.Contracts.MateType type) => (int)(type switch
    {
        SwAgent.Contracts.MateType.Coincident => swMateType_e.swMateCOINCIDENT,
        SwAgent.Contracts.MateType.Parallel => swMateType_e.swMatePARALLEL,
        SwAgent.Contracts.MateType.Perpendicular => swMateType_e.swMatePERPENDICULAR,
        SwAgent.Contracts.MateType.Tangent => swMateType_e.swMateTANGENT,
        SwAgent.Contracts.MateType.Concentric => swMateType_e.swMateCONCENTRIC,
        SwAgent.Contracts.MateType.Lock => swMateType_e.swMateLOCK,
        SwAgent.Contracts.MateType.Distance => swMateType_e.swMateDISTANCE,
        _ => swMateType_e.swMateANGLE,
    });

    /// <summary>The kind of an advanced or mechanical swMateType_e; null for the standard types and those this stage does not name.</summary>
    public static MateKind? MateKindOf(int type) => (swMateType_e)type switch
    {
        swMateType_e.swMateSYMMETRIC => MateKind.Symmetric,
        swMateType_e.swMateWIDTH => MateKind.Width,
        swMateType_e.swMatePROFILECENTER => MateKind.ProfileCenter,
        swMateType_e.swMateGEAR => MateKind.Gear,
        swMateType_e.swMateRACKPINION => MateKind.RackPinion,
        swMateType_e.swMateSCREW => MateKind.Screw,
        swMateType_e.swMateCAMFOLLOWER => MateKind.Cam,
        swMateType_e.swMateHINGE => MateKind.Hinge,
        swMateType_e.swMateSLOT => MateKind.Slot,
        _ => null,
    };

    /// <summary>The swMateType_e of an advanced or mechanical kind.</summary>
    public static int MateType(MateKind kind) => (int)(kind switch
    {
        MateKind.Symmetric => swMateType_e.swMateSYMMETRIC,
        MateKind.Width => swMateType_e.swMateWIDTH,
        MateKind.ProfileCenter => swMateType_e.swMatePROFILECENTER,
        MateKind.Gear => swMateType_e.swMateGEAR,
        MateKind.RackPinion => swMateType_e.swMateRACKPINION,
        MateKind.Screw => swMateType_e.swMateSCREW,
        MateKind.Cam => swMateType_e.swMateCAMFOLLOWER,
        MateKind.Hinge => swMateType_e.swMateHINGE,
        _ => swMateType_e.swMateSLOT,
    });

    /// <summary>swMateWidthOptions_e of a width option.</summary>
    public static int WidthOption(SwAgent.Contracts.WidthOption option) => (int)(option switch
    {
        SwAgent.Contracts.WidthOption.Free => swMateWidthOptions_e.swMateWidth_Free,
        SwAgent.Contracts.WidthOption.Distance => swMateWidthOptions_e.swMateWidth_Dimension,
        SwAgent.Contracts.WidthOption.Percent => swMateWidthOptions_e.swMateWidth_Percent,
        _ => swMateWidthOptions_e.swMateWidth_Centered,
    });

    /// <summary>The width option of an swMateWidthOptions_e.</summary>
    public static SwAgent.Contracts.WidthOption WidthOptionOf(int value) => (swMateWidthOptions_e)value switch
    {
        swMateWidthOptions_e.swMateWidth_Free => SwAgent.Contracts.WidthOption.Free,
        swMateWidthOptions_e.swMateWidth_Dimension => SwAgent.Contracts.WidthOption.Distance,
        swMateWidthOptions_e.swMateWidth_Percent => SwAgent.Contracts.WidthOption.Percent,
        _ => SwAgent.Contracts.WidthOption.Centred,
    };

    /// <summary>swSlotMateConstraintOptions_e of a slot option (the width options' names).</summary>
    public static int SlotOption(SwAgent.Contracts.WidthOption option) => (int)(option switch
    {
        SwAgent.Contracts.WidthOption.Centred => swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Centered,
        SwAgent.Contracts.WidthOption.Distance => swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Distance,
        SwAgent.Contracts.WidthOption.Percent => swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Percent,
        _ => swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Free,
    });

    /// <summary>The slot option of an swSlotMateConstraintOptions_e.</summary>
    public static SwAgent.Contracts.WidthOption SlotOptionOf(int value) => (swSlotMateConstraintOptions_e)value switch
    {
        swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Centered => SwAgent.Contracts.WidthOption.Centred,
        swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Distance => SwAgent.Contracts.WidthOption.Distance,
        swSlotMateConstraintOptions_e.swSlotMateConstraintOption_Percent => SwAgent.Contracts.WidthOption.Percent,
        _ => SwAgent.Contracts.WidthOption.Free,
    };

    /// <summary>The standard mate type of an swMateType_e, or null for an advanced or mechanical mate.</summary>
    public static SwAgent.Contracts.MateType? MateTypeOf(int swType) => (swMateType_e)swType switch
    {
        swMateType_e.swMateCOINCIDENT => SwAgent.Contracts.MateType.Coincident,
        swMateType_e.swMatePARALLEL => SwAgent.Contracts.MateType.Parallel,
        swMateType_e.swMatePERPENDICULAR => SwAgent.Contracts.MateType.Perpendicular,
        swMateType_e.swMateTANGENT => SwAgent.Contracts.MateType.Tangent,
        swMateType_e.swMateCONCENTRIC => SwAgent.Contracts.MateType.Concentric,
        swMateType_e.swMateLOCK => SwAgent.Contracts.MateType.Lock,
        swMateType_e.swMateDISTANCE => SwAgent.Contracts.MateType.Distance,
        swMateType_e.swMateANGLE => SwAgent.Contracts.MateType.Angle,
        _ => null,
    };

    public static string MateTypeName(int swType) => Enum.GetName(typeof(swMateType_e), swType) ?? $"unknown_{swType}";

    public static string AddMateError(int code) => Enum.GetName(typeof(swAddMateError_e), code) ?? $"unknown_{code}";

    /// <summary>swMateAlign_e: aligned 0, anti-aligned 1, closest 2.</summary>
    public static int Align(SwAgent.Contracts.MateAlignment alignment) => alignment switch
    {
        SwAgent.Contracts.MateAlignment.AntiAligned => (int)swMateAlign_e.swMateAlignANTI_ALIGNED,
        SwAgent.Contracts.MateAlignment.Closest => (int)swMateAlign_e.swMateAlignCLOSEST,
        _ => (int)swMateAlign_e.swMateAlignALIGNED,
    };

    public static SwAgent.Contracts.MateAlignment AlignmentOf(int swAlign) => swAlign switch
    {
        1 => SwAgent.Contracts.MateAlignment.AntiAligned,
        2 => SwAgent.Contracts.MateAlignment.Closest,
        _ => SwAgent.Contracts.MateAlignment.Aligned,
    };

    /// <summary>A feature's rebuild error code (IFeature.GetErrorCode2, What's Wrong) as its swFeatureError_e name.</summary>
    public static string FeatureError(int code) => Enum.GetName(typeof(swFeatureError_e), code) ?? $"unknown_{code}";

    /// <summary>
    /// What SOLIDWORKS records an on-plane relation as. swConstraintType_e has no on-plane type; plan 11.B Task 10 measured
    /// that sgCOINCIDENT between a 3D sketch point and a plane puts the point on the plane and reads back as coincident.
    /// </summary>
    public const int OnPlaneConstraint = (int)swConstraintType_e.swConstraintType_COINCIDENT;

    /// <summary>The swConstraintType_e a sketch relation of this type has.</summary>
    public static int Constraint(SketchRelationType type) => (int)(type switch
    {
        SketchRelationType.Horizontal => swConstraintType_e.swConstraintType_HORIZONTAL,
        SketchRelationType.Vertical => swConstraintType_e.swConstraintType_VERTICAL,
        SketchRelationType.Coincident => swConstraintType_e.swConstraintType_COINCIDENT,
        SketchRelationType.Tangent => swConstraintType_e.swConstraintType_TANGENT,
        SketchRelationType.Parallel => swConstraintType_e.swConstraintType_PARALLEL,
        SketchRelationType.Perpendicular => swConstraintType_e.swConstraintType_PERPENDICULAR,
        SketchRelationType.Equal => swConstraintType_e.swConstraintType_SAMELENGTH,
        SketchRelationType.Concentric => swConstraintType_e.swConstraintType_CONCENTRIC,
        SketchRelationType.Midpoint => swConstraintType_e.swConstraintType_ATMIDDLE,
        SketchRelationType.Collinear => swConstraintType_e.swConstraintType_COLINEAR,
        SketchRelationType.Symmetric => swConstraintType_e.swConstraintType_SYMMETRIC,
        // Plan 11.B Task 10: an along-x relation in a 3D sketch reads back as ALONGX3D; the interop has ALONGY3D, and no ALONGZ3D.
        SketchRelationType.AlongX => swConstraintType_e.swConstraintType_ALONGX3D,
        SketchRelationType.AlongY => swConstraintType_e.swConstraintType_ALONGY3D,
        SketchRelationType.AlongZ => swConstraintType_e.swConstraintType_ALONGZ,
        SketchRelationType.OnPlane => (swConstraintType_e)OnPlaneConstraint,
        _ => swConstraintType_e.swConstraintType_FIXED,
    });

    /// <summary>
    /// A dimension's full name as agents read and pass it: name@owner. SOLIDWORKS' IDimension.FullName adds the
    /// document (width@plate@sketches.Part, 3.B live run); names hold no '@' of their own, so that is the third part.
    /// </summary>
    public static string DimensionName(string fullName)
    {
        var parts = fullName.Split('@');
        return parts.Length > 2 ? parts[0] + "@" + parts[1] : fullName;
    }

    /// <summary>A relation's swConstraintType_e as an agent reads it: the sketch.create name where there is one, else SOLIDWORKS' own in lower case.</summary>
    public static string RelationName(int constraint)
    {
        foreach (SketchRelationType type in Enum.GetValues(typeof(SketchRelationType)))
        {
            if (Constraint(type) == constraint) return WireNames.ForEnum(type);
        }
        if (constraint == (int)swConstraintType_e.swConstraintType_HORIZPOINTS) return "horizontal";
        if (constraint == (int)swConstraintType_e.swConstraintType_VERTPOINTS) return "vertical";
        if (constraint == (int)swConstraintType_e.swConstraintType_ALONGX || constraint == (int)swConstraintType_e.swConstraintType_ALONGXPOINTS
            || constraint == (int)swConstraintType_e.swConstraintType_ALONGXPOINTS3D) return "along_x";
        if (constraint == (int)swConstraintType_e.swConstraintType_ALONGY || constraint == (int)swConstraintType_e.swConstraintType_ALONGYPOINTS
            || constraint == (int)swConstraintType_e.swConstraintType_ALONGYPOINTS3D) return "along_y";
        if (constraint == (int)swConstraintType_e.swConstraintType_ALONGZPOINTS) return "along_z";
        // Two points at one place are made coincident by merging them (3.B live run).
        if (constraint == (int)swConstraintType_e.swConstraintType_MERGEPOINTS) return "coincident";
        string? name = Enum.GetName(typeof(swConstraintType_e), constraint);
        return name == null ? $"unknown_{constraint}" : name.Substring("swConstraintType_".Length).ToLowerInvariant();
    }

    /// <summary>A selected object's swSelectType_e as the name selection results use.</summary>
    public static string SelectType(int type) => type switch
    {
        (int)swSelectType_e.swSelEDGES => "edge",
        (int)swSelectType_e.swSelFACES => "face",
        (int)swSelectType_e.swSelVERTICES => "vertex",
        (int)swSelectType_e.swSelDATUMPLANES => "plane",
        (int)swSelectType_e.swSelDATUMAXES => "axis",
        (int)swSelectType_e.swSelDATUMPOINTS => "point",
        (int)swSelectType_e.swSelSKETCHES => "sketch",
        (int)swSelectType_e.swSelSKETCHSEGS => "sketch_segment",
        (int)swSelectType_e.swSelSKETCHPOINTS => "sketch_point",
        (int)swSelectType_e.swSelDIMENSIONS => "dimension",
        (int)swSelectType_e.swSelBODYFEATURES => "feature",
        (int)swSelectType_e.swSelSOLIDBODIES => "solid_body",
        (int)swSelectType_e.swSelCOMPONENTS => "component",
        _ => "other",
    };

    /// <summary>The names of the single-bit members of <typeparamref name="T"/> set in <paramref name="flags"/>, and unknown_&lt;bit&gt; for any other bit.</summary>
    public static IReadOnlyList<string> Names<T>(int flags) where T : struct, Enum
    {
        var names = new List<string>();
        var known = Enum.GetValues(typeof(T)).Cast<T>().Select(v => (Name: v.ToString(), Value: Convert.ToInt32(v))).ToList();
        for (int bit = 0; bit < 31; bit++)
        {
            int mask = 1 << bit;
            if ((flags & mask) == 0) continue;
            var match = known.FirstOrDefault(k => k.Value == mask);
            names.Add(match.Name ?? $"unknown_{mask}");
        }
        return names;
    }
}
