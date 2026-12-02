using SwAgent.Contracts;

namespace SwAgent.AddIn;

/// <summary>An extrude as ISwDocument.Extrude makes it: millimetres and degrees, references already resolved to SOLIDWORKS' objects.</summary>
public sealed class ExtrudeSpec
{
    public bool Cut { get; set; }
    public ExtrudeEnd End { get; set; }

    /// <summary>For blind and mid_plane; 0 otherwise.</summary>
    public double DepthMm { get; set; }

    /// <summary>The face, plane, vertex or point an up_to end names; null otherwise.</summary>
    public object? UpTo { get; set; }

    public bool Reverse { get; set; }

    /// <summary>0 for no draft.</summary>
    public double DraftDeg { get; set; }

    public bool DraftOutward { get; set; }
    public bool Merge { get; set; } = true;

    /// <summary>The second direction, or null for one direction.</summary>
    public ExtrudeSecond? Direction2 { get; set; }

    /// <summary>The thin wall, or null for a solid extrude.</summary>
    public ThinSpec? Thin { get; set; }

    /// <summary>The solid bodies the feature acts on (its feature scope, auto-select off); null for SOLIDWORKS' own choice.</summary>
    public System.Collections.Generic.IReadOnlyList<object>? ScopeBodies { get; set; }
}

/// <summary>An extrude's second direction: its end, depth (blind), up-to entity and draft.</summary>
public sealed class ExtrudeSecond
{
    public ExtrudeEnd End { get; set; }
    public double DepthMm { get; set; }
    public object? UpTo { get; set; }
    public double DraftDeg { get; set; }
}

/// <summary>A thin wall: its side and thickness (and the other side's, for two_sides).</summary>
public sealed class ThinSpec
{
    public ThinSide Side { get; set; }
    public double ThicknessMm { get; set; }
    public double Thickness2Mm { get; set; }
}

/// <summary>A revolve as ISwDocument.Revolve makes it: degrees, the axis resolved to SOLIDWORKS' object.</summary>
public sealed class RevolveSpec
{
    public bool Cut { get; set; }

    /// <summary>A line or centerline in the sketch, a reference axis or a straight edge.</summary>
    public object Axis { get; set; } = new object();

    public double AngleDeg { get; set; } = 360;
    public bool Reverse { get; set; }
    public bool Merge { get; set; } = true;

    /// <summary>The solid bodies the feature acts on (its feature scope, auto-select off); null for SOLIDWORKS' own choice.</summary>
    public System.Collections.Generic.IReadOnlyList<object>? ScopeBodies { get; set; }
}

/// <summary>A chamfer as ISwDocument.Chamfer makes it: distance and angle, or two distances (Distance2Mm set).</summary>
public sealed class ChamferSpec
{
    public double DistanceMm { get; set; }
    public double AngleDeg { get; set; } = 45;

    /// <summary>For a distance-distance chamfer; null for distance and angle.</summary>
    public double? Distance2Mm { get; set; }
}

/// <summary>A reference plane as ISwDocument.Plane makes it: its references in SOLIDWORKS' order (first, second, third), mm and degrees.</summary>
public sealed class PlaneSpec
{
    public PlaneMode Mode { get; set; }
    public System.Collections.Generic.List<object> References { get; } = new System.Collections.Generic.List<object>();
    public double DistanceMm { get; set; }
    public double AngleDeg { get; set; }
    public bool Flip { get; set; }
}

/// <summary>A reference axis or point as ISwDocument.Axis and ISwDocument.Point make them: the entities resolved, in order.</summary>
public sealed class RefSpec
{
    public System.Collections.Generic.List<object> References { get; } = new System.Collections.Generic.List<object>();

    /// <summary>The axis's mode, for an axis.</summary>
    public AxisMode AxisMode { get; set; }

    /// <summary>The point's mode, for a point.</summary>
    public PointMode PointMode { get; set; }

    /// <summary>For a point along a curve, mm.</summary>
    public double DistanceMm { get; set; }
}

/// <summary>A sweep as ISwDocument.Sweep makes it: the path and guides resolved to SOLIDWORKS' objects.</summary>
public sealed class SweepSpec
{
    public bool Cut { get; set; }

    /// <summary>A sketch, a curve feature, or a model edge.</summary>
    public object Path { get; set; } = new object();

    /// <summary>Guide sketches or curve features, in order.</summary>
    public System.Collections.Generic.List<object> Guides { get; } = new System.Collections.Generic.List<object>();

    public bool Merge { get; set; } = true;

    /// <summary>The solid bodies the feature acts on (its feature scope, auto-select off); null for SOLIDWORKS' own choice.</summary>
    public System.Collections.Generic.IReadOnlyList<object>? ScopeBodies { get; set; }
}

/// <summary>A loft as ISwDocument.Loft makes it: the profiles and guides resolved, in order.</summary>
public sealed class LoftSpec
{
    public bool Cut { get; set; }
    public System.Collections.Generic.List<object> Profiles { get; } = new System.Collections.Generic.List<object>();

    /// <summary>Guide sketches or curve features, in order.</summary>
    public System.Collections.Generic.List<object> Guides { get; } = new System.Collections.Generic.List<object>();
    public bool Merge { get; set; } = true;

    /// <summary>The solid bodies the feature acts on (its feature scope, auto-select off); null for SOLIDWORKS' own choice.</summary>
    public System.Collections.Generic.IReadOnlyList<object>? ScopeBodies { get; set; }
}

/// <summary>A rib as ISwDocument.Rib makes it: mm and degrees.</summary>
public sealed class RibSpec
{
    public double ThicknessMm { get; set; }
    public RibSide Side { get; set; }
    public bool NormalToSketch { get; set; }
    public bool FlipMaterial { get; set; }

    /// <summary>0 for no draft.</summary>
    public double DraftDeg { get; set; }

    public bool DraftOutward { get; set; }
}

/// <summary>A neutral-plane draft as ISwDocument.Draft makes it: degrees, the plane and faces resolved.</summary>
public sealed class DraftSpec
{
    /// <summary>A plane feature or a planar face.</summary>
    public object Neutral { get; set; } = new object();

    public System.Collections.Generic.List<object> Faces { get; } = new System.Collections.Generic.List<object>();
    public double AngleDeg { get; set; }
    public bool Reverse { get; set; }
}

/// <summary>A Hole Wizard hole as ISwDocument.Hole makes it: the face, the sketch points at its positions, mm.</summary>
public sealed class HoleSpec
{
    public object Face { get; set; } = new object();

    /// <summary>The sketch points the operation drew at the positions, in their order.</summary>
    public System.Collections.Generic.List<object> Points { get; } = new System.Collections.Generic.List<object>();

    /// <summary>The positions in model space, mm, in the same order.</summary>
    public System.Collections.Generic.List<Point3> Positions { get; } = new System.Collections.Generic.List<Point3>();

    /// <summary>What ISwDocument.Hole tried to place the holes and what SOLIDWORKS did with each try; null when it says nothing.</summary>
    public string? How { get; set; }

    public HoleType Type { get; set; }
    public HoleStandard Standard { get; set; }
    public string Size { get; set; } = "";
    public HoleEnd End { get; set; }

    /// <summary>For blind; 0 for through_all.</summary>
    public double DepthMm { get; set; }
}

/// <summary>A linear pattern as ISwDocument.LinearPattern makes it: the seeds and directions resolved, mm.</summary>
public sealed class LinearPatternSpec
{
    public System.Collections.Generic.List<object> Seeds { get; } = new System.Collections.Generic.List<object>();

    /// <summary>Faces to repeat instead of seeds (a geometry pattern).</summary>
    public System.Collections.Generic.List<object> Faces { get; } = new System.Collections.Generic.List<object>();

    public object Direction { get; set; } = new object();
    public double SpacingMm { get; set; }
    public int Count { get; set; }
    public bool Reverse { get; set; }

    /// <summary>The second direction, or null for one row.</summary>
    public object? Direction2 { get; set; }

    public double SpacingMm2 { get; set; }

    /// <summary>1 without a second direction.</summary>
    public int Count2 { get; set; } = 1;

    public bool Reverse2 { get; set; }
}

/// <summary>A circular pattern as ISwDocument.CircularPattern makes it: the seeds and axis resolved, degrees.</summary>
public sealed class CircularPatternSpec
{
    public System.Collections.Generic.List<object> Seeds { get; } = new System.Collections.Generic.List<object>();

    /// <summary>Faces to repeat instead of seeds (a geometry pattern).</summary>
    public System.Collections.Generic.List<object> Faces { get; } = new System.Collections.Generic.List<object>();

    public object Axis { get; set; } = new object();
    public int Count { get; set; }

    /// <summary>The total angle with equal spacing; the angle between neighbours without.</summary>
    public double AngleDeg { get; set; } = 360;

    public bool EqualSpacing { get; set; } = true;
    public bool Reverse { get; set; }
}

/// <summary>A mirror as ISwDocument.Mirror makes it: features or the body, about a plane or planar face.</summary>
public sealed class MirrorSpec
{
    public System.Collections.Generic.List<object> Seeds { get; } = new System.Collections.Generic.List<object>();

    /// <summary>Mirror every solid body instead of <see cref="Seeds"/>.</summary>
    public bool Body { get; set; }

    public object Plane { get; set; } = new object();
}

/// <summary>A helix or spiral as ISwDocument.Helix makes it: every number resolved (the mode's two given, the third worked out), mm and degrees.</summary>
public sealed class HelixSpec
{
    public HelixMode Mode { get; set; }
    public double PitchMm { get; set; }
    public double Revolutions { get; set; }

    /// <summary>0 for a spiral.</summary>
    public double HeightMm { get; set; }

    public double StartAngleDeg { get; set; }
    public bool Clockwise { get; set; }

    /// <summary>0 for no taper.</summary>
    public double TaperDeg { get; set; }

    public bool TaperOutward { get; set; }
    public bool Reverse { get; set; }
}

/// <summary>A cosmetic thread as ISwDocument.CosmeticThread makes it: the edge resolved, mm.</summary>
public sealed class CosmeticThreadSpec
{
    public object Edge { get; set; } = new object();

    /// <summary>A hole's (internal) thread, or a shaft's.</summary>
    public bool Hole { get; set; }

    /// <summary>Null for a thread given by its diameter.</summary>
    public HoleStandard? Standard { get; set; }

    /// <summary>As MetricThreads writes it (M8x1.25); null for a thread given by its diameter.</summary>
    public string? Size { get; set; }

    /// <summary>The thread's other diameter: the major for a hole, the minor for a shaft.</summary>
    public double DiameterMm { get; set; }

    public ThreadEnd End { get; set; }

    /// <summary>For blind; 0 otherwise.</summary>
    public double DepthMm { get; set; }
}

/// <summary>A surface extrude as ISwDocument.SurfaceExtrude makes it: mm, the up-to entities resolved (plan 11.D).</summary>
public sealed class SurfaceExtrudeSpec
{
    /// <summary>Blind, MidPlane, UpToVertex or UpToSurface.</summary>
    public ExtrudeEnd End { get; set; }

    /// <summary>For blind and mid_plane; 0 otherwise.</summary>
    public double DepthMm { get; set; }

    /// <summary>The face, plane, vertex or point an up_to end names; null otherwise.</summary>
    public object? UpTo { get; set; }

    public bool Reverse { get; set; }

    /// <summary>The second direction (no draft: DraftDeg stays 0), or null for one direction.</summary>
    public ExtrudeSecond? Direction2 { get; set; }
}

/// <summary>A surface revolve as ISwDocument.SurfaceRevolve makes it: degrees, the axis resolved.</summary>
public sealed class SurfaceRevolveSpec
{
    /// <summary>A line or centerline in the sketch, a reference axis or a straight edge.</summary>
    public object Axis { get; set; } = new object();

    public double AngleDeg { get; set; } = 360;
    public bool Reverse { get; set; }
}

/// <summary>A surface sweep as ISwDocument.SurfaceSweep makes it: the path and guides resolved.</summary>
public sealed class SurfaceSweepSpec
{
    /// <summary>A sketch, a curve feature, or a model edge.</summary>
    public object Path { get; set; } = new object();

    /// <summary>Guide sketches or curve features, in order.</summary>
    public System.Collections.Generic.List<object> Guides { get; } = new System.Collections.Generic.List<object>();
}

/// <summary>A surface loft as ISwDocument.SurfaceLoft makes it: the profiles and guides resolved, in order.</summary>
public sealed class SurfaceLoftSpec
{
    public System.Collections.Generic.List<object> Profiles { get; } = new System.Collections.Generic.List<object>();

    /// <summary>Guide sketches or curve features, in order.</summary>
    public System.Collections.Generic.List<object> Guides { get; } = new System.Collections.Generic.List<object>();
}

/// <summary>A knit as ISwDocument.SurfaceKnit makes it (plan 11.E).</summary>
public sealed class SurfaceKnitSpec
{
    /// <summary>Make a solid when the knitted surfaces close.</summary>
    public bool FormSolid { get; set; }

    /// <summary>The widest gap the knit may close, mm; null for SOLIDWORKS' own knit tolerance.</summary>
    public double? GapToleranceMm { get; set; }
}

/// <summary>A filled surface as ISwDocument.SurfaceFill makes it (plan 11.E).</summary>
public sealed class SurfaceFillSpec
{
    public FillContinuity Continuity { get; set; }

    /// <summary>Knit the patch into the surfaces around it.</summary>
    public bool Merge { get; set; }
}

/// <summary>A thicken as ISwDocument.SurfaceThicken makes it (plan 11.E): mm.</summary>
public sealed class SurfaceThickenSpec
{
    /// <summary>0 with FromEnclosed.</summary>
    public double ThicknessMm { get; set; }

    public ThickenSide Side { get; set; }

    /// <summary>Fill the volume a closed surface encloses instead of thickening it.</summary>
    public bool FromEnclosed { get; set; }
}

/// <summary>Structural members as ISwDocument.StructuralMember makes them (plan 11.F): the profile's file and configuration, each group's segments, mm and degrees.</summary>
public sealed class StructuralMemberSpec
{
    /// <summary>The library feature file (.sldlfp).</summary>
    public string ProfilePath { get; set; } = "";

    /// <summary>Its configuration (the size); "" for a file per size.</summary>
    public string Configuration { get; set; } = "";

    /// <summary>The sketch segments of each group, in order.</summary>
    public System.Collections.Generic.List<System.Collections.Generic.List<object>> Groups { get; } = new System.Collections.Generic.List<System.Collections.Generic.List<object>>();

    /// <summary>Null: no corner treatment.</summary>
    public CornerTreatment? Corner { get; set; }

    public double GapMm { get; set; }
    public double RotationDeg { get; set; }

    /// <summary>Null: not mirrored.</summary>
    public ProfileAxis? Mirror { get; set; }

    /// <summary>A line, edge or axis to align the profile with; null for SOLIDWORKS' default.</summary>
    public object? AlignTo { get; set; }

    public ProfileAxis AlignAxis { get; set; }
}

/// <summary>A trim/extend as ISwDocument.WeldmentTrim makes it (plan 11.F): mm.</summary>
public sealed class WeldmentTrimSpec
{
    public MemberTrim Type { get; set; }
    public double GapMm { get; set; }
}

/// <summary>End caps as ISwDocument.EndCap makes them (plan 11.F): mm.</summary>
public sealed class EndCapSpec
{
    public double ThicknessMm { get; set; }
    public double InsetMm { get; set; }

    /// <summary>Null: no chamfer.</summary>
    public double? ChamferMm { get; set; }
}

/// <summary>A gusset as ISwDocument.Gusset makes it (plan 11.F): mm.</summary>
public sealed class GussetSpec
{
    public GussetShape Shape { get; set; }
    public double D1Mm { get; set; }
    public double D2Mm { get; set; }

    /// <summary>Polygonal only; 0 for a triangle.</summary>
    public double D3Mm { get; set; }

    /// <summary>Null: no chamfer.</summary>
    public double? ChamferMm { get; set; }

    public double ThicknessMm { get; set; }
    public GussetLocation Location { get; set; }
}
