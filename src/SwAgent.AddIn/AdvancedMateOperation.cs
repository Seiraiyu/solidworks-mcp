using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>A resolved side and the request field it came from.</summary>
public sealed class PlacedSide
{
    public PlacedSide(ResolvedSide side, string field)
    {
        Side = side;
        Field = field;
    }

    public ResolvedSide Side { get; }

    public string Field { get; }
}

/// <summary>
/// An advanced mate (design 1142, Advanced mates): its sides resolved and refused before SOLIDWORKS is asked, made by
/// AddAdvancedMate on a selection, checked by measuring its condition between its sides as they are after the solve, and
/// on failure deleted with every component the solve moved put back (AssemblyChangeOperation). Each kind supplies its
/// groups, refusal, values and measurement.
/// </summary>
public abstract class AdvancedMateOperation<TRequest> : AssemblyChangeOperation<TRequest, AdvancedMateResult>
    where TRequest : class
{
    // One request runs at a time on the UI thread.
    IReadOnlyList<IReadOnlyList<PlacedSide>>? _groups;

    protected AdvancedMateOperation(AddInServices services)
        : base(services)
    {
    }

    protected abstract MateKind Kind { get; }

    protected abstract string? NameOf(TRequest request);

    /// <summary>The request's groups, resolved, each side with its field pointer; refuses bad values with invalid_argument.</summary>
    protected abstract IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, TRequest request);

    /// <summary>Null when the kind joins these sides; otherwise why not.</summary>
    protected abstract string? Refusal(TRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups);

    protected abstract AdvancedMateSpec Spec(TRequest request);

    protected abstract IEnumerable<MateMeasurement> Measure(TRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups);

    /// <summary>The kind's values that read back from SOLIDWORKS rather than being measured (a profile-centre mate's lock).</summary>
    protected virtual void CheckValues(TRequest request, MateFacts facts)
    {
    }

    /// <summary>
    /// Checks that need SOLIDWORKS after the solve: the mechanical mates' drive, and measures that need the closest
    /// distance. Adds to <paramref name="measured"/> and returns what drive says; null for a kind with nothing to drive.
    /// </summary>
    protected virtual string? Drive(ISwDocument doc, ISwAssembly asm, TRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured) => null;

    protected PlacedSide Place(ISwDocument doc, ISwAssembly asm, MateEntity side, string pointer) =>
        new PlacedSide(MateEntities.ResolveAt(Services.References, doc, asm, side, pointer), pointer);

    protected override IEnumerable<string> Joined(AdvancedMateResult result) =>
        result.Mate.Entities.Where(e => e.Component != null).Select(e => e.Component!);

    protected override AdvancedMateResult Change(ISwDocument doc, ISwAssembly asm, TRequest request, ModelTransaction tx, IOperationContext context)
    {
        if (MateRecipes.Gap(Kind) is string gap)
            throw new SwAgentException(ErrorCode.OperationFailed, $"the add-in makes no {WireNames.ForEnum(Kind)} mate: {gap}. Nothing was changed", new JsonObject { ["gap"] = gap });
        var groups = _groups = Sides(doc, asm, request);
        var all = groups.SelectMany(g => g).ToList();
        var owners = all.Select(s => s.Side.Info.Component?.ToLowerInvariant() ?? "").Distinct().ToList();
        if (owners.Count < 2)
            throw MateRequests.Invalid(all[all.Count - 1].Field, $"every side belongs to {(owners[0].Length == 0 ? "the assembly" : all[0].Side.Info.Component)}; a mate joins two components (or a component and the assembly)");
        string? refusal = Refusal(request, Infos(groups));
        if (refusal != null) throw new SwAgentException(ErrorCode.InvalidArgument, refusal, new JsonObject { ["field"] = refusal.StartsWith("tab", StringComparison.Ordinal) ? groups[1][0].Field : groups[0][0].Field });
        string? name = NameOf(request);
        if (name != null && asm.MateByName(name) != null) throw MateRequests.Invalid("/name", $"{doc.Info().Title} already has a mate named {name}");

        var spec = Spec(request);
        spec.Kind = Kind;
        spec.Name = name;
        spec.Groups = groups.Select(g => (IReadOnlyList<object>)g.Select(s => s.Side.Entity).ToList()).ToList();
        var mate = asm.AddAdvancedMate(spec, out string? error, out string recipe);
        context.Log.Info($"{Name}: selection recipe {recipe}");
        if (mate != null)
        {
            string made = asm.ReadMate(mate).Name;
            tx.Made(new CreatedItem { Name = made, Kind = ReferenceKind.Mate, Reference = Services.References.Issue(doc, mate, doc.Describe(mate)) },
                () => asm.DeleteMates(new[] { mate }));
        }
        if (mate == null || error != null)
        {
            throw new SwAgentException(ErrorCode.OperationFailed, $"SOLIDWORKS did not make the {WireNames.ForEnum(Kind)} mate: {error ?? "it returned no mate"}",
                new JsonObject { ["mate_error"] = error, ["recipe"] = recipe });
        }
        asm.Rebuild();
        return new AdvancedMateResult { Mate = MateChecks.Describe(Services.References, doc, asm, mate) };
    }

    protected override void Check(ISwDocument doc, ISwAssembly asm, TRequest request, AdvancedMateResult result)
    {
        var mate = asm.MateByName(result.Mate.Name)
            ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"SOLIDWORKS reported {result.Mate.Name} made, but the assembly has no such mate", new JsonObject { ["check"] = "exists" });
        var facts = asm.ReadMate(mate);
        if (facts.Error != null)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{facts.Name} has the mate error {facts.Error}", new JsonObject { ["check"] = "mate_error", ["measured"] = facts.Error });
        if (facts.Kind != Kind)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{facts.Name} is a {facts.SolidWorksType} mate, not {WireNames.ForEnum(Kind)}", new JsonObject { ["check"] = "kind", ["measured"] = facts.SolidWorksType });
        CheckValues(request, facts);
        var now = _groups!.Select(g => (IReadOnlyList<EntityInfo>)g.Select(s => MateChecks.Again(Services.References, doc, s.Side, s.Field + "/entity").Info).ToList()).ToList();
        result.Measured = Measure(request, now).ToList();
        MateChecks.Require(result.Measured, facts.Name);
        result.Drive = Drive(doc, asm, request, _groups!, result.Measured);
        MateChecks.Require(result.Measured, facts.Name);
    }

    static IReadOnlyList<IReadOnlyList<EntityInfo>> Infos(IReadOnlyList<IReadOnlyList<PlacedSide>> groups) =>
        groups.Select(g => (IReadOnlyList<EntityInfo>)g.Select(s => s.Side.Info).ToList()).ToList();
}
