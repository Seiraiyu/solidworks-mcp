using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Operations;

/// <summary>mate.gear (design 1142, Mechanical mates): b turns ratio_a / ratio_b of a's turn.</summary>
public sealed class MateGearOperation : MechanicalMateOperation<MateGearRequest>
{
    public MateGearOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Gear;

    protected override string? DocumentOf(MateGearRequest request) => request.Document;

    protected override string? NameOf(MateGearRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateGearRequest request)
    {
        MechanicalRequests.Positive("/ratio_a", request.RatioA);
        MechanicalRequests.Positive("/ratio_b", request.RatioB);
        if (request.Entities.Count != 2) throw MateRequests.Invalid("/entities", $"a gear mate couples two entities; {request.Entities.Count} were given");
        var a = Place(doc, asm, request.Entities[0], "/entities/0");
        var b = Place(doc, asm, request.Entities[1], "/entities/1");
        const string why = "a gear coupled to a fixed component cannot turn; float it and mate it concentric to a fixed shaft instead";
        RefuseFixed(asm, a, why);
        RefuseFixed(asm, b, why);
        return new[] { (IReadOnlyList<PlacedSide>)new[] { a }, new[] { b } };
    }

    protected override string? Refusal(MateGearRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MechanicalMateGeometry.TurningRefusal("gear", groups[0][0], groups[1][0]);

    protected override AdvancedMateSpec Spec(MateGearRequest request) =>
        new AdvancedMateSpec { RatioNumerator = request.RatioA, RatioDenominator = request.RatioB, Reverse = request.Reverse == true };

    protected override IEnumerable<MateMeasurement> Measure(MateGearRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) => Array.Empty<MateMeasurement>();

    protected override void CheckValues(MateGearRequest request, MateFacts facts)
    {
        MechanicalRequests.Value(facts, "ratio", request.RatioA / request.RatioB, facts.Ratio, 1e-9);
        MechanicalRequests.Flag(facts, "reverse", request.Reverse == true, facts.Reverse);
    }

    protected override string? Drive(ISwDocument doc, ISwAssembly asm, MateGearRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured)
    {
        PlacedSide a = sides[0][0], b = sides[1][0];
        var axisA = Now(doc, a).Info.Axis!;
        var axisB = Now(doc, b).Info.Axis!;
        string? driven = b.Side.Info.Component;
        double k = request.RatioA / request.RatioB;
        var ratios = new List<double>();
        string note = Driven(doc, asm, a, axisA, new[] { driven }, (step, i) =>
        {
            double turned = step.TurnDeg(driven, axisB);
            ratios.Add(turned / step.DriverTurnDeg);
            return new[] { MateDrive.Turn(Step("driven_turn_deg", i), step.DriverTurnDeg * k, turned) };
        }, measured);
        if (ratios.Count == 2) measured.Add(MateDrive.Sense("turn_sense", ratios[0], ratios[1]));
        return note;
    }
}

/// <summary>mate.rack_pinion (design 1142, Mechanical mates): the rack slides the pinion's turn / 360 x its travel per turn.</summary>
public sealed class MateRackPinionOperation : MechanicalMateOperation<MateRackPinionRequest>
{
    public MateRackPinionOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.RackPinion;

    protected override string? DocumentOf(MateRackPinionRequest request) => request.Document;

    protected override string? NameOf(MateRackPinionRequest request) => request.Name;

    static double PerTurn(MateRackPinionRequest request) => request.PinionDiameterMm is double d ? Math.PI * d : request.DistancePerTurnMm!.Value;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateRackPinionRequest request)
    {
        if ((request.PinionDiameterMm == null) == (request.DistancePerTurnMm == null))
            throw MateRequests.Invalid("/pinion_diameter_mm", "give exactly one of pinion_diameter_mm and distance_per_turn_mm");
        if (request.PinionDiameterMm is double d) MechanicalRequests.Positive("/pinion_diameter_mm", d);
        if (request.DistancePerTurnMm is double p) MechanicalRequests.Positive("/distance_per_turn_mm", p);
        var rack = Place(doc, asm, request.Rack, "/rack");
        var pinion = Place(doc, asm, request.Pinion, "/pinion");
        RefuseFixed(asm, rack, "a rack coupled to a pinion must be free to slide");
        RefuseFixed(asm, pinion, "a pinion must be free to turn; mate it concentric to a fixed shaft instead");
        return new[] { (IReadOnlyList<PlacedSide>)new[] { rack }, new[] { pinion } };
    }

    protected override string? Refusal(MateRackPinionRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MechanicalMateGeometry.RackPinionRefusal(groups[0][0], groups[1][0]);

    protected override AdvancedMateSpec Spec(MateRackPinionRequest request) =>
        new AdvancedMateSpec { PinionDiameterMm = request.PinionDiameterMm, DistancePerTurnMm = request.DistancePerTurnMm, Reverse = request.Reverse == true };

    protected override IEnumerable<MateMeasurement> Measure(MateRackPinionRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) => Array.Empty<MateMeasurement>();

    protected override void CheckValues(MateRackPinionRequest request, MateFacts facts)
    {
        if (request.PinionDiameterMm is double d) MechanicalRequests.Value(facts, "pinion_diameter_mm", d, facts.PinionDiameterMm, MateGeometry.DistanceToleranceMm);
        else MechanicalRequests.Value(facts, "distance_per_turn_mm", request.DistancePerTurnMm!.Value, facts.DistancePerTurnMm, MateGeometry.DistanceToleranceMm);
        MechanicalRequests.Flag(facts, "reverse", request.Reverse == true, facts.Reverse);
    }

    protected override string? Drive(ISwDocument doc, ISwAssembly asm, MateRackPinionRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured)
    {
        PlacedSide rack = sides[0][0], pinion = sides[1][0];
        var along = Now(doc, rack).Info.Axis!;
        string? rackComponent = rack.Side.Info.Component;
        double per = PerTurn(request);
        var ratios = new List<double>();
        string note = Driven(doc, asm, pinion, Now(doc, pinion).Info.Axis!, new[] { rackComponent }, (step, i) =>
        {
            double slid = step.SlideMm(rackComponent, along);
            ratios.Add(slid / step.DriverTurnDeg);
            return new[] { MateDrive.Slide(Step("rack_slide_mm", i), step.DriverTurnDeg * per / 360, slid) };
        }, measured);
        if (ratios.Count == 2) measured.Add(MateDrive.Sense("slide_sense", ratios[0], ratios[1]));
        return note;
    }
}
