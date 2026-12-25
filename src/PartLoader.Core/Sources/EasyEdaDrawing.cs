using System.Globalization;
using System.Text.RegularExpressions;
using PartLoader.Core.Altium;

namespace PartLoader.Core.Sources;

/// <summary>
/// The drawing of a part as EasyEDA's editor stores it: JSON holding one text for each shape, with fields separated by "~".
/// A unit is 10 mil in symbols and footprints alike, and Y points down.
/// </summary>
public sealed class EasyEdaDrawing
{
    const double Mm = 0.254, Mil = 10, Outline = 0.1;
    const int Maroon = 0x000080, Yellow = 0xB0FFFF;

    public string Name { get; private set; } = "";
    public string Manufacturer { get; private set; } = "";
    public Symbol Symbol { get; } = new();
    public Footprint? Footprint { get; private set; }
    /// <summary>The 3D model in EasyEDA's store, or empty.</summary>
    public string ModelId { get; private set; } = "";
    /// <summary>EasyEDA's copyright notice, which has to stay with the part.</summary>
    public string License { get; private set; } = "";
    public List<string> Warnings { get; } = [];
    /// <summary>Equal for two downloads of the same drawing, whatever the price and stock sent with it.</summary>
    public string ContentId { get; private set; } = "";

    string modelName = "";
    double[] modelTurn = [0, 0, 0];
    double modelX, modelY, modelZ;

    EasyEdaDrawing() { }

    public static EasyEdaDrawing Parse(string json)
    {
        var part = Json.Parse(json, T("The part data from EasyEDA could not be understood.", "Không hiểu dữ liệu linh kiện của EasyEDA.")).At("result");
        if (part.At("dataStr") == null) throw new PartException(T("EasyEDA has no symbol and footprint for this part yet.", "EasyEDA chưa có symbol và footprint cho linh kiện này."));
        var d = new EasyEdaDrawing();
        var facts = part.At("dataStr", "head", "c_para");
        d.Name = new[] { facts.Text("Manufacturer Part"), facts.Text("name"), part.Text("title") }.First(n => n != "" || n == part.Text("title"));
        d.Manufacturer = PlainName(facts.Text("Manufacturer"));
        d.License = part.Text("dataStr", "head", "license");
        d.Symbol.Name = d.Name;
        d.Symbol.Description = part.Text("description");
        d.Symbol.Prefix = facts.Text("pre").TrimEnd('?') is { Length: > 0 } prefix ? prefix : "U";

        var units = part.List("subparts").Select(p => p.At("dataStr")).DefaultIfEmpty(part.At("dataStr")).ToList();
        foreach (var unit in units) d.Each(unit, new Unit(d, unit).Draw);
        if (units.Count > 1) d.Warnings.Add(T($"The symbol has {units.Count} units, drawn together as one.", $"Symbol có {units.Count} phần, được vẽ chung thành một."));
        if (d.Symbol.Pins.Count == 0) throw new PartException(T("The EasyEDA symbol has no pins.", "Symbol của EasyEDA không có chân nào."));

        if (part.At("packageDetail", "dataStr") is { } package)
        {
            d.Footprint = new() { Name = PcbLib.SafeName(part.Text("packageDetail", "title")) };
            d.Symbol.Footprint = d.Footprint.Name;
            var (x, y) = (Number(package.Text("head", "x")), Number(package.Text("head", "y")));
            d.Each(package, a => d.DrawFootprint(a, x, y));
            d.NameVias();
            if (d.Footprint.Pads.Count == 0) throw new PartException(T("The EasyEDA footprint has no pads.", "Footprint của EasyEDA không có pad nào."));
        }
        d.ContentId = PartFiles.Id(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", units.Append(part.At("packageDetail", "dataStr")).SelectMany(u => u.List("shape")))));
        return d;
    }

    /// <summary>"TI(德州仪器)" is TI.</summary>
    internal static string PlainName(string name) => Regex.Replace(name, @"\s*[(（][^()（）]*[^\x00-\x7F][^()（）]*[)）]\s*$", "") is { Length: > 0 } plain ? plain : name;

    void Each(object? drawing, Action<string[]> draw)
    {
        foreach (var shape in drawing.List("shape").OfType<string>())
            try { draw(shape.Split('~')); }
            catch (Exception e) when (e is FormatException or OverflowException or IndexOutOfRangeException or ArgumentOutOfRangeException)
            {
                // A pad or pin left out would give a wrong part without anyone noticing.
                throw new PartException(T("The part data from EasyEDA could not be understood: ", "Không hiểu dữ liệu linh kiện của EasyEDA: ") + (shape.Length > 120 ? shape.Substring(0, 120) + "…" : shape), e);
            }
    }

    static double Number(string s) => s.Trim() == "" ? 0 : double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
    static List<(double X, double Y)> Points(string text) { var n = SvgPath.Numbers(text); return Enumerable.Range(0, n.Length / 2).Select(i => (n[2 * i], n[2 * i + 1])).ToList(); }
    static double Turn(double degrees, double full = 360) => Math.Round(((degrees % full) + full) % full, 3) % full;
    static bool Filled(string colour) => colour != "" && colour != "none" && colour != "transparent";
    static int Colour(string text, int otherwise) => Regex.Match(text, "^#([0-9A-Fa-f]{2})([0-9A-Fa-f]{2})([0-9A-Fa-f]{2})$") is { Success: true } m
        ? Convert.ToInt32(m.Groups[3].Value + m.Groups[2].Value + m.Groups[1].Value, 16) : otherwise;

    /// <summary>Start and end for Altium, which draws anticlockwise with Y up.</summary>
    static (double Start, double End) Angles(SvgPath.Piece p) => p.Sweep > 0 ? (Turn(-p.Start - p.Sweep), Turn(-p.Start)) : (Turn(-p.Start), Turn(-p.Start - p.Sweep));

    // ---- symbol

    /// <summary>One of the separately drawn parts of a component, such as a single gate. Most components have one.</summary>
    sealed class Unit
    {
        readonly EasyEdaDrawing d;
        readonly double left, top; // EasyEDA's position of the symbol's origin
        readonly string body; // the shape that is the box around the component

        public Unit(EasyEdaDrawing d, object? drawing)
        {
            this.d = d;
            var shapes = drawing.List("shape").OfType<string>().Select(s => s.Split('~')).ToList();
            body = shapes.Where(a => a[0] == "R" && a.Length > 6).OrderByDescending(a => Math.Abs(Number(a[5]) * Number(a[6]))).Select(a => string.Join("~", a)).FirstOrDefault() ?? "";
            (left, top) = (Number(drawing.Text("head", "x")), Number(drawing.Text("head", "y")));
            var pins = shapes.Where(a => a[0] == "P" && a.Length > 5).Select(a => (X: Number(a[4]), Y: Number(a[5]))).ToList();
            if (pins.Count == 0) return;
            // Pins should be on Altium's 100 mil grid when the origin is; some are drawn on a finer one, so most of them have to do.
            static double Shift(IEnumerable<double> offsets) => offsets.GroupBy(o => Math.Round((o % 10 + 10) % 10, 3)).OrderByDescending(g => g.Count()).First().Key;
            (left, top) = (left + Shift(pins.Select(p => p.X - left)), top + Shift(pins.Select(p => p.Y - top)));
            if (d.Symbol.Pins.Count > 0) top = pins.Min(p => p.Y) + Math.Round(d.Symbol.Pins.Min(p => p.Y) / 100 - 3) * 10; // below the units before it
        }

        double X(double x) => Math.Round((x - left) * Mil, 4);
        double Y(double y) => Math.Round((top - y) * Mil, 4);

        void Lines(IEnumerable<SvgPath.Piece> pieces, string colour)
        {
            foreach (var p in pieces)
                if (p.Sweep == 0) d.Symbol.Lines.Add(new(X(p.X1), Y(p.Y1), X(p.X2), Y(p.Y2), Colour(colour, Maroon)));
                else { var (start, end) = Angles(p); d.Symbol.Arcs.Add(new(X(p.X), Y(p.Y), p.Radius * Mil, start, end, Colour(colour, Maroon))); }
        }

        void Shape(SvgPath path, string stroke, string fill)
        {
            if (!Filled(fill)) { Lines(path.Pieces, stroke); return; }
            foreach (var o in path.Outlines().Where(o => o.Count > 2)) d.Symbol.Polygons.Add(new(o.Select(p => (X(p.X), Y(p.Y))).ToList(), Colour(stroke, Maroon), Colour(fill, Maroon)));
        }

        static SvgPath Joined(string points, bool closed) => SvgPath.Parse("M" + string.Join(" ", SvgPath.Numbers(points).Select(n => n.ToString("R", CultureInfo.InvariantCulture))) + (closed ? "Z" : ""));

        public void Draw(string[] a)
        {
            switch (a[0])
            {
                case "P": AddPin(string.Join("~", a).Split(["^^"], StringSplitOptions.None).Select(p => p.Split('~')).ToArray()); break;
                case "R":
                    double x = Number(a[1]), y = Number(a[2]), w = Number(a[5]), h = Number(a[6]);
                    if (string.Join("~", a) == body && !Filled(a[10])) d.Symbol.Rectangles.Add(new(X(x), Y(y), X(x + w), Y(y + h), Colour(a[7], Maroon), Yellow));
                    else if (Filled(a[10])) d.Symbol.Rectangles.Add(new(X(x), Y(y), X(x + w), Y(y + h), Colour(a[7], Maroon), Colour(a[10], Yellow)));
                    else Lines(SvgPath.Parse(FormattableString.Invariant($"M{x} {y}h{w}v{h}h{-w}Z")).Pieces, a[7]);
                    break;
                case "E": Ellipse(Number(a[1]), Number(a[2]), Number(a[3]), Number(a[4]), a[5], a[8]); break;
                case "C": Ellipse(Number(a[1]), Number(a[2]), Number(a[3]), Number(a[3]), a[4], a[7]); break;
                case "PL": Shape(Joined(a[1], false), a[2], a[5]); break;
                case "PG": Shape(Joined(a[1], true), a[2], a[5]); break;
                case "PT": Shape(SvgPath.Parse(a[1]), a[2], a[5]); break;
                case "A": Shape(SvgPath.Parse(a[1]), a[3], a[6]); break;
                case "T": if (a.Length < 13 || a[11] != "comment" || a[12] != "") d.Warnings.Add(T("Text in the symbol was not copied.", "Chữ trong symbol không được chép sang.")); break;
                default: d.Warnings.Add(T("Skipped an unsupported shape in the symbol: ", "Bỏ qua hình chưa hỗ trợ trong symbol: ") + a[0] + "."); break;
            }
        }

        void Ellipse(double x, double y, double rx, double ry, string stroke, string fill)
        {
            if (rx == ry && !Filled(fill)) d.Symbol.Arcs.Add(new(X(x), Y(y), rx * Mil, 0, 360, Colour(stroke, Maroon)));
            else Shape(SvgPath.Parse(FormattableString.Invariant($"M{x - rx} {y}A{rx} {ry} 0 1 1 {x + rx} {y}A{rx} {ry} 0 1 1 {x - rx} {y}")), stroke, fill);
        }

        /// <summary>Settings, dot, line, name, number, inversion mark and clock mark.</summary>
        void AddPin(string[][] p)
        {
            double x = Number(p[0][4]), y = Number(p[0][5]);
            // The line starts at the outer end or at the body; the outer end is where the wire goes.
            var line = SvgPath.Parse(p[2][0]).Pieces;
            var (bodyX, bodyY) = line.Count == 0 ? (x, y) : Math.Abs(line[0].X1 - x) + Math.Abs(line[0].Y1 - y) < 0.01 ? (line[line.Count - 1].X2, line[line.Count - 1].Y2) : (line[0].X1, line[0].Y1);
            var length = Math.Sqrt((x - bodyX) * (x - bodyX) + (y - bodyY) * (y - bodyY));
            var turn = length > 0 ? Math.Atan2(bodyY - y, x - bodyX) * 180 / Math.PI : Number(p[0][6]);
            var number = p[4][4];
            if (d.Symbol.Pins.Any(o => o.Designator == number)) return; // power pins are repeated in every unit
            d.Symbol.Pins.Add(new(X(bodyX), Y(bodyY), Math.Round(length * Mil, 4), (int)Turn(Math.Round(turn / 90) * 90), number, p[3][4],
                p[0][2] switch { "1" => PinType.Input, "2" => PinType.Output, "3" => PinType.InputOutput, "4" => PinType.Power, _ => PinType.Passive }, p[3][0] != "0")
            { Inverted = p.Length > 5 && p[5][0] == "1", Clock = p.Length > 6 && p[6][0] == "1" });
        }
    }

    // ---- footprint

    static PcbLayer? Layer(string id) => id switch
    {
        "1" => PcbLayer.TopCopper, "2" => PcbLayer.BottomCopper, "3" => PcbLayer.TopOverlay, "4" => PcbLayer.BottomOverlay,
        "5" => PcbLayer.TopPaste, "7" => PcbLayer.TopSolder, "11" => PcbLayer.MultiLayer, "12" or "13" => PcbLayer.Assembly, _ => null,
    };

    void DrawFootprint(string[] a, double left, double top)
    {
        var f = Footprint!;
        double X(double x) => (x - left) * Mm;
        double Y(double y) => (top - y) * Mm;
        void Lines(IEnumerable<SvgPath.Piece> pieces, double width, PcbLayer layer)
        {
            foreach (var p in pieces)
                if (p.Sweep == 0) f.Tracks.Add(new(X(p.X1), Y(p.Y1), X(p.X2), Y(p.Y2), width, layer));
                else { var (start, end) = Angles(p); f.Arcs.Add(new(X(p.X), Y(p.Y), p.Radius * Mm, start, end, width, layer)); }
        }
        SvgPath Joined(string points) => SvgPath.Parse("M" + points);
        PcbLayer? Drawn(string id)
        {
            // Notes for EasyEDA itself: mechanical notes, body, leads and marks.
            if (Layer(id) is { } l and not PcbLayer.MultiLayer) return l;
            if (id is not ("15" or "19" or "99" or "100" or "101")) Warnings.Add(T($"Skipped a shape on layer {id} of the footprint.", $"Bỏ qua hình trên lớp {id} của footprint."));
            return null;
        }

        switch (a[0])
        {
            case "PAD": AddPad(a, X, Y); break;
            case "HOLE": var drill = 2 * Number(a[3]) * Mm; f.Pads.Add(new("", X(Number(a[1])), Y(Number(a[2])), drill, drill, true, 0, drill, false)); break;
            case "VIA": var size = Number(a[3]) * Mm; f.Pads.Add(new("", X(Number(a[1])), Y(Number(a[2])), size, size, true, 0, 2 * Number(a[5]) * Mm, true)); break;
            case "TRACK": if (Drawn(a[2]) is { } l1) Lines(Joined(a[4]).Pieces, Number(a[1]) * Mm, l1); break;
            case "ARC": if (Drawn(a[2]) is { } l2) Lines(SvgPath.Parse(a[4]).Pieces, Number(a[1]) * Mm, l2); break;
            case "CIRCLE": if (Drawn(a[5]) is { } l3) f.Arcs.Add(new(X(Number(a[1])), Y(Number(a[2])), Number(a[3]) * Mm, 0, 360, Number(a[4]) * Mm, l3)); break;
            case "RECT":
                if (Drawn(a[5]) is not { } l4) break;
                double x = Number(a[1]), y = Number(a[2]), w = Number(a[3]), h = Number(a[4]);
                var box = SvgPath.Parse(FormattableString.Invariant($"M{x} {y}h{w}v{h}h{-w}Z"));
                if (a.Length > 9 && Filled(a[9]) && l4 != PcbLayer.Assembly) f.Regions.Add(new(box.Outlines()[0].Select(p => (X(p.X), Y(p.Y))).ToList(), l4));
                else Lines(box.Pieces, a.Length > 8 ? Number(a[8]) * Mm : Outline, l4);
                break;
            case "SOLIDREGION":
                if (a[1] == "99") { Lines(SvgPath.Parse(a[3]).Pieces, Outline, PcbLayer.Assembly); break; } // the body
                if (a[4] == "npth") { Warnings.Add(T("The footprint has an unplated slot; add it in Altium.", "Footprint có rãnh khoét không mạ, hãy vẽ thêm trong Altium.")); break; }
                if (Drawn(a[1]) is not { } l5) break;
                if (a[4] != "solid") { Warnings.Add(T("The footprint has a cutout in copper or silkscreen that was not copied.", "Footprint có vùng khoét trong mảng đồng hoặc nét in không được chép sang.")); break; }
                if (l5 == PcbLayer.Assembly) Lines(SvgPath.Parse(a[3]).Pieces, Outline, l5);
                else f.Regions.AddRange(SvgPath.Parse(a[3]).Outlines().Where(o => o.Count > 2).Select(o => new PcbRegion(o.Select(p => (X(p.X), Y(p.Y))).ToList(), l5)));
                break;
            case "TEXT": if (a[12] != "none" && a[11] != "" && Drawn(a[7]) is { } l6) Lines(SvgPath.Parse(a[11]).Pieces, Number(a[4]) * Mm, l6); break;
            case "SVGNODE": AddModel(string.Join("~", a.Skip(1)), X, Y); break;
            default: Warnings.Add(T("Skipped an unsupported shape in the footprint: ", "Bỏ qua hình chưa hỗ trợ trong footprint: ") + a[0] + "."); break;
        }
    }

    void AddPad(string[] a, Func<double, double> X, Func<double, double> Y)
    {
        var f = Footprint!;
        double x = Number(a[2]), y = Number(a[3]), w = Number(a[4]), h = Number(a[5]), hole = 2 * Number(a[9]), turn = Number(a[11]);
        var round = a[1] is "OVAL" or "ELLIPSE";
        var points = Points(a[10]);
        static double Angle((double X, double Y) p, (double X, double Y) q) => Math.Atan2(p.Y - q.Y, q.X - p.X) * 180 / Math.PI;
        static double Distance((double X, double Y) p, (double X, double Y) q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));
        var layer = hole > 0 ? PcbLayer.MultiLayer : a[6] == "2" ? PcbLayer.BottomCopper : PcbLayer.TopCopper;

        // The corners show how the pad lies. An oval has the two ends of its middle line instead.
        switch (a[1])
        {
            case "RECT" when points.Count == 4:
                turn = Math.Abs(Distance(points[0], points[1]) - w) <= Math.Abs(Distance(points[1], points[2]) - w) ? Angle(points[0], points[1]) : Angle(points[1], points[2]);
                break;
            case "OVAL" when points.Count == 2 && Distance(points[0], points[1]) > 0.01:
                turn = Angle(points[0], points[1]) - (w >= h ? 0 : 90);
                break;
            case "ELLIPSE" when w != h: Warnings.Add(T($"Pad {a[8]} is an ellipse and was replaced by an oval.", $"Pad {a[8]} hình elip được thay bằng hình bầu dục.")); break;
            case "POLYGON":
                double x1 = points.Min(p => p.X), x2 = points.Max(p => p.X), y1 = points.Min(p => p.Y), y2 = points.Max(p => p.Y);
                var area = Math.Abs(points.Select((p, i) => (p, q: points[(i + 1) % points.Count])).Sum(e => e.p.X * e.q.Y - e.q.X * e.p.Y)) / 2;
                var inside = points.Select((p, i) => ToLine((x, y), p, points[(i + 1) % points.Count])).Min();
                if (area < 0.98 * (x2 - x1) * (y2 - y1) && hole == 0 && Contains(points, x, y) && inside > 0.2)
                {
                    // A round pad inside the shape carries the name; the shape itself is an area of copper, open in the mask and with paste.
                    (w, h, turn, round) = (2 * inside, 2 * inside, 0, true);
                    var shape = points.Select(p => (X(p.X), Y(p.Y))).ToList();
                    if (layer == PcbLayer.TopCopper) foreach (var l in new[] { layer, PcbLayer.TopSolder, PcbLayer.TopPaste }) f.Regions.Add(new(shape, l));
                    else f.Regions.Add(new(shape, layer));
                    Warnings.Add(T($"Pad {a[8]} has a special shape, made of a round pad and a copper area; please check it.", $"Pad {a[8]} có hình đặc biệt, gồm một pad tròn và một mảng đồng; hãy kiểm tra lại."));
                    break;
                }
                if (area < 0.98 * (x2 - x1) * (y2 - y1)) Warnings.Add(T($"Pad {a[8]} has a special shape and was replaced by a rectangle; please check it.", $"Pad {a[8]} có hình đặc biệt được thay bằng hình chữ nhật; hãy kiểm tra lại."));
                (x, y, w, h, turn) = ((x1 + x2) / 2, (y1 + y2) / 2, x2 - x1, y2 - y1, 0);
                break;
        }
        turn = Turn(turn, 180);

        double slot = 0, slotTurn = 0;
        if (hole > 0 && Number(a[13]) > hole + 0.01)
        {
            slot = Number(a[13]);
            var ends = Points(a[14]);
            slotTurn = Turn((ends.Count == 2 ? Angle(ends[0], ends[1]) : w >= h ? turn : turn + 90) - turn, 180);
        }
        f.Pads.Add(new(a[8], X(x), Y(y), w * Mm, h * Mm, round, turn, hole * Mm, hole > 0 && a[15] != "N")
        { Layer = layer, Slot = slot * Mm, SlotRotation = slotTurn });
    }

    static double ToLine((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, all = dx * dx + dy * dy, t = all == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / all));
        return Math.Sqrt(Math.Pow(p.X - a.X - t * dx, 2) + Math.Pow(p.Y - a.Y - t * dy, 2));
    }

    static bool Contains(List<(double X, double Y)> shape, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = shape.Count - 1; i < shape.Count; j = i++)
            if (shape[i].Y > y != shape[j].Y > y && x < (shape[j].X - shape[i].X) * (y - shape[i].Y) / (shape[j].Y - shape[i].Y) + shape[i].X) inside = !inside;
        return inside;
    }

    /// <summary>A via in a pad is part of it; without the pad's name Altium would see a short circuit.</summary>
    void NameVias()
    {
        var pads = Footprint!.Pads;
        for (var i = 0; i < pads.Count; i++)
        {
            if (pads[i] is not { Name: "", Plated: true } via) continue;
            var around = pads.FirstOrDefault(p =>
            {
                double c = Math.Cos(p.Rotation * Math.PI / 180), s = Math.Sin(p.Rotation * Math.PI / 180), dx = via.X - p.X, dy = via.Y - p.Y;
                return p.Name != "" && Math.Abs(c * dx + s * dy) <= p.Width / 2 && Math.Abs(c * dy - s * dx) <= p.Height / 2;
            });
            if (around != null) pads[i] = via with { Name = around.Name };
        }
    }

    // ---- 3D model

    void AddModel(string json, Func<double, double> X, Func<double, double> Y)
    {
        var node = Json.Parse(json, T("The 3D data from EasyEDA could not be understood.", "Không hiểu dữ liệu 3D của EasyEDA."));
        var a = node.At("attrs");
        if (a.Text("c_etype") != "outline3D" || a.Text("uuid") == "") return;
        if (ModelId != "") { Warnings.Add(T("The footprint has several 3D models; only the first was taken.", "Footprint có nhiều mô hình 3D, chỉ lấy mô hình đầu tiên.")); return; }
        ModelId = a.Text("uuid");
        modelName = a.Text("title");
        var turn = SvgPath.Numbers(a.Text("c_rotation").Replace(',', ' '));
        if (turn.Length == 3) modelTurn = turn;
        // The model's outline is drawn where the model belongs; c_origin is sometimes left from another drawing.
        var outline = node.List("childNodes").SelectMany(c => Points(c.Text("attrs", "points"))).ToList();
        if (outline.Count == 0) outline = Points(a.Text("c_origin"));
        if (outline.Count == 0) throw new FormatException("model position");
        (modelX, modelY) = (X((outline.Min(p => p.X) + outline.Max(p => p.X)) / 2), Y((outline.Min(p => p.Y) + outline.Max(p => p.Y)) / 2));
        modelZ = Number(a.Text("z")) * Mm;
    }

    /// <summary>
    /// Places the model on the footprint. EasyEDA gives the middle and the lowest point of the turned model, not its origin,
    /// so its corners are needed. They come from the same model as an OBJ mesh, which shares the origin of the STEP file.
    /// </summary>
    public void SetModel(byte[] step, string mesh)
    {
        double[] t = modelTurn.Select(d => d * Math.PI / 180).ToArray();
        var corners = Regex.Matches(mesh, @"^v\s+(\S+)\s+(\S+)\s+(\S+)", RegexOptions.Multiline).Cast<Match>().Select(m =>
        {
            double x = Number(m.Groups[1].Value), y = Number(m.Groups[2].Value), z = Number(m.Groups[3].Value);
            (y, z) = (y * Math.Cos(t[0]) - z * Math.Sin(t[0]), y * Math.Sin(t[0]) + z * Math.Cos(t[0]));
            (x, z) = (x * Math.Cos(t[1]) + z * Math.Sin(t[1]), z * Math.Cos(t[1]) - x * Math.Sin(t[1]));
            (x, y) = (x * Math.Cos(t[2]) - y * Math.Sin(t[2]), x * Math.Sin(t[2]) + y * Math.Cos(t[2]));
            return (X: x, Y: y, Z: z);
        }).ToList();
        if (corners.Count == 0) throw new FormatException("mesh");
        var low = corners.Min(c => c.Z);
        Footprint!.Height = Math.Max(0, corners.Max(c => c.Z) - low + modelZ);
        Footprint.Model = new((modelName != "" ? modelName : Footprint.Name) + ".step", step, Turn(modelTurn[0]), Turn(modelTurn[1]), Turn(modelTurn[2]),
            modelX - (corners.Min(c => c.X) + corners.Max(c => c.X)) / 2, modelY - (corners.Min(c => c.Y) + corners.Max(c => c.Y)) / 2, modelZ - low);
        if (modelTurn[0] % 360 != 0 || modelTurn[1] % 360 != 0) Warnings.Add(T("Check the orientation of the 3D model in Altium.", "Hãy kiểm tra hướng của mô hình 3D trong Altium."));
    }
}
