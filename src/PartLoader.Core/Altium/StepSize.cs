using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PartLoader.Core.Altium;

/// <summary>
/// The space a STEP model takes. Altium stores it next to the model, but only works it out when it imports the model itself.
/// Corners and arcs count; other curved edges only with their ends, which is enough for the housings of parts.
/// </summary>
public static class StepSize
{
    public readonly record struct Box(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);

    /// <summary>A position and three directions: turns a point inside it into one outside.</summary>
    sealed record Frame(V X, V Y, V Z, V Origin)
    {
        public static readonly Frame None = new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), new(0, 0, 0));
        public V Out(V p) => X * p.X + Y * p.Y + Z * p.Z + Origin;
        public V In(V p) { var d = p + Origin * -1; return new(d.Dot(X), d.Dot(Y), d.Dot(Z)); }
    }

    readonly record struct V(double X, double Y, double Z)
    {
        public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V operator *(V a, double f) => new(a.X * f, a.Y * f, a.Z * f);
        public double Dot(V b) => X * b.X + Y * b.Y + Z * b.Z;
        public V Cross(V b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public V Unit() { var n = Math.Sqrt(Dot(this)); return n > 0 ? this * (1 / n) : this; }
    }

    /// <summary>The box around the model as it stands on the board, in millimetres, or null when the file is not understood.</summary>
    public static Box? Of(Model3D model)
    {
        List<V> points;
        try { points = new Reader(Encoding.GetEncoding(28591).GetString(model.Step)).Points(); }
        catch (Exception e) when (e is FormatException or KeyNotFoundException or ArgumentException or InvalidOperationException or OverflowException) { return null; }
        if (points.Count == 0) return null;
        static (double, double) Turn(double a, double b, double degrees) { var (s, c) = (Math.Sin(degrees * Math.PI / 180), Math.Cos(degrees * Math.PI / 180)); return (a * c - b * s, a * s + b * c); }
        var placed = points.Select(p =>
        {
            var (x, y, z) = (p.X, p.Y, p.Z);
            (y, z) = Turn(y, z, model.RotX); (z, x) = Turn(z, x, model.RotY); (x, y) = Turn(x, y, model.RotZ);
            return new V(x + model.X, y + model.Y, z + model.Z);
        }).ToList();
        var box = new Box(placed.Min(p => p.X), placed.Min(p => p.Y), placed.Min(p => p.Z), placed.Max(p => p.X), placed.Max(p => p.Y), placed.Max(p => p.Z));
        var size = Math.Max(box.MaxX - box.MinX, Math.Max(box.MaxY - box.MinY, box.MaxZ - box.MinZ));
        return size is > 0.01 and < 1000 ? box : null;
    }

    sealed class Reader
    {
        const string Number = @"[-+]?[\d.]+(?:[Ee][-+]?\d+)?";
        readonly Dictionary<int, string> lines = [];
        /// <summary>For a representation, those that are part of it, and how they are placed in it.</summary>
        readonly Dictionary<int, List<(int Part, Func<V, V> Place)>> parts = [];

        public Reader(string text)
        {
            // Texts are emptied first, because they may contain any of the characters looked for.
            text = Regex.Replace(Regex.Replace(text, "'(?:[^']|'')*'", "''"), @"\s+", "");
            foreach (Match m in Regex.Matches(text, @"#(\d+)=([^;]*);")) lines[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)] = m.Groups[2].Value;
        }

        string Line(int id) => lines.TryGetValue(id, out var l) ? l : "";
        static List<int> Links(string line) => Regex.Matches(line, @"#(\d+)").Cast<Match>().Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        static bool Is(string line, string type) => Regex.IsMatch(line, @"(?<![A-Z_])" + type + @"\(");
        static bool IsShape(string line) => Regex.IsMatch(line, @"^(?!CONTEXT_)[A-Z_]*SHAPE_REPRESENTATION\(");
        static double[] Numbers(string line) => Regex.Matches(line, @"(?<=[(,])" + Number + "(?=[),])").Cast<Match>().Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();

        public List<V> Points()
        {
            var inside = new HashSet<int>();
            void Add(int whole, int part, Func<V, V> place)
            {
                if (!parts.TryGetValue(whole, out var list)) parts[whole] = list = [];
                list.Add((part, place)); inside.Add(part);
            }
            var same = new List<(int, int)>();
            foreach (var line in lines.Values)
            {
                if (!Is(line, "REPRESENTATION_RELATIONSHIP") && !Is(line, "SHAPE_REPRESENTATION_RELATIONSHIP")) continue;
                var link = Links(line);
                if (link.Count < 2 || !IsShape(Line(link[0])) || !IsShape(Line(link[1]))) continue;
                if (Regex.Match(line, @"WITH_TRANSFORMATION\(#(\d+)") is not { Success: true } with) { same.Add((link[0], link[1])); continue; }
                var ends = Links(Line(int.Parse(with.Groups[1].Value, CultureInfo.InvariantCulture)));
                if (ends.Count < 2) continue;
                // The part comes first. Each position belongs to one of the two; some programs write them the other way round.
                var (part, whole) = (link[0], link[1]);
                var (from, to) = Links(Line(part)).Contains(ends[1]) && !Links(Line(part)).Contains(ends[0]) ? (ends[1], ends[0]) : (ends[0], ends[1]);
                var (a, b) = (Position(from, Scale(part)), Position(to, Scale(whole)));
                Add(whole, part, p => b.Out(a.In(p)));
            }
            // A plain relation joins the frame of a part to its shape. The one that is placed somewhere, or has parts, is the frame.
            foreach (var (x, y) in same)
                if (Bare(x) || !Bare(y)) Add(x, y, p => p); else Add(y, x, p => p);

            var result = new List<V>();
            // Creo names each solid a second time in a representation that is not placed anywhere; the solid itself counts once.
            var shapes = lines.Where(l => IsShape(l.Value)).Select(l => l.Key).ToList();
            var placed = new HashSet<int>(shapes.Where(inside.Contains).SelectMany(Items));
            foreach (var top in shapes.Where(s => !inside.Contains(s) && (Bare(s) || !Items(s).All(placed.Contains)))) Collect(top, p => p, result, 0);
            return result;
        }

        /// <summary>Whether the representation holds nothing but positions.</summary>
        bool Bare(int shape) => Items(shape).All(i => Is(Line(i), "AXIS2_PLACEMENT_3D"));

        List<int> Items(int shape) => Regex.Match(Line(shape), @"\(([#\d,]*)\)") is { Success: true } m ? Links(m.Groups[1].Value) : [];

        void Collect(int shape, Func<V, V> place, List<V> result, int depth)
        {
            if (depth > 20 || result.Count > 2000000) throw new FormatException();
            foreach (var p in Own(shape)) result.Add(place(p));
            foreach (var item in Items(shape))
            {
                if (!Is(Line(item), "MAPPED_ITEM")) continue;
                var link = Links(Line(item)); var map = Links(Line(link[0]));
                var (a, b) = (Position(map[0], Scale(map[1])), Position(link[1], Scale(shape)));
                Collect(map[1], p => place(b.Out(a.In(p))), result, depth + 1);
            }
            if (parts.TryGetValue(shape, out var list)) foreach (var (part, into) in list) Collect(part, p => place(into(p)), result, depth + 1);
        }

        readonly Dictionary<int, List<V>> own = [];

        /// <summary>The corners and arcs of the representation itself.</summary>
        List<V> Own(int shape)
        {
            if (own.TryGetValue(shape, out var result)) return result;
            own[shape] = result = [];
            var (scale, seen) = (Scale(shape), new HashSet<int>());
            var open = new Stack<int>(Items(shape).Where(i => !Is(Line(i), "MAPPED_ITEM") && !Is(Line(i), "AXIS2_PLACEMENT_3D")));
            while (open.Count > 0)
            {
                var id = open.Pop();
                if (!seen.Add(id)) continue;
                var line = Line(id);
                if (line.StartsWith("EDGE_CURVE(", StringComparison.Ordinal)) result.AddRange(Edge(line, scale));
                else if (line.StartsWith("VERTEX_POINT(", StringComparison.Ordinal)) result.Add(Point(Links(line)[0], scale));
                else if (Regex.IsMatch(line, "^(?:PLANE|LINE|CYLINDRICAL_SURFACE|CARTESIAN_POINT|DIRECTION)")) continue;
                else foreach (var l in Links(line)) open.Push(l);
            }
            return result;
        }

        IEnumerable<V> Edge(string line, double scale)
        {
            var link = Links(line);
            var (start, end) = (Point(Links(Line(link[0]))[0], scale), Point(Links(Line(link[1]))[0], scale));
            yield return start; yield return end;
            var curve = Line(link[2]);
            if (Is(curve, "SURFACE_CURVE") || Is(curve, "SEAM_CURVE")) curve = Line(Links(curve)[0]);
            if (!curve.StartsWith("CIRCLE(", StringComparison.Ordinal)) yield break;
            var (at, radius) = (Position(Links(curve)[0], scale), Numbers(curve).Last() * scale);
            if (line.EndsWith(".F.)", StringComparison.Ordinal)) (start, end) = (end, start);
            double Angle(V p) { var q = at.In(p); return Math.Atan2(q.Y, q.X); }
            var (from, to) = (Angle(start), Angle(end));
            if (to <= from + 1e-6) to += 2 * Math.PI;
            for (var i = 1; i < 32; i++) { var t = from + (to - from) * i / 32; yield return at.Out(new(radius * Math.Cos(t), radius * Math.Sin(t), 0)); }
        }

        V Point(int id, double scale) { var n = Numbers(Line(id)); return n.Length >= 3 ? new V(n[0], n[1], n[2]) * scale : throw new FormatException(); }

        Frame Position(int id, double scale)
        {
            var line = Line(id);
            if (!Is(line, "AXIS2_PLACEMENT_3D")) return Frame.None;
            var field = line.Substring(line.IndexOf('(') + 1).TrimEnd(')').Split(',');
            V Direction(int i, V otherwise) => i < field.Length && field[i].StartsWith("#", StringComparison.Ordinal) ? Point(int.Parse(field[i].Substring(1), CultureInfo.InvariantCulture), 1).Unit() : otherwise;
            var z = Direction(2, new(0, 0, 1));
            var x = Direction(3, Math.Abs(z.X) < 0.9 ? new(1, 0, 0) : new(0, 1, 0));
            x = (x + z * -x.Dot(z)).Unit();
            return new(x, z.Cross(x), z, Point(Links(line)[0], scale));
        }

        /// <summary>Millimetres in the unit of length of the representation.</summary>
        double Scale(int shape)
        {
            var context = Links(Line(shape)).Select(Line).FirstOrDefault(l => l.Contains("GLOBAL_UNIT_ASSIGNED_CONTEXT("));
            var unit = context == null ? "" : Links(Regex.Match(context, @"GLOBAL_UNIT_ASSIGNED_CONTEXT\(\(([^)]*)").Groups[1].Value).Select(Line).FirstOrDefault(l => l.Contains("LENGTH_UNIT(")) ?? "";
            return Millimetres(unit, 0);
        }

        double Millimetres(string unit, int depth)
        {
            if (Regex.Match(unit, @"CONVERSION_BASED_UNIT\([^#]*#(\d+)") is { Success: true } other && depth < 4)
            {
                var measure = Line(int.Parse(other.Groups[1].Value, CultureInfo.InvariantCulture));
                return Numbers(measure).First() * Millimetres(Line(Links(measure)[0]), depth + 1);
            }
            return Regex.Match(unit, @"SI_UNIT\((\.[A-Z]+\.|\$)").Groups[1].Value switch { "$" => 1000, ".CENTI." => 10, ".MICRO." => 0.001, ".DECI." => 100, _ => 1 };
        }
    }
}
