using System.IO.Compression;
using System.Text.RegularExpressions;
using PartLoader.Core.Altium;

namespace PartLoader.Core.Sources;

/// <summary>What an .epw file, found in SamacSys downloads, says about the part to fetch.</summary>
public sealed record SamacSysTicket(string? PartId, string? PartNumber, string Partner);

/// <summary>Files the user downloaded: .IntLib, .SchLib, .PcbLib or .epw, alone or in a ZIP.</summary>
public static class LibraryFile
{
    static readonly string[] Libraries = [".intlib", ".schlib", ".pcblib"];
    public static string DialogFilter => T("Downloaded parts|*.zip;*.IntLib;*.SchLib;*.PcbLib;*.epw", "Linh kiện tải về|*.zip;*.IntLib;*.SchLib;*.PcbLib;*.epw");

    static string Extension(string name) => Path.GetExtension(name).ToLowerInvariant();

    /// <summary>True for a finished download holding an Altium library. Never throws.</summary>
    public static bool HasLibrary(string file)
    {
        try
        {
            if (Extension(file) == ".intlib") { using (File.OpenRead(file)) return true; }
            if (Extension(file) != ".zip") return false;
            using var zip = ZipFile.OpenRead(file);
            return zip.Entries.Any(e => Libraries.Contains(Extension(e.Name))) && zip.Entries.All(e => Extension(e.Name) != ".epw");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The ticket inside a SamacSys download, or null when the file is something else.</summary>
    public static SamacSysTicket? ReadTicket(string file)
    {
        if (Extension(file) == ".epw") return ParseTicket(File.ReadAllText(file));
        if (Extension(file) != ".zip") return null;
        using var zip = OpenZip(file);
        var entry = zip.Entries.FirstOrDefault(e => Extension(e.Name) == ".epw");
        if (entry == null) return null;
        using var reader = new StreamReader(entry.Open());
        return ParseTicket(reader.ReadToEnd());
    }

    public static SamacSysTicket ParseTicket(string text)
    {
        var lines = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).ToArray();
        string? Field(params string[] keys) => keys.Select(k => lines.FirstOrDefault(l => l.StartsWith(k + "=", StringComparison.Ordinal))?.Substring(k.Length + 1)).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        return new(Regex.IsMatch(lines[0], @"^\d+$") ? lines[0] : null, Field("mpn", "p"), Field("pna", "w") ?? SamacSysClient.DefaultPartner);
    }

    public static PartFiles Read(string file, string source = "SnapEDA")
    {
        byte[]? sch = null, pcb = null;
        void Take(string name, Func<byte[]> content)
        {
            switch (Extension(name))
            {
                case ".intlib": var (s, p) = IntLib.Extract(content()); sch ??= s; pcb ??= p; break;
                case ".schlib": sch ??= content(); break;
                case ".pcblib": pcb ??= content(); break;
            }
        }
        if (Extension(file) == ".zip")
        {
            using var zip = OpenZip(file);
            foreach (var e in zip.Entries.OrderBy(e => Extension(e.Name) == ".intlib" ? 0 : 1))
                Take(e.Name, () => { using var stream = e.Open(); return Binary.ReadAll(stream); });
            if (sch == null && pcb == null)
                throw new PartException(zip.Entries.Any(e => Extension(e.Name) == ".lia")
                    ? T("This file is in the old P-CAD format (.lia). Drag the .lia file into Altium to convert it.", "File này ở định dạng P-CAD cũ (.lia). Hãy kéo file .lia vào Altium để chuyển đổi.")
                    : T("The ZIP file has no Altium library. On SnapEDA, choose the Altium format when downloading.", "File ZIP không có thư viện Altium. Trên SnapEDA, hãy chọn định dạng Altium khi tải."));
        }
        else Take(file, () => File.ReadAllBytes(file));
        if (sch == null && pcb == null) throw new PartException(T("The file has no Altium library.", "File không có thư viện Altium."));

        // Reading them now refuses a damaged file before anything is stored.
        var symbols = sch == null ? [] : SchLib.Read(sch);
        if (sch != null && symbols.Count == 0) throw new PartException(T("The symbol library is empty.", "Thư viện symbol trống."));
        if (pcb != null) PcbLib.Read(pcb);

        // "NE555DR (1).zip" is the browser's name for a second download.
        var name = Regex.Replace(Path.GetFileNameWithoutExtension(file), @"\s*\(\d+\)$", "");
        var symbol = symbols.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? symbols.FirstOrDefault();
        string Parameter(string key) => symbol?.Parameters.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value ?? "";
        return new PartFiles(name, source, sch, pcb, PartFiles.Id(sch, pcb))
        {
            Manufacturer = Parameter("MF") is { Length: > 0 } mf ? mf : Parameter("MANUFACTURER"),
            Description = symbol?.Description.Trim() ?? "",
            Warnings = symbols.Count > 1 ? [T($"The library has {symbols.Count} symbols; PartLoader uses {symbol!.Name}.", $"Thư viện có {symbols.Count} symbol; Loader dùng {symbol!.Name}.")] : [],
        };
    }

    static ZipArchive OpenZip(string file)
    {
        try { return ZipFile.OpenRead(file); }
        catch (InvalidDataException e) { throw new PartException(T("The ZIP file is damaged or not fully downloaded.", "File ZIP bị hỏng hoặc chưa tải xong."), e); }
    }
}
