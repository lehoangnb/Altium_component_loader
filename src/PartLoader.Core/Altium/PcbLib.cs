using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PartLoader.Core.Altium;

/// <summary>
/// Footprint libraries. The board settings around a footprint are long and always the same, so they come from
/// Empty.PcbLib, an empty library saved by Altium. Each footprint is a storage whose "Data" stream holds its name and
/// then its objects: one byte of kind followed by length-prefixed blocks (six for a pad, two for a text, one otherwise).
/// </summary>
public static class PcbLib
{
    const byte ArcKind = 1, PadKind = 2, TrackKind = 4, TextKind = 5, RegionKind = 11, BodyKind = 12;
    const double UnitsPerMil = 10000, MmPerMil = 0.0254;
    const int MaxName = 31; // longest storage name

    /// <summary>Footprint names are cut to what the file format can hold; use this for the symbol's link too.</summary>
    public static string SafeName(string name)
    {
        foreach (var c in "/\\:!|") name = name.Replace(c, '_');
        name = name.Trim(' ', ','); // version 1.0 left a comma at the end of some names
        return name.Length > MaxName ? name.Substring(0, MaxName) : name.Length == 0 ? "Footprint" : name;
    }

    // ---- writing

    public static byte[] Write(Footprint footprint)
    {
        var file = Empty();
        var library = file.Storages["Library"];
        var name = SafeName(footprint.Name);

        var objects = new List<byte[]>();
        objects.AddRange(footprint.Pads.Select(Pad));
        objects.AddRange(footprint.Tracks.Select(Track));
        objects.AddRange(footprint.Arcs.Select(Arc));
        objects.AddRange(footprint.Regions.Select(Region));
        if (footprint.Model is { } model)
        {
            var id = Guid.NewGuid().ToString("B").ToUpperInvariant();
            objects.Add(Body(footprint, model, id));
            var models = library.Folder("Models");
            models.Streams["Header"] = BitConverter.GetBytes(1);
            models.Streams["Data"] = Binary.Build(w => w.Block(Encoding.Default.GetBytes(
                $"EMBED=TRUE|MODELSOURCE=Undefined|ID={id}|ROTX={Angle(model.RotX)}|ROTY={Angle(model.RotY)}|ROTZ={Angle(model.RotZ)}|DZ={Units(model.Z)}|CHECKSUM={Checksum(model.Step)}|NAME={OneLine(model.Name)}\0")));
            models.Streams["0"] = Binary.Deflate(model.Step);
        }

        var part = new CompoundStorage();
        part.Streams["Header"] = BitConverter.GetBytes(objects.Count);
        part.Streams["Data"] = Binary.Build(w => { w.Block(Binary.ShortText(name)); foreach (var o in objects) w.Write(o); });
        part.Streams["Parameters"] = Block(new AltiumRecord().Set("PATTERN", name).Set("HEIGHT", Mil(footprint.Height)).Set("DESCRIPTION", OneLine(footprint.Description)));
        part.Streams["WideStrings"] = Binary.Build(w => w.Block([0]));
        var ids = part.Folder("UniqueIDPrimitiveInformation");
        ids.Streams["Header"] = BitConverter.GetBytes(footprint.Pads.Count);
        ids.Streams["Data"] = Binary.Build(w =>
        {
            for (var i = 1; i <= footprint.Pads.Count; i++)
                w.Write(Block(new AltiumRecord().Set("PRIMITIVEINDEX", i).Set("PRIMITIVEOBJECTID", "Pad").Set("UNIQUEID", SchLib.UniqueId())));
        });
        AddFootprint(file, name, part);
        return CompoundFile.Write(file);
    }

    /// <summary>The embedded library without its one blank footprint.</summary>
    /// <summary>A library without any footprint.</summary>
    public static byte[] WriteEmpty() => CompoundFile.Write(Empty());

    static CompoundStorage Empty()
    {
        using var s = typeof(PcbLib).Assembly.GetManifestResourceStream("Empty.PcbLib")!;
        var file = CompoundFile.Read(Binary.ReadAll(s));
        foreach (var (name, _) in Footprints(file)) file.Storages.Remove(name);
        var library = file.Storages["Library"];
        var settings = library.Streams["Data"];
        library.Streams["Data"] = Binary.Build(w => { w.Write(settings, 0, 4 + BitConverter.ToInt32(settings, 0)); w.Write(0); });
        library.Folder("ComponentParamsTOC").Streams["Data"] = Binary.Build(w => w.Block([0]));
        return file;
    }

    static List<(string Section, CompoundStorage Footprint)> Footprints(CompoundStorage file) =>
        file.Storages.Where(s => s.Key != "Library" && s.Value.Streams.ContainsKey("Data") && s.Value.Streams.ContainsKey("Header") && s.Value.Streams.ContainsKey("Parameters"))
            .Select(s => (s.Key, s.Value)).ToList();

    /// <summary>Adds the footprint's storage and lists it in the library. The name must be new to the library.</summary>
    static void AddFootprint(CompoundStorage file, string name, CompoundStorage footprint)
    {
        var library = file.Storages["Library"];
        var data = library.Streams["Data"];
        var count = 4 + BitConverter.ToInt32(data, 0); // where the number of footprints stands; their names follow
        library.Streams["Data"] = Binary.Build(w =>
        {
            w.Write(data, 0, count); w.Write(BitConverter.ToInt32(data, count) + 1); w.Write(data, count + 4, data.Length - count - 4);
            w.Block(Binary.ShortText(name));
        });
        if (library.Storages.TryGetValue("ComponentParamsTOC", out var toc) && toc.Streams.TryGetValue("Data", out var list))
        {
            var about = AltiumRecord.Parse(footprint.Streams["Parameters"].Skip(4).ToArray());
            var height = (about["HEIGHT"] ?? "0").Replace("mil", "");
            var line = $"Name={name}|Pad Count={ReadFootprint(footprint.Streams["Data"]).Pads.Count}|Height={height}|Description={OneLine(about["DESCRIPTION"] ?? "")}\r\n\0";
            toc.Streams["Data"] = Binary.Build(w => w.Block(list.Skip(4).TakeWhile(b => b != 0).Concat(Encoding.Default.GetBytes(line)).ToArray()));
        }
        file.Storages[name] = footprint;
    }

    // ---- adding to a library

    /// <summary>
    /// Adds all footprints of one library to another, leaving what is there as it is. A footprint that is already there
    /// under the same name with the same drawing is used again; one with another drawing gets a new name.
    /// </summary>
    /// <param name="library">The library to add to, or null to start one.</param>
    /// <returns>The new library, and the name each footprint has in it.</returns>
    public static (byte[] File, Dictionary<string, string> Names) Merge(byte[]? library, byte[] addition)
    {
        var (file, names) = Merge(library, [(addition, _ => true)]);
        return (file, names[0]);
    }

    /// <summary>The same for many libraries at once, and only for the footprints that are wanted from each.</summary>
    public static (byte[] File, List<Dictionary<string, string>> Names) Merge(byte[]? library, IEnumerable<(byte[] File, Func<string, bool> Wanted)> additions)
    {
        var to = library == null ? Empty() : CompoundFile.Read(library);
        var present = new Dictionary<string, Footprint>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, f) in Footprints(to)) { var drawing = ReadFootprint(f.Streams["Data"]); present[drawing.Name] = drawing; }
        var names = additions.Select(a => Add(to, present, CompoundFile.Read(a.File), a.Wanted)).ToList();
        RepairBodies(to);
        return (CompoundFile.Write(to), names);
    }

    static Dictionary<string, string> Add(CompoundStorage to, Dictionary<string, Footprint> present, CompoundStorage from, Func<string, bool> wanted)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, f) in Footprints(from))
        {
            var drawing = ReadFootprint(f.Streams["Data"]);
            if (!wanted(drawing.Name)) continue;
            var same = present.Values.FirstOrDefault(p => (p.Name.Equals(SafeName(drawing.Name), StringComparison.OrdinalIgnoreCase) || p.Name.StartsWith(SafeName(drawing.Name) + "_", StringComparison.OrdinalIgnoreCase))
                && (p.Has3D || !drawing.Has3D) && Drawing(p).SequenceEqual(Drawing(drawing)));
            if (same != null) { names[drawing.Name] = same.Name; continue; }

            var name = SchLib.Unique(SafeName(drawing.Name), n => present.ContainsKey(n) || to.Storages.ContainsKey(n), MaxName);
            names[drawing.Name] = name;
            if (name != drawing.Name) Rename(f, name);
            AddModels(to.Storages["Library"], from.Storages["Library"], f);
            AddFootprint(to, name, f);
            drawing.Name = name;
            present[name] = drawing;
        }
        // Links may use the name that the footprint should have had.
        foreach (var n in names.ToList()) if (!names.ContainsKey(SafeName(n.Key))) names[SafeName(n.Key)] = n.Value;
        return names;
    }

    // ---- removing from a library

    /// <summary>The library without these footprints and the 3D models only they used.</summary>
    public static byte[] Remove(byte[] library, ISet<string> names)
    {
        var file = CompoundFile.Read(library);
        var removed = Footprints(file).Where(f => names.Contains(ReadFootprint(f.Footprint.Streams["Data"]).Name)).ToList();
        foreach (var (section, _) in removed) file.Storages.Remove(section);

        static string Name(byte[] block) => Encoding.Default.GetString(block, 1, block.Length - 1); // after its length
        var lib = file.Storages["Library"];
        var data = lib.Streams["Data"];
        var count = 4 + BitConverter.ToInt32(data, 0); // as in AddFootprint
        var listed = Blocks(data.Skip(count + 4).ToArray()).Where(b => !names.Contains(Name(b))).ToList();
        lib.Streams["Data"] = Binary.Build(w => { w.Write(data, 0, count); w.Write(listed.Count); foreach (var b in listed) w.Block(b); });
        if (lib.Storages.TryGetValue("ComponentParamsTOC", out var toc) && toc.Streams.TryGetValue("Data", out var list))
        {
            var lines = Regex.Matches(Encoding.GetEncoding(28591).GetString(list, 4, list.Length - 4).TrimEnd('\0'), @"[^\r\n]*\r\n").Cast<Match>()
                .Select(m => Encoding.GetEncoding(28591).GetBytes(m.Value)).Where(l => !names.Contains(AltiumRecord.Parse(l)["Name"] ?? ""));
            toc.Streams["Data"] = Binary.Build(w => w.Block(lines.SelectMany(l => l).Concat(new byte[] { 0 }).ToArray()));
        }
        // Altium lists names that are too long for a storage: a count, then name and storage in turn.
        if (file.Streams.TryGetValue("SectionKeys", out var keys))
        {
            var all = Blocks(keys.Skip(4).ToArray());
            var kept = Enumerable.Range(0, all.Count / 2).Where(i => !names.Contains(Name(all[2 * i]))).ToList();
            if (kept.Count == 0) file.Streams.Remove("SectionKeys");
            else file.Streams["SectionKeys"] = Binary.Build(w => { w.Write(kept.Count); foreach (var i in kept) { w.Block(all[2 * i]); w.Block(all[2 * i + 1]); } });
        }
        RemoveModels(file, removed.Select(f => f.Footprint));
        return CompoundFile.Write(file);
    }

    /// <summary>Drops the models of the removed footprints that no other footprint uses, and numbers the rest again.</summary>
    static void RemoveModels(CompoundStorage file, IEnumerable<CompoundStorage> removed)
    {
        if (!file.Storages["Library"].Storages.TryGetValue("Models", out var models) || !models.Streams.TryGetValue("Data", out var data)) return;
        static HashSet<string> Used(IEnumerable<CompoundStorage> footprints) => new(footprints.SelectMany(f =>
            Regex.Matches(Encoding.Default.GetString(f.Streams["Data"]), @"\|MODELID=([^|\0]*)", RegexOptions.IgnoreCase).Cast<Match>().Select(m => m.Groups[1].Value)), StringComparer.OrdinalIgnoreCase);
        var unused = Used(removed);
        unused.ExceptWith(Used(Footprints(file).Select(f => f.Footprint)));
        var all = Blocks(data).Select((line, i) => (Line: line, Key: i.ToString(CultureInfo.InvariantCulture))).Select(m => (m.Line, m.Key, Step: models.Streams.TryGetValue(m.Key, out var s) ? s : null)).ToList();
        foreach (var m in all) models.Streams.Remove(m.Key);
        all.RemoveAll(m => unused.Contains(AltiumRecord.Parse(m.Line)["ID"] ?? ""));
        for (var i = 0; i < all.Count; i++) if (all[i].Step is { } step) models.Streams[i.ToString(CultureInfo.InvariantCulture)] = step;
        models.Streams["Header"] = BitConverter.GetBytes(all.Count);
        models.Streams["Data"] = Binary.Build(w => { foreach (var m in all) w.Block(m.Line); });
    }

    // ---- repairing

    /// <summary>
    /// The library with its 3D bodies put right, or null when there is nothing to do. Up to version 1.3.0 a body could name
    /// its model by a check value that Altium does not recognise, and Altium then drew a plain box.
    /// </summary>
    public static byte[]? Repair(byte[] library)
    {
        var file = CompoundFile.Read(library);
        return RepairBodies(file) ? CompoundFile.Write(file) : null;
    }

    static bool RepairBodies(CompoundStorage file)
    {
        if (!file.Storages["Library"].Storages.TryGetValue("Models", out var models) || !models.Streams.TryGetValue("Data", out var list)) return false;
        var ids = Blocks(list).Select(l => AltiumRecord.Parse(l)["ID"]).ToList();
        var changed = false;
        foreach (var (_, f) in Footprints(file))
        {
            var data = f.Streams["Data"];
            f.Streams["Data"] = Binary.Build(w =>
            {
                var at = 4 + BitConverter.ToInt32(data, 0);
                w.Write(data, 0, at);
                while (at < data.Length)
                {
                    var (kind, start) = (data[at++], at - 1);
                    for (var blocks = kind == PadKind ? 6 : kind == TextKind ? 2 : 1; blocks > 0; blocks--)
                    {
                        var size = at + 4 <= data.Length ? BitConverter.ToInt32(data, at) : -1;
                        if (size < 0 || size > data.Length - at - 4) { w.Write(data, start, data.Length - start); return; } // not understood, so left as it is
                        at += 4 + size;
                    }
                    if (kind == BodyKind && Repaired(data.Skip(start + 5).Take(at - start - 5).ToArray()) is { } body) { w.Write(body); changed = true; }
                    else w.Write(data, start, at - start);
                }
            });

            byte[]? Repaired(byte[] body)
            {
                var text = body.Skip(22).Take(BitConverter.ToInt32(body, 18)).ToArray();
                // Altium names the resolution twice. A body without the second one was written by an old version and never touched since.
                if (Regex.Matches(Encoding.Default.GetString(text), @"\|ARCRESOLUTION=").Count != 1) return null;
                var r = AltiumRecord.Parse(text);
                var i = ids.FindIndex(x => x != null && x.Equals(r["MODELID"], StringComparison.OrdinalIgnoreCase));
                if (i < 0 || !models.Streams.TryGetValue(i.ToString(CultureInfo.InvariantCulture), out var step)) return null;
                double Size(string key) => double.TryParse((r[key] ?? "").Replace("mil", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v * MmPerMil : 0;
                var drawing = ReadFootprint(data);
                drawing.Height = Size("OVERALLHEIGHT");
                return Body(drawing, new(r["MODEL.NAME"] ?? "", Binary.Inflate(step, 0), r.Number("MODEL.3D.ROTX"), r.Number("MODEL.3D.ROTY"), r.Number("MODEL.3D.ROTZ"),
                    Size("MODEL.2D.X"), Size("MODEL.2D.Y"), Size("MODEL.3D.DZ")), r["MODELID"]!);
            }
        }
        return changed;
    }

    /// <summary>Everything that matters when comparing two drawings, to a thousandth of a millimetre and in any order.</summary>
    static IEnumerable<string> Drawing(Footprint f) =>
        f.Pads.Select(p => FormattableString.Invariant($"P {p.Name} {p.X:F3} {p.Y:F3} {p.Width:F3} {p.Height:F3} {p.Round} {p.Rotation:F2} {p.Hole:F3} {p.Slot:F3} {p.SlotRotation:F1} {p.Plated} {p.Layer}"))
        .Concat(f.Tracks.Select(t => FormattableString.Invariant($"T {t.X1:F3} {t.Y1:F3} {t.X2:F3} {t.Y2:F3} {t.Width:F3} {t.Layer}")))
        .Concat(f.Arcs.Select(a => FormattableString.Invariant($"A {a.X:F3} {a.Y:F3} {a.Radius:F3} {a.Start:F2} {a.End:F2} {a.Width:F3} {a.Layer}")))
        .Concat(f.Regions.Select(r => $"R {r.Layer} " + string.Join(" ", r.Points.Select(p => FormattableString.Invariant($"{p.X:F3},{p.Y:F3}")))))
        .Select(s => s.Replace("-0.000", "0.000")).OrderBy(s => s, StringComparer.Ordinal);

    static void Rename(CompoundStorage footprint, string name)
    {
        var data = footprint.Streams["Data"];
        var objects = 4 + BitConverter.ToInt32(data, 0);
        footprint.Streams["Data"] = Binary.Build(w => { w.Block(Binary.ShortText(name)); w.Write(data, objects, data.Length - objects); });
        footprint.Streams["Parameters"] = Block(AltiumRecord.Parse(footprint.Streams["Parameters"].Skip(4).ToArray()).Set("PATTERN", name));
    }

    /// <summary>Copies the 3D models the footprint uses. A model is a line in "Data" and, at the same position, a numbered stream.</summary>
    static void AddModels(CompoundStorage to, CompoundStorage from, CompoundStorage footprint)
    {
        if (!from.Storages.TryGetValue("Models", out var source) || !source.Streams.TryGetValue("Data", out var data)) return;
        var target = to.Folder("Models");
        var text = Encoding.Default.GetString(footprint.Streams["Data"]);
        var lines = target.Streams.TryGetValue("Data", out var old) ? Blocks(old) : [];
        var ids = new HashSet<string?>(lines.Select(l => AltiumRecord.Parse(l)["ID"]), StringComparer.OrdinalIgnoreCase);
        var i = -1;
        foreach (var line in Blocks(data))
        {
            i++;
            if (AltiumRecord.Parse(line)["ID"] is not { } id || text.IndexOf(id, StringComparison.OrdinalIgnoreCase) < 0 || !ids.Add(id)) continue;
            if (source.Streams.TryGetValue(i.ToString(CultureInfo.InvariantCulture), out var model)) target.Streams[lines.Count.ToString(CultureInfo.InvariantCulture)] = model;
            lines.Add(line);
        }
        target.Streams["Header"] = BitConverter.GetBytes(lines.Count);
        target.Streams["Data"] = Binary.Build(w => { foreach (var l in lines) w.Block(l); });
    }

    static List<byte[]> Blocks(byte[] data)
    {
        var result = new List<byte[]>();
        for (var p = 0; p + 4 <= data.Length;)
        {
            var size = BitConverter.ToInt32(data, p);
            if (size < 0 || p + 4 + size > data.Length) throw new PartException(T("The footprint library is damaged.", "Thư viện footprint bị hỏng."));
            result.Add(data.Skip(p + 4).Take(size).ToArray());
            p += 4 + size;
        }
        return result;
    }

    /// <summary>First 13 bytes of every object: layer, flags, and no net, polygon or component.</summary>
    static void Start(BinaryWriter w, PcbLayer layer) { w.Write((byte)layer); w.Write((byte)0x0C); w.Write((byte)0); for (var i = 0; i < 10; i++) w.Write((byte)0xFF); }

    /// <summary>The same layer in the numbering of newer Altium versions.</summary>
    static int NewLayer(PcbLayer layer) => layer switch
    {
        PcbLayer.TopCopper => 0x01000001,
        PcbLayer.BottomCopper => 0x0100FFFF,
        >= PcbLayer.TopOverlay and <= PcbLayer.TopSolder => 0x01030006 + (layer - PcbLayer.TopOverlay),
        PcbLayer.MultiLayer => 0x0103000F,
        >= (PcbLayer)57 and <= (PcbLayer)72 => 0x01020000 | ((int)layer - 56), // mechanical 1 to 16
        _ => throw new ArgumentOutOfRangeException(nameof(layer)),
    };

    static byte[] Object(byte kind, Action<BinaryWriter> body) => Binary.Build(w => { w.Write(kind); w.Block(Binary.Build(body)); });

    static byte[] Track(Track t) => Object(TrackKind, w =>
    {
        Start(w, t.Layer);
        w.Write(Units(t.X1)); w.Write(Units(t.Y1)); w.Write(Units(t.X2)); w.Write(Units(t.Y2)); w.Write(Units(t.Width));
        w.Write(0L); w.Write(NewLayer(t.Layer)); w.Write(0);
    });

    static byte[] Arc(PcbArc a) => Object(ArcKind, w =>
    {
        Start(w, a.Layer);
        w.Write(Units(a.X)); w.Write(Units(a.Y)); w.Write(Units(a.Radius)); w.Write(a.Start); w.Write(a.End); w.Write(Units(a.Width));
        w.Write(new byte[7]); w.Write(NewLayer(a.Layer)); w.Write(0);
    });

    // The end of the pad block: paste and mask rules, thermal relief and other defaults, as Altium 26 writes them.
    // They were taken from pads it saved, and are 142 bytes long; Altium refuses the whole footprint when one byte is out of place.
    static readonly byte[] SurfacePad = Binary.FromHex("0000000000000000a08601000400a0860100400d0300400d030000000000409c0000000000000000000000000000000000000000000001000001000000409c000000000000000000000000000000000000000000000000000000000000000000000000000000ffffff7fffffff7f00011a0000000000000000000000010300000000000000000000000000000000");
    static readonly byte[] HolePad = Binary.FromHex("0100000000000000a08601000400a0860100400d0300400d030000000000409c000000000000000000000000000000000000000000000f000301000000409c000000000000000000000000000000000000000000000000000000000000000000000000000000ffffff7fffffff7f00011a0000000000000000000000010300000000000000000000000000000000");

    static byte[] Pad(Pad p) => Binary.Build(w =>
    {
        w.Write(PadKind);
        w.Block(Binary.ShortText(p.Name)); w.Block([0]); w.Block(Binary.ShortText("|&|0")); w.Block([0]);
        w.Block(Binary.Build(b =>
        {
            Start(b, p.Layer);
            b.Write(Units(p.X)); b.Write(Units(p.Y));
            for (var i = 0; i < 3; i++) { b.Write(Units(p.Width)); b.Write(Units(p.Height)); }  // top, middle and bottom
            b.Write(Units(p.Hole));
            var shape = (byte)(p.Round ? 1 : 2);
            b.Write(shape); b.Write(shape); b.Write(shape);
            b.Write(p.Rotation);
            var rest = (byte[])(p.Hole > 0 ? HolePad : SurfacePad).Clone();
            rest[0] = (byte)(p.Plated ? 1 : 0);
            rest[185 - 60] = (byte)(p.Round ? 1 : 3);
            b.Write(rest);
        }));
        w.Block(p.Slot > 0 ? Slot(p) : []);
    });

    /// <summary>The optional last block of a pad. It repeats size and shape for the inner layers and describes the hole.</summary>
    static byte[] Slot(Pad p) => Binary.Build(w =>
    {
        var shape = (byte)(p.Round ? 1 : 2);
        for (var i = 0; i < 29; i++) w.Write(Units(p.Width));
        for (var i = 0; i < 29; i++) w.Write(Units(p.Height));
        for (var i = 0; i < 29; i++) w.Write(shape);
        w.Write((byte)0);
        w.Write((byte)2);               // a slot
        w.Write(Units(p.Slot)); w.Write(p.SlotRotation);
        w.Write(new byte[2 * 32 * 4]);  // the hole is in the middle on every layer
        w.Write((byte)0);
        for (var i = 0; i < 32; i++) w.Write(shape);
        w.Write(new byte[32]);          // no rounded corners
    });

    static byte[] Region(PcbRegion a) => Object(RegionKind, w =>
    {
        Start(w, a.Layer); w.Write(0); w.Write((byte)0);
        w.Block(new AltiumRecord().Set("V7_LAYER", a.Layer switch
            {
                PcbLayer.TopCopper => "TOP", PcbLayer.BottomCopper => "BOTTOM", PcbLayer.TopOverlay => "TOPOVERLAY", PcbLayer.BottomOverlay => "BOTTOMOVERLAY",
                PcbLayer.TopPaste => "TOPPASTE", PcbLayer.TopSolder => "TOPSOLDER", _ => throw new ArgumentOutOfRangeException(nameof(a)),
            }).Set("NAME", " ").Set("KIND", 0).Set("SUBPOLYINDEX", -1).Set("UNIONINDEX", 0).Set("ARCRESOLUTION", "0.5mil").Set("ISSHAPEBASED", "FALSE")
            .Set("CAVITYHEIGHT", "0mil").ToBytes().Skip(1).ToArray());
        w.Write(a.Points.Count);
        foreach (var (x, y) in a.Points) { w.Write((double)Units(x)); w.Write((double)Units(y)); }
    });

    static byte[] Body(Footprint f, Model3D m, string id)
    {
        // As Altium does, the outline and heights are those of the model.
        var (left, bottom, right, top) = Extent(f);
        var (low, high) = (0.0, f.Height);
        if (StepSize.Of(m) is { } box) (left, bottom, right, top, low, high) = (box.MinX, box.MinY, box.MaxX, box.MaxY, box.MinZ, box.MaxZ);
        var text = new AltiumRecord().Set("V7_LAYER", "MECHANICAL1").Set("NAME", " ").Set("KIND", 0).Set("SUBPOLYINDEX", -1).Set("UNIONINDEX", 0)
            .Set("ARCRESOLUTION", "0.5mil").Set("ISSHAPEBASED", "FALSE").Set("CAVITYHEIGHT", "0mil").Set("STANDOFFHEIGHT", Mil(low))
            .Set("OVERALLHEIGHT", Mil(high)).Set("BODYPROJECTION", 0).Set("BODYCOLOR3D", 8421504).Set("BODYOPACITY3D", "1.000")
            .Set("IDENTIFIER", "").Set("TEXTURE", "").Set("TEXTURECENTERX", "0mil").Set("TEXTURECENTERY", "0mil").Set("TEXTURESIZEX", "0mil")
            .Set("TEXTURESIZEY", "0mil").Set("TEXTUREROTATION", " 0.00000000000000E+0000").Set("MODELID", id).Set("MODEL.CHECKSUM", unchecked((uint)Checksum(m.Step)).ToString(CultureInfo.InvariantCulture))
            .Set("MODEL.EMBED", "TRUE").Set("MODEL.NAME", OneLine(m.Name)).Set("MODEL.2D.X", Mil(m.X)).Set("MODEL.2D.Y", Mil(m.Y)).Set("MODEL.2D.ROTATION", "0.000")
            .Set("MODEL.3D.ROTX", Angle(m.RotX)).Set("MODEL.3D.ROTY", Angle(m.RotY)).Set("MODEL.3D.ROTZ", Angle(m.RotZ)).Set("MODEL.3D.DZ", Mil(m.Z))
            .Set("MODEL.MODELTYPE", 1).Set("MODEL.MODELSOURCE", "Undefined").ToBytes().Skip(1).ToArray(); // this one has no leading separator
        text = Encoding.Default.GetBytes(Encoding.Default.GetString(text).Replace("|BODYCOLOR3D=", "|ARCRESOLUTION=0.5mil|BODYCOLOR3D=")); // a second time, as Altium does
        return Object(BodyKind, w =>
        {
            Start(w, (PcbLayer)57); w.Write(0); w.Write((byte)0);
            w.Block(text);
            w.Write(4);
            foreach (var (x, y) in new[] { (left, bottom), (right, bottom), (right, top), (left, top) }) { w.Write((double)Units(x)); w.Write((double)Units(y)); }
        });
    }

    /// <summary>The part's body as drawn on the assembly layer, or else the area of the pads.</summary>
    static (double, double, double, double) Extent(Footprint f)
    {
        var points = f.Tracks.Where(t => t.Layer == PcbLayer.Assembly).SelectMany(t => new[] { (t.X1, t.Y1), (t.X2, t.Y2) })
            .Concat(f.Arcs.Where(a => a.Layer == PcbLayer.Assembly).SelectMany(a => new[] { (a.X - a.Radius, a.Y - a.Radius), (a.X + a.Radius, a.Y + a.Radius) })).ToList();
        if (points.Count == 0) points = f.Pads.SelectMany(p => { var r = Math.Max(p.Width, p.Height) / 2; return new[] { (p.X - r, p.Y - r), (p.X + r, p.Y + r) }; }).ToList();
        if (points.Count == 0) points = [(-1, -1), (1, 1)];
        return (points.Min(p => p.Item1), points.Min(p => p.Item2), points.Max(p => p.Item1), points.Max(p => p.Item2));
    }

    /// <summary>Altium's check value of a model: every byte times its position, the first counting as position 1.</summary>
    public static int Checksum(byte[] data)
    {
        var sum = data.Length > 0 ? (uint)data[0] : 0;
        for (var i = 1; i < data.Length; i++) sum += data[i] * (uint)i;
        return (int)sum;
    }

    static byte[] Block(AltiumRecord r) => Binary.Build(w => w.Block(r.ToBytes()));
    static int Units(double mm) => (int)Math.Round(mm / MmPerMil * UnitsPerMil);
    static string Text(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    static string Mil(double mm) => Text(mm / MmPerMil) + "mil";
    static string Angle(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
    static string OneLine(string s) => s.Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/');

    // ---- reading

    /// <summary>Reads what is needed to list and draw the footprints. Unknown objects are skipped.</summary>
    public static List<Footprint> Read(byte[] file) => Footprints(CompoundFile.Read(file)).Select(f => ReadFootprint(f.Footprint.Streams["Data"])).ToList();

    static Footprint ReadFootprint(byte[] data)
    {
        var f = new Footprint();
        using var r = new BinaryReader(new MemoryStream(data));
        byte[] Next() { var n = r.ReadInt32(); if (n < 0 || n > data.Length) throw new EndOfStreamException(); return r.ReadBytes(n); }
        static string Name(byte[] b) => b.Length < 1 ? "" : Encoding.Default.GetString(b, 1, Math.Min(b[0], b.Length - 1));
        static double Mm(byte[] b, int at) => BitConverter.ToInt32(b, at) / UnitsPerMil * MmPerMil;
        try
        {
            f.Name = Name(Next());
            while (r.BaseStream.Position < data.Length)
            {
                var kind = r.ReadByte();
                var b = Next();
                switch (kind)
                {
                    case PadKind:
                        Next(); Next(); Next(); var m = Next(); var hole = Next();
                        var slot = hole.Length >= 275 && hole[262] == 2;
                        f.Pads.Add(new(Name(b), Mm(m, 13), Mm(m, 17), Mm(m, 21), Mm(m, 25), m[49] == 1, BitConverter.ToDouble(m, 52), Mm(m, 45), m[60] != 0)
                        {
                            Layer = (PcbLayer)m[0], Slot = slot ? Mm(hole, 263) : 0, SlotRotation = slot ? BitConverter.ToDouble(hole, 267) : 0,
                        });
                        break;
                    case TextKind: Next(); break;
                    case TrackKind: f.Tracks.Add(new(Mm(b, 13), Mm(b, 17), Mm(b, 21), Mm(b, 25), Mm(b, 29), (PcbLayer)b[0])); break;
                    case ArcKind: f.Arcs.Add(new(Mm(b, 13), Mm(b, 17), Mm(b, 21), BitConverter.ToDouble(b, 25), BitConverter.ToDouble(b, 33), Mm(b, 41), (PcbLayer)b[0])); break;
                    case RegionKind:
                        var at = 22 + BitConverter.ToInt32(b, 18); var count = BitConverter.ToInt32(b, at);
                        f.Regions.Add(new(Enumerable.Range(0, count).Select(i => (BitConverter.ToDouble(b, at + 4 + 16 * i) / UnitsPerMil * MmPerMil, BitConverter.ToDouble(b, at + 12 + 16 * i) / UnitsPerMil * MmPerMil)).ToList(), (PcbLayer)b[0]));
                        break;
                    case BodyKind: f.Has3D = true; break;
                }
            }
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or IndexOutOfRangeException) { } // show what could be read
        return f;
    }
}
