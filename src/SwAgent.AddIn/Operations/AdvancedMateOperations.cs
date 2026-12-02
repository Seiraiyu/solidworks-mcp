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

/// <summary>mate.profile_center (design 1142, Advanced mates).</summary>
public sealed class MateProfileCenterOperation : AdvancedMateOperation<MateProfileCenterRequest>
{
    public MateProfileCenterOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.ProfileCenter;

    protected override string? DocumentOf(MateProfileCenterRequest request) => request.Document;

    protected override string? NameOf(MateProfileCenterRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateProfileCenterRequest request)
    {
        if (request.OffsetMm is double o && !(o >= 0 && o <= 100_000)) throw MateRequests.Invalid("/offset_mm", $"offset_mm must be 0 to 100000 mm, not {o}");
        if (request.Entities.Count != 2) throw MateRequests.Invalid("/entities", $"a profile-centre mate joins two profiles; {request.Entities.Count} were given");
        return new[] { (IReadOnlyList<PlacedSide>)new[] { Place(doc, asm, request.Entities[0], "/entities/0"), Place(doc, asm, request.Entities[1], "/entities/1") } };
    }

    protected override string? Refusal(MateProfileCenterRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        AdvancedMateGeometry.ProfileCenterRefusal(groups[0][0], groups[0][1]);

    protected override AdvancedMateSpec Spec(MateProfileCenterRequest request) =>
        new AdvancedMateSpec { DistanceMm = request.OffsetMm ?? 0, Flip = request.Flip == true, LockRotation = request.LockRotation == true };

    protected override IEnumerable<MateMeasurement> Measure(MateProfileCenterRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        AdvancedMateGeometry.ProfileCenter(groups[0][0], groups[0][1], request.OffsetMm ?? 0);

    protected override void CheckValues(MateProfileCenterRequest request, MateFacts facts)
    {
        if (request.LockRotation == true && facts.LockRotation != true)
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{facts.Name} does not lock rotation", new SwAgent.Contracts.Serialization.JsonObject { ["check"] = "lock_rotation" });
    }
}
