using System;
using System.Drawing;
using System.IO;
using SwAgent.AddIn.Core;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class GraphicsSeamTests : DocumentTestBase
{
    static ViewCamera Camera(double scale, double first = 1) =>
        new ViewCamera(new[] { first, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }, new[] { 0.0, 0.0, 0.0 }, scale);

    [Fact]
    public void A_camera_is_the_same_within_a_tolerance_and_not_beyond_it()
    {
        Assert.True(Camera(2).Same(Camera(2 + 1e-12)));
        Assert.False(Camera(2).Same(Camera(2.001)));
        Assert.False(Camera(2).Same(Camera(2, first: 0.5)));
        Assert.True(Camera(2).Same(Camera(2.001), tolerance: 0.01));
        Assert.StartsWith("orientation [1 0 0 0 0 1", Camera(2).ToString());
        Assert.EndsWith("scale 2", Camera(2).ToString());
        Assert.Throws<ArgumentException>(() => new ViewCamera(new double[3], new double[3], 1));
        Assert.Throws<ArgumentException>(() => new ViewCamera(new double[16], new double[2], 1));
    }

    [Fact]
    public void The_fake_moves_its_camera_for_views_and_zoom_and_records_each_picture()
    {
        var doc = Sw.Track(FakeDocument.Part("block.SLDPRT", PathOf("block.SLDPRT")));
        var users = doc.View;
        doc.Graphics.ShowStandardView(7);
        Assert.False(users.Same(doc.Graphics.Camera()!));
        doc.Graphics.ZoomToFit();
        Assert.Equal(1.0, doc.Graphics.Camera()!.Scale);
        doc.Graphics.SetDisplayMode(5);
        string bmp = PathOf("shot.bmp");
        Assert.True(doc.Graphics.SaveBitmap(bmp, 320, 240));
        using (var picture = new Bitmap(bmp))
        {
            Assert.Equal(320, picture.Width);
            Assert.Equal(240, picture.Height);
        }
        var taken = Assert.Single(doc.Pictures);
        Assert.Equal(5, taken.Display);
        Assert.Equal(new[] { "standard view 7", "zoom to fit", "display 5", "bitmap 320 x 240" }, doc.GraphicsCalls);
        doc.Graphics.SetCamera(users);
        Assert.True(users.Same(doc.Graphics.Camera()!));
    }

    [Fact]
    public void No_window_is_never_minimised_and_the_services_ask_the_runtimes_window()
    {
        Assert.False(WindowState.Minimised(IntPtr.Zero));
        Assert.False(Services.SolidWorksMinimised());
    }
}
