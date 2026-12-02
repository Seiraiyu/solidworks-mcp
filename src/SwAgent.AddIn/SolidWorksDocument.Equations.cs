using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SwAgent.AddIn;

/// <summary>Equations and global variables of a part or an assembly (design 1123, Equations; plan 9.C).</summary>
internal sealed partial class SolidWorksDocument
{
    IEquationMgr EquationManager() => (IEquationMgr)Doc.GetEquationMgr();

    public EquationTable Equations()
    {
        var mgr = EquationManager();
        var list = new List<EquationFacts>();
        int count = mgr.GetCount();
        for (int i = 0; i < count; i++)
        {
            string text = mgr.get_Equation(i) ?? "";
            double? value = null;
            string? error = null;
            try
            {
                double v = mgr.get_Value(i);
                if (double.IsNaN(v) || double.IsInfinity(v)) error = "SOLIDWORKS gives it no value";
                else value = v;
            }
            catch (COMException e)
            {
                error = $"SOLIDWORKS gives it no value ({e.Message})";
            }
            // Plan 9.C: swAllConfiguration for an equation of every configuration; This configuration and Specify
            // configurations both read as some. Measured on 2027 (live probe): an equation added with Add2 reads 2
            // (swAllConfiguration), and one set with Specify configurations naming the active configuration reads 1
            // (swThisConfiguration), and so does the active configuration's own equation once another configuration has
            // its own value (case 13: Default kept "Width" = 60mm, not suppressed, after Long took 80mm). An equation
            // naming an unknown global variable is refused when written: Add2 answers -1 (case 14), so it never reaches
            // this list; the Value check above stays for one that stops solving later.
            bool all = mgr.GetConfigurationOption(i) == (int)swInConfigurationOpts_e.swAllConfiguration;
            list.Add(new EquationFacts(i, text, mgr.get_GlobalVariable(i), value, all, mgr.get_Suppression(i), error));
        }
        string angle = mgr.AngularEquationUnits == (int)swAngularEquationUnits_e.swAngularEquationUnitsRadians ? "rad" : "deg";
        string length = LengthUnitName(Doc.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swUnitsLinear));
        return new EquationTable(list, length, angle, mgr.LinkToFile ? mgr.FilePath : null);
    }

    /// <summary>
    /// Measured on 2027 (plan 9.C's live probe): Add3 with index -1 inserts at index 0, not at the end, and Add3 answers -1
    /// in an assembly; Add2 with index -1 appends, in parts and assemblies. So an equation of every configuration goes
    /// through Add2, and one of named configurations through Add3 at an explicit index (the end for -1).
    /// </summary>
    public int AddEquation(int index, string text, IReadOnlyList<string>? configurations)
    {
        var mgr = EquationManager();
        if (configurations == null) return mgr.Add2(index, text, false);
        return mgr.Add3(index < 0 ? mgr.GetCount() : index, text, false, ConfigurationOption(configurations), configurations.ToArray());
    }

    public int SetEquation(int index, string text, IReadOnlyList<string>? configurations) =>
        EquationManager().SetEquationAndConfigurationOption(index, text, ConfigurationOption(configurations), configurations?.ToArray());

    public int DeleteEquation(int index) => EquationManager().Delete(index);

    public int SolveEquations() => EquationManager().EvaluateAll();

    /// <summary>Measured on 2027 (plan 9.C's live run, case 17): IModelDoc2.Parameter finds a component's dimension in an assembly's context (height@Sketch1@eblock-1.Part).</summary>
    public DimensionReading? DimensionNamed(string fullName, string? configuration)
    {
        if (!(Doc.Parameter(fullName) is IDimension d)) return null;
        bool angle = d.GetType() == (int)swDimensionParamType_e.swDimensionParamTypeDoubleAngular;
        object values = configuration == null
            ? d.GetSystemValue3((int)swInConfigurationOpts_e.swThisConfiguration, null)
            : d.GetSystemValue3((int)swInConfigurationOpts_e.swSpecifyConfiguration, new[] { configuration });
        if (!(values is double[] read) || read.Length == 0) return null;
        return new DimensionReading(angle ? read[0] * 180 / Math.PI : read[0] * Mm, angle);
    }

    static int ConfigurationOption(IReadOnlyList<string>? configurations) => configurations == null
        ? (int)swInConfigurationOpts_e.swAllConfiguration
        : (int)swInConfigurationOpts_e.swSpecifyConfiguration;

    static string LengthUnitName(int unit) => unit switch
    {
        (int)swLengthUnit_e.swCM => "cm",
        (int)swLengthUnit_e.swMETER => "m",
        (int)swLengthUnit_e.swINCHES => "in",
        (int)swLengthUnit_e.swFEET => "ft",
        (int)swLengthUnit_e.swFEETINCHES => "ft_in",
        (int)swLengthUnit_e.swANGSTROM => "angstrom",
        (int)swLengthUnit_e.swNANOMETER => "nm",
        (int)swLengthUnit_e.swMICRON => "um",
        (int)swLengthUnit_e.swMIL => "mil",
        (int)swLengthUnit_e.swUIN => "uin",
        _ => "mm",
    };
}
