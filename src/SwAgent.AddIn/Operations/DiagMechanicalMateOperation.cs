using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// diag.mechanical_mate (plan 12.B's diagnostic pass): every selection MateRecipes lists for the kind, tried on its own
/// through AddAdvancedMate, read back and undone; then, when asked, a SolveDrive of the first that worked, undone too.
/// </summary>
public sealed class DiagMechanicalMateOperation : Operation<DiagMechanicalMateRequest, DiagMechanicalMateResult>
{
    readonly AddInServices _services;
    ISwAssembly? _asm;
    Snapshot? _before;
    int _matesBefore;

    public DiagMechanicalMateOperation(AddInServices services)
    {
        _services = services;
    }

    /// <summary>Resolves the drive's standard planes; tests replace it.</summary>
    public Func<ISwDocument, ISwAssembly, string, string?, ResolvedSide?>? Planes { get; set; }

    protected override DiagMechanicalMateResult Run(DiagMechanicalMateRequest request, IOperationContext context)
    {
        if (!_services.Runtime.DiagnosticsEnabled)
        {
            throw new SwAgentException(ErrorCode.InvalidArgument,
                @"diagnostic operations are off; set HKCU\Software\solidworks-mcp\Diagnostics (DWORD) to 1 and reload the add-in to use them");
        }
        var (doc, asm) = DocumentLocator.FindAssembly(_services.SolidWorks, request.Document, Name);
        AssemblyChangeGuard.Require(_services.SolidWorks, doc, asm, Name);
        if (request.Groups.Count == 0 || request.Groups.Any(g => g.Count == 0))
            throw MateRequests.Invalid("/groups", "give at least one group, each with at least one entity");
        var sides = request.Groups.Select((g, i) => g.Select((e, j) => MateEntities.ResolveAt(_services.References, doc, asm, e, $"/groups/{i}/{j}")).ToList()).ToList();
        var spec = new AdvancedMateSpec
        {
            Kind = request.Kind,
            Groups = sides.Select(g => (IReadOnlyList<object>)g.Select(s => s.Entity).ToList()).ToList(),
            RatioNumerator = request.RatioA ?? 1, RatioDenominator = request.RatioB ?? 1, Reverse = request.Reverse == true,
            PinionDiameterMm = request.PinionDiameterMm, DistancePerTurnMm = request.DistancePerTurnMm, Option = request.Option,
            DistanceMm = request.DistanceMm, Percent = request.Percent, MinDeg = request.MinDeg, MaxDeg = request.MaxDeg,
        };
        _asm = asm;
        _matesBefore = asm.Mates().Count;
        var before = _before = Snapshot.Take(asm);
        var result = new DiagMechanicalMateResult();
        int? worked = null;
        var candidates = MateRecipes.For(request.Kind);
        if (request.Recipe is int only && (only < 0 || only >= candidates.Count))
            throw MateRequests.Invalid("/recipe", $"recipe is 0 to {candidates.Count - 1} for a {WireNames.ForEnum(request.Kind)} mate, not {only}");
        for (int i = 0; i < candidates.Count; i++)
        {
            if (request.Recipe is int chosen && chosen != i) continue;
            spec.Recipe = i;
            // Logged before SOLIDWORKS is asked, so a crash names the selection it was trying.
            context.Log.Info($"{Name} {WireNames.ForEnum(request.Kind)}: trying selection {i}, {candidates[i].Say()}");
            object? mate = null;
            try
            {
                mate = asm.AddAdvancedMate(spec, out string? error, out string recipe);
                var outcome = new DiagRecipeOutcome { Recipe = recipe, Made = mate != null, Error = error };
                if (mate != null)
                {
                    asm.Rebuild();
                    outcome.Mate = MateChecks.Describe(_services.References, doc, asm, mate);
                    outcome.Raw = asm.ReadMate(mate).Raw;
                    outcome.Moved = Moved(asm, before);
                    worked ??= i;
                }
                result.Recipes.Add(outcome);
            }
            finally
            {
                Undo(asm, mate, before);
            }
        }
        if (request.DriveComponent != null && request.DriveAxis != null && worked is int k)
        {
            spec.Recipe = k;
            object? mate = null;
            try
            {
                mate = asm.AddAdvancedMate(spec, out _, out _);
                asm.Rebuild();
                var watched = sides.SelectMany(g => g).Select(s => s.Info.Component).Where(c => c != null).Select(c => c!)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                Func<string, string?, ResolvedSide?> planes = Planes != null ? (p, c) => Planes(doc, asm, p, c) : SolveDrive.Planes(_services.References, doc, asm);
                var drive = SolveDrive.Run(asm, request.DriveComponent, request.DriveAxis, watched, planes);
                result.DriveNote = drive.Note;
                foreach (var step in drive.Steps)
                {
                    var s = new DiagDriveStep { TargetDeg = step.TargetDeg, DriverTurnDeg = step.DriverTurnDeg };
                    foreach (var name in step.Before.Keys)
                    {
                        Point3 o0 = step.Before[name].Origin, o1 = step.After[name].Origin;
                        s.Components.Add(new DiagComponentMove { Name = name, TurnDeg = step.TurnDeg(name, request.DriveAxis), Moved = new Vector3(o1.X - o0.X, o1.Y - o0.Y, o1.Z - o0.Z) });
                    }
                    result.Drive.Add(s);
                }
            }
            finally
            {
                Undo(asm, mate, before);
            }
        }
        else if (request.DriveComponent != null)
        {
            result.DriveNote = worked == null ? "not driven: no selection made the mate" : "not driven: drive_axis is missing";
        }
        context.Log.Info($"{Name} {WireNames.ForEnum(request.Kind)}: {string.Join("; ", result.Recipes.Select(r => r.Made ? r.Recipe : $"{r.Recipe} ({r.Error})"))}; drive: {result.DriveNote ?? "not asked"}");
        return result;
    }

    static List<string> Moved(ISwAssembly asm, Snapshot before) =>
        Snapshot.Take(asm).Components.Where(p => before.Components.TryGetValue(p.Key, out var was) && Placement.Moved(was.Transform, p.Value.Transform)).Select(p => p.Key).ToList();

    static void Undo(ISwAssembly asm, object? mate, Snapshot before)
    {
        if (mate != null) asm.DeleteMates(new[] { mate });
        before.Restore(asm);
        asm.Rebuild();
    }

    /// <summary>The diagnostic leaves the assembly as it found it: no mate more, every component where it was.</summary>
    protected override void Verify(DiagMechanicalMateRequest request, DiagMechanicalMateResult result, IOperationContext context)
    {
        var asm = _asm ?? throw new InvalidOperationException($"{Name} was verified without being run");
        int extra = asm.Mates().Count - _matesBefore;
        var moved = Moved(asm, _before!);
        if (extra != 0 || moved.Count > 0)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed,
                $"the diagnostic left {extra} mates more and moved {(moved.Count == 0 ? "nothing" : string.Join(", ", moved))}",
                new JsonObject { ["mates_left"] = extra, ["moved"] = moved.Select(m => (object?)m).ToList() });
        }
    }
}
