namespace PartLoader.Core.Altium;

/// <summary>Integrated libraries: a compound file with whole .SchLib and .PcbLib files packed inside.</summary>
public static class IntLib
{
    public static (byte[]? SchLib, byte[]? PcbLib) Extract(byte[] file)
    {
        var root = CompoundFile.Read(file);
        return (First(root, "SchLib"), First(root, "PCBLib"));
    }

    static byte[]? First(CompoundStorage root, string folder)
    {
        if (!root.Storages.TryGetValue(folder, out var s) || s.Streams.Count == 0) return null;
        var data = s.Streams.First().Value;
        // The first byte tells how the rest is stored: 2 is zlib, 0 is plain.
        return data[0] == 2 ? Binary.Inflate(data, 1) : data.Skip(1).ToArray();
    }
}
