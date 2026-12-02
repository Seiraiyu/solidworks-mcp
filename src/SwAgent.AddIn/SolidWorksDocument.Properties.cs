using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>Custom properties of a part, assembly or drawing (design 1123, Custom properties; plan 9.A).</summary>
internal sealed partial class SolidWorksDocument
{
    ICustomPropertyManager? PropertyManager(string configuration) => Doc.Extension.get_CustomPropertyManager(configuration);

    public IReadOnlyList<CustomPropertyFacts> CustomProperties(string configuration) => ReadProperties(PropertyManager(configuration));

    public string? WriteCustomProperty(string configuration, string name, CustomPropertyType type, string value) => WriteProperty(PropertyManager(configuration), name, type, value);

    public string? DeleteCustomProperty(string configuration, string name) => DeleteProperty(PropertyManager(configuration), name);

    /// <summary>Every property of a manager in SOLIDWORKS' order, as written and resolved (a file's, a configuration's or a cut-list item's).</summary>
    static IReadOnlyList<CustomPropertyFacts> ReadProperties(ICustomPropertyManager? cpm)
    {
        var list = new List<CustomPropertyFacts>();
        if (cpm == null || !(cpm.GetNames() is object[] names)) return list;
        foreach (string name in names.OfType<string>())
        {
            // Get2 resolves linked values where Get5 does not (CADapter, design 454); measured again on 2027 SP0 by plan 9.A's
            // live run: $PRP:"PartNo" block resolved to BLK-001 block, and "SW-Mass@block.SLDPRT" to the mass (8.00 for 8 g).
            cpm.Get2(name, out string value, out string resolved);
            list.Add(new CustomPropertyFacts(name, TypeOf(cpm.GetType2(name)), value ?? "", resolved ?? ""));
        }
        return list;
    }

    static string? WriteProperty(ICustomPropertyManager? cpm, string name, CustomPropertyType type, string value)
    {
        if (cpm == null) return "no_custom_property_manager";
        bool has = cpm.GetNames() is object[] names && names.OfType<string>().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (has && TypeOf(cpm.GetType2(name)) == type)
        {
            int set = cpm.Set2(name, value);
            return set == (int)swCustomInfoSetResult_e.swCustomInfoSetResult_OK ? null : ((swCustomInfoSetResult_e)set).ToString();
        }
        // A new property, or one whose type changes: delete and add, as the Custom tab does when the type is changed.
        int added = cpm.Add3(name, SwType(type, value), value, (int)swCustomPropertyAddOption_e.swCustomPropertyDeleteAndAdd);
        return added == (int)swCustomInfoAddResult_e.swCustomInfoAddResult_AddedOrChanged ? null : ((swCustomInfoAddResult_e)added).ToString();
    }

    static string? DeleteProperty(ICustomPropertyManager? cpm, string name)
    {
        if (cpm == null) return "no_custom_property_manager";
        int deleted = cpm.Delete2(name);
        return deleted == (int)swCustomInfoDeleteResult_e.swCustomInfoDeleteResult_OK ? null : ((swCustomInfoDeleteResult_e)deleted).ToString();
    }

    static CustomPropertyType TypeOf(int swType) => swType switch
    {
        (int)swCustomInfoType_e.swCustomInfoNumber => CustomPropertyType.Number,
        (int)swCustomInfoType_e.swCustomInfoDouble => CustomPropertyType.Number,
        (int)swCustomInfoType_e.swCustomInfoDate => CustomPropertyType.Date,
        (int)swCustomInfoType_e.swCustomInfoYesOrNo => CustomPropertyType.YesNo,
        _ => CustomPropertyType.Text,
    };

    /// <summary>
    /// SOLIDWORKS' type for a write. A number with a fraction is written as a double, a whole one as a number. Both read
    /// back as Number: plan 9.A's live run on 2027 SP0 wrote 12.5 as a double and read it back typed number (12.500000).
    /// </summary>
    static int SwType(CustomPropertyType type, string value) => type switch
    {
        CustomPropertyType.Number => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && Math.Floor(n) != n
            ? (int)swCustomInfoType_e.swCustomInfoDouble
            : (int)swCustomInfoType_e.swCustomInfoNumber,
        CustomPropertyType.Date => (int)swCustomInfoType_e.swCustomInfoDate,
        CustomPropertyType.YesNo => (int)swCustomInfoType_e.swCustomInfoYesOrNo,
        _ => (int)swCustomInfoType_e.swCustomInfoText,
    };
}
