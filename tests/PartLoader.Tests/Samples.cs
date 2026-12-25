using System.IO.Compression;
using System.Text;
using PartLoader.Core;
using PartLoader.Core.Altium;
using PartLoader.Core.Sources;

namespace PartLoader.Tests;

/// <summary>Parts made up for the tests, and a folder that is deleted afterwards.</summary>
static class Samples
{
    public static readonly string DrawingText = File.ReadAllText("drawing.txt");
    public static readonly byte[] Step = Encoding.ASCII.GetBytes("ISO-10303-21;\nHEADER;\nENDSEC;\nEND-ISO-10303-21;\n");

    public static SamacSysDrawing Drawing(bool with3D = true)
    {
        var d = SamacSysDrawing.Parse(DrawingText);
        if (with3D) d.Footprint!.Model = d.Model! with { Step = Step };
        return d;
    }
    public static byte[] SchLibFile() => SchLib.Write(Drawing().Symbol!, @"C:\Users\Supplier\somewhere\other.PcbLib");
    public static byte[] PcbLibFile() => PcbLib.Write(Drawing().Footprint!);
    public static PartFiles Files(string name = "TEST-IC/8", string id = "1") => new(name, "SnapEDA", SchLibFile(), PcbLibFile(), id);

    public static byte[] IntLibFile(bool packed)
    {
        byte[] Pack(byte[] b)
        {
            if (!packed) return new byte[] { 0 }.Concat(b).ToArray();
            using var m = new MemoryStream(); m.Write([2, 0x78, 0x9C], 0, 3);
            using (var z = new DeflateStream(m, CompressionLevel.Fastest, true)) z.Write(b, 0, b.Length);
            m.Write([0, 0, 0, 0], 0, 4); // the check value is not looked at
            return m.ToArray();
        }
        var root = new CompoundStorage();
        root.Folder("SchLib").Streams["0.schlib"] = Pack(SchLibFile());
        root.Folder("PCBLib").Streams["0.pcblib"] = Pack(PcbLibFile());
        return CompoundFile.Write(root);
    }

    public static string Zip(string path, params (string Name, byte[] Data)[] files)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, data) in files) { using var s = zip.CreateEntry(name).Open(); s.Write(data, 0, data.Length); }
        return path;
    }
}

public abstract class WithFolder : IDisposable
{
    protected string Folder { get; } = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "PartLoader.Tests", Guid.NewGuid().ToString("N"))).FullName;
    protected string At(string name) => Path.Combine(Folder, name);
    public void Dispose() => Directory.Delete(Folder, true);
}
