using System.Globalization;
using System.Text.RegularExpressions;
using PartLoader.Core.Altium;

namespace PartLoader.Core.Sources;

/// <summary>
/// The drawing of a part as Component Search Engine sends it to Altium: the part name, then one command per line
/// with arguments separated by ", ". Symbols are in mils and footprints in millimetres.
/// </summary>
public sealed class SamacSysDrawing
{
    const int Black = 0, Blue = 0xFF0000, Maroon = 0x000080, Yellow = 0xB0FFFF;

    public string Name { get; private set; } = "";
    public Symbol? Symbol { get; private set; }
    public Footprint? Footprint { get; private set; }
    /// <summary>Position of the 3D model, whose content has to be downloaded separately.</summary>
    public Model3D? Model { get; private set; }
    public List<string> Warnings { get; } = [];

    public static SamacSysDrawing Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var d = new SamacSysDrawing { Name = lines[0].Trim() };
        foreach (var line in lines.Skip(1).Select(l => l.Trim()).Where(l => l != ""))
            // The space after the last comma belongs to the separator: "Name, " has an empty text at its end.
            try { d.Run((line.EndsWith(",", StringComparison.Ordinal) ? line + " " : line).Split([", "], StringSplitOptions.None)); }
            catch (Exception e) when (e is FormatException or OverflowException or IndexOutOfRangeException or ArgumentOutOfRangeException)
            {
                // A pad or pin left out would give a wrong part without anyone noticing.
                throw new PartException(T("The part data received could not be understood: ", "Không hiểu dữ liệu linh kiện nhận được: ") + line, e);
            }
        if (d.Symbol == null && d.Footprint == null) throw new PartException(T("The data received has no symbol and footprint.", "Dữ liệu nhận được không có symbol và footprint."));
        if (d.Footprint != null && d.Symbol?.Parameters.FirstOrDefault(p => p.Key == "Height").Value is { } height
            && Regex.Match(height, @"^\s*([\d.]+)\s*mm") is { Success: true } m) d.Footprint.Height = Number(m.Groups[1].Value);
        return d;
    }

    void Run(string[] a)
    {
        double N(int i) => Number(a[i]);
        // Text may contain the separator, so it is whatever lies between the arguments around it.
        string Rest(int first, int after = 0) => string.Join(", ", a.Skip(first).Take(a.Length - first - after));
        Symbol S() => Symbol ?? throw new FormatException("no symbol yet");
        Footprint F() => Footprint ?? throw new FormatException("no footprint yet");

        switch (a[0])
        {
            case "CreateFootprintInLib": Footprint = new() { Name = PcbLib.SafeName(a[1]), Description = Rest(2) }; break;
            case "CreateRectangularSMD": AddPad(false, false); break;
            case "CreateRoundedSMD" or "CreateRoundedRectangularSMD": AddPad(true, false); break; // corners are rounded all the way
            case "CreateRectangularPTH": AddPad(false, true); break;
            case "CreateRoundedPTH": AddPad(true, true); break;
            case "CreateCourtyardLine": AddTrack(PcbLayer.Courtyard); break;
            case "CreateAssemblyLine": AddTrack(PcbLayer.Assembly); break;
            case "CreateSilkscreenLine": AddTrack(PcbLayer.TopOverlay); break;
            case "CreateCourtyardCircle": F().Arcs.Add(new(N(1), N(2), N(3), 0, 360, N(4), PcbLayer.Courtyard)); break;
            case "CreateAssemblyCircle": F().Arcs.Add(new(N(1), N(2), N(3), 0, 360, N(4), PcbLayer.Assembly)); break;
            case "CreateSilkscreenCircle": F().Arcs.Add(new(N(1), N(2), N(3), 0, 360, N(4), PcbLayer.TopOverlay)); break;
            case "CreateAssemblyArc": F().Arcs.Add(new(N(1), N(2), N(3), N(4), N(5), N(6), PcbLayer.Assembly)); break;
            case "CreateSilkscreenArc": F().Arcs.Add(new(N(1), N(2), N(3), N(4), N(5), N(6), PcbLayer.TopOverlay)); break;
            case "AssignSTEPmodel": Model = new(a[1], [], N(2), N(3), N(4), N(5), N(6), N(7)); break;

            case "CreateComponentInLib": Symbol = new() { Name = a[1], Description = Rest(2, 1), Prefix = a[a.Length - 1] }; break;
            case "CreateLeftPin": AddPin(180); break;
            case "CreateRightPin": AddPin(0); break;
            case "CreateTopPin": AddPin(90); break;
            case "CreateBottomPin": AddPin(270); break;
            case "DrawLine": S().Lines.Add(new(N(1), N(2), N(3), N(4), Black)); break;
            case "DrawLine2": S().Lines.Add(new(N(1), N(2), N(3), N(4), Blue)); break;
            case "DrawCircle": S().Arcs.Add(new(N(1), N(2), N(3), 0, 360, Black)); break;
            case "DrawCircle2": S().Arcs.Add(new(N(1), N(2), N(3), 0, 360, Blue)); break;
            case "DrawArc": S().Arcs.Add(new(N(1), N(2), N(5), N(3), N(4), Black)); break;
            case "DrawArc2": S().Arcs.Add(new(N(1), N(2), N(5), N(3), N(4), Blue)); break;
            case "DrawRectangle": S().Rectangles.Add(new(N(1), N(2), N(3), N(4), Maroon, Yellow)); break;
            case "AddParameter": S().Parameters.Add(new(a[1], Rest(2))); break;
            case "AssignFootprint":
                S().Footprint = PcbLib.SafeName(a[1]);
                foreach (Match m in Regex.Matches(Rest(2), @"\(([^:()]+):([^()]+)\)"))
                    if (m.Groups[1].Value != m.Groups[2].Value) S().PinMap.Add(new(m.Groups[1].Value, m.Groups[2].Value));
                break;
            case "FinaliseComponentInLib": break;
            default:
                if (Regex.IsMatch(a[0], "^(Create|Draw|Add|Assign)[A-Za-z0-9]*$")) Warnings.Add(T("Skipped an unsupported drawing command: ", "Bỏ qua lệnh vẽ chưa hỗ trợ: ") + a[0]);
                break;
        }

        // x, y, length, width, hole, name, plated, rotation
        void AddPad(bool round, bool hole) => F().Pads.Add(new(a[6], N(1), N(2), N(3), N(4), round, N(8), hole ? N(5) : 0, hole && Truth(a[7])));
        void AddTrack(PcbLayer layer) => F().Tracks.Add(new(N(1), N(2), N(3), N(4), N(5), layer));
        // x, y, designator, name, length, type, show name
        void AddPin(int rotation) => S().Pins.Add(new(N(1), N(2), Number(a[a.Length - 3]), rotation, a[3], Rest(4, 3), (PinType)(int)Number(a[a.Length - 2]), Truth(a[a.Length - 1])));
    }

    static double Number(string s) => double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
    static bool Truth(string s) => bool.TryParse(s.Trim(), out var b) ? b : Number(s) != 0;
}
