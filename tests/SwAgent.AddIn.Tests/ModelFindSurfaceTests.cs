using System;
using System.IO;
using System.Linq;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

/// <summary>
/// model.find without body searches every body of a part, surfaces too (plan 11.E, Task 10). Plan 11.E's diagnostic pass
/// (run 20261202-131902-218) found no surface edge: SolidWorksDocument.Topology walked the solid bodies only, so an agent
/// filling a surface's hole could find its edges only by naming the body.
/// </summary>
public class ModelFindSurfaceTests : FeatureTestBase
{
    [Fact]
    public void A_surfaces_open_edge_is_found_without_naming_its_body()
    {
        var doc = Part();
        doc.AddSurface("tube", 1200, FakeDocument.Rectangle(140, 60, 40, 20));
        var found = Run(new ModelFindOperation(Services), new ModelFindRequest { Kind = TopologyKind.Edge, Geometry = GeometryType.Line });
        Assert.Equal(4, found.Total);
    }

    /// <summary>Read from the add-in's source, since no unit test can run SOLIDWORKS.</summary>
    [Fact]
    public void SolidWorks_topology_walks_every_body_not_only_the_solids()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SolidWorksMcp.slnx"))) dir = dir.Parent;
        Assert.True(dir != null, "the repository root (SolidWorksMcp.slnx) is above the test's folder");
        var lines = File.ReadAllLines(Path.Combine(dir!.FullName, "src", "SwAgent.AddIn", "SolidWorksDocument.cs"));
        int start = Array.FindIndex(lines, l => l.Contains("public IReadOnlyList<object> Topology(TopologyKind kind)"));
        Assert.True(start >= 0, "SolidWorksDocument.Topology is in SolidWorksDocument.cs");
        var body = lines.Skip(start).TakeWhile(l => l != "    }").ToList();
        Assert.Contains(body, l => l.Contains("AllBodies()"));
        Assert.DoesNotContain(body, l => l.Contains("SolidBodies()"));
    }
}
