using System.Collections.Generic;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;

namespace SwAgent.AddIn;

/// <summary>
/// The SOLIDWORKS preferences file.import sets for the call and puts back (design 1125, Import): through the scoped
/// preference journal, as the export options are, so a crash mid-import is undone at the next load.
/// Measured in the 10.B live run on SOLIDWORKS 2027 SP0 (35.0.0): every one held for the call and read back as the user's
/// afterwards (the suite compares them before and after each of six imports); 3D Interconnect off gave native parts
/// (FeatureManager: Imported1, no link); no import-diagnostics prompt appeared. Imports took 0.7-1.4 s (STEP part 0.8 s,
/// IGES 0.8 s, inch STEP 0.7 s, assembly 0.9 s, with save_as 1.2-1.4 s), far inside the file family's 120 s. SOLIDWORKS
/// shows an "Open Progress..." window for each, which the dialog watch does not count as a prompt.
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
        // The file's own length unit, not the document template's, so the scale never depends on the user's choice (10.B
        // live run; the checks prove it by the file's vertices).
        Integer(nameof(swUserPreferenceIntegerValue_e.swImportUnitPreference), (int)swUserPreferenceIntegerValue_e.swImportUnitPreference, (int)swGeneralImportUnitsOptions_e.swGeneralImportFileSpecifiedUnit),
        Integer(nameof(swUserPreferenceIntegerValue_e.swImportNeutralUnits), (int)swUserPreferenceIntegerValue_e.swImportNeutralUnits, (int)swImportNeutralUnits_e.swImportNeutralUnits_ImportFileUnits),
    };

    static PreferenceSetting Integer(string name, int id, int value) => new PreferenceSetting(name, PreferenceKind.Integer, id, value);

    static PreferenceSetting Toggle(string name, int id, bool value) => new PreferenceSetting(name, PreferenceKind.Toggle, id, value ? 1 : 0);
}
