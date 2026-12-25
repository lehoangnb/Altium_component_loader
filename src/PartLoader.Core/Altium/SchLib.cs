using System.Globalization;
using System.Text;

namespace PartLoader.Core.Altium;

/// <summary>
/// Schematic libraries. Each symbol is a storage holding a "Data" stream of records:
/// three bytes of length, one byte telling text (0) from binary (1, only pins), then the record.
/// Lengths are in units of 10 mil; keys ending in _Frac hold hundred-thousandths of a unit.
/// </summary>
public static class SchLib
{
    const string Component = "1", PinRecord = "2", Polyline = "6", Polygon = "7", Arc = "12", Line = "13", Rectangle = "14",
        Designator = "34", Parameter = "41", ModelList = "44", Model = "45", PinMapList = "46", PinMapItem = "47", ModelEnd = "48";
    const int TextColor = 0x800000;

    // ---- writing

    /// <param name="footprintLibrary">Full path the symbol's footprint link will point to.</param>
    public static byte[] Write(Symbol symbol, string? footprintLibrary)
    {
        var file = Empty();
        var data = new CompoundStorage();
        data.Streams["Data"] = Join(Records(symbol, footprintLibrary));
        AddSymbol(file, symbol.Name, data);
        return CompoundFile.Write(file);
    }

    /// <summary>A library without any symbol.</summary>
    public static byte[] WriteEmpty()
    {
        var file = Empty();
        file.Streams["FileHeader"] = Text(Single(file.Streams["FileHeader"]).Set("CompCount", 0));
        return CompoundFile.Write(file);
    }

    static CompoundStorage Empty()
    {
        var file = new CompoundStorage();
        file.Streams["FileHeader"] = Text(new AltiumRecord()
            .Set("HEADER", "Protel for Windows - Schematic Library Editor Binary File Version 5.0")
            .Set("Weight", 0).Set("MinorVersion", 2).Set("UniqueID", UniqueId())
            .Set("FontIdCount", 1).Set("Size1", 10).Set("FontName1", "Times New Roman")
            .Set("UseMBCS", "T").Set("IsBOC", "T").Set("SheetStyle", 9).Set("BorderOn", "T").Set("SheetNumberSpaceSize", 12)
            .Set("AreaColor", 16317695).Set("SnapGridOn", "T").Set("SnapGridSize", 10).Set("VisibleGridOn", "T").Set("VisibleGridSize", 10)
            .Set("CustomX", 18000).Set("CustomY", 18000).Set("UseCustomSheet", "T").Set("ReferenceZonesOn", "T").Set("Display_Unit", 0)
            .Set("CompCount", 0));
        file.Streams["Storage"] = Text(new AltiumRecord().Set("HEADER", "Icon storage"));
        return file;
    }

    static AltiumRecord Single(byte[] stream) => AltiumRecord.Parse(Split(stream).First().Data);

    /// <summary>Adds the symbol's storage and lists it in the file header. The name must be new to the library.</summary>
    static void AddSymbol(CompoundStorage file, string name, CompoundStorage symbol)
    {
        var records = Split(symbol.Streams["Data"]).ToList();
        var first = AltiumRecord.Parse(records[0].Data);
        var header = Single(file.Streams["FileHeader"]);
        var n = header.Int("CompCount");
        header.Set("Weight", header.Int("Weight") + records.Count).Set("CompCount", n + 1)
            .Set("LibRef" + n, name).Set("CompDescr" + n, first["ComponentDescription"] ?? "").Set("PartCount" + n, Math.Max(2, first.Int("PartCount")));
        file.Streams["FileHeader"] = Text(header);

        var section = Unique(SectionName(name), file.Storages.ContainsKey, 31);
        if (section != name)
        {
            var keys = file.Streams.TryGetValue("SectionKeys", out var old) ? Single(old) : new AltiumRecord().Set("KeyCount", 0);
            var k = keys.Int("KeyCount");
            file.Streams["SectionKeys"] = Text(keys.Set("KeyCount", k + 1).Set("LibRef" + k, name).Set("SectionKey" + k, section));
        }
        file.Storages[section] = symbol;
    }

    /// <summary>Takes numbered entries such as LibRef0, LibRef1... out of a list and closes the gaps.</summary>
    /// <param name="fields">The fields of an entry. The first one is the symbol's name.</param>
    /// <returns>How many are left.</returns>
    static int RemoveEntries(AltiumRecord list, string count, string[] fields, ISet<string> names)
    {
        var entries = Enumerable.Range(0, list.Int(count)).Select(i => fields.Select(f => list[f + i]).ToArray()).ToList();
        for (var i = 0; i < entries.Count; i++) foreach (var f in fields) list.Remove(f + i);
        entries.RemoveAll(e => names.Contains(e[0] ?? ""));
        for (var i = 0; i < entries.Count; i++)
            for (var f = 0; f < fields.Length; f++) if (entries[i][f] is { } value) list.Set(fields[f] + i, value);
        list.Set(count, entries.Count);
        return entries.Count;
    }

    /// <summary>The library without these symbols. The others stay the same to the byte.</summary>
    public static byte[] Remove(byte[] library, ISet<string> names)
    {
        var file = CompoundFile.Read(library);
        var records = 0;
        foreach (var s in file.Storages.Where(s => s.Value.Streams.ContainsKey("Data")).ToList())
        {
            if (!names.Contains(Single(s.Value.Streams["Data"])["LibReference"] ?? "")) continue;
            records += Split(s.Value.Streams["Data"]).Count();
            file.Storages.Remove(s.Key);
        }
        var header = Single(file.Streams["FileHeader"]);
        RemoveEntries(header, "CompCount", ["LibRef", "CompDescr", "PartCount"], names);
        file.Streams["FileHeader"] = Text(header.Set("Weight", Math.Max(0, header.Int("Weight") - records)));
        if (file.Streams.TryGetValue("SectionKeys", out var old))
        {
            var keys = Single(old);
            if (RemoveEntries(keys, "KeyCount", ["LibRef", "SectionKey"], names) > 0) file.Streams["SectionKeys"] = Text(keys);
            else file.Streams.Remove("SectionKeys");
        }
        return CompoundFile.Write(file);
    }

    /// <summary>Every footprint link of every symbol, with the library file it names. A symbol can have several.</summary>
    public static List<(string Symbol, string Footprint, string Library)> Links(byte[] file) =>
        Symbols(CompoundFile.Read(file)).SelectMany(s => Split(s.Symbol.Streams["Data"]).Where(r => !r.Binary).Select(r => AltiumRecord.Parse(r.Data))
            .Where(IsFootprintLink).Select(r => (s.Name, r["ModelName"] ?? "", r["ModelDatafile0"] ?? ""))).ToList();

    static bool IsFootprintLink(AltiumRecord r) => r["RECORD"] == Model && "PCBLIB".Equals(r["ModelType"], StringComparison.OrdinalIgnoreCase);

    /// <summary>The name itself, or else the first of name_2, name_3... that is not taken.</summary>
    internal static string Unique(string name, Func<string, bool> taken, int longest = int.MaxValue)
    {
        var result = name;
        for (var i = 2; taken(result); i++)
        {
            var end = "_" + i;
            result = (name.Length + end.Length > longest ? name.Substring(0, longest - end.Length) : name) + end;
        }
        return result;
    }

    static List<byte[]> Records(Symbol symbol, string? footprintLibrary)
    {
        var list = new List<byte[]>();
        void Add(AltiumRecord r) => list.Add(Text(r));
        AltiumRecord New(string kind) => new AltiumRecord().Set("RECORD", kind);
        // Everything drawn belongs to part 1 of the component.
        AltiumRecord Shape(string kind) => New(kind).Set("IndexInSheet", list.Count - 1).Set("OwnerPartId", 1);

        Add(New(Component).Set("LibReference", symbol.Name).Set("ComponentDescription", symbol.Description)
            .Set("PartCount", 2).Set("DisplayModeCount", 1).Set("IndexInSheet", -1).Set("OwnerPartId", -1).Set("CurrentPartId", 1)
            .Set("LibraryPath", "*").Set("SourceLibraryName", "*").Set("SheetPartFileName", "*").Set("TargetFileName", "*")
            .Set("UniqueID", UniqueId()).Set("AreaColor", 0xB0FFFF).Set("Color", 128).Set("PartIDLocked", "T").Set("AllPinCount", symbol.Pins.Count));
        // Filled shapes first, so that they do not cover the rest.
        foreach (var r in symbol.Rectangles)
        {
            var o = Shape(Rectangle);
            Point(o, "Location", Math.Min(r.X1, r.X2), Math.Min(r.Y1, r.Y2)); Point(o, "Corner", Math.Max(r.X1, r.X2), Math.Max(r.Y1, r.Y2));
            Add(o.Set("LineWidth", 1).Set("Color", r.Color).Set("AreaColor", r.Fill).Set("IsSolid", "T").Set("UniqueID", UniqueId()));
        }
        foreach (var p in symbol.Polygons)
        {
            var o = Shape(Polygon).Set("LineWidth", 1).Set("Color", p.Color).Set("AreaColor", p.Fill).Set("IsSolid", "T").Set("LocationCount", p.Points.Count);
            for (var i = 0; i < p.Points.Count; i++) { Length(o, "X" + (i + 1), p.Points[i].X); Length(o, "Y" + (i + 1), p.Points[i].Y); }
            Add(o.Set("UniqueID", UniqueId()));
        }
        foreach (var l in symbol.Lines)
        {
            var o = Shape(Line);
            Point(o, "Location", l.X1, l.Y1); Point(o, "Corner", l.X2, l.Y2);
            Add(o.Set("LineWidth", 1).Set("Color", l.Color).Set("UniqueID", UniqueId()));
        }
        foreach (var a in symbol.Arcs)
        {
            var o = Shape(Arc);
            Point(o, "Location", a.X, a.Y); Length(o, "Radius", a.Radius);
            Add(o.Set("LineWidth", 1).Set("StartAngle", Fixed(a.Start)).Set("EndAngle", Fixed(a.End)).Set("Color", a.Color).Set("UniqueID", UniqueId()));
        }
        foreach (var pin in symbol.Pins) list.Add(Pin(pin));
        foreach (var p in symbol.Parameters)
            Add(New(Parameter).Set("IndexInSheet", list.Count - 1).Set("OwnerPartId", -1).Set("Color", TextColor).Set("FontID", 1)
                .Set("IsHidden", "T").Set("Text", p.Value).Set("Name", p.Key).Set("UniqueID", UniqueId()));
        Add(New(Designator).Set("IndexInSheet", -1).Set("OwnerPartId", -1).Set("Location.X", -5).Set("Location.Y", 5).Set("Color", TextColor)
            .Set("FontID", 1).Set("Text", symbol.Prefix.TrimEnd('?') + "?").Set("Name", "Designator").Set("ReadOnlyState", 1).Set("UniqueID", UniqueId()));
        Add(New(Parameter).Set("IndexInSheet", -1).Set("OwnerPartId", -1).Set("Location.X", -5).Set("Location.Y", -15).Set("Color", TextColor)
            .Set("FontID", 1).Set("Text", symbol.Name).Set("Name", "Comment").Set("UniqueID", UniqueId()));

        // OwnerIndex is the position of the parent record in this list.
        var models = list.Count;
        Add(New(ModelList));
        if (symbol.Footprint != "")
        {
            Add(New(Model).Set("OwnerIndex", models).Set("IndexInSheet", -1).Set("ModelName", symbol.Footprint).Set("ModelType", "PCBLIB")
                .Set("DatafileCount", 1).Set("ModelDatafile0", footprintLibrary ?? "").Set("ModelDatafileEntity0", symbol.Footprint)
                .Set("ModelDatafileKind0", "PCBLIB").Set("IsCurrent", "T").Set("UniqueID", UniqueId()));
            Add(New(PinMapList).Set("OwnerIndex", models + 1));
            foreach (var m in symbol.PinMap)
                Add(New(PinMapItem).Set("OwnerIndex", models + 2).Set("DesIntf", m.Key).Set("DesImpCount", 1).Set("DesImp0", m.Value));
            Add(New(ModelEnd).Set("OwnerIndex", models + 1));
        }
        return list;
    }

    static byte[] Pin(SymbolPin p) => Frame(Binary.Build(w =>
    {
        w.Write(2);                     // record kind
        w.Write((byte)0);
        w.Write((short)1);              // part
        w.Write((byte)0);               // display mode
        w.Write((byte)(p.Clock ? 3 : 0)); w.Write((byte)(p.Inverted ? 1 : 0)); w.Write((short)0); // marks at the inner and outer edge
        w.Write((byte)0);               // no description
        w.Write((byte)1);
        w.Write((byte)p.Type);
        w.Write((byte)((((p.Rotation % 360) + 360) % 360 / 90) | (p.ShowName ? 0x08 : 0) | 0x10)); // 0x10 shows the designator
        w.Write((short)Math.Round(p.Length / 10));
        w.Write((short)Math.Round(p.X / 10));
        w.Write((short)Math.Round(p.Y / 10));
        w.Write(0);                     // black
        w.ShortText(p.Name);
        w.ShortText(p.Designator);
        w.ShortText("");
        w.ShortText("|&|");             // no swap groups
        w.ShortText("");
    }), 1);

    static byte[] Text(AltiumRecord record) => Frame(record.ToBytes(), 0);
    static byte[] Frame(byte[] data, byte kind) => Binary.Build(w => { w.Write(data.Length | kind << 24); w.Write(data); });
    static byte[] Join(IEnumerable<byte[]> parts) => Binary.Build(w => { foreach (var p in parts) w.Write(p); });
    static string Fixed(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    static void Point(AltiumRecord r, string key, double x, double y) { Length(r, key + ".X", x); Length(r, key + ".Y", y); }
    static void Length(AltiumRecord r, string key, double mils)
    {
        var all = (long)Math.Round(mils * 10000);
        if (all / 100000 != 0) r.Set(key, all / 100000);
        if (all % 100000 != 0) r.Set(key + "_Frac", all % 100000);
    }

    /// <summary>Storage names hold at most 31 characters, and not these four.</summary>
    static string SectionName(string name)
    {
        foreach (var c in "/\\:!") name = name.Replace(c, '_');
        return name.Length > 31 ? name.Substring(0, 31) : name;
    }

    static readonly Random Letters = new();
    internal static string UniqueId() { lock (Letters) return new string(Enumerable.Range(0, 8).Select(_ => (char)('A' + Letters.Next(26))).ToArray()); }

    // ---- reading

    /// <summary>Reads what is needed to list and draw the symbols. Unknown records are skipped.</summary>
    public static List<Symbol> Read(byte[] file)
    {
        var result = new List<Symbol>();
        foreach (var s in CompoundFile.Read(file).Storages.Values)
            if (s.Streams.TryGetValue("Data", out var data)) result.Add(ReadSymbol(data));
        return result;
    }

    // ---- adding to a library

    static readonly string[] FontFields = ["Size", "FontName", "Bold", "Italic", "Underline", "StrikeOut", "Rotation"];

    /// <summary>
    /// Adds all symbols of one library to another, leaving what is there as it is. On the way, footprint links, which
    /// carry a path from the supplier's computer, are pointed at the given library, and designators get the "?" without
    /// which Altium does not number them. A link to a footprint that did not come along keeps its path.
    /// </summary>
    /// <param name="library">The library to add to, or null to start one.</param>
    /// <param name="footprints">The names that the footprints of the added library have in the given one.</param>
    /// <returns>The new library, and the name each added symbol has in it.</returns>
    public static (byte[] File, Dictionary<string, string> Names) Merge(byte[]? library, byte[] addition, string? footprintLibrary, IReadOnlyDictionary<string, string> footprints)
    {
        var (file, names) = Merge(library, [(addition, _ => true, footprints)], footprintLibrary);
        return (file, names[0]);
    }

    /// <summary>The same for many libraries at once, and only for the symbols that are wanted from each.</summary>
    public static (byte[] File, List<Dictionary<string, string>> Names) Merge(byte[]? library, IEnumerable<(byte[] File, Func<string, bool> Wanted, IReadOnlyDictionary<string, string> Footprints)> additions, string? footprintLibrary)
    {
        var to = library == null ? Empty() : CompoundFile.Read(library);
        var taken = new HashSet<string>(Symbols(to).Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        var names = additions.Select(a => Add(to, taken, CompoundFile.Read(a.File), a.Wanted, footprintLibrary, a.Footprints)).ToList();
        return (CompoundFile.Write(to), names);
    }

    static Dictionary<string, string> Add(CompoundStorage to, HashSet<string> taken, CompoundStorage from, Func<string, bool> wanted, string? footprintLibrary, IReadOnlyDictionary<string, string> footprints)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fonts = MergeFonts(to, from);
        foreach (var (name, symbol) in Symbols(from))
        {
            if (!wanted(name)) continue;
            var newName = names[name] = Unique(name, taken.Contains);
            taken.Add(newName);
            symbol.Streams["Data"] = Join(Split(symbol.Streams["Data"]).Select(r =>
            {
                if (r.Binary) return Frame(r.Data, 1);
                var record = AltiumRecord.Parse(r.Data);
                var changed = false;
                void Change(string key, string value) { if (record[key] != value) { record.Set(key, value); changed = true; } }
                if (fonts.TryGetValue(record.Int("FontID"), out var font)) Change("FontID", font.ToString(CultureInfo.InvariantCulture));
                switch (record["RECORD"])
                {
                    case Component:
                        Change("LibReference", newName);
                        if (record["DesignItemId"] != null) Change("DesignItemId", newName);
                        break;
                    case Designator when record["Text"] is { Length: > 0 } text && char.IsLetter(text[text.Length - 1]):
                        Change("Text", text + "?"); break;
                    case Model when footprintLibrary != null && IsFootprintLink(record) && record["ModelName"] is { } model && footprints.TryGetValue(model, out var renamed):
                        for (var i = 0; i < Math.Max(1, record.Int("DatafileCount")); i++) Change("ModelDatafile" + i, footprintLibrary);
                        if (renamed != model)
                        {
                            Change("ModelName", renamed); Change("ModelDatafileEntity0", renamed);
                        }
                        break;
                }
                return changed ? Text(record) : Frame(r.Data, 0); // the rest stays the same to the byte
            }));
            AddSymbol(to, newName, symbol);
        }
        return names;
    }

    static List<(string Name, CompoundStorage Symbol)> Symbols(CompoundStorage file) =>
        file.Storages.Values.Where(s => s.Streams.ContainsKey("Data")).Select(s => (Single(s.Streams["Data"])["LibReference"] ?? "", s)).ToList();

    public static List<string> Names(byte[] file) => Symbols(CompoundFile.Read(file)).Select(s => s.Name).ToList();

    /// <summary>Texts name their font by its number in the file header. Returns the new number of every font.</summary>
    static Dictionary<int, int> MergeFonts(CompoundStorage to, CompoundStorage from)
    {
        var (target, source) = (Single(to.Streams["FileHeader"]), Single(from.Streams["FileHeader"]));
        var map = new Dictionary<int, int>();
        for (var i = 1; i <= source.Int("FontIdCount"); i++)
        {
            var count = target.Int("FontIdCount");
            var same = Enumerable.Range(1, count).FirstOrDefault(n => FontFields.All(f => target[f + n] == source[f + i]));
            if (same == 0)
            {
                same = count + 1;
                target.Set("FontIdCount", same);
                foreach (var f in FontFields) if (source[f + i] is { } value) target.Set(f + same, value);
            }
            map[i] = same;
        }
        to.Streams["FileHeader"] = Text(target);
        return map;
    }

    static IEnumerable<(bool Binary, byte[] Data)> Split(byte[] data)
    {
        for (var p = 0; p + 4 <= data.Length;)
        {
            var size = BitConverter.ToInt32(data, p) & 0xFFFFFF;
            if (p + 4 + size > data.Length) throw new PartException(T("The symbol library is damaged.", "Thư viện symbol bị hỏng."));
            var body = new byte[size];
            Array.Copy(data, p + 4, body, 0, size);
            yield return (data[p + 3] != 0, body);
            p += 4 + size;
        }
    }

    static Symbol ReadSymbol(byte[] data)
    {
        var symbol = new Symbol();
        foreach (var (binary, body) in Split(data))
        {
            if (binary) { if (ReadPin(body) is { } pin) symbol.Pins.Add(pin); continue; }
            var r = AltiumRecord.Parse(body);
            double Mils(string key) => r.Number(key) * 10 + r.Number(key + "_Frac") / 10000;
            switch (r["RECORD"])
            {
                case Component:
                    symbol.Name = r["LibReference"] ?? ""; symbol.Description = r["ComponentDescription"] ?? ""; break;
                case Line:
                    symbol.Lines.Add(new(Mils("Location.X"), Mils("Location.Y"), Mils("Corner.X"), Mils("Corner.Y"), r.Int("Color"))); break;
                case Polyline or Polygon:
                    var n = r.Int("LocationCount");
                    if (r["RECORD"] == Polygon && r.Flag("IsSolid"))
                    {
                        symbol.Polygons.Add(new(Enumerable.Range(1, n).Select(i => (Mils("X" + i), Mils("Y" + i))).ToList(), r.Int("Color"), r.Int("AreaColor")));
                        break;
                    }
                    for (var i = 1; i <= n; i++)
                    {
                        var next = i < n ? i + 1 : 1;
                        if (next == 1 && r["RECORD"] == Polyline) break;
                        symbol.Lines.Add(new(Mils("X" + i), Mils("Y" + i), Mils("X" + next), Mils("Y" + next), r.Int("Color")));
                    }
                    break;
                case Arc:
                    symbol.Arcs.Add(new(Mils("Location.X"), Mils("Location.Y"), Mils("Radius"), r.Number("StartAngle"), r.Number("EndAngle"), r.Int("Color"))); break;
                case Rectangle:
                    symbol.Rectangles.Add(new(Mils("Location.X"), Mils("Location.Y"), Mils("Corner.X"), Mils("Corner.Y"), r.Int("Color"), r.Flag("IsSolid") ? r.Int("AreaColor") : 0xFFFFFF)); break;
                case Designator:
                    symbol.Prefix = (r["Text"] ?? "").TrimEnd('?'); break;
                case Parameter when r["Name"] is { } name && name != "Comment":
                    symbol.Parameters.Add(new(name, r["Text"] ?? "")); break;
                case Model when "PCBLIB".Equals(r["ModelType"], StringComparison.OrdinalIgnoreCase) && (symbol.Footprint == "" || r.Flag("IsCurrent")):
                    symbol.Footprint = r["ModelName"] ?? ""; break;
                case PinMapItem when r["DesIntf"] is { } from && r["DesImp0"] is { } to:
                    symbol.PinMap.Add(new(from, to)); break;
            }
        }
        return symbol;
    }

    static SymbolPin? ReadPin(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data));
        string Short() => Encoding.Default.GetString(r.ReadBytes(r.ReadByte()));
        try
        {
            r.ReadBytes(8); var clock = r.ReadByte() == 3; var inverted = r.ReadByte() == 1; r.ReadBytes(2);
            Short();
            r.ReadByte();
            var type = r.ReadByte(); var look = r.ReadByte();
            double length = r.ReadInt16() * 10, x = r.ReadInt16() * 10, y = r.ReadInt16() * 10;
            r.ReadInt32();
            var name = Short(); var designator = Short();
            return new(x, y, length, (look & 3) * 90, designator, name, (PinType)(type & 7), (look & 8) != 0) { Clock = clock, Inverted = inverted };
        }
        catch (EndOfStreamException) { return null; }
    }
}
