namespace PartLoader.Core;

// A part as drawn, independent of where it came from and of Altium's file formats.
// Symbol units are mils, footprint units are millimetres, angles are degrees anticlockwise.

/// <summary>Electrical types with the numbers Altium uses.</summary>
public enum PinType { Input = 0, InputOutput = 1, Output = 2, OpenCollector = 3, Passive = 4, HiZ = 5, OpenEmitter = 6, Power = 7 }

/// <summary>X, Y is where the pin meets the body; Rotation 0 points right, 180 left.</summary>
public sealed record SymbolPin(double X, double Y, double Length, int Rotation, string Designator, string Name, PinType Type, bool ShowName)
{
    /// <summary>Drawn with the circle of an inverted signal.</summary>
    public bool Inverted { get; init; }
    /// <summary>Drawn with the triangle of a clock input.</summary>
    public bool Clock { get; init; }
}

/// <summary>Colours are 0xBBGGRR, as in Altium files.</summary>
public sealed record SymbolLine(double X1, double Y1, double X2, double Y2, int Color);
public sealed record SymbolArc(double X, double Y, double Radius, double Start, double End, int Color);
public sealed record SymbolRectangle(double X1, double Y1, double X2, double Y2, int Color, int Fill);
/// <summary>A filled shape.</summary>
public sealed record SymbolPolygon(IReadOnlyList<(double X, double Y)> Points, int Color, int Fill);

public sealed class Symbol
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Prefix { get; set; } = "U";
    public List<SymbolPin> Pins { get; } = [];
    public List<SymbolLine> Lines { get; } = [];
    public List<SymbolArc> Arcs { get; } = [];
    public List<SymbolRectangle> Rectangles { get; } = [];
    public List<SymbolPolygon> Polygons { get; } = [];
    public List<KeyValuePair<string, string>> Parameters { get; } = [];
    /// <summary>Name of the footprint this symbol uses, or empty.</summary>
    public string Footprint { get; set; } = "";
    /// <summary>Pin to pad pairs that differ from "pin n is pad n".</summary>
    public List<KeyValuePair<string, string>> PinMap { get; } = [];
}

/// <summary>Layer numbers used in Altium footprints.</summary>
public enum PcbLayer : byte { TopCopper = 1, BottomCopper = 32, TopOverlay = 33, BottomOverlay = 34, TopPaste = 35, TopSolder = 37, Assembly = 69, Courtyard = 71, MultiLayer = 74 }

/// <summary>A pad with a hole goes through the board; without one it lies on the top layer.</summary>
public sealed record Pad(string Name, double X, double Y, double Width, double Height, bool Round, double Rotation, double Hole, bool Plated)
{
    public PcbLayer Layer { get; init; } = Hole > 0 ? PcbLayer.MultiLayer : PcbLayer.TopCopper;
    /// <summary>Length of a slot from end to end, or 0 for a round hole; Hole is then the width.</summary>
    public double Slot { get; init; }
    /// <summary>Direction of the slot, relative to the pad.</summary>
    public double SlotRotation { get; init; }
}
public sealed record Track(double X1, double Y1, double X2, double Y2, double Width, PcbLayer Layer);
public sealed record PcbArc(double X, double Y, double Radius, double Start, double End, double Width, PcbLayer Layer);
/// <summary>A filled area.</summary>
public sealed record PcbRegion(IReadOnlyList<(double X, double Y)> Points, PcbLayer Layer);
public sealed record Model3D(string Name, byte[] Step, double RotX, double RotY, double RotZ, double X, double Y, double Z);

public sealed class Footprint
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<Pad> Pads { get; } = [];
    public List<Track> Tracks { get; } = [];
    public List<PcbArc> Arcs { get; } = [];
    public List<PcbRegion> Regions { get; } = [];
    public Model3D? Model { get; set; }
    /// <summary>Overall height in millimetres; 0 when unknown.</summary>
    public double Height { get; set; }
    /// <summary>True for a footprint read from a file that has a 3D body.</summary>
    public bool Has3D { get; set; }
}

/// <summary>An error whose message is meant for the user.</summary>
public sealed class PartException(string message, Exception? inner = null) : Exception(message, inner);
