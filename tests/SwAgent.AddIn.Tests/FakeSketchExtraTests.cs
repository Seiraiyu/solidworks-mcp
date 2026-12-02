using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class FakeSketchExtraTests
{
    static Point3 Q(double x, double y, double z) => new Point3(x, y, z);

    [Fact]
    public void A_3d_sketch_draws_in_the_part_and_reads_back_three_d()
    {
        var doc = FakeDocument.Part("Part1");
        var editor = doc.NewSketch3d();
        Assert.True(editor.ThreeD);
        editor.Line3d(Q(0, 0, 0), Q(30, 0, 40), false);
        editor.Point3d(Q(1, 2, 3));
        editor.Close();
        var read = doc.ReadSketch(editor.Sketch);
        Assert.True(read.ThreeD);
        Assert.Equal("3DSketch1", read.Name);
        var line = read.Segments.Single();
        Assert.Equal(50, line.LengthMm, 12);
        Assert.Equal(40, line.End3!.Z);
        Assert.Equal(3, read.Points.Single().At3!.Z);
        Assert.Equal("3DProfileFeature", doc.Tree.Single(f => f.Name == "3DSketch1").Type);
    }

    [Fact]
    public void A_convert_projects_its_curves_onto_the_sketch()
    {
        var doc = FakeDocument.Part("Part1");
        var edge = doc.Add(ReferenceKind.Edge, new EntityInfo { Name = "Edge1", Geometry = GeometryType.Line });
        doc.Curves[edge] = new List<ModelCurve> { ModelCurve.Line(Q(0, 0, 0), Q(30, 0, 40)) };
        var editor = doc.NewSketch(doc.StandardPlane(0)!);
        var made = editor.Convert(new object[] { edge });
        Assert.Equal(30, made.Single().LengthMm, 12);
        Assert.Equal(30, made.Single().End!.X, 12);
    }

    [Fact]
    public void An_offset_goes_right_of_each_line_and_out_from_each_arc()
    {
        var doc = FakeDocument.Part("Part1");
        var editor = doc.NewSketch(doc.StandardPlane(0)!);
        var rectangle = editor.Rectangle(new Point2(0, 0), new Point2(40, 20));
        var made = editor.Offset(rectangle, 5, reverse: false, bothDirections: false, chain: true);
        Assert.Equal(4, made.Count);
        var frame = new SketchFrame(Q(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1));
        var chain = rectangle.SelectMany(doc.CurvesOf).SelectMany(c => SketchCurves.InSketch(c, frame)).ToList();
        Assert.All(made, s => Assert.Equal(5, SketchCurves.Distance(s.Mid!, chain), 12));
        Assert.Contains(made, s => s.Mid!.Y < 0);
        Assert.Equal(8, editor.Offset(rectangle, 5, reverse: true, bothDirections: true, chain: true).Count);
    }
}
