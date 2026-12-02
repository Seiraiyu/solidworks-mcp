using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// Plan 12.B's fake mechanisms, beside MateTestBase's plate, pin and block:
/// - gear-1 (Ø20) and gear-2 (Ø40), turning about z at (0, 100) and (30, 100);
/// - a rack (100 x 10 x 10) below gear-1, its top edge along x at y 90;
/// - a nut on a fixed bolt at (0, 200);
/// - a Ø30 cam pivoting about z at (0, 300), its centre 5 mm along +x, with a flat follower on top at y 315.
/// Standard planes: each component's right (normal x) and top (normal y), and the assembly's right and top.
/// <see cref="Solve"/> stands in for SOLIDWORKS' solver for the drive's temporary angle mate.
/// </summary>
public abstract class MechanicalMateTestBase : MateTestBase
{
    internal static readonly Vector3 Z = new Vector3(0, 0, 1);
    internal readonly FakeComponent Gear1, Gear2, Rack, Bolt, Nut, Cam, Follower;
    internal readonly FakeEntity Gear1Side, Gear2Side, RackEdge, BoltSide, NutHole, CamSide, FollowerBottom;
    readonly Dictionary<string, ResolvedSide> _planes = new Dictionary<string, ResolvedSide>(StringComparer.OrdinalIgnoreCase);

    protected MechanicalMateTestBase()
    {
        Gear1 = Asm.AddComponent("gear-1", PathOf("gear20.SLDPRT"), new Point3(0, 100, 0));
        Gear2 = Asm.AddComponent("gear-2", PathOf("gear40.SLDPRT"), new Point3(30, 100, 0));
        Rack = Asm.AddComponent("rack-1", PathOf("rack.SLDPRT"), new Point3(-50, 80, 0));
        Bolt = Asm.AddComponent("bolt-1", PathOf("bolt.SLDPRT"), new Point3(0, 200, 0), fix: true);
        Nut = Asm.AddComponent("nut-1", PathOf("nut.SLDPRT"), new Point3(-10, 190, 10));
        Cam = Asm.AddComponent("cam-1", PathOf("cam.SLDPRT"), new Point3(0, 300, 0));
        Follower = Asm.AddComponent("follower-1", PathOf("cube.SLDPRT"), new Point3(0, 315, 0));
        Gear1Side = Cylinder("gear-1", new Point3(0, 100, 5), 10);
        Gear2Side = Cylinder("gear-2", new Point3(30, 100, 5), 20);
        RackEdge = Asm.AddEntity("rack-1", ReferenceKind.Edge, new EntityInfo { Geometry = GeometryType.Line, Origin = new Point3(0, 90, 10), Axis = new Vector3(1, 0, 0), LengthMm = 100 });
        BoltSide = Cylinder("bolt-1", new Point3(0, 200, 20), 3);
        NutHole = Cylinder("nut-1", new Point3(0, 200, 15), 3);
        CamSide = Cylinder("cam-1", new Point3(5, 300, 5), 15);
        FollowerBottom = Asm.AddEntity("follower-1", ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Plane, Origin = new Point3(5, 315, 5), Normal = new Vector3(0, -1, 0), AreaMm2 = 100 });
        foreach (var c in new[] { "gear-1", "gear-2", "rack-1", "bolt-1", "nut-1", "cam-1", "follower-1" })
        {
            Plane(c, "right", new Vector3(1, 0, 0));
            Plane(c, "top", new Vector3(0, 1, 0));
        }
        Plane(null, "right", new Vector3(1, 0, 0));
        Plane(null, "top", new Vector3(0, 1, 0));
    }

    FakeEntity Cylinder(string component, Point3 origin, double radius) =>
        Asm.AddEntity(component, ReferenceKind.Face, new EntityInfo { Geometry = GeometryType.Cylinder, Origin = origin, Axis = Z, RadiusMm = radius });

    void Plane(string? component, string name, Vector3 normal)
    {
        var info = new EntityInfo { Name = name, Geometry = GeometryType.Plane, Origin = new Point3(0, 0, 0), Normal = normal };
        var e = component == null ? Doc.Add(ReferenceKind.Plane, info) : Asm.AddEntity(component, ReferenceKind.Plane, info);
        _planes[$"{name}@{component}"] = new ResolvedSide(e, info);
    }

    /// <summary>The drive's plane resolver in these tests: a component's or (component null) the assembly's standard plane.</summary>
    internal ResolvedSide? PlaneOf(string name, string? component) => _planes.TryGetValue($"{name}@{component}", out var p) ? p : null;

    /// <summary>Turns a component and its faces' origins by <paramref name="deg"/> about z through <paramref name="through"/> (default its origin).</summary>
    internal void Turn(FakeComponent c, double deg, Point3? through = null)
    {
        var p = through ?? c.Info.Transform.Origin;
        c.Info.Transform = MateDrive.Turned(c.Info.Transform, p, Z, deg);
        foreach (var e in Doc.Entities.Where(e => e.Component == c && e.Info.Origin != null))
            e.Info.Origin = MateDrive.Turned(new Transform { Origin = e.Info.Origin! }, p, Z, deg).Origin;
    }

    /// <summary>
    /// The solver for the drive's temporary angle mate: each time it is made or edited, <paramref name="driver"/> turns
    /// by the change in its angle about <paramref name="pivot"/>, then <paramref name="follow"/> moves the rest by that change.
    /// After <paramref name="turns"/> solves, its other mates hold it: nothing moves.
    /// </summary>
    internal void Solve(FakeComponent driver, Action<double> follow, Point3? pivot = null, int turns = int.MaxValue)
    {
        double angle = 0;
        int solves = 0;
        Asm.OnMate = (_, m) =>
        {
            if (m.Facts.Type != MateType.Angle || solves++ >= turns) return;
            double delta = m.Facts.AngleDeg!.Value - angle;
            angle = m.Facts.AngleDeg.Value;
            Turn(driver, delta, pivot);
            follow(delta);
        };
    }
}
