using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>
/// Mirror and replace components (plan 12.C). Both are asked on a marked selection, as patterns are (4.D), with the recipes
/// ComponentRecipes lists. Nothing sets IMirrorComponentFeatureData's object-array properties, and nothing calls
/// CreateDefinition(swFmMirrorComponent). Components are passed to MirrorComponents3 as an argument only on
/// ComponentRecipes.Arrays, the object-array probe, which runs only for a kind every selection failed for (Q1564).
/// </summary>
internal sealed partial class SolidWorksAssembly
{
    public IReadOnlyList<object> Mirrors()
    {
        var list = new List<object>();
        for (var f = _doc.FirstFeature() as IFeature; f != null; f = f.GetNextFeature() as IFeature)
        {
            // GetDefinition only on features whose type names a mirror: the pass (Task 7) records the type name.
            if (!(f.GetTypeName2() is string type) || type.IndexOf("Mirror", StringComparison.OrdinalIgnoreCase) < 0) continue;
            try
            {
                if (f.GetDefinition() is IMirrorComponentFeatureData) list.Add(f);
            }
            catch (COMException)
            {
            }
        }
        return list;
    }

    static IEnumerable<IComponent2> ComponentsIn(object? array) => array is object[] items ? items.OfType<IComponent2>() : Enumerable.Empty<IComponent2>();

    static IEnumerable<string> StringsIn(object? array) => array is object[] items ? items.OfType<string>() : array is string[] s ? s : Enumerable.Empty<string>();

    public MirrorFacts ReadMirror(object mirror)
    {
        var f = (IFeature)mirror;
        var d = (IMirrorComponentFeatureData)f.GetDefinition();
        int error = f.GetErrorCode2(out bool warning);
        var facts = new MirrorFacts { Name = f.Name, TypeName = f.GetTypeName2(), Error = error == 0 || warning ? null : SolidWorksCodes.FeatureError(error) };
        for (var sub = f.GetFirstSubFeature() as IFeature; sub != null; sub = sub.GetNextSubFeature() as IFeature)
        {
            if (sub.GetSpecificFeature2() is IComponent2 c) facts.Made.Add(c);
        }
        var made = new HashSet<string>(facts.Made.Cast<IComponent2>().Select(c => c.Name2), StringComparer.OrdinalIgnoreCase);
        // Reading these getters is safe (a getter of a SAFEARRAY of dispatch); setting them is what the design forbids.
        List<IComponent2> Seeds() => ComponentsIn(d.ComponentsToInstanceAlignToComponentOrigin)
            .Concat(ComponentsIn(d.ComponentsToInstanceAlignToSelection))
            .Concat(ComponentsIn(d.OppositeHandComponents))
            .Where(c => !made.Contains(c.Name2))
            .GroupBy(c => c.Name2, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        var seeds = new List<IComponent2>();
        try
        {
            seeds = Seeds();
            facts.SeedsFrom = "definition";
            if (seeds.Count == 0)
            {
                facts.SeedsFrom = "definition after AccessSelections";
                d.AccessSelections(_doc, null);
                try
                {
                    seeds = Seeds();
                }
                finally
                {
                    d.ReleaseSelectionAccess();
                }
            }
        }
        catch (COMException e)
        {
            facts.SeedsFrom = $"definition threw {e.Message}";
        }
        if (seeds.Count == 0)
        {
            seeds = (f.GetParents() as object[] ?? Array.Empty<object>()).OfType<IFeature>()
                .Select(p => p.GetSpecificFeature2() as IComponent2).Where(c => c != null && !made.Contains(c.Name2)).Cast<IComponent2>().ToList();
            facts.SeedsFrom = "GetParents";
        }
        facts.Seeds.AddRange(seeds);
        try
        {
            facts.Raw = $"type {facts.TypeName}; MirrorType {d.MirrorType}; NameModifierType {d.NameModifierType}; NameModifier '{d.NameModifier}'; "
                + $"folder '{d.MirrorComponentsFolderLocation}'; filenames [{string.Join(", ", StringsIn(d.MirroredComponentFilenames))}]; "
                + $"opposite hand {ComponentsIn(d.OppositeHandComponents).Count()}; seeds from {facts.SeedsFrom}";
        }
        catch (COMException e)
        {
            facts.Raw = $"type {facts.TypeName}; the definition's getters threw {e.Message}; seeds from {facts.SeedsFrom}";
        }
        return facts;
    }

    public object? Mirror(ComponentMirrorSpec s, out string tried)
    {
        var attempts = new List<string>();
        // A recipe asked for by index is checked here as well as by its caller: the probe only for a kind every selection
        // failed for (Q1564), and never a recipe that crashed SOLIDWORKS.
        if (s.Recipe is int asked && ComponentRecipes.Refusal(asked, s.Kind) is string refused)
            throw new SwAgentException(ErrorCode.InvalidArgument, refused, new Contracts.Serialization.JsonObject { ["field"] = "/recipe" });
        var recipes = s.Recipe is int only ? new[] { ComponentRecipes.Mirror(only) } : ComponentRecipes.MirrorFor(s.Kind);
        foreach (var r in recipes)
        {
            var made = AttemptMirror(attempts, r, s);
            if (made != null)
            {
                tried = string.Join("; ", attempts);
                return made;
            }
        }
        tried = attempts.Count == 0 ? "no recipe to try" : string.Join("; ", attempts);
        return null;
    }

    /// <summary>
    /// One recipe: the selection made afresh, MirrorComponents3, the selection cleared. Kept only when SOLIDWORKS made one
    /// new mirror feature of the kind asked (copies use their seeds' files; opposite-hand parts do not); anything else it
    /// made is deleted again, and the attempt says so.
    /// </summary>
    IFeature? AttemptMirror(List<string> attempts, MirrorRecipe r, ComponentMirrorSpec s)
    {
        bool copy = s.Kind == ComponentMirrorKind.Copy;
        var before = new HashSet<string>(Mirrors().Cast<IFeature>().Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        int componentsBefore = Components(true).Count;
        object? returned;
        _doc.ClearSelection2(true);
        try
        {
            if (!r.Arrays)
            {
                if (r.PlaneMark is int mark) Pick(s.Plane, mark);
                foreach (var seed in s.Seeds) Pick(seed, r.ComponentsMark);
            }
            object? components = r.Arrays ? s.Seeds.ToArray() : null;
            object? orientations = r.Arrays && copy
                ? s.Seeds.Select(_ => (int)swMirrorComponentOrientation2_e.swOrientation_MirroredX_MirroredY).ToArray()
                : null;
            returned = _asm.MirrorComponents3(
                r.PlaneMark == null ? s.Plane : null,
                copy ? components : null,
                orientations,
                true,
                copy ? null : components,
                false,
                null,
                (int)swMirrorComponentNameModifier_e.swMirrorComponentName_Suffix,
                s.Suffix,
                s.Folder ?? "",
                (int)swMirrorPartOptions_e.swMirrorPartOptions_ImportSolids,
                false,
                false,
                false);
        }
        catch (Exception e) when (e is COMException || e is SwAgentException)
        {
            attempts.Add($"{r.Say()}: {e.Message}");
            return null;
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
        string said = returned is object[] a ? $"returned {a.Length} objects" : returned == null ? "returned null" : $"returned a {returned.GetType().Name}";
        var made = Mirrors().Cast<IFeature>().FirstOrDefault(f => !before.Contains(f.Name));
        if (made == null)
        {
            attempts.Add($"{r.Say()}: {said}, no mirror feature (components {componentsBefore} -> {Components(true).Count})");
            return null;
        }
        var facts = ReadMirror(made);
        var seedPaths = new HashSet<string>(s.Seeds.Cast<IComponent2>().Select(c => (string)c.GetPathName()), StringComparer.OrdinalIgnoreCase);
        bool copies = facts.Made.Cast<IComponent2>().All(c => seedPaths.Contains((string)c.GetPathName()));
        if (facts.Made.Count == 0 || copies != copy)
        {
            attempts.Add($"{r.Say()}: {said}, made {made.Name} ({facts.TypeName}) with {facts.Made.Count} components, "
                + $"{(facts.Made.Count == 0 ? "none" : copies ? "copies" : "opposite-hand parts")}, not {(copy ? "copies" : "opposite-hand parts")}; deleted it");
            DeleteMirrors(new object[] { made });
            return null;
        }
        attempts.Add($"{r.Say()}: {said}, made {made.Name} ({facts.TypeName}), {facts.Made.Count} components; {facts.Raw}");
        return made;
    }

    public void DeleteMirrors(IReadOnlyList<object> mirrors) => DeleteFeatures(mirrors.Cast<IFeature>().ToList());

    public FileConfigurationFacts ConfigurationsOf(string path)
    {
        var facts = new FileConfigurationFacts();
        var model = _sw.GetOpenDocumentByName(path) as IModelDoc2;
        if (model == null)
        {
            // Loaded as Insert loads a file: silently, without a window, resolved.
            int type = path.EndsWith(".SLDASM", StringComparison.OrdinalIgnoreCase) ? (int)swDocumentTypes_e.swDocASSEMBLY : (int)swDocumentTypes_e.swDocPART;
            int errors = 0, warnings = 0;
            int options = (int)swOpenDocOptions_e.swOpenDocOptions_Silent
                | (type == (int)swDocumentTypes_e.swDocASSEMBLY ? (int)swOpenDocOptions_e.swOpenDocOptions_OverrideDefaultLoadLightweight : 0);
            _sw.DocumentVisible(false, type);
            try
            {
                model = _sw.OpenDoc6(path, type, options, "", ref errors, ref warnings);
            }
            finally
            {
                _sw.DocumentVisible(true, type);
            }
            if (model == null)
            {
                var names = SolidWorksCodes.LoadErrors(errors);
                throw new SwAgentException(ErrorCode.OperationFailed,
                    $"SOLIDWORKS could not load {path} to read its configurations: {string.Join(", ", names.DefaultIfEmpty("no error reported"))}",
                    new Contracts.Serialization.JsonObject { ["path"] = path, ["errors"] = names.Select(n => (object?)n).ToList() });
            }
            facts.Loaded = true;
            int activateErrors = 0;
            _sw.ActivateDoc3(_doc.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref activateErrors);
        }
        facts.Names = model.GetConfigurationNames() is object all ? ((System.Collections.IEnumerable)all).OfType<string>().ToList() : new List<string>();
        facts.Active = (model.ConfigurationManager?.ActiveConfiguration as IConfiguration)?.Name ?? facts.Names.FirstOrDefault() ?? "";
        return facts;
    }

    public string? MateGroupName() => MateGroup()?.Name;

    public bool Replace(ReplaceSpec s, out string tried)
    {
        var attempts = new List<string>();
        foreach (var (index, label, mark) in ComponentRecipes.ReplaceFor(s.Recipe))
        {
            bool replaced;
            _doc.ClearSelection2(true);
            try
            {
                foreach (var c in s.Components) Pick(c, mark);
                replaced = _asm.ReplaceComponents2(s.Path, s.Configuration, s.AllInstances,
                    (int)swReplaceComponentsConfiguration_e.swReplaceComponentsConfiguration_ManuallySelect, true);
            }
            catch (Exception e) when (e is COMException || e is SwAgentException)
            {
                attempts.Add($"replace recipe {index} ({label}): {e.Message}");
                continue;
            }
            finally
            {
                _doc.ClearSelection2(true);
            }
            attempts.Add($"replace recipe {index} ({label}): ReplaceComponents2 returned {replaced}");
            if (replaced)
            {
                tried = string.Join("; ", attempts);
                return true;
            }
        }
        tried = string.Join("; ", attempts);
        return false;
    }
}
