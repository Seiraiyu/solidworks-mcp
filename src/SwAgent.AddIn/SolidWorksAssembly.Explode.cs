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
/// Exploded views (plan 4.E). A view is made with IAssemblyDoc.CreateExplodedView and its steps with
/// IConfiguration.AddExplodeStep2, which acts on the selection: the components, the direction and the rotation axis are
/// selected with marks, never set through IExplodeStep.SetComponents, a SAFEARRAY-of-dispatch setter of the kind that
/// crashed SOLIDWORKS 2026 SP4 in plan 4.B (handled the same on 2027 SP0; not re-measured, 7.C). SOLIDWORKS' help gives no marks for it, so AddExplodeStep tries a short list
/// of schemes and keeps the first that makes a step holding every component; tried says how each went. The live run
/// (plan 4.E, Task 14) found the scheme SOLIDWORKS takes (see AddExplodeStep). A view's steps are read through IConfiguration while it is shown
/// exploded, and what was shown before is shown again.
/// </summary>
internal sealed partial class SolidWorksAssembly
{
    static readonly (string Label, int Components, int Direction, int Axis)[] ExplodeMarks =
    {
        ("components mark 1, direction mark 2, rotation axis mark 4", 1, 2, 4),
        ("components mark 0, direction mark 2, rotation axis mark 4", 0, 2, 4),
    };

    IConfiguration ActiveConfig() => (IConfiguration)_doc.ConfigurationManager.ActiveConfiguration;

    static List<string> Strings(object? o) => o switch
    {
        string[] s => s.ToList(),
        object[] a => a.OfType<string>().ToList(),
        _ => new List<string>(),
    };

    public IReadOnlyList<string> ExplodedViews(string configuration) => Strings(_asm.GetExplodedViewNames2(configuration));

    public string? ShownExploded() => _doc.Extension.IsExploded(out string view) && !string.IsNullOrEmpty(view) ? view : null;

    public bool ShowExploded(string view, bool exploded) => _asm.ShowExploded2(exploded, view);

    public IReadOnlyList<ExplodeStepFacts> ExplodeSteps(string view)
    {
        string? shown = ShownExploded();
        bool switched = !string.Equals(shown, view, StringComparison.OrdinalIgnoreCase);
        if (switched && !_asm.ShowExploded2(true, view))
            throw new SwAgentException(ErrorCode.ApiError, $"SOLIDWORKS would not show the exploded view {view} to read its steps");
        try
        {
            var config = ActiveConfig();
            var steps = new List<ExplodeStepFacts>();
            int count = config.GetNumberOfExplodeSteps();
            for (int i = 0; i < count; i++)
            {
                if (!(config.GetExplodeStep(i) is IExplodeStep s)) continue;
                var facts = new ExplodeStepFacts
                {
                    Name = s.Name, DistanceMm = s.ExplodeDistance * Mm, AngleDeg = s.RotationAngle * 180 / Math.PI, Reversed = s.ReverseTranslationDirection,
                };
                for (int c = 0; c < s.GetNumOfComponents(); c++)
                {
                    if (s.GetComponent(c) is IComponent2 component) facts.Components.Add(component);
                }
                // Plan 4.E live run: SOLIDWORKS 2026 SP4 (and again 2027 SP0, 7.C) puts a Chain1 first in every view made through the API, holding every
                // component and reading distance 0, no angle, yet in a mated assembly it moves them (a fully mated pin 37.8 mm,
                // its fixed plate 85.6 mm). It is not one of the view's steps, so a zero step is not listed. That is safe:
                // explode.create deletes Chain1 after each step, and a Chain1 left behind would move components and fail
                // the per-step check that nothing else moved.
                if (s.ExplodeDistance == 0 && s.RotationAngle == 0) continue;
                steps.Add(facts);
            }
            return steps;
        }
        finally
        {
            if (switched)
            {
                if (shown != null) _asm.ShowExploded2(true, shown);
                else _asm.ShowExploded2(false, view);
            }
        }
    }

    public string? CreateExplodedView()
    {
        string config = ActiveConfig().Name;
        var before = ExplodedViews(config);
        if (!_asm.CreateExplodedView()) return null;
        return ExplodedViews(config).FirstOrDefault(v => !before.Contains(v, StringComparer.OrdinalIgnoreCase));
    }

    /// <remarks>
    /// Plan 4.E live run (SOLIDWORKS 2026 SP4; again on 2027 SP0, 7.C assemblies case 27): every step was made with the first scheme, components mark 1 and direction
    /// mark 2. The second scheme (components mark 0) never ran live; it stays as a fallback. The rotation axis mark is
    /// never used, because turned steps are refused.
    /// </remarks>
    public string? AddExplodeStep(ExplodeStepSpec s, out string tried)
    {
        var attempts = new List<string>();
        var config = ActiveConfig();
        foreach (var (label, components, direction, axis) in ExplodeMarks)
        {
            int before = config.GetNumberOfExplodeSteps();
            object? made;
            int error;
            _doc.ClearSelection2(true);
            try
            {
                foreach (var c in s.Components) Pick(c, components);
                Pick(s.Direction, direction);
                if (s.RotationAxis != null) Pick(s.RotationAxis, axis);
                // ExplDirIndex Unknown: the step goes along the selected direction (plan 4.E live run: XAxis moved along the
                // assembly's X whatever was selected; Unknown followed the front, top and right planes' normals).
                made = config.AddExplodeStep2(s.DistanceMm / Mm, (int)swExplodeDirectionIndex_e.swExplodeDirectionIndex_Unknown, s.Reverse,
                    s.AngleDeg * Math.PI / 180, (int)swExplodeDirectionIndex_e.swExplodeDirectionIndex_Unknown, false, false, false, out error);
            }
            catch (Exception e) when (e is COMException || e is SwAgentException)
            {
                attempts.Add($"AddExplodeStep2, {label}: {e.Message}");
                continue;
            }
            finally
            {
                _doc.ClearSelection2(true);
            }
            if (made is IExplodeStep step && error == 0 && step.GetNumOfComponents() == s.Components.Count)
            {
                attempts.Add($"AddExplodeStep2, {label}: made {step.Name}");
                // Plan 4.E live run: SOLIDWORKS 2026 SP4 (and again 2027 SP0, 7.C) adds a Chain1 to a view made through the API, holding every component
                // and reading distance 0, yet in a mated assembly it moves them (a fully mated pin 37.8 mm, its fixed plate
                // 85.6 mm). Deleting it leaves exactly the steps asked for.
                string madeName = step.Name;
                for (int i = config.GetNumberOfExplodeSteps() - 1; i >= 0; i--)
                {
                    if (!(config.GetExplodeStep(i) is IExplodeStep other) || other.Name == madeName) continue;
                    if (other.ExplodeDistance != 0 || other.RotationAngle != 0) continue;
                    string chain = other.Name;
                    attempts.Add($"deleted SOLIDWORKS' own {chain}: {config.DeleteExplodeStep(chain)}");
                }
                tried = string.Join("; ", attempts);
                return step.Name;
            }
            string what = made is IExplodeStep partial ? $"made {partial.Name} with {partial.GetNumOfComponents()} of {s.Components.Count} components" : "returned null";
            attempts.Add($"AddExplodeStep2, {label}: {what}, {ExplodeStepError(error)}; deleted what it made");
            // Anything an attempt made that is not the step asked for goes again, so the next attempt starts clean.
            int now = config.GetNumberOfExplodeSteps();
            for (int i = now - 1; i >= before; i--)
            {
                if (config.GetExplodeStep(i) is IExplodeStep stray) config.DeleteExplodeStep(stray.Name);
            }
        }
        tried = string.Join("; ", attempts);
        return null;
    }

    static string ExplodeStepError(int code) =>
        Enum.IsDefined(typeof(swCreateExplodeStepError_e), code) ? ((swCreateExplodeStepError_e)code).ToString() : $"swCreateExplodeStepError {code}";

    bool HasView(string view) => ExplodedViews(ActiveConfig().Name).Contains(view, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Plan 4.E live run, SOLIDWORKS 2026 SP4 (again on 2027 SP0: the 7.C SelectByID2 probe answered False): an exploded view cannot be selected through the API. SelectByID2 with
    /// EXPLODEVIEWS selects nothing under any name, the view is in no feature list, and GetSelectByIdSpecification gives a
    /// view the user selected an empty name. Selected by hand, DeleteSelection2 deletes it. So the view is selected by name
    /// once, in case a later SOLIDWORKS allows it, and otherwise every one of its steps is deleted (DeleteExplodeStep, read
    /// while the view is shown), which leaves the view empty. True when it has no steps left; tried says how each way went.
    /// </summary>
    public bool DeleteExplodedView(string view, out string tried)
    {
        var attempts = new List<string>();
        try
        {
            _doc.ClearSelection2(true);
            if (_doc.Extension.SelectByID2(view, "EXPLODEVIEWS", 0, 0, 0, false, 0, null, 0))
            {
                bool deleted = _doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
                attempts.Add($"SelectByID2({view}, EXPLODEVIEWS) + DeleteSelection2: {deleted}");
                if (!HasView(view))
                {
                    tried = string.Join("; ", attempts);
                    return true;
                }
            }
            else
            {
                attempts.Add($"SelectByID2({view}, EXPLODEVIEWS): not selected");
            }

            if (!_asm.ShowExploded2(true, view))
            {
                attempts.Add($"ShowExploded2({view}) refused, so its steps were not read");
                tried = string.Join("; ", attempts);
                return false;
            }
            var config = ActiveConfig();
            for (int i = config.GetNumberOfExplodeSteps() - 1; i >= 0; i--)
            {
                if (!(config.GetExplodeStep(i) is IExplodeStep step)) continue;
                string stepName = step.Name;
                attempts.Add($"DeleteExplodeStep({stepName}): {config.DeleteExplodeStep(stepName)}");
            }
            int left = config.GetNumberOfExplodeSteps();
            _asm.ShowExploded2(false, view);
            attempts.Add(left == 0 ? $"no steps left; {view} itself stays, empty" : $"{left} steps left");
            tried = string.Join("; ", attempts);
            return left == 0;
        }
        catch (COMException e)
        {
            attempts.Add(e.Message);
            tried = string.Join("; ", attempts);
            return false;
        }
        finally
        {
            _doc.ClearSelection2(true);
        }
    }
}
