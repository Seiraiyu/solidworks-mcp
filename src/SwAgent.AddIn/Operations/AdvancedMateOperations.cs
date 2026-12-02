using System.Collections.Generic;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Operations;

/// <summary>mate.symmetric (design 1142, Advanced mates).</summary>
public sealed class MateSymmetricOperation : AdvancedMateOperation<MateSymmetricRequest>
{
    public MateSymmetricOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Symmetric;

    protected override string? DocumentOf(MateSymmetricRequest request) => request.Document;

    protected override string? NameOf(MateSymmetricRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateSymmetricRequest request)
    {
        if (request.Entities.Count != 2) throw MateRequests.Invalid("/entities", $"a symmetric mate holds two entities symmetric; {request.Entities.Count} were given");
        return new[]
        {
            (IReadOnlyList<PlacedSide>)new[] { Place(doc, asm, request.Entities[0], "/entities/0"), Place(doc, asm, request.Entities[1], "/entities/1") },
            new[] { Place(doc, asm, request.Plane, "/plane") },
        };
    }

    protected override string? Refusal(MateSymmetricRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        AdvancedMateGeometry.SymmetricRefusal(groups[0][0], groups[0][1], groups[1][0]);

    protected override AdvancedMateSpec Spec(MateSymmetricRequest request) => new AdvancedMateSpec();

    protected override IEnumerable<MateMeasurement> Measure(MateSymmetricRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        AdvancedMateGeometry.Symmetric(groups[0][0], groups[0][1], groups[1][0]);
}
