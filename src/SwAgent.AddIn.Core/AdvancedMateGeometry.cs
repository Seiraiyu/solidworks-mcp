using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// The advanced mates' geometry (design 1142, Advanced mates): which entities symmetric, width and profile-centre mates
/// join, and the condition each imposes, measured after the solve in the assembly's coordinates (mm, degrees) to
/// MateGeometry's tolerances. Pure arithmetic: unit-tested.
/// </summary>
public static class AdvancedMateGeometry
{
    static readonly MateShape[] Mirrorable = { MateShape.Point, MateShape.Planar, MateShape.Linear, MateShape.Cylindrical, MateShape.Spherical };

    public static string? SymmetricRefusal(EntityInfo a, EntityInfo b, EntityInfo plane)
    {
        if (MateGeometry.ShapeOf(plane) != MateShape.Planar || plane.Normal == null || plane.Origin == null)
            return "the plane of symmetry must be a plane or a planar face";
        var sa = MateGeometry.ShapeOf(a);
        var sb = MateGeometry.ShapeOf(b);
        bool lines = (sa == MateShape.Linear || sa == MateShape.Cylindrical) && (sb == MateShape.Linear || sb == MateShape.Cylindrical);
        if (!Mirrorable.Contains(sa) || (sa != sb && !lines))
            return $"a symmetric mate joins two of a kind (points or vertices, planes or planar faces, straight edges, axes or cylinders, or spheres); these are a {WireNames.ForEnum(sa)} and a {WireNames.ForEnum(sb)}";
        return null;
    }

    public static IEnumerable<MateMeasurement> Symmetric(EntityInfo a, EntityInfo b, EntityInfo plane)
    {
        var n = Unit(plane.Normal!);
        var p0 = plane.Origin!;
        var shape = MateGeometry.ShapeOf(a);
        switch (shape)
        {
            case MateShape.Planar:
                yield return Mm("plane_offsets_mm", 0, Math.Abs(Along(a.Origin!, p0, n) + Along(b.Origin!, p0, n)));
                yield return Deg("mirror_angle_deg", 0, Folded(FeatureChecks.AngleDeg(Reflect(a.Normal!, n), b.Normal!)));
                break;
            case MateShape.Linear:
            case MateShape.Cylindrical:
                var xa = a.Axis!;
                yield return Mm("mirror_axis_offset_mm", 0, MateGeometry.LineOffset(b.Origin!, b.Axis!, Reflect(a.Origin!, p0, n)));
                yield return Deg("mirror_angle_deg", 0, Folded(FeatureChecks.AngleDeg(Reflect(xa, n), b.Axis!)));
                break;
            default:
                yield return Mm("mirror_offset_mm", 0, Distance(Reflect(a.Origin!, p0, n), b.Origin!));
                break;
        }
    }

    public static string? WidthRefusal(IReadOnlyList<EntityInfo> width, IReadOnlyList<EntityInfo> tab)
    {
        if (width.Count != 2 || width.Any(w => MateGeometry.ShapeOf(w) != MateShape.Planar || w.Normal == null || w.Origin == null))
            return "width is two planar faces or planes";
        if (Folded(FeatureChecks.AngleDeg(width[0].Normal!, width[1].Normal!)) > MateGeometry.AngleToleranceDeg)
            return "the two width faces must be parallel";
        bool pin = tab.Count == 1 && MateGeometry.ShapeOf(tab[0]) == MateShape.Cylindrical && tab[0].RadiusMm != null && tab[0].Origin != null;
        bool faces = tab.Count == 2 && tab.All(t => MateGeometry.ShapeOf(t) == MateShape.Planar && t.Normal != null && t.Origin != null
            && Folded(FeatureChecks.AngleDeg(t.Normal!, width[0].Normal!)) <= MateGeometry.AngleToleranceDeg);
        return pin || faces ? null : "tab is two planar faces parallel to the width faces, or one cylinder";
    }

    /// <summary>Positions along the first width face's normal, from that face: where the option puts the tab, measured.</summary>
    public static IEnumerable<MateMeasurement> Width(IReadOnlyList<EntityInfo> width, IReadOnlyList<EntityInfo> tab, WidthOption option, double? distanceMm, double? percent)
    {
        var n = Unit(width[0].Normal!);
        var o = width[0].Origin!;
        double far = Along(width[1].Origin!, o, n);
        double centre, half;
        if (tab.Count == 1)
        {
            centre = Along(tab[0].Origin!, o, n);
            half = tab[0].RadiusMm!.Value;
        }
        else
        {
            double c = Along(tab[0].Origin!, o, n), d = Along(tab[1].Origin!, o, n);
            centre = (c + d) / 2;
            half = Math.Abs(c - d) / 2;
        }
        double sign = far >= 0 ? 1 : -1;
        double fromFirst = sign * centre - half;     // first width face to the tab's nearer face
        double travel = Math.Abs(far) - 2 * half;
        switch (option)
        {
            case WidthOption.Distance:
                yield return Mm("tab_distance_mm", distanceMm ?? 0, fromFirst);
                break;
            case WidthOption.Percent:
                yield return Mm("tab_distance_mm", (percent ?? 0) / 100 * travel, fromFirst);
                break;
            case WidthOption.Free:
                yield return MateGeometry.WithinLimits("tab_inside_mm", fromFirst, 0, travel);
                break;
            default:
                yield return Mm("tab_centre_offset_mm", 0, Math.Abs(centre - far / 2));
                break;
        }
    }

    public static string? ProfileCenterRefusal(EntityInfo a, EntityInfo b) =>
        new[] { a, b }.All(e => (MateGeometry.ShapeOf(e) == MateShape.Planar && e.Normal != null || MateGeometry.ShapeOf(e) == MateShape.Circular && e.Axis != null) && e.Origin != null)
            ? null
            : "a profile-centre mate joins two planar faces or circular edges";

    public static IEnumerable<MateMeasurement> ProfileCenter(EntityInfo a, EntityInfo b, double offsetMm)
    {
        var n = Unit(a.Normal ?? a.Axis!);
        var d = new Vector3(b.Origin!.X - a.Origin!.X, b.Origin.Y - a.Origin.Y, b.Origin.Z - a.Origin.Z);
        double along = Dot(d, n);
        var flat = new Vector3(d.X - along * n.X, d.Y - along * n.Y, d.Z - along * n.Z);
        yield return Mm("centre_offset_mm", 0, Math.Sqrt(Dot(flat, flat)));
        yield return Mm("profile_offset_mm", offsetMm, Math.Abs(along));
    }

    static double Along(Point3 p, Point3 o, Vector3 n) => (p.X - o.X) * n.X + (p.Y - o.Y) * n.Y + (p.Z - o.Z) * n.Z;

    static Point3 Reflect(Point3 p, Point3 o, Vector3 n)
    {
        double d = 2 * Along(p, o, n);
        return new Point3(p.X - d * n.X, p.Y - d * n.Y, p.Z - d * n.Z);
    }

    static Vector3 Reflect(Vector3 v, Vector3 n)
    {
        double d = 2 * Dot(v, n);
        return new Vector3(v.X - d * n.X, v.Y - d * n.Y, v.Z - d * n.Z);
    }

    /// <summary>An angle between directions that may point either way: 0 for parallel and anti-parallel.</summary>
    static double Folded(double deg) => Math.Min(deg, 180 - deg);

    static double Distance(Point3 a, Point3 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    static Vector3 Unit(Vector3 v)
    {
        double l = Math.Sqrt(Dot(v, v));
        return new Vector3(v.X / l, v.Y / l, v.Z / l);
    }

    static double Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    static MateMeasurement Mm(string condition, double expected, double measured) =>
        new MateMeasurement { Condition = condition, Expected = expected, Measured = measured, Tolerance = MateGeometry.DistanceToleranceMm };

    static MateMeasurement Deg(string condition, double expected, double measured) =>
        new MateMeasurement { Condition = condition, Expected = expected, Measured = measured, Tolerance = MateGeometry.AngleToleranceDeg };
}
