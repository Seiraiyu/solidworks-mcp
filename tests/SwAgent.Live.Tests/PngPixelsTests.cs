using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Xunit;

namespace SwAgent.Live.Tests;

/// <summary>PngPixels, which the model I/O suite reads pictures with, against PNGs written here with every row filter. Runs without SOLIDWORKS.</summary>
public class PngPixelsTests
{
    /// <summary>An RGBA or RGB PNG of these pixels, row y written with filter y % 5 (CRCs left zero: PngPixels does not read them).</summary>
    static byte[] Png(int width, int height, int[] argb, bool alpha)
    {
        int channels = alpha ? 4 : 3, stride = width * channels;
        var rows = new byte[height][];
        for (int y = 0; y < height; y++)
        {
            rows[y] = new byte[stride];
            for (int x = 0; x < width; x++)
            {
                int p = argb[y * width + x];
                rows[y][x * channels] = (byte)(p >> 16);
                rows[y][x * channels + 1] = (byte)(p >> 8);
                rows[y][x * channels + 2] = (byte)p;
                if (alpha) rows[y][x * channels + 3] = (byte)(p >> 24);
            }
        }
        var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            int filter = y % 5;
            raw.WriteByte((byte)filter);
            var previous = y > 0 ? rows[y - 1] : new byte[stride];
            for (int i = 0; i < stride; i++)
            {
                int left = i >= channels ? rows[y][i - channels] : 0, up = previous[i], upLeft = i >= channels ? previous[i - channels] : 0;
                int predicted = filter switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => 0,
                };
                raw.WriteByte((byte)(rows[y][i] - predicted));
            }
        }
        var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) raw.WriteTo(z);
        var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        void Chunk(string type, byte[] body)
        {
            png.Write(Big(body.Length));
            png.Write(System.Text.Encoding.ASCII.GetBytes(type));
            png.Write(body);
            png.Write(new byte[4]);
        }
        Chunk("IHDR", Big(width).Concat(Big(height)).Concat(new byte[] { 8, (byte)(alpha ? 6 : 2), 0, 0, 0 }).ToArray());
        byte[] data = compressed.ToArray();
        Chunk("IDAT", data.Take(data.Length / 2).ToArray());
        Chunk("IDAT", data.Skip(data.Length / 2).ToArray());
        Chunk("IEND", Array.Empty<byte>());
        return png.ToArray();
    }

    static byte[] Big(int v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    static int[] Noise(int width, int height)
    {
        var random = new Random(10);
        return Enumerable.Range(0, width * height).Select(_ => unchecked((int)0xFF000000) | random.Next(0, 0x1000000)).ToArray();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_row_filter_reads_back_to_the_pixels_written(bool alpha)
    {
        var pixels = Noise(7, 11);
        var (width, height, argb) = PngPixels.Read(Png(7, 11, pixels, alpha));
        Assert.Equal((7, 11), (width, height));
        Assert.Equal(pixels, argb);
    }

    /// <summary>A gradient background, as SOLIDWORKS draws one, with a box at these columns.</summary>
    static int[] Pictured(int width, int height, int from, int to)
    {
        var argb = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            int g = 240 - y * 80 / (height - 1);
            for (int x = 0; x < width; x++) argb[y * width + x] = x >= from && x <= to && y >= 3 && y < height - 3 ? unchecked((int)0xFF466EA0) : unchecked((int)0xFF000000) | (g << 16) | (g << 8) | 250;
        }
        return argb;
    }

    [Fact]
    public void Content_clear_of_both_sides_is_not_cut_and_content_at_a_side_is()
    {
        Assert.Empty(PngPixels.RowsCutAtTheSides(40, 20, Pictured(40, 20, 5, 34)));
        Assert.Equal(Enumerable.Range(3, 14), PngPixels.RowsCutAtTheSides(40, 20, Pictured(40, 20, 10, 39)));
        Assert.Equal(Enumerable.Range(3, 14), PngPixels.RowsCutAtTheSides(40, 20, Pictured(40, 20, 0, 20)));
    }
}
