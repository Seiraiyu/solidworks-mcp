using System.Collections.Generic;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Tests;

public abstract class WeldmentTestBase : FeatureTestBase
{
    /// <summary>
    /// A profile library in the test's folder, which the preference names: iso\square tube.sldlfp (40 x 40 x 4 at
    /// 534.796 mm², 40 × 40 mm, and 20 x 20 x 2, in the data file) and ansi\pipe.sldlfp (sizes from its configurations).
    /// </summary>
    internal string Library()
    {
        string lib = PathOf("profiles");
        Directory.CreateDirectory(Path.Combine(lib, "iso"));
        File.WriteAllText(Path.Combine(lib, "iso", "square tube.sldlfp"), "");
        Directory.CreateDirectory(Path.Combine(lib, "ansi"));
        File.WriteAllText(Path.Combine(lib, "ansi", "pipe.sldlfp"), "");
        Directory.CreateDirectory(Path.Combine(lib, "weldment_profiles_data"));
        File.WriteAllText(Path.Combine(lib, WeldmentProfiles.DataFile),
            "{\"weldment_profile_data\": {\"iso\": {\"square tube\": ["
            + "{\"size\": \"20 x 20 x 2\", \"sketch_area\": 0.000133699, \"bbox_width\": 0.02, \"bbox_height\": 0.02},"
            + "{\"size\": \"40 x 40 x 4\", \"sketch_area\": 0.000534796, \"bbox_width\": 0.04, \"bbox_height\": 0.04}]}}}");
        Sw.WeldmentProfileFolderList.Clear();
        Sw.WeldmentProfileFolderList.Add(lib);
        Sw.LibraryConfigurationNames[Path.Combine(lib, "ansi", "pipe.sldlfp")] = new List<string> { "1 sch 40" };
        return lib;
    }

    /// <summary>
    /// A part whose next sketch on front is a 400 × 300 frame of four lines (a along x at y 0, b up at x 400, c back at
    /// y 300, d down at x 0), with the profile library; the four lines' references, in that order.
    /// </summary>
    internal FakeDocument Frame(out List<string> segments)
    {
        var doc = Part();
        Library();
        var made = Sketch(new SketchGeometry
        {
            Lines = new List<SketchLine>
            {
                new SketchLine { Id = "a", Start = P(0, 0), End = P(400, 0) },
                new SketchLine { Id = "b", Start = P(400, 0), End = P(400, 300) },
                new SketchLine { Id = "c", Start = P(400, 300), End = P(0, 300) },
                new SketchLine { Id = "d", Start = P(0, 300), End = P(0, 0) },
            },
        });
        segments = new[] { "a", "b", "c", "d" }.Select(id => made.Ids.Single(i => i.Id == id).References.Single()).ToList();
        return doc;
    }

    /// <summary>The entity a reference names, in <paramref name="doc"/>.</summary>
    internal object Entity(FakeDocument doc, string reference, params ReferenceKind[] kinds) => Services.References.Resolve(doc, reference, "test", kinds).Entity;

    internal static string Field(SwAgentException e) => (string)e.Error.Details!["field"]!;

    internal static string Check(SwAgentException e) => (string)e.Error.Details!["check"]!;

    internal WeldmentResult Member(WeldmentStructuralMemberRequest request) => Run(new WeldmentStructuralMemberOperation(Services), request);

    /// <summary>ISO square tube 40 x 40 x 4 along the segments, in one group.</summary>
    internal static WeldmentStructuralMemberRequest Tube(IEnumerable<string> segments, CornerTreatment? corner = null) => new WeldmentStructuralMemberRequest
    {
        Standard = "iso", Type = "square tube", Size = "40 x 40 x 4", Corner = corner,
        Groups = new List<StructuralMemberGroup> { new StructuralMemberGroup { Segments = segments.ToList() } },
    };

    internal WeldmentResult Trim(WeldmentTrimExtendRequest request) => Run(new WeldmentTrimExtendOperation(Services), request);

    /// <summary>A reference plane x = <paramref name="x"/>, named <paramref name="name"/>, as refgeom.plane would make it.</summary>
    internal static FakeEntity PlaneAt(FakeDocument doc, string name, double x)
    {
        var plane = doc.AddFeature(name, "RefPlane", ReferenceKind.Plane);
        plane.Info.Geometry = GeometryType.Plane;
        plane.Info.Origin = new Point3(x, 0, 0);
        plane.Info.Normal = new Vector3(1, 0, 0);
        return plane;
    }

    internal WeldmentResult Cap(WeldmentEndCapRequest request) => Run(new WeldmentEndCapOperation(Services), request);

    /// <summary>
    /// A planar end face at x = <paramref name="x"/> whose outer loop is a <paramref name="side"/> mm square about the x
    /// axis (a 40 x 40 tube's end, its corners left square); its reference.
    /// </summary>
    internal string EndFace(FakeDocument doc, double x, double side = 40, GeometryType geometry = GeometryType.Plane)
    {
        var face = doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = geometry, Normal = new Vector3(1, 0, 0), Feature = "Structural Member1" });
        double h = side / 2;
        Point3 Q(double y, double z) => new Point3(x, y, z);
        doc.Curves[face] = new List<ModelCurve>
        {
            ModelCurve.Line(Q(-h, -h), Q(h, -h)), ModelCurve.Line(Q(h, -h), Q(h, h)), ModelCurve.Line(Q(h, h), Q(-h, h)), ModelCurve.Line(Q(-h, h), Q(-h, -h)),
        };
        return Services.References.Describe(doc, face).Reference!;
    }

    internal WeldmentResult Gusset(WeldmentGussetRequest request) => Run(new WeldmentGussetOperation(Services), request);

    /// <summary>A planar face with that outward normal (an inner face of a frame's corner); its reference.</summary>
    internal string FlatFace(FakeDocument doc, Vector3 normal, GeometryType geometry = GeometryType.Plane) =>
        Services.References.Describe(doc, doc.Add(ReferenceKind.Face, new EntityInfo { Geometry = geometry, Normal = normal, Feature = "Structural Member1" })).Reference!;

    /// <summary>The bottom member's inner face (+y) and the left member's (+x): square to each other.</summary>
    internal List<string> Corner(FakeDocument doc) => new List<string> { FlatFace(doc, new Vector3(0, 1, 0)), FlatFace(doc, new Vector3(1, 0, 0)) };
}
