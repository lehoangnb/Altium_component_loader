using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using PartLoader.Core.Altium;

namespace PartLoader.Core;

/// <summary>A part in the library, with what is known about its origin.</summary>
public sealed class StoredPart
{
    public string Name { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
    /// <summary>Name of the symbol in the library; empty when the part has only a footprint.</summary>
    public string Symbol { get; set; } = "";
    /// <summary>Name of the footprint in the library, or empty.</summary>
    public string Footprint { get; set; } = "";
    public string ContentId { get; set; } = "";
    public DateTime Added { get; set; }
}

/// <summary>
/// The user's parts: one PartLoader.SchLib and one PartLoader.PcbLib for all of them. PartLoader.json only adds where a
/// part came from; the libraries decide what exists, because the user edits them in Altium. Parts are only ever added.
/// </summary>
public sealed class PartStore(string root)
{
    const string FileName = "PartLoader";
    public string Root { get; } = root;
    public string SchLibPath => Path.Combine(Root, FileName + ".SchLib");
    public string PcbLibPath => Path.Combine(Root, FileName + ".PcbLib");
    string IndexPath => Path.Combine(Root, FileName + ".json");

    /// <summary>Altium scripts and links are only reliable with plain paths.</summary>
    public static bool IsUsablePath(string path) => Regex.IsMatch(path, @"^[A-Za-z]:\\[ -~]+$") && path.IndexOfAny(['|', '\'', '"', '%']) < 0;

    /// <summary>All symbols in the library, and the parts that have only a footprint, newest first.</summary>
    public List<StoredPart> List()
    {
        var known = ReadIndex();
        var symbols = File.Exists(SchLibPath) ? SchLib.Read(File.ReadAllBytes(SchLibPath)) : [];
        return symbols.Select(s => known.LastOrDefault(p => p.Symbol.Equals(s.Name, StringComparison.OrdinalIgnoreCase))
                ?? new StoredPart { Name = s.Name, Symbol = s.Name, Footprint = s.Footprint, Description = s.Description })
            .Concat(known.Where(p => p.Symbol == "" && File.Exists(PcbLibPath)))
            .OrderByDescending(p => p.Added).ToList();
    }

    /// <summary>A part of this name that is in the library already.</summary>
    public StoredPart? Find(PartFiles files)
    {
        var same = List().Where(p => p.Name.Equals(files.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        return same.FirstOrDefault(p => p.ContentId == files.ContentId) ?? same.FirstOrDefault();
    }

    /// <summary>Adds the part, or returns the one in the library when this very download was added before.</summary>
    public StoredPart Save(PartFiles files)
    {
        if (!IsUsablePath(Root)) throw new PartException("Thư mục thư viện không được có dấu tiếng Việt hoặc ký tự đặc biệt: " + Root);
        Directory.CreateDirectory(Root);
        if (Find(files) is { } old && old.ContentId == files.ContentId) return old;

        // The footprints come first, so that a symbol is never without the footprint it names.
        var footprints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (files.PcbLib != null) footprints = Update(PcbLibPath, now => PcbLib.Merge(now, files.PcbLib));
        var (symbol, footprint) = ("", footprints.Values.FirstOrDefault() ?? "");
        if (files.SchLib != null)
        {
            var symbols = Update(SchLibPath, now => SchLib.Merge(now, files.SchLib, files.PcbLib == null ? null : PcbLibPath, footprints));
            symbol = symbols.TryGetValue(files.Name, out var s) ? s : symbols.Values.First();
            footprint = SchLib.Read(files.SchLib).FirstOrDefault(x => symbols[x.Name] == symbol)?.Footprint is { } f && footprints.TryGetValue(f, out var renamed) ? renamed : footprint;
        }

        var part = new StoredPart
        {
            Name = files.Name, Manufacturer = files.Manufacturer, Description = files.Description, Source = files.Source,
            Symbol = symbol, Footprint = footprint, ContentId = files.ContentId, Added = DateTime.UtcNow,
        };
        Replace(IndexPath, new UTF8Encoding(false).GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(ReadIndex().Append(part))));
        return part;
    }

    static Dictionary<string, string> Update(string file, Func<byte[]?, (byte[], Dictionary<string, string>)> change)
    {
        var (content, names) = change(File.Exists(file) ? File.ReadAllBytes(file) : null);
        Replace(file, content);
        return names;
    }

    /// <summary>Exchanges the file in one step and keeps the one before as .bak.</summary>
    static void Replace(string file, byte[] content)
    {
        var work = file + ".new";
        try
        {
            File.WriteAllBytes(work, content);
            if (File.Exists(file)) File.Replace(work, file, file + ".bak"); else File.Move(work, file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PartException($"Không ghi được {file}.\nNếu thư viện này đang mở trong Altium, hãy lưu và đóng nó rồi thử lại.", e);
        }
        finally { if (File.Exists(work)) File.Delete(work); }
    }

    List<StoredPart> ReadIndex()
    {
        try { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<StoredPart>>(File.ReadAllText(IndexPath)) ?? []; }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Puts right what an earlier version wrote wrongly; see <see cref="PcbLib.Repair"/>. Returns whether the library changed.</summary>
    public bool Repair()
    {
        if (!File.Exists(PcbLibPath) || PcbLib.Repair(File.ReadAllBytes(PcbLibPath)) is not { } better) return false;
        Replace(PcbLibPath, better);
        return true;
    }

    /// <summary>
    /// Version 1.0 kept every part in a folder of its own. Copies those parts into a library that does not exist yet and
    /// leaves the folders alone, because schematics may refer to them. Returns the number of parts.
    /// </summary>
    public int AdoptFolders()
    {
        if (!Directory.Exists(Root) || File.Exists(IndexPath) || File.Exists(SchLibPath) || File.Exists(PcbLibPath)) return 0;
        var count = 0;
        foreach (var folder in Directory.GetDirectories(Root).Where(d => File.Exists(Path.Combine(d, "part.json"))).OrderBy(Directory.GetCreationTimeUtc))
        {
            byte[]? Library(string extension) => Path.Combine(folder, Path.GetFileName(folder) + extension) is var f && File.Exists(f) ? File.ReadAllBytes(f) : null;
            try
            {
                var info = new JavaScriptSerializer().Deserialize<StoredPart>(File.ReadAllText(Path.Combine(folder, "part.json")));
                var (sch, pcb) = (Library(".SchLib"), Library(".PcbLib"));
                if (info == null || (sch == null && pcb == null)) continue;
                Save(new PartFiles(info.Name, info.Source, sch, pcb, info.ContentId) { Manufacturer = info.Manufacturer, Description = info.Description });
                count++;
            }
            catch (Exception e) when (e is PartException or IOException or ArgumentException or InvalidOperationException) { } // a damaged one stays where it is
        }
        return count;
    }
}
