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

/// <summary>mate.width (design 1142, Advanced mates).</summary>
public sealed class MateWidthOperation : AdvancedMateOperation<MateWidthRequest>
{
    public MateWidthOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Width;

    protected override string? DocumentOf(MateWidthRequest request) => request.Document;

    protected override string? NameOf(MateWidthRequest request) => request.Name;

    static WidthOption OptionOf(MateWidthRequest r) => r.Option ?? WidthOption.Centred;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateWidthRequest request)
    {
        var option = OptionOf(request);
        if (option == WidthOption.Distance && !(request.DistanceMm is double d && d >= 0 && d <= 100_000)) throw MateRequests.Invalid("/distance_mm", "option distance needs distance_mm, 0 to 100000 mm");
        if (option != WidthOption.Distance && request.DistanceMm != null) throw MateRequests.Invalid("/distance_mm", "distance_mm is for option distance");
        if (option == WidthOption.Percent && !(request.Percent is double p && p >= 0 && p <= 100)) throw MateRequests.Invalid("/percent", "option percent needs percent, 0 to 100");
        if (option != WidthOption.Percent && request.Percent != null) throw MateRequests.Invalid("/percent", "percent is for option percent");
        if (request.Width.Count != 2) throw MateRequests.Invalid("/width", $"width is two faces; {request.Width.Count} were given");
        if (request.Tab.Count != 1 && request.Tab.Count != 2) throw MateRequests.Invalid("/tab", $"tab is two faces or one cylinder; {request.Tab.Count} were given");
        var width = new List<PlacedSide>();
        for (int i = 0; i < 2; i++) width.Add(Place(doc, asm, request.Width[i], $"/width/{i}"));
        var tab = new List<PlacedSide>();
        for (int i = 0; i < request.Tab.Count; i++) tab.Add(Place(doc, asm, request.Tab[i], $"/tab/{i}"));
        return new[] { (IReadOnlyList<PlacedSide>)width, tab };
    }

    protected override string? Refusal(MateWidthRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        AdvancedMateGeometry.WidthRefusal(groups[0], groups[1]);

    protected override AdvancedMateSpec Spec(MateWidthRequest request) =>
        new AdvancedMateSpec { Option = OptionOf(request), DistanceMm = request.DistanceMm, Percent = request.Percent };

    protected override IEnumerable<MateMeasurement> Measure(MateWidthRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        AdvancedMateGeometry.Width(groups[0], groups[1], OptionOf(request), request.DistanceMm, request.Percent);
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
