using System.Collections.Generic;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;

namespace SwAgent.AddIn;

/// <summary>
/// The SOLIDWORKS preferences file.import sets for the call and puts back (design 1125, Import): through the scoped
/// preference journal, as the export options are, so a crash mid-import is undone at the next load.
/// </summary>
public static class ImportSettings
{
    /// <summary>The preferences for a STEP or IGES import, in the order they are set.</summary>
    public static IReadOnlyList<PreferenceSetting> For() => new[]
    {
        // A native part or assembly with Imported features, not a 3D Interconnect link to the file (Q1538).
        Toggle(nameof(swUserPreferenceToggle_e.swMultiCAD_Enable3DInterconnect), (int)swUserPreferenceToggle_e.swMultiCAD_Enable3DInterconnect, false),
        // The default part and assembly templates, without asking which.
        Toggle(nameof(swUserPreferenceToggle_e.swAlwaysUseDefaultTemplates), (int)swUserPreferenceToggle_e.swAlwaysUseDefaultTemplates, true),
        // No import diagnostics run, and none offered after the import.
        Toggle(nameof(swUserPreferenceToggle_e.swImportAutoRunImportDiagnostics), (int)swUserPreferenceToggle_e.swImportAutoRunImportDiagnostics, false),
        Toggle(nameof(swUserPreferenceToggle_e.swForceEnableImportDiagnosis), (int)swUserPreferenceToggle_e.swForceEnableImportDiagnosis, false),
        // Solids and surfaces both come in, and surfaces that close are knitted into solids (SOLIDWORKS' default).
        Toggle(nameof(swUserPreferenceToggle_e.swImportNeutral_SolidandSurface), (int)swUserPreferenceToggle_e.swImportNeutral_SolidandSurface, true),
        Integer(nameof(swUserPreferenceIntegerValue_e.swImportNeutral_KnitOption), (int)swUserPreferenceIntegerValue_e.swImportNeutral_KnitOption, (int)swImportNeutralKnitOption_e.swImportNeutralKnitOption_FormSolids),
        // The file's assembly structure kept: an assembly of parts, not one multi-body part.
        Integer(nameof(swUserPreferenceIntegerValue_e.swImportNeutralAssemblyStructureMapping), (int)swUserPreferenceIntegerValue_e.swImportNeutralAssemblyStructureMapping, (int)swImportNeutralAssemblyStructureMapping_e.swImportNeutralAssemblyStructureMapping_Default),
    };

    static PreferenceSetting Integer(string name, int id, int value) => new PreferenceSetting(name, PreferenceKind.Integer, id, value);

    static PreferenceSetting Toggle(string name, int id, bool value) => new PreferenceSetting(name, PreferenceKind.Toggle, id, value ? 1 : 0);
}
