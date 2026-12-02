using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// Reflections through a plane (design 1142, Mirror and replace components; plan 12.C). A reflection makes a
/// right-handed frame left-handed, so SOLIDWORKS keeps a mirrored copy rigid by reversing one of the reflected axes, or
/// all three: a copy's axes are one of four candidates. The add-in passes MirrorComponents3's OrientAboutCenterOfMass as
/// true, so a copy's centre of mass lands on the seed's reflected centre of mass whatever the part (Deviation 1).
/// 12.C's diagnostic pass (run 20261202-121129-244) made no opposite-hand part by any selection (#77). So SOLIDWORKS'
/// file name and whether it writes the file during the call are not measured yet. component.mirror saves each new document
/// to <see cref="OppositeHandPath"/> either way (Deviation 3).
/// </summary>
public static class MirrorGeometry
{
    /// <summary>A copy's origin, and an opposite-hand part's centre of mass, within this many mm of where it should be.</summary>
    public const double OffsetToleranceMm = 0.001;

    /// <summary>An opposite-hand part's volume within this fraction of its seed's.</summary>
    public const double VolumeTolerance = 1e-6;

    /// <summary>The four rigid placements of a copy, in the order CopyPlacements gives them.</summary>
    public static readonly IReadOnlyList<string> Orientations = new[] { "x_flipped", "y_flipped", "z_flipped", "all_flipped" };

    public static Vector3 Reflect(Vector3 v, Vector3 normal)
    {
        var n = PatternGeometry.Unit(normal);
        double d = 2 * PatternGeometry.Dot(v, n);
        return new Vector3(v.X - d * n.X, v.Y - d * n.Y, v.Z - d * n.Z);
    }

    public static Point3 Reflect(Point3 p, Point3 planePoint, Vector3 normal)
    {
        var n = PatternGeometry.Unit(normal);
        double d = 2 * ((p.X - planePoint.X) * n.X + (p.Y - planePoint.Y) * n.Y + (p.Z - planePoint.Z) * n.Z);
        return new Point3(p.X - d * n.X, p.Y - d * n.Y, p.Z - d * n.Z);
    }

    static Vector3 Neg(Vector3 v) => new Vector3(-v.X, -v.Y, -v.Z);

    /// <summary>
    /// The four rigid placements a copy of a component at <paramref name="seed"/>, with its centre of mass at
    /// <paramref name="seedCentre"/> (assembly mm), can take when mirrored through the plane: the reflected axes with one
    /// reversed (x, y or z) or all three, each with its origin set so that the centre of mass lands on its reflection.
    /// </summary>
    public static IReadOnlyList<(string Orientation, Transform At)> CopyPlacements(Transform seed, Point3 seedCentre, Point3 planePoint, Vector3 normal)
    {
        Vector3 x = Reflect(seed.XAxis, normal), y = Reflect(seed.YAxis, normal), z = Reflect(seed.ZAxis, normal);
        var target = Reflect(seedCentre, planePoint, normal);
        var local = Placement.ToComponent(seed, seedCentre);
        var list = new List<(string, Transform)>();
        foreach (var name in Orientations)
        {
            var (a, b, c) = name switch
            {
                "x_flipped" => (Neg(x), y, z),
                "y_flipped" => (x, Neg(y), z),
                "z_flipped" => (x, y, Neg(z)),
                _ => (Neg(x), Neg(y), Neg(z)),
            };
            var origin = new Point3(
                target.X - (local.X * a.X + local.Y * b.X + local.Z * c.X),
                target.Y - (local.X * a.Y + local.Y * b.Y + local.Z * c.Y),
                target.Z - (local.X * a.Z + local.Y * b.Z + local.Z * c.Z));
            list.Add((name, new Transform { Origin = origin, XAxis = a, YAxis = b, ZAxis = c }));
        }
        return list;
    }

    /// <summary>
    /// The placement whose axes <paramref name="actual"/> has (each to 1e-6) and how far <paramref name="actual"/>'s origin
    /// is from its origin (mm). When no candidate's axes match, a null orientation, with the candidate turned least from it.
    /// </summary>
    public static (string? Orientation, double OffsetMm, Transform Nearest) MatchCopy(IReadOnlyList<(string Orientation, Transform At)> candidates, Transform actual)
    {
        foreach (var (orientation, at) in candidates)
        {
            if (!Placement.Rotated(at, actual)) return (orientation, PatternGeometry.Distance(at.Origin, actual.Origin), at);
        }
        var nearest = candidates.OrderBy(c => PatternGeometry.TurnDeg(c.At, actual)).First().At;
        return (null, PatternGeometry.Distance(nearest.Origin, actual.Origin), nearest);
    }

    /// <summary>|a - b| as a fraction of a.</summary>
    public static double RelativeDifference(double a, double b) => Math.Abs(a - b) / Math.Max(Math.Abs(a), 1e-12);

    /// <summary>The file an opposite-hand mirror of <paramref name="seedPath"/> is written to: folder\stem + suffix + extension (Task 8 confirms SOLIDWORKS' naming).</summary>
    public static string OppositeHandPath(string seedPath, string folder, string suffix) =>
        System.IO.Path.Combine(folder, System.IO.Path.GetFileNameWithoutExtension(seedPath) + suffix + System.IO.Path.GetExtension(seedPath));
}
