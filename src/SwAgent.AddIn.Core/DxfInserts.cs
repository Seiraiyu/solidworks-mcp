using System;
using System.Collections.Generic;
using System.Globalization;

namespace SwAgent.AddIn.Core;

/// <summary>
/// INSERT expansion (sketch.import_dxf, design 1125): the BLOCKS section's blocks, kept as their entities' group codes,
/// and each INSERT measured as its block's entities placed by the INSERT's transform (insertion point, x and y scale,
/// rotation; nested INSERTs composed). A uniform scale keeps arcs and circles round, a mirror reverses them; arcs,
/// circles, bulges and ellipses under an unequal x and y scale would become ellipses SOLIDWORKS draws its own way, so
/// they are counted under <see cref="Skipped"/> instead of measured. Column and row arrays (codes 70, 71) are placed once.
/// </summary>
public sealed partial class DxfFile
{
    /// <summary>INSERTs inside blocks are followed this deep; deeper ones are skipped (a block that inserts itself).</summary>
    const int MaxDepth = 8;

    /// <summary>A block: its base point and its entities, each as its type and group codes (a POLYLINE as an LWPOLYLINE).</summary>
    sealed class BlockDefinition
    {
        public BlockDefinition(double baseX, double baseY)
        {
            BaseX = baseX;
            BaseY = baseY;
        }

        public double BaseX { get; }
        public double BaseY { get; }
        public List<(string Type, List<(int Code, string Value)> Group)> Entities { get; } = new List<(string, List<(int, string)>)>();
    }

    readonly Dictionary<string, BlockDefinition> _blocks = new Dictionary<string, BlockDefinition>(StringComparer.OrdinalIgnoreCase);

    /// <summary>An affine map of the drawing's plane: x' = A x + B y + Tx, y' = C x + D y + Ty.</summary>
    readonly struct Placement
    {
        public Placement(double a, double b, double c, double d, double tx, double ty, bool uniform)
        {
            A = a;
            B = b;
            C = c;
            D = d;
            Tx = tx;
            Ty = ty;
            Uniform = uniform;
        }

        public static Placement Identity => new Placement(1, 0, 0, 1, 0, 0, true);

        public double A { get; }
        public double B { get; }
        public double C { get; }
        public double D { get; }
        public double Tx { get; }
        public double Ty { get; }

        /// <summary>True when every scale on the way here was the same in x and y, so circles stay circles.</summary>
        public bool Uniform { get; }

        public bool Mirrored => A * D - B * C < 0;

        public double Scale => Math.Sqrt(Math.Abs(A * D - B * C));

        public (double X, double Y) Point(double x, double y) => (A * x + B * y + Tx, C * x + D * y + Ty);

        public (double X, double Y) Vector(double x, double y) => (A * x + B * y, C * x + D * y);

        /// <summary>Where a direction at <paramref name="degrees"/> points after the map.</summary>
        public double Angle(double degrees)
        {
            double r = degrees * Math.PI / 180;
            var (x, y) = Vector(Math.Cos(r), Math.Sin(r));
            return Math.Atan2(y, x) * 180 / Math.PI;
        }

        /// <summary>This map after <paramref name="inner"/>: a point is placed by inner, then by this.</summary>
        public Placement Then(Placement inner) => new Placement(
            A * inner.A + B * inner.C, A * inner.B + B * inner.D,
            C * inner.A + D * inner.C, C * inner.B + D * inner.D,
            A * inner.Tx + B * inner.Ty + Tx, C * inner.Tx + D * inner.Ty + Ty,
            Uniform && inner.Uniform);
    }

    /// <summary>Reads a BLOCK and its entities up to ENDBLK; the index of its last pair.</summary>
    int Block(List<(int Code, string Value)> pairs, int start)
    {
        var head = Group(pairs, start, stopAtNine: false);
        string name = head.Find(p => p.Code == 2).Value ?? "";
        var block = new BlockDefinition(First("BLOCK", head, 10) ?? 0, First("BLOCK", head, 20) ?? 0);
        int i = start + 1 + head.Count;
        while (i < pairs.Count && !(pairs[i].Code == 0 && (pairs[i].Value == "ENDBLK" || pairs[i].Value == "ENDSEC")))
        {
            if (pairs[i].Code != 0)
            {
                i++;
                continue;
            }
            string type = pairs[i].Value;
            var group = Group(pairs, i, stopAtNine: false);
            i += 1 + group.Count;
            if (type != "POLYLINE")
            {
                block.Entities.Add((type, group));
                continue;
            }
            // An old-style POLYLINE and its VERTEX entities, kept as the LWPOLYLINE they draw.
            var lw = new List<(int Code, string Value)>(group.FindAll(p => p.Code == 8 || p.Code == 6 || p.Code == 70));
            while (i < pairs.Count && pairs[i].Code == 0 && pairs[i].Value == "VERTEX")
            {
                var vertex = Group(pairs, i, stopAtNine: false);
                lw.AddRange(vertex.FindAll(p => p.Code == 10 || p.Code == 20 || p.Code == 42));
                i += 1 + vertex.Count;
            }
            if (i < pairs.Count && pairs[i].Code == 0 && pairs[i].Value == "SEQEND") i += 1 + Group(pairs, i, stopAtNine: false).Count;
            block.Entities.Add(("LWPOLYLINE", lw));
        }
        if (name.Length > 0) _blocks[name] = block;
        return i < pairs.Count && pairs[i].Value == "ENDBLK" ? i : i - 1;
    }

    /// <summary>An INSERT: its block's entities measured where the INSERT (inside <paramref name="outer"/>) places them.</summary>
    void Insert(List<(int Code, string Value)> group, Placement outer, int depth)
    {
        string name = group.Find(p => p.Code == 2).Value ?? "";
        if (depth >= MaxDepth || !_blocks.TryGetValue(name, out var block))
        {
            Skip(depth >= MaxDepth ? "INSERT nested too deep" : "INSERT of a block not in the file");
            return;
        }
        double x = First("INSERT", group, 10) ?? 0, y = First("INSERT", group, 20) ?? 0;
        double sx = First("INSERT", group, 41) ?? 1, sy = First("INSERT", group, 42) ?? 1;
        double rotation = (First("INSERT", group, 50) ?? 0) * Math.PI / 180;
        double cos = Math.Cos(rotation), sin = Math.Sin(rotation);
        // p' = insertion + R(rotation) · diag(sx, sy) · (p - base)
        double a = cos * sx, b = -sin * sy, c = sin * sx, d = cos * sy;
        var own = new Placement(a, b, c, d, x - (a * block.BaseX + b * block.BaseY), y - (c * block.BaseX + d * block.BaseY), Math.Abs(Math.Abs(sx) - Math.Abs(sy)) < 1e-12);
        var placement = outer.Then(own);
        foreach (var (type, entity) in block.Entities)
        {
            if (type == "INSERT")
            {
                Insert(entity, placement, depth + 1);
                continue;
            }
            var placed = Placed(type, entity, placement);
            if (placed == null)
            {
                Skip($"{type} in an INSERT scaled unequally in x and y");
                continue;
            }
            Entity(type, placed);
        }
    }

    /// <summary>The entity's group codes with its geometry placed; null for a round curve under an unequal scale.</summary>
    static List<(int Code, string Value)>? Placed(string type, List<(int Code, string Value)> group, Placement p)
    {
        bool round = type == "CIRCLE" || type == "ARC" || type == "ELLIPSE" || (type == "LWPOLYLINE" && group.Exists(g => g.Code == 42 && Number(type, 42, g.Value) != 0));
        if (round && !p.Uniform) return null;
        var placed = new List<(int Code, string Value)>(group.Count);
        double? x10 = null, x11 = null;
        double? start = First(type, group, 50), end = First(type, group, 51), from = First(type, group, 41), to = First(type, group, 42);
        foreach (var (code, value) in group)
        {
            switch (code)
            {
                case 10:
                    x10 = Number(type, code, value);
                    break;
                case 20 when x10 != null:
                {
                    var (px, py) = p.Point(x10.Value, Number(type, code, value));
                    placed.Add((10, Text(px)));
                    placed.Add((20, Text(py)));
                    x10 = null;
                    break;
                }
                case 11:
                    x11 = Number(type, code, value);
                    break;
                case 21 when x11 != null:
                {
                    // A LINE's second end is a point; an ELLIPSE's major axis, from its centre, is a vector.
                    var (px, py) = type == "ELLIPSE" ? p.Vector(x11.Value, Number(type, code, value)) : p.Point(x11.Value, Number(type, code, value));
                    placed.Add((11, Text(px)));
                    placed.Add((21, Text(py)));
                    x11 = null;
                    break;
                }
                case 40 when type == "CIRCLE" || type == "ARC":
                    placed.Add((40, Text(Number(type, code, value) * p.Scale)));
                    break;
                case 42 when type == "LWPOLYLINE":
                    placed.Add((42, Text(p.Mirrored ? -Number(type, code, value) : Number(type, code, value))));
                    break;
                case 50 when type == "ARC":
                    placed.Add((50, Text(p.Angle(p.Mirrored ? end!.Value : start!.Value))));
                    break;
                case 51 when type == "ARC":
                    placed.Add((51, Text(p.Angle(p.Mirrored ? start!.Value : end!.Value))));
                    break;
                case 41 when type == "ELLIPSE" && p.Mirrored:
                    placed.Add((41, Text(-(to ?? 2 * Math.PI))));
                    break;
                case 42 when type == "ELLIPSE" && p.Mirrored:
                    placed.Add((42, Text(-(from ?? 0))));
                    break;
                default:
                    placed.Add((code, value));
                    break;
            }
        }
        return placed;
    }

    static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
