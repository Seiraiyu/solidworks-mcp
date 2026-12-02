using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace SwAgent.Live.Tests;

/// <summary>
/// A PNG's pixels read here, not by the add-in, so the live suites check document.screenshot's pictures themselves: 8-bit
/// RGB or RGBA, not interlaced, as System.Drawing writes them. Pixels are 0xAARRGGBB, row by row from the top.
/// </summary>
public static class PngPixels
{
    static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static (int Width, int Height, int[] Argb) Read(string path) => Read(File.ReadAllBytes(path));

    public static (int Width, int Height, int[] Argb) Read(byte[] png)
    {
        for (int i = 0; i < Signature.Length; i++)
        {
            if (png[i] != Signature[i]) throw new InvalidDataException("not a PNG");
        }
        int width = 0, height = 0, channels = 0;
        var data = new MemoryStream();
        int at = 8;
        while (at < png.Length)
        {
            int length = Big(png, at);
            string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (type == "IHDR")
            {
                width = Big(png, at + 8);
                height = Big(png, at + 12);
                int depth = png[at + 16], colour = png[at + 17], interlace = png[at + 20];
                if (depth != 8 || (colour != 2 && colour != 6) || interlace != 0)
                    throw new InvalidDataException($"only 8-bit RGB or RGBA without interlacing is read here (depth {depth}, colour type {colour}, interlace {interlace})");
                channels = colour == 6 ? 4 : 3;
            }
            else if (type == "IDAT")
            {
                data.Write(png, at + 8, length);
            }
            else if (type == "IEND")
            {
                break;
            }
            at += 12 + length;
        }
        if (channels == 0) throw new InvalidDataException("no IHDR chunk");
        int stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        data.Position = 0;
        using (var z = new ZLibStream(data, CompressionMode.Decompress))
        {
            int read = 0;
            while (read < raw.Length)
            {
                int n = z.Read(raw, read, raw.Length - read);
                if (n == 0) throw new InvalidDataException("the image data ends early");
                read += n;
            }
        }
        var argb = new int[width * height];
        var previous = new byte[stride];
        var row = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)];
            Buffer.BlockCopy(raw, y * (stride + 1) + 1, row, 0, stride);
            for (int i = 0; i < stride; i++)
            {
                int left = i >= channels ? row[i - channels] : 0, up = previous[i], upLeft = i >= channels ? previous[i - channels] : 0;
                row[i] = (byte)(row[i] + filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => throw new InvalidDataException($"row {y} has filter {filter}"),
                });
            }
            for (int x = 0; x < width; x++)
            {
                int p = x * channels;
                int alpha = channels == 4 ? row[p + 3] : 0xFF;
                argb[y * width + x] = (alpha << 24) | (row[p] << 16) | (row[p + 1] << 8) | row[p + 2];
            }
            (previous, row) = (row, previous);
        }
        return (width, height, argb);
    }

    /// <summary>
    /// The rows whose leftmost or rightmost pixel is not the row's background (between the top-left and bottom-left
    /// corners' colours, within 24 a channel, as the add-in reads it): what is pictured runs off that edge there.
    /// </summary>
    public static IReadOnlyList<int> RowsCutAtTheSides(int width, int height, int[] argb)
    {
        int top = argb[0], bottom = argb[(height - 1) * width];
        var cut = new List<int>();
        for (int y = 0; y < height; y++)
        {
            double t = height == 1 ? 0 : (double)y / (height - 1);
            int background = 0;
            for (int shift = 0; shift <= 16; shift += 8)
            {
                int a = (top >> shift) & 0xFF, b = (bottom >> shift) & 0xFF;
                background |= (int)Math.Round(a + (b - a) * t) << shift;
            }
            if (!Near(argb[y * width], background) || !Near(argb[y * width + width - 1], background)) cut.Add(y);
        }
        return cut;
    }

    static bool Near(int a, int b)
    {
        for (int shift = 0; shift <= 16; shift += 8)
        {
            if (Math.Abs(((a >> shift) & 0xFF) - ((b >> shift) & 0xFF)) > 24) return false;
        }
        return true;
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    static int Big(byte[] bytes, int at) => (bytes[at] << 24) | (bytes[at + 1] << 16) | (bytes[at + 2] << 8) | bytes[at + 3];
}
