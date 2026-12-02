using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Appearances: colour and transparency through MaterialPropertyValues (design 1123, Appearances; plan 9.D). The
/// document, features, faces and components take configurations (swSpecifyConfiguration with their names); a body has
/// MaterialPropertyValues2, which the 2027 interop gives no configuration, so a body is the active configuration's.
/// </summary>
internal sealed partial class SolidWorksDocument
{
    const int InConfigurations = (int)swInConfigurationOpts_e.swSpecifyConfiguration;

    public double[]? OwnAppearance(AppearanceSubject subject, string configuration)
    {
        object names = new[] { configuration };
        switch (subject.Kind)
        {
            case AppearanceTargetKind.Document:
                return Doc.Extension.HasMaterialPropertyValues() ? Values(Doc.Extension.GetMaterialPropertyValues(InConfigurations, names)) : null;
            case AppearanceTargetKind.Body:
                if (configuration != ActiveConfiguration()) return null;
                var body = FolderBody(subject.Name);
                return body != null && body.HasMaterialPropertyValues() ? Values(body.MaterialPropertyValues2) : null;
            case AppearanceTargetKind.Feature:
                var feature = (IFeature)subject.Entity!;
                return feature.HasMaterialPropertyValues() ? Values(feature.GetMaterialPropertyValues2(InConfigurations, names)) : null;
            case AppearanceTargetKind.Face:
                var face = (IFace2)subject.Entity!;
                return face.HasMaterialPropertyValues() ? Values(face.GetMaterialPropertyValues2(InConfigurations, names)) : null;
            default:
                var component = (IComponent2)subject.Entity!;
                return component.HasMaterialPropertyValues() ? Values(component.GetMaterialPropertyValues2(InConfigurations, names)) : null;
        }
    }

    public double[] ShownAppearance(AppearanceSubject subject, string configuration)
    {
        var own = OwnAppearance(subject, configuration);
        if (own != null) return own;
        switch (subject.Kind)
        {
            case AppearanceTargetKind.Document:
                return Values(Doc.Extension.GetMaterialPropertyValues(InConfigurations, new[] { configuration })) ?? Values(Doc.MaterialPropertyValues)
                    ?? throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS gave no appearance for {Info().Title} in {configuration}");
            case AppearanceTargetKind.Face:
                var face = (IFace2)subject.Entity!;
                if (face.GetFeature() is IFeature feature && OwnAppearance(new AppearanceSubject(AppearanceTargetKind.Feature, feature.Name, feature), configuration) is double[] f) return f;
                if (face.GetBody() is IBody2 body && OwnAppearance(new AppearanceSubject(AppearanceTargetKind.Body, body.Name ?? "", null), configuration) is double[] b) return b;
                break;
            case AppearanceTargetKind.Component:
                var component = (IComponent2)subject.Entity!;
                if (Values(component.GetModelMaterialPropertyValues(component.ReferencedConfiguration)) is double[] file) return file;
                break;
        }
        return ShownAppearance(AppearanceSubject.Document, configuration);
    }

    public void SetAppearance(AppearanceSubject subject, IReadOnlyList<string> configurations, double[] values)
    {
        object names = configurations.ToArray();
        switch (subject.Kind)
        {
            case AppearanceTargetKind.Document:
                Doc.Extension.SetMaterialPropertyValues(values, InConfigurations, names);
                break;
            case AppearanceTargetKind.Body:
                WithBodySelected(subject.Name, body =>
                {
                    body.MaterialPropertyValues2 = values;
                    return true;
                });
                break;
            case AppearanceTargetKind.Feature:
                ((IFeature)subject.Entity!).SetMaterialPropertyValues2(values, InConfigurations, names);
                break;
            case AppearanceTargetKind.Face:
                ((IFace2)subject.Entity!).SetMaterialPropertyValues2(values, InConfigurations, names);
                break;
            default:
                ((IComponent2)subject.Entity!).SetMaterialPropertyValues2(values, InConfigurations, names);
                break;
        }
        Doc.GraphicsRedraw2();
    }

    public bool ClearAppearance(AppearanceSubject subject, IReadOnlyList<string> configurations)
    {
        object names = configurations.ToArray();
        bool done = subject.Kind switch
        {
            AppearanceTargetKind.Document => Doc.Extension.RemoveMaterialProperty(InConfigurations, names),
            AppearanceTargetKind.Body => WithBodySelected(subject.Name, body => body.RemoveMaterialProperty(InConfigurations, names)),
            AppearanceTargetKind.Feature => ((IFeature)subject.Entity!).RemoveMaterialProperty2(InConfigurations, names),
            AppearanceTargetKind.Face => ((IFace2)subject.Entity!).RemoveMaterialProperty2(InConfigurations, names),
            _ => ((IComponent2)subject.Entity!).RemoveMaterialProperty2(InConfigurations, names),
        };
        Doc.GraphicsRedraw2();
        return done;
    }

    /// <summary>
    /// The nine values when SOLIDWORKS gave an appearance; null for none: no array, too short, or red, green and blue all
    /// below 0. Measured in 9.D's live run (2027 SP0, 2026-12-02): a feature, face or assembly with none of its own in a
    /// configuration reads nine -1s there. A part's document does not: GetMaterialPropertyValues gives the material's (or,
    /// with no material, the default #E4E4E4) values in a configuration without its own, and HasMaterialPropertyValues
    /// takes no configuration, true when any configuration has its own. So a part coloured in one configuration reports
    /// its material's colour as its own in the others: a known limit, in the README and the issue filed from that run.
    /// </summary>
    static double[]? Values(object? raw) =>
        raw is double[] v && v.Length >= Colour.Count && !(v[0] < 0 && v[1] < 0 && v[2] < 0) ? v.Take(Colour.Count).ToArray() : null;

    /// <summary>
    /// Runs <paramref name="write"/> on the Solid Bodies folder's body, selected, and puts the user's selection back: 9.B
    /// found that 2027 ignores a body's material written any other way, and plan 9.D's live run measures the same for
    /// its appearance.
    /// </summary>
    bool WithBodySelected(string name, Func<IBody2, bool> write)
    {
        var body = FolderBody(name)
            ?? throw new SwAgentException(ErrorCode.OperationFailed, $"{Info().Title} no longer has a solid body named {name}");
        var kept = KeepSelection();
        try
        {
            body.Select2(false, null);
            return write(body);
        }
        finally
        {
            RestoreSelection(kept);
        }
    }
}
