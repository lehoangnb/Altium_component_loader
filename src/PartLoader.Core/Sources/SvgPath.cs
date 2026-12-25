using System.Globalization;
using System.Text.RegularExpressions;

namespace PartLoader.Core.Sources;

/// <summary>An SVG path as straight lines and circular arcs, with Y pointing down as in SVG. Other curves become short lines.</summary>
sealed class SvgPath
{
    /// <summary>Sweep is 0 for a line. Angles are in degrees, clockwise on screen.</summary>
    public readonly record struct Piece(double X1, double Y1, double X2, double Y2, double X = 0, double Y = 0, double Radius = 0, double Start = 0, double Sweep = 0);

    public List<Piece> Pieces { get; } = [];
    double x, y;

    public static SvgPath Parse(string path)
    {
        var result = new SvgPath();
        foreach (Match m in Regex.Matches(path, @"([A-Za-z])([^A-Za-z]*(?:[eE][-+]?\d[^A-Za-z]*)*)"))
            result.Run(m.Groups[1].Value[0], Numbers(m.Groups[2].Value));
        return result;
    }

    public static double[] Numbers(string text) => Regex.Matches(text, @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?").Cast<Match>().Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();

    double startX, startY;

    void Run(char command, double[] n)
    {
        var relative = char.IsLower(command);
        var size = char.ToUpperInvariant(command) switch { 'M' or 'L' or 'T' => 2, 'H' or 'V' => 1, 'Q' or 'S' => 4, 'C' => 6, 'A' => 7, 'Z' => 0, _ => throw new FormatException("path command " + command) };
        if (size == 0) { Line(startX, startY); return; }
        if (n.Length % size != 0 || n.Length == 0) throw new FormatException("path numbers");
        for (var i = 0; i < n.Length; i += size)
        {
            double X(int k) => n[i + k] + (relative ? x : 0);
            double Y(int k) => n[i + k] + (relative ? y : 0);
            switch (char.ToUpperInvariant(command))
            {
                case 'M' when i == 0: (x, y) = (X(0), Y(1)); (startX, startY) = (x, y); break;
                case 'M' or 'L': Line(X(0), Y(1)); break;
                case 'H': Line(X(0), y); break;
                case 'V': Line(x, Y(0)); break;
                case 'Q': { var (cx, cy, ex, ey) = (X(0), Y(1), X(2), Y(3)); Curve(x + (cx - x) * 2 / 3, y + (cy - y) * 2 / 3, ex + (cx - ex) * 2 / 3, ey + (cy - ey) * 2 / 3, ex, ey); break; }
                case 'C': Curve(X(0), Y(1), X(2), Y(3), X(4), Y(5)); break;
                case 'A': Arc(Math.Abs(n[i]), Math.Abs(n[i + 1]), n[i + 2], n[i + 3] != 0, n[i + 4] != 0, X(5), Y(6)); break;
                default: throw new FormatException("path command " + command);
            }
        }
    }

    void Line(double toX, double toY)
    {
        if (toX != x || toY != y) Pieces.Add(new(x, y, toX, toY));
        (x, y) = (toX, toY);
    }

    void Curve(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        var (x0, y0) = (x, y);
        for (var i = 1; i <= 12; i++)
        {
            double t = i / 12.0, u = 1 - t;
            Line(u * u * u * x0 + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3, u * u * u * y0 + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3);
        }
    }

    /// <summary>From end points to centre, as described in appendix B.2.4 of the SVG specification.</summary>
    void Arc(double rx, double ry, double rotation, bool large, bool clockwise, double toX, double toY)
    {
        if (toX == x && toY == y) return; // nothing is drawn, says the specification
        if (rx == 0 || ry == 0) { Line(toX, toY); return; }
        double phi = rotation * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (x - toX) / 2, dy = (y - toY) / 2, px = cos * dx + sin * dy, py = -sin * dx + cos * dy;
        var grow = Math.Sqrt(px * px / (rx * rx) + py * py / (ry * ry));
        if (grow > 1) (rx, ry) = (rx * grow, ry * grow);
        var under = (rx * rx * ry * ry - rx * rx * py * py - ry * ry * px * px) / (rx * rx * py * py + ry * ry * px * px);
        var k = (large == clockwise ? -1 : 1) * Math.Sqrt(Math.Max(0, under));
        double qx = k * rx * py / ry, qy = -k * ry * px / rx, cx = cos * qx - sin * qy + (x + toX) / 2, cy = sin * qx + cos * qy + (y + toY) / 2;
        double start = Math.Atan2((py - qy) / ry, (px - qx) / rx), sweep = Math.Atan2((-py - qy) / ry, (-px - qx) / rx) - start;
        if (clockwise && sweep < 0) sweep += 2 * Math.PI; else if (!clockwise && sweep > 0) sweep -= 2 * Math.PI;
        if (Math.Abs(rx - ry) < 1e-6 * rx)
        {
            Pieces.Add(new(x, y, toX, toY, cx, cy, rx, start * 180 / Math.PI + rotation, sweep * 180 / Math.PI));
            (x, y) = (toX, toY);
            return;
        }
        for (var i = 1; i < 24; i++)
        {
            var a = start + sweep * i / 24;
            Line(cx + rx * Math.Cos(a) * cos - ry * Math.Sin(a) * sin, cy + rx * Math.Cos(a) * sin + ry * Math.Sin(a) * cos);
        }
        Line(toX, toY);
    }

    /// <summary>The corners of the outlines in the path, one list for each, with arcs as short lines.</summary>
    public List<List<(double X, double Y)>> Outlines()
    {
        var result = new List<List<(double X, double Y)>>();
        var last = (X: double.NaN, Y: double.NaN);
        foreach (var p in Pieces)
        {
            if (last != (p.X1, p.Y1)) result.Add([(p.X1, p.Y1)]);
            var steps = p.Sweep == 0 ? 1 : Math.Max(2, (int)Math.Ceiling(Math.Abs(p.Sweep) / 15));
            for (var i = 1; i < steps; i++)
            {
                var a = (p.Start + p.Sweep * i / steps) * Math.PI / 180;
                result[result.Count - 1].Add((p.X + p.Radius * Math.Cos(a), p.Y + p.Radius * Math.Sin(a)));
            }
            result[result.Count - 1].Add(last = (p.X2, p.Y2));
        }
        foreach (var o in result) if (o.Count > 1 && o[0] == o[o.Count - 1]) o.RemoveAt(o.Count - 1);
        return result.Where(o => o.Count > 1).ToList();
    }
}
