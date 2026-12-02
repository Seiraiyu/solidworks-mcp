using System;
using System.Collections.Generic;
using System.Globalization;

namespace SwAgent.AddIn.Core;

/// <summary>
/// Moves an ASCII DXF's entities by an offset in the DXF's own units, for sketch.import_dxf's origin: SOLIDWORKS 2027
/// SP0 ignored IImportDxfDwgData.SetPosition (10.B live run: the inch plate asked at (5, 5) came in at the sketch
/// origin), so the add-in brings in a moved copy instead. Only the ENTITIES section changes; block definitions stay
/// as they are, since an INSERT places them and its point moves. Points move (group codes 10/20 of every entity,
/// 11/21 where they are a second point: LINE's end, a SPLINE's fit points, text alignment, a face's corners);
/// vectors do not (an ELLIPSE's major axis, a SPLINE's tangents, an MTEXT's direction).
/// </summary>
public static class DxfShift
{
    static readonly HashSet<string> SecondPointIsAPoint = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "LINE", "SPLINE", "TEXT", "ATTRIB", "ATTDEF", "3DFACE", "SOLID", "TRACE", "DIMENSION" };

    static readonly HashSet<string> CornersArePoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "3DFACE", "SOLID", "TRACE" };

    /// <summary>The DXF text with its entities moved by (<paramref name="dx"/>, <paramref name="dy"/>), in its units.</summary>
    public static string Translate(string text, double dx, double dy)
    {
        if (dx == 0 && dy == 0) return text;
        var lines = text.Split('\n');
        string? section = null;
        string? entity = null;
        bool sectionName = false;
        for (int i = 0; i + 1 < lines.Length; i += 2)
        {
            string codeText = lines[i].TrimEnd('\r').Trim();
            string value = lines[i + 1].TrimEnd('\r');
            if (!int.TryParse(codeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int code)) continue;
            if (code == 0)
            {
                string v = value.Trim();
                if (v == "SECTION") sectionName = true;
                else if (v == "ENDSEC") section = null;
                entity = v;
                continue;
            }
            if (code == 2 && sectionName)
            {
                section = value.Trim();
                sectionName = false;
                continue;
            }
            if (!string.Equals(section, "ENTITIES", StringComparison.OrdinalIgnoreCase) || entity == null) continue;
            double? offset = Offset(entity, code, dx, dy);
            if (offset == null) continue;
            if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) continue;
            string moved = (number + offset.Value).ToString("R", CultureInfo.InvariantCulture);
            lines[i + 1] = lines[i + 1].EndsWith("\r", StringComparison.Ordinal) ? moved + "\r" : moved;
        }
        return string.Join("\n", lines);
    }

    static double? Offset(string entity, int code, double dx, double dy)
    {
        int axis = code / 10;
        int which = code % 10;
        if (axis != 1 && axis != 2) return null;
        bool point = which == 0
            || (which == 1 && SecondPointIsAPoint.Contains(entity))
            || ((which == 2 || which == 3) && CornersArePoints.Contains(entity))
            || ((which == 3 || which == 4) && string.Equals(entity, "DIMENSION", StringComparison.OrdinalIgnoreCase));
        if (!point) return null;
        return axis == 1 ? dx : dy;
    }
}
