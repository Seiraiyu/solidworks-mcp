using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace SwAgent.AddIn.Core;

/// <summary>What document.screenshot's picture holds, as read back from disk: its size, background and how much of it is not background.</summary>
public sealed class PictureFacts
{
    public long Bytes { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>The background compared against: #rrggbb, or #rrggbb-#rrggbb from top to bottom for a gradient.</summary>
    public string Background { get; set; } = "";

    /// <summary>The share of pixels that differ from the background, 0 to 1.</summary>
    public double ContentShare { get; set; }

    /// <summary>The larger of the width and height shares of the box those pixels fill, 0 to 1.</summary>
    public double SpanShare { get; set; }

    public List<string> Checks { get; } = new List<string>();
}

/// <summary>
/// document.screenshot's picture (design 1125, Screenshots): the bitmap SOLIDWORKS renders (IModelDoc2.SaveBMP) written
/// as PNG, and the PNG checked on disk: written by this call, a PNG of the asked size, and not blank. Blank means too few
/// pixels differ from the background, which is read per row from the left edge, between the top-left and bottom-left
/// corners' colours, so SOLIDWORKS' gradient backgrounds count as background and a model touching the edge does not.
/// </summary>
public static class PictureFile
{
    /// <summary>A pixel differs from the background when one of its channels does by more than this (0 to 255).</summary>
    public const int ChannelTolerance = 24;

    /// <summary>
    /// The least share of pixels that must differ from the background. Set below the smallest share the 10.A live run
    /// measured on the block, the assembly and a drawing sheet, so a blank or uniform picture fails and none of those does.
    /// </summary>
    public const double MinContentShare = 0.005;

    /// <summary>Zoomed to fit, the least share of the width or height the differing pixels must span (10.A live run, as above).</summary>
    public const double MinSpanShare = 0.25;

    static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>Writes the bitmap at <paramref name="bmpPath"/> as a PNG at <paramref name="pngPath"/>, replacing it.</summary>
    public static void WritePng(string bmpPath, string pngPath)
    {
        using var stream = new MemoryStream(File.ReadAllBytes(bmpPath));
        using var bitmap = new Bitmap(stream);
        bitmap.Save(pngPath, ImageFormat.Png);
    }

    /// <summary>
    /// The PNG at <paramref name="path"/>, checked: written at or after <paramref name="startedUtc"/>, a PNG, of the
    /// asked size, and not blank (and, when <paramref name="zoomedToFit"/>, spanning enough of the picture). Anything else
    /// is verification_failed naming the check.
    /// </summary>
    public static PictureFacts Check(string path, int width, int height, DateTime startedUtc, bool zoomedToFit)
    {
        var written = ExportFileCheck.Written(path, startedUtc);
        var facts = new PictureFacts { Bytes = written.Bytes };
        facts.Checks.AddRange(written.Checks);
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < PngSignature.Length || !StartsWith(bytes, PngSignature))
            throw ExportFileCheck.Failed("file_format", path, "a PNG", "not a PNG", $"{path} is not a PNG: it does not start with the PNG signature");
        int[] pixels;
        using (var stream = new MemoryStream(bytes))
        using (var bitmap = new Bitmap(stream))
        {
            facts.Width = bitmap.Width;
            facts.Height = bitmap.Height;
            pixels = Pixels(bitmap);
        }
        if (facts.Width != width || facts.Height != height)
            throw ExportFileCheck.Failed("picture_size", path, $"{width} × {height}", $"{facts.Width} × {facts.Height}",
                $"{path} is {facts.Width} × {facts.Height} pixels, not the {width} × {height} asked");
        facts.Checks.Add($"a PNG, {width} × {height} pixels as asked");
        var m = Measure(pixels, facts.Width, facts.Height);
        facts.Background = m.Background;
        facts.ContentShare = m.ContentShare;
        facts.SpanShare = m.SpanShare;
        string found = $"{Percent(m.ContentShare, 1)} of its pixels differ from the background {m.Background}, spanning {Percent(m.SpanShare, 0)} of the picture";
        if (m.ContentShare < MinContentShare)
            throw ExportFileCheck.Failed("picture_blank", path, $"at least {Percent(MinContentShare, 1)} of the pixels not background", Percent(m.ContentShare, 2),
                $"{path} is blank: {found}. SOLIDWORKS drew nothing there (a window it could not draw into, or a document with nothing shown); the file is left for you to look at");
        if (zoomedToFit && m.SpanShare < MinSpanShare)
            throw ExportFileCheck.Failed("picture_span", path, $"at least {Percent(MinSpanShare, 0)} of the width or height", Percent(m.SpanShare, 1),
                $"{path} is nearly blank although zoomed to fit: {found}; the file is left for you to look at");
        facts.Checks.Add($"not blank: {found}");
        return facts;
    }

    /// <summary>The background and how much of the picture is not background, for ARGB pixels row by row from the top.</summary>
    public static (string Background, double ContentShare, double SpanShare) Measure(int[] argb, int width, int height)
    {
        if (width <= 0 || height <= 0 || argb.Length < width * height) throw new ArgumentException("the pixels do not fill the size given");
        int top = argb[0], bottom = argb[(height - 1) * width];
        int count = 0, minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            int expected = Between(top, bottom, height == 1 ? 0 : (double)y / (height - 1));
            int edge = argb[y * width];
            int background = Near(edge, expected) ? edge : expected;
            for (int x = 0; x < width; x++)
            {
                if (Near(argb[y * width + x], background)) continue;
                count++;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        double content = (double)count / ((long)width * height);
        double span = count == 0 ? 0 : Math.Max((double)(maxX - minX + 1) / width, (double)(maxY - minY + 1) / height);
        string described = Near(top, bottom) ? Hex(top) : Hex(top) + "-" + Hex(bottom);
        return (described, content, span);
    }

    static int[] Pixels(Bitmap bitmap)
    {
        using var copy = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy)) g.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
        var data = copy.LockBits(new Rectangle(0, 0, copy.Width, copy.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new int[copy.Width * copy.Height];
            for (int y = 0; y < copy.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * copy.Width, copy.Width);
            return pixels;
        }
        finally
        {
            copy.UnlockBits(data);
        }
    }

    static bool Near(int a, int b) =>
        Math.Abs(((a >> 16) & 0xFF) - ((b >> 16) & 0xFF)) <= ChannelTolerance &&
        Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)) <= ChannelTolerance &&
        Math.Abs((a & 0xFF) - (b & 0xFF)) <= ChannelTolerance;

    static int Between(int a, int b, double t)
    {
        int Channel(int shift) => (int)Math.Round(((a >> shift) & 0xFF) + ((((b >> shift) & 0xFF) - ((a >> shift) & 0xFF)) * t));
        return unchecked((int)0xFF000000) | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }

    static string Hex(int argb) => "#" + (argb & 0xFFFFFF).ToString("x6", CultureInfo.InvariantCulture);

    static bool StartsWith(byte[] bytes, byte[] prefix)
    {
        for (int i = 0; i < prefix.Length; i++)
        {
            if (bytes[i] != prefix[i]) return false;
        }
        return true;
    }

    /// <summary>A share as a percentage with <paramref name="decimals"/> decimals, such as 30.0%.</summary>
    static string Percent(double share, int decimals) => (share * 100).ToString("F" + decimals, CultureInfo.InvariantCulture) + "%";
}

/// <summary>Where document.screenshot writes a picture no path was given for, and how that folder is kept small.</summary>
public static class ScreenshotFolder
{
    /// <summary>How many pictures the folder keeps; older ones are deleted after each new one.</summary>
    public const int Keep = 200;

    /// <summary>%LOCALAPPDATA%\solidworks-mcp\screenshots.</summary>
    public static string Default => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "solidworks-mcp", "screenshots");

    /// <summary>&lt;folder&gt;\&lt;title without extension&gt;-&lt;utc yyyyMMdd-HHmmss-fff&gt;.png, any character a file name cannot hold made _.</summary>
    public static string NewPath(string folder, string title, DateTime utcNow)
    {
        string name = title;
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = Path.GetFileNameWithoutExtension(name);
        if (name.Length == 0) name = "document";
        return Path.Combine(folder, name + "-" + utcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".png");
    }

    /// <summary>Deletes the oldest .png files in <paramref name="folder"/> beyond the newest <paramref name="keep"/>; returns what it deleted. A file it cannot delete is left.</summary>
    public static IReadOnlyList<string> Prune(string folder, int keep = Keep)
    {
        var deleted = new List<string>();
        if (!Directory.Exists(folder)) return deleted;
        var files = new DirectoryInfo(folder).GetFiles("*.png");
        Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
        for (int i = keep; i < files.Length; i++)
        {
            try
            {
                files[i].Delete();
                deleted.Add(files[i].FullName);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        return deleted;
    }
}
