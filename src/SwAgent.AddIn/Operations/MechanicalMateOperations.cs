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
        // SOLIDWORKS holds a gear's ratio as b over a (12.B's diagnostic passes: gears of 20 and 40 hold 40/20).
        MechanicalRequests.Value(facts, "ratio", request.RatioB / request.RatioA, facts.Ratio, 1e-9);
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

/// <summary>mate.screw (design 1142, Mechanical mates): concentric, and the relative slide is the relative turn / 360 x distance_per_turn_mm.</summary>
public sealed class MateScrewOperation : MechanicalMateOperation<MateScrewRequest>
{
    public MateScrewOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Screw;

    protected override string? DocumentOf(MateScrewRequest request) => request.Document;

    protected override string? NameOf(MateScrewRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateScrewRequest request)
    {
        MechanicalRequests.Positive("/distance_per_turn_mm", request.DistancePerTurnMm);
        if (request.Entities.Count != 2) throw MateRequests.Invalid("/entities", $"a screw mate joins two entities; {request.Entities.Count} were given");
        var a = Place(doc, asm, request.Entities[0], "/entities/0");
        var b = Place(doc, asm, request.Entities[1], "/entities/1");
        if (IsFixed(asm, a) && IsFixed(asm, b)) throw MateRequests.Invalid("/entities/1", "both components are fixed, so neither could turn on the other");
        return new[] { (IReadOnlyList<PlacedSide>)new[] { a }, new[] { b } };
    }

    protected override string? Refusal(MateScrewRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MechanicalMateGeometry.ScrewRefusal(groups[0][0], groups[1][0]);

    protected override AdvancedMateSpec Spec(MateScrewRequest request) =>
        new AdvancedMateSpec { DistancePerTurnMm = request.DistancePerTurnMm, Reverse = request.Reverse == true };

    /// <summary>Concentric, as mate.add measures it (the closest distance is not needed for two axes).</summary>
    protected override IEnumerable<MateMeasurement> Measure(MateScrewRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MateGeometry.Measure(MateType.Concentric, groups[0][0], groups[1][0], null, null, () => double.NaN);

    protected override void CheckValues(MateScrewRequest request, MateFacts facts)
    {
        MechanicalRequests.Value(facts, "distance_per_turn_mm", request.DistancePerTurnMm, facts.DistancePerTurnMm, MateGeometry.DistanceToleranceMm);
        MechanicalRequests.Flag(facts, "reverse", request.Reverse == true, facts.Reverse);
    }

    protected override string? Drive(ISwDocument doc, ISwAssembly asm, MateScrewRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured)
    {
        PlacedSide a = sides[0][0], b = sides[1][0];
        var (driver, other) = IsFixed(asm, a) ? (b, a) : (a, b);
        var axis = Now(doc, driver).Info.Axis!;
        string? driverComponent = driver.Side.Info.Component, otherComponent = other.Side.Info.Component;
        var ratios = new List<double>();
        string note = Driven(doc, asm, driver, axis, new[] { otherComponent }, (step, i) =>
        {
            double turn = step.DriverTurnDeg - step.TurnDeg(otherComponent, axis);
            double slide = step.SlideMm(driverComponent, axis) - step.SlideMm(otherComponent, axis);
            ratios.Add(slide / turn);
            return new[] { MateDrive.Slide(Step("screw_slide_mm", i), turn * request.DistancePerTurnMm / 360, slide) };
        }, measured);
        if (ratios.Count == 2) measured.Add(MateDrive.Sense("slide_sense", ratios[0], ratios[1]));
        return note;
    }
}

/// <summary>mate.cam (design 1142, Mechanical mates): the follower touches the cam after the solve and at each drive step.</summary>
public sealed class MateCamOperation : MechanicalMateOperation<MateCamRequest>
{
    public MateCamOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Cam;

    protected override string? DocumentOf(MateCamRequest request) => request.Document;

    protected override string? NameOf(MateCamRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateCamRequest request)
    {
        if (request.CamFaces.Count == 0 || request.CamFaces.Count > 50) throw MateRequests.Invalid("/cam_faces", $"give 1 to 50 cam faces, not {request.CamFaces.Count}");
        var cam = request.CamFaces.Select((f, i) => Place(doc, asm, f, $"/cam_faces/{i}")).ToList();
        return new[] { (IReadOnlyList<PlacedSide>)cam, new[] { Place(doc, asm, request.Follower, "/follower") } };
    }

    protected override string? Refusal(MateCamRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MechanicalMateGeometry.CamRefusal(groups[0], groups[1][0]);

    protected override AdvancedMateSpec Spec(MateCamRequest request) => new AdvancedMateSpec();

    /// <summary>Touching needs SOLIDWORKS' closest distance for a general profile, so it is measured in Drive.</summary>
    protected override IEnumerable<MateMeasurement> Measure(MateCamRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) => Array.Empty<MateMeasurement>();

    protected override string? Drive(ISwDocument doc, ISwAssembly asm, MateCamRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured)
    {
        var follower = sides[1][0];
        double Touching()
        {
            var f = Now(doc, follower);
            return sides[0].Select(s => Now(doc, s)).Min(c => MateGeometry.Touching(c.Info, f.Info, () => doc.ClosestDistance(c.Entity, f.Entity, out _, out _)));
        }
        measured.Add(Mm("touching_mm", 0, Touching()));
        var turning = sides[0].FirstOrDefault(s => MateGeometry.ShapeOf(Now(doc, s).Info) == MateShape.Cylindrical);
        if (turning == null) return "not driven: no cam face is a cylinder, so the turn axis is not known; touching checked after the solve";
        return Driven(doc, asm, turning, Now(doc, turning).Info.Axis!, new[] { follower.Side.Info.Component },
            (_, _) => Array.Empty<MateMeasurement>(), measured, i => new[] { Mm(Step("touching_mm_driven", i), 0, Touching()) });
    }
}

/// <summary>mate.hinge (design 1142, Mechanical mates): concentric and coincident measured as mate.add measures them; limits read back.</summary>
public sealed class MateHingeOperation : MechanicalMateOperation<MateHingeRequest>
{
    public MateHingeOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Hinge;

    protected override string? DocumentOf(MateHingeRequest request) => request.Document;

    protected override string? NameOf(MateHingeRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateHingeRequest request)
    {
        if (request.Concentric.Count != 2) throw MateRequests.Invalid("/concentric", $"concentric is a pair; {request.Concentric.Count} were given");
        if (request.Coincident.Count != 2) throw MateRequests.Invalid("/coincident", $"coincident is a pair; {request.Coincident.Count} were given");
        MateRequests.ValidateLimits(MateType.Angle, null, null, null, null, request.MinDeg, request.MaxDeg);
        bool limited = request.MinDeg != null;
        if (limited && request.Angle == null) throw MateRequests.Invalid("/angle", "limits need angle: the two planar faces or planes whose angle they limit");
        if (!limited && request.Angle != null) throw MateRequests.Invalid("/angle", "angle is for limits: give min_deg and max_deg with it");
        if (request.Angle != null && request.Angle.Count != 2) throw MateRequests.Invalid("/angle", $"angle is a pair; {request.Angle.Count} were given");
        var groups = new List<IReadOnlyList<PlacedSide>>
        {
            new[] { Place(doc, asm, request.Concentric[0], "/concentric/0"), Place(doc, asm, request.Concentric[1], "/concentric/1") },
            new[] { Place(doc, asm, request.Coincident[0], "/coincident/0"), Place(doc, asm, request.Coincident[1], "/coincident/1") },
        };
        if (request.Angle != null) groups.Add(new[] { Place(doc, asm, request.Angle[0], "/angle/0"), Place(doc, asm, request.Angle[1], "/angle/1") });
        return groups;
    }

    protected override string? Refusal(MateHingeRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MechanicalMateGeometry.HingeRefusal(groups[0][0], groups[0][1], groups[1][0], groups[1][1], groups.Count > 2 ? groups[2][0] : null, groups.Count > 2 ? groups[2][1] : null);

    protected override AdvancedMateSpec Spec(MateHingeRequest request) => new AdvancedMateSpec { MinDeg = request.MinDeg, MaxDeg = request.MaxDeg };

    protected override IEnumerable<MateMeasurement> Measure(MateHingeRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) => Array.Empty<MateMeasurement>();

    protected override void CheckValues(MateHingeRequest request, MateFacts facts) =>
        MateChecks.RequireLimits(facts, null, null, request.MinDeg, request.MaxDeg);

    protected override string? Drive(ISwDocument doc, ISwAssembly asm, MateHingeRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured)
    {
        measured.AddRange(MateChecks.Measure(doc, MateType.Concentric, Now(doc, sides[0][0]), Now(doc, sides[0][1]), null, null));
        measured.AddRange(MateChecks.Measure(doc, MateType.Coincident, Now(doc, sides[1][0]), Now(doc, sides[1][1]), null, null));
        return "not driven: a hinge couples no motion; its concentric and coincident conditions are measured and its limits read back";
    }
}

/// <summary>mate.slot (design 1142, Mechanical mates): other square to the slot; the option and its value read back.</summary>
public sealed class MateSlotOperation : MechanicalMateOperation<MateSlotRequest>
{
    public MateSlotOperation(AddInServices services)
        : base(services)
    {
    }

    protected override MateKind Kind => MateKind.Slot;

    protected override string? DocumentOf(MateSlotRequest request) => request.Document;

    protected override string? NameOf(MateSlotRequest request) => request.Name;

    protected override IReadOnlyList<IReadOnlyList<PlacedSide>> Sides(ISwDocument doc, ISwAssembly asm, MateSlotRequest request)
    {
        var option = request.Option ?? WidthOption.Free;
        if (option == WidthOption.Percent && MateRecipes.ValueGap(MateKind.Slot, "percent") is string gap)
        {
            throw new SwAgentException(ErrorCode.OperationFailed, $"the add-in cannot give a slot mate a percentage: {gap}. Use option distance. Nothing was changed",
                new SwAgent.Contracts.Serialization.JsonObject { ["field"] = "/option", ["gap"] = gap });
        }
        if (option == WidthOption.Distance)
        {
            if (!(request.DistanceMm is double d && d >= 0 && d <= 100_000)) throw MateRequests.Invalid("/distance_mm", "option distance needs distance_mm, 0 to 100000 mm");
        }
        else if (request.DistanceMm != null) throw MateRequests.Invalid("/distance_mm", "distance_mm is for option distance");
        if (option == WidthOption.Percent)
        {
            if (!(request.Percent is double p && p >= 0 && p <= 100)) throw MateRequests.Invalid("/percent", "option percent needs percent, 0 to 100");
        }
        else if (request.Percent != null) throw MateRequests.Invalid("/percent", "percent is for option percent");
        return new[] { (IReadOnlyList<PlacedSide>)new[] { Place(doc, asm, request.Slot, "/slot") }, new[] { Place(doc, asm, request.Other, "/other") } };
    }

    protected override string? Refusal(MateSlotRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        MechanicalMateGeometry.SlotRefusal(groups[0][0], groups[1][0]);

    protected override AdvancedMateSpec Spec(MateSlotRequest request) =>
        new AdvancedMateSpec { Option = request.Option ?? WidthOption.Free, DistanceMm = request.DistanceMm, Percent = request.Percent };

    protected override IEnumerable<MateMeasurement> Measure(MateSlotRequest request, IReadOnlyList<IReadOnlyList<EntityInfo>> groups) =>
        new[] { MechanicalMateGeometry.SlotSquare(groups[0][0], groups[1][0]) };

    protected override void CheckValues(MateSlotRequest request, MateFacts facts)
    {
        var option = request.Option ?? WidthOption.Free;
        if (facts.Option != option)
        {
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{facts.Name}'s option reads {(facts.Option is WidthOption o ? WireNames.ForEnum(o) : "nothing")}, not {WireNames.ForEnum(option)}",
                new SwAgent.Contracts.Serialization.JsonObject { ["check"] = "option" });
        }
        if (request.DistanceMm is double d) MechanicalRequests.Value(facts, "distance_mm", d, facts.DistanceMm, MateGeometry.DistanceToleranceMm);
        if (request.Percent is double p) MechanicalRequests.Value(facts, "percent", p, facts.Percent, 0.01);
    }

    protected override string? Drive(ISwDocument doc, ISwAssembly asm, MateSlotRequest request, IReadOnlyList<IReadOnlyList<PlacedSide>> sides, List<MateMeasurement> measured) =>
        "not driven: a slot couples no motion; other's axis is measured square to the slot and the option read back (where along the slot it sits is not measured from one face)";
}
