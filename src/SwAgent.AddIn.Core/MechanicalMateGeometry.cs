using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>Which entities the mechanical mates join, and the slot's one static measure (design 1142, Mechanical mates). Pure: unit-tested.</summary>
public static class MechanicalMateGeometry
{
    static bool Turns(EntityInfo e)
    {
        var s = MateGeometry.ShapeOf(e);
        return (s == MateShape.Cylindrical || s == MateShape.Circular || s == MateShape.Linear) && e.Axis != null;
    }

    static string Say(EntityInfo e) => WireNames.ForEnum(MateGeometry.ShapeOf(e));

    public static string? TurningRefusal(string kind, EntityInfo a, EntityInfo b) =>
        Turns(a) && Turns(b) ? null : $"a {kind} mate couples two cylindrical faces, circular edges or axes; these are a {Say(a)} and a {Say(b)}";

    public static string? RackPinionRefusal(EntityInfo rack, EntityInfo pinion)
    {
        if (!(MateGeometry.ShapeOf(rack) == MateShape.Linear && rack.Axis != null)) return $"the rack must be a straight edge or axis along it, not a {Say(rack)}";
        return Turns(pinion) ? null : $"the pinion must be a cylindrical face, a circular edge or an axis, not a {Say(pinion)}";
    }

    public static string? ScrewRefusal(EntityInfo a, EntityInfo b)
    {
        bool Ok(EntityInfo e) => (MateGeometry.ShapeOf(e) == MateShape.Cylindrical || MateGeometry.ShapeOf(e) == MateShape.Linear) && e.Axis != null && e.Origin != null;
        return Ok(a) && Ok(b) ? null : $"a screw mate joins two cylindrical faces or axes; these are a {Say(a)} and a {Say(b)}";
    }

    public static string? CamRefusal(IReadOnlyList<EntityInfo> cam, EntityInfo follower)
    {
        if (cam.Count == 0 || cam.Any(c => c.Kind != ReferenceKind.Face)) return "cam_faces must be faces of the cam's profile";
        var s = MateGeometry.ShapeOf(follower);
        return s == MateShape.Point || s == MateShape.Planar || s == MateShape.Cylindrical ? null : $"the follower must be a vertex, a face or a cylinder, not a {Say(follower)}";
    }

    public static string? HingeRefusal(EntityInfo a, EntityInfo b, EntityInfo c, EntityInfo d, EntityInfo? e, EntityInfo? f)
    {
        string? concentric = MateGeometry.Refusal(MateType.Concentric, MateGeometry.ShapeOf(a), MateGeometry.ShapeOf(b));
        if (concentric != null) return "concentric: " + concentric;
        string? coincident = MateGeometry.Refusal(MateType.Coincident, MateGeometry.ShapeOf(c), MateGeometry.ShapeOf(d));
        if (coincident != null) return "coincident: " + coincident;
        if (e != null && f != null && (MateGeometry.ShapeOf(e) != MateShape.Planar || MateGeometry.ShapeOf(f) != MateShape.Planar))
            return "angle: the angle pair must be two planar faces or planes";
        return null;
    }

    public static string? SlotRefusal(EntityInfo slot, EntityInfo other)
    {
        var s = MateGeometry.ShapeOf(slot);
        if (slot.Kind != ReferenceKind.Face || !(s == MateShape.Planar || s == MateShape.Cylindrical)) return $"slot must be a face of the slot, not a {Say(slot)}";
        var o = MateGeometry.ShapeOf(other);
        return (o == MateShape.Cylindrical || o == MateShape.Linear) && other.Axis != null ? null : $"other must be an axis or a cylinder, not a {Say(other)}";
    }

    /// <summary>other's axis square to the slot: parallel to an end's cylinder axis (0), or at 90 degrees to a wall's normal.</summary>
    public static MateMeasurement SlotSquare(EntityInfo slot, EntityInfo other)
    {
        if (MateGeometry.ShapeOf(slot) == MateShape.Planar)
            return Deg("axis_to_slot_wall_deg", 90, FeatureChecks.AngleDeg(slot.Normal!, other.Axis!));
        double a = FeatureChecks.AngleDeg(slot.Axis!, other.Axis!);
        return Deg("axis_to_slot_deg", 0, Math.Min(a, 180 - a));
    }

    static MateMeasurement Deg(string condition, double expected, double measured) =>
        new MateMeasurement { Condition = condition, Expected = expected, Measured = measured, Tolerance = MateGeometry.AngleToleranceDeg };
}
