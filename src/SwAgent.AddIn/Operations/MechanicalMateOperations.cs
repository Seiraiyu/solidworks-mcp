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
