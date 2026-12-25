using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using PartLoader.Core.Altium;
using PartLoader.Core.Sources;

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
/// part came from; the libraries decide what exists, because the user edits them in Altium. Parts that are not being added
/// or removed are never touched.
/// </summary>
public sealed class PartStore(string root)
{
    const string FileName = "PartLoader";
    public string Root { get; } = root;
    public string SchLibPath => Path.Combine(Root, FileName + ".SchLib");
    public string PcbLibPath => Path.Combine(Root, FileName + ".PcbLib");
    /// <summary>The library files that exist.</summary>
    public string[] Libraries => new[] { SchLibPath, PcbLibPath }.Where(File.Exists).ToArray();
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
        Prepare();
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
        WriteIndex(ReadIndex().Append(part));
        return part;
    }

    /// <summary>
    /// Adds parts from the libraries of older loaders, which stay as they are. One whose name is taken gets a new name.
    /// All go in at once, because the library is written anew for every change.
    /// </summary>
    public List<StoredPart> Import(IReadOnlyCollection<OldPart> parts)
    {
        if (parts.Count == 0) return [];
        Prepare();
        var files = parts.GroupBy(p => (p.SchLib, p.PcbLib)).Select(g =>
        {
            var symbols = new HashSet<string>(g.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            var sch = File.ReadAllBytes(g.Key.SchLib);
            var wanted = new HashSet<string>(SchLib.Links(sch).Where(l => symbols.Contains(l.Symbol)).Select(l => PcbLib.SafeName(l.Footprint)), StringComparer.OrdinalIgnoreCase);
            return (Parts: g.ToList(), Symbols: symbols, Sch: sch, Footprints: wanted, Pcb: g.Key.PcbLib is { } f ? File.ReadAllBytes(f) : null);
        }).OrderBy(f => f.Pcb == null).ToList(); // those with footprints first, so that their names below have the same positions

        List<Dictionary<string, string>> footprints = [], names = [];
        if (files[0].Pcb != null)
            Update(PcbLibPath, now => { (var file, footprints) = PcbLib.Merge(now, files.Where(f => f.Pcb != null).Select(f => (f.Pcb!, new Func<string, bool>(n => f.Footprints.Contains(PcbLib.SafeName(n)))))); return file; });
        while (footprints.Count < files.Count) footprints.Add([]);
        Update(SchLibPath, now => { (var file, names) = SchLib.Merge(now, files.Select((f, i) => (f.Sch, new Func<string, bool>(f.Symbols.Contains), (IReadOnlyDictionary<string, string>)footprints[i])), PcbLibPath); return file; });

        var added = files.SelectMany((f, i) => f.Parts.Select(p => new StoredPart
        {
            Name = p.Name, Manufacturer = p.Manufacturer, Description = p.Description, Source = p.Source, Added = DateTime.UtcNow,
            Symbol = names[i][p.Name], Footprint = footprints[i].TryGetValue(p.Footprint, out var footprint) ? footprint : "",
        })).ToList();
        WriteIndex(ReadIndex().Concat(added));
        return added;
    }

    /// <summary>Removes the parts, with the footprints and 3D models that no other part uses.</summary>
    public void Remove(IReadOnlyCollection<StoredPart> parts)
    {
        var symbols = new HashSet<string>(parts.Select(p => p.Symbol).Where(s => s != ""), StringComparer.OrdinalIgnoreCase);
        bool Goes(StoredPart p) => p.Symbol != "" ? symbols.Contains(p.Symbol) : parts.Any(x => x.Symbol == "" && x.Name == p.Name && x.Footprint == p.Footprint);
        // Before the first file is changed, so that a library in use does not leave half of the work done.
        foreach (var file in new[] { SchLibPath, PcbLibPath, IndexPath }.Where(File.Exists))
            try { using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw NotWritable(file, e); }

        var index = ReadIndex();
        var links = File.Exists(SchLibPath) ? SchLib.Links(File.ReadAllBytes(SchLibPath)) : [];
        // A link to some other library says nothing about the footprint of that name in this one.
        var unused = new HashSet<string>(links.Where(l => symbols.Contains(l.Symbol) && (l.Library == "" || Path.GetFileName(l.Library).Equals(Path.GetFileName(PcbLibPath), StringComparison.OrdinalIgnoreCase))).Select(l => l.Footprint)
            .Concat(parts.Where(p => p.Symbol == "").Select(p => p.Footprint)), StringComparer.OrdinalIgnoreCase);
        unused.ExceptWith(links.Where(l => !symbols.Contains(l.Symbol)).Select(l => l.Footprint));
        unused.ExceptWith(index.Where(p => p.Symbol == "" && !Goes(p)).Select(p => p.Footprint));

        if (symbols.Count > 0 && File.Exists(SchLibPath)) Update(SchLibPath, now => SchLib.Remove(now!, symbols));
        if (unused.Count > 0 && File.Exists(PcbLibPath)) Update(PcbLibPath, now => PcbLib.Remove(now!, unused));
        WriteIndex(index.Where(p => !Goes(p)));
    }

    /// <summary>Makes the library files that are missing, without any part, so that Altium can list them from the start.</summary>
    public void Create()
    {
        Prepare();
        if (!File.Exists(PcbLibPath)) Replace(PcbLibPath, PcbLib.WriteEmpty());
        if (!File.Exists(SchLibPath)) Replace(SchLibPath, SchLib.WriteEmpty());
    }

    void Prepare()
    {
        if (!IsUsablePath(Root)) throw new PartException(T("The library folder must not have accented letters or special characters: ", "Thư mục thư viện không được có dấu tiếng Việt hoặc ký tự đặc biệt: ") + Root);
        Directory.CreateDirectory(Root);
    }

    void WriteIndex(IEnumerable<StoredPart> parts) => Replace(IndexPath, new UTF8Encoding(false).GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(parts)));

    static void Update(string file, Func<byte[]?, byte[]> change) => Replace(file, change(File.Exists(file) ? File.ReadAllBytes(file) : null));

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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw NotWritable(file, e); }
        finally { if (File.Exists(work)) File.Delete(work); }
    }

    static PartException NotWritable(string file, Exception e) => new(T($"Could not write {file}.\nIf this library is open in Altium, save and close it, then try again.", $"Không ghi được {file}.\nNếu thư viện này đang mở trong Altium, hãy lưu và đóng nó rồi thử lại."), e);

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
    /// Version 1.0 kept every part in a folder of its own. Copies those parts into a library that has none yet and
    /// leaves the folders alone, because schematics may refer to them. Returns the number of parts.
    /// </summary>
    public int AdoptFolders()
    {
        if (!Directory.Exists(Root) || File.Exists(IndexPath)) return 0;
        if (File.Exists(SchLibPath) && SchLib.Names(File.ReadAllBytes(SchLibPath)).Count > 0) return 0;
        if (File.Exists(PcbLibPath) && PcbLib.Read(File.ReadAllBytes(PcbLibPath)).Count > 0) return 0;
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
