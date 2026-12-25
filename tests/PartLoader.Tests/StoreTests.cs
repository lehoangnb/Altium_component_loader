using PartLoader.Core;
using PartLoader.Core.Altium;

namespace PartLoader.Tests;

public class StoreTests : WithFolder
{
    PartStore Store => new(Folder);
    string[] Symbols => SchLib.Names(File.ReadAllBytes(Store.SchLibPath)).ToArray();
    string[] Footprints => PcbLib.Read(File.ReadAllBytes(Store.PcbLibPath)).Select(f => f.Name).ToArray();
    static Dictionary<string, byte[]> Streams(CompoundStorage s, string path = "") => s.Streams.ToDictionary(x => path + x.Key, x => x.Value)
        .Concat(s.Storages.SelectMany(x => Streams(x.Value, path + x.Key + "/"))).ToDictionary(x => x.Key, x => x.Value);

    /// <summary>A part with drawings of its own: the pads are shifted by the number.</summary>
    static PartFiles Part(string name, int number, string? footprintName = null, bool with3D = true)
    {
        var d = Samples.Drawing(with3D);
        d.Symbol!.Name = name;
        d.Footprint!.Name = d.Symbol.Footprint = footprintName ?? "FP-" + name;
        d.Footprint.Pads[0] = d.Footprint.Pads[0] with { X = d.Footprint.Pads[0].X + number };
        return new(name, "SnapEDA", SchLib.Write(d.Symbol, @"C:\Users\Supplier\other.PcbLib"), PcbLib.Write(d.Footprint), name + number);
    }

    [Fact]
    public void All_parts_share_one_library_and_link_to_it()
    {
        for (var i = 1; i <= 3; i++) Store.Save(Part("PART" + i, i));
        Assert.Equal(["PartLoader.PcbLib", "PartLoader.SchLib", "PartLoader.json"], Directory.GetFiles(Folder).Select(Path.GetFileName).Where(f => !f!.EndsWith(".bak")).OrderBy(f => f, StringComparer.Ordinal));
        Assert.Empty(Directory.GetDirectories(Folder));
        Assert.Equal(["PART1", "PART2", "PART3"], Symbols.OrderBy(s => s));
        Assert.Equal(["FP-PART1", "FP-PART2", "FP-PART3"], Footprints.OrderBy(s => s));
        foreach (var s in CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath)).Storages.Values)
        {
            var text = System.Text.Encoding.Default.GetString(s.Streams["Data"]);
            Assert.Contains($"|ModelDatafile0={Store.PcbLibPath}|", text);
            Assert.DoesNotContain("Supplier", text);
        }
        Assert.Equal(["PART3", "PART2", "PART1"], Store.List().Select(p => p.Symbol));
        Assert.All(Store.List(), p => Assert.Equal("FP-" + p.Name, p.Footprint));
    }

    [Fact]
    public void Lists_inside_the_libraries_name_every_part()
    {
        for (var i = 1; i <= 3; i++) Store.Save(Part("PART" + i, i));
        var header = System.Text.Encoding.Default.GetString(CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath)).Streams["FileHeader"]);
        Assert.Contains("|CompCount=3|", header);
        Assert.Contains("|LibRef2=PART3|", header);
        var library = CompoundFile.Read(File.ReadAllBytes(Store.PcbLibPath)).Storages["Library"];
        var data = library.Streams["Data"];
        Assert.Equal(3, BitConverter.ToInt32(data, 4 + BitConverter.ToInt32(data, 0)));
        var toc = library.Storages["ComponentParamsTOC"].Streams["Data"];
        Assert.Equal(toc.Length - 4, BitConverter.ToInt32(toc, 0));
        Assert.Equal(3, System.Text.Encoding.Default.GetString(toc).Split(["Name="], StringSplitOptions.None).Length - 1);
        Assert.Equal(0, toc[toc.Length - 1]);
        var models = library.Storages["Models"].Streams;
        Assert.Equal(3, BitConverter.ToInt32(models["Header"], 0));
        Assert.All(["0", "1", "2"], n => Assert.Equal(Samples.Step, Binary.Inflate(models[n], 0)));
    }

    [Fact]
    public void Adding_leaves_the_parts_in_the_library_as_they_are()
    {
        Store.Save(Part("PART1", 1));
        var (sch, pcb) = (Streams(CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath))), Streams(CompoundFile.Read(File.ReadAllBytes(Store.PcbLibPath))));
        Store.Save(Part("PART2", 2)); Store.Save(Part("PART1", 3));
        var (sch2, pcb2) = (Streams(CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath))), Streams(CompoundFile.Read(File.ReadAllBytes(Store.PcbLibPath))));
        foreach (var s in sch.Where(s => s.Key != "FileHeader")) Assert.Equal(s.Value, sch2[s.Key]);
        foreach (var s in pcb.Where(s => s.Key is not ("Library/Data" or "Library/ComponentParamsTOC/Data" or "Library/Models/Header" or "Library/Models/Data"))) Assert.Equal(s.Value, pcb2[s.Key]);
    }

    [Fact]
    public void Same_name_with_another_drawing_is_added_under_a_new_name()
    {
        var first = Store.Save(Part("PART", 1));
        Assert.Equal(first.Symbol, Store.Save(Part("PART", 1)).Symbol);
        Assert.Single(Symbols);
        var second = Store.Save(Part("PART", 2));
        Assert.Equal(("PART_2", "FP-PART_2"), (second.Symbol, second.Footprint));
        Assert.Equal(["PART", "PART_2"], Symbols.OrderBy(s => s));
        Assert.Equal("FP-PART_2", SchLib.Read(File.ReadAllBytes(Store.SchLibPath)).Single(s => s.Name == "PART_2").Footprint);
        Assert.Equal(["FP-PART", "FP-PART_2"], Footprints.OrderBy(s => s));
    }

    [Fact]
    public void A_footprint_is_shared_when_its_drawing_is_the_same()
    {
        Store.Save(Part("A", 1, "SOIC8")); Store.Save(Part("B", 1, "SOIC8", with3D: false));
        Assert.Equal(["SOIC8"], Footprints);
        Assert.Equal("SOIC8_2", Store.Save(Part("C", 2, "SOIC8")).Footprint);
        Assert.Equal("SOIC8_2", Store.Save(Part("D", 2, "SOIC8")).Footprint);
        Assert.Equal(2, Footprints.Length);
    }

    [Fact]
    public void A_footprint_without_3D_does_not_hide_one_that_has_it()
    {
        Store.Save(Part("A", 1, "SOIC8", with3D: false));
        Assert.Equal("SOIC8_2", Store.Save(Part("B", 1, "SOIC8")).Footprint);
    }

    [Fact]
    public void The_library_decides_which_parts_exist()
    {
        Store.Save(Part("PART1", 1)); Store.Save(Part("PART2", 2));
        // As if the user had deleted PART1 and drawn MINE in Altium.
        File.WriteAllBytes(Store.SchLibPath, SchLib.Merge(Part("PART2", 2).SchLib, Part("MINE", 0).SchLib!, null, new Dictionary<string, string>()).File);
        Assert.Equal(["PART2", "MINE"], Store.List().Select(p => p.Symbol));
        Assert.Equal("PART1", Store.Save(Part("PART1", 1)).Symbol);
        Assert.Equal(3, Symbols.Length);
    }

    [Fact]
    public void A_library_in_use_is_reported_and_kept()
    {
        Store.Save(Part("PART1", 1));
        var before = File.ReadAllBytes(Store.PcbLibPath);
        using (File.Open(Store.PcbLibPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Contains("Altium", Assert.Throws<PartException>(() => Store.Save(Part("PART2", 2))).Message);
        Assert.Equal(before, File.ReadAllBytes(Store.PcbLibPath));
        Assert.DoesNotContain(Directory.GetFiles(Folder), f => f.EndsWith(".new"));
        Assert.Equal("PART2", Store.Save(Part("PART2", 2)).Symbol);
    }

    [Fact]
    public void A_damaged_library_is_never_replaced()
    {
        File.WriteAllText(Store.SchLibPath, "damaged");
        Assert.ThrowsAny<PartException>(() => Store.Save(Part("PART1", 1)));
        Assert.Equal("damaged", File.ReadAllText(Store.SchLibPath));
    }

    [Fact]
    public void A_new_library_is_empty_and_takes_parts_like_any_other()
    {
        Store.Create();
        Assert.Empty(Store.List()); Assert.Empty(Symbols); Assert.Empty(Footprints);
        Assert.Equal([Store.SchLibPath, Store.PcbLibPath], Store.Libraries);
        Assert.Contains("|CompCount=0|", System.Text.Encoding.Default.GetString(CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath)).Streams["FileHeader"]).Replace("\0", "|"));
        Assert.False(Store.Repair());
        Store.Save(Part("PART1", 1));
        Assert.Equal(["PART1"], Symbols); Assert.Equal(["FP-PART1"], Footprints);

        // What is there already stays; only the missing file is made.
        var before = File.ReadAllBytes(Store.SchLibPath);
        File.Delete(Store.PcbLibPath);
        Store.Create();
        Assert.Equal(before, File.ReadAllBytes(Store.SchLibPath)); Assert.Empty(Footprints);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Folders_of_version_1_0_are_copied_once(bool installed)
    {
        if (installed) Store.Create(); // the installer comes before the program
        for (var i = 1; i <= 2; i++)
        {
            var (part, dir) = (Part("OLD" + i, i), Directory.CreateDirectory(At("OLD" + i)).FullName);
            File.WriteAllBytes(Path.Combine(dir, $"OLD{i}.SchLib"), part.SchLib!); File.WriteAllBytes(Path.Combine(dir, $"OLD{i}.PcbLib"), part.PcbLib!);
            File.WriteAllText(Path.Combine(dir, "part.json"), $$"""{"Name":"OLD{{i}}","Manufacturer":"TI","Source":"SamacSys","Symbol":"OLD{{i}}","ContentId":"{{i}}"}""");
        }
        Directory.CreateDirectory(At("BROKEN")); File.WriteAllText(At(@"BROKEN\part.json"), "{");
        Directory.CreateDirectory(At("NOTES"));
        Assert.Equal(2, Store.AdoptFolders());
        Assert.Equal(["OLD1", "OLD2"], Symbols.OrderBy(s => s));
        Assert.All(Store.List(), p => Assert.Equal(("TI", "SamacSys"), (p.Manufacturer, p.Source)));
        Assert.True(File.Exists(At(@"OLD1\OLD1.SchLib")));
        Assert.Equal(0, Store.AdoptFolders());
    }

    [Fact]
    public void A_name_that_version_1_0_spoiled_is_repaired()
    {
        var part = Part("OLD", 1, "SOIC8");
        var file = CompoundFile.Read(part.PcbLib!);
        var fp = file.Storages["SOIC8"]; file.Storages.Remove("SOIC8"); file.Storages["SOIC8,"] = fp;
        var data = fp.Streams["Data"];
        fp.Streams["Data"] = new byte[] { 7, 0, 0, 0, 6 }.Concat(System.Text.Encoding.ASCII.GetBytes("SOIC8,")).Concat(data.Skip(4 + 6)).ToArray();
        Assert.Equal("SOIC8,", PcbLib.Read(CompoundFile.Write(file)).Single().Name);
        Assert.Equal("SOIC8", Store.Save(part with { PcbLib = CompoundFile.Write(file) }).Footprint);
        Assert.Equal(["SOIC8"], Footprints);
        Assert.Equal("SOIC8", SchLib.Read(File.ReadAllBytes(Store.SchLibPath)).Single().Footprint);
    }

    [Fact]
    public void A_part_may_lack_symbol_or_footprint()
    {
        Assert.Equal("", Store.Save(Samples.Files("F") with { SchLib = null }).Symbol);
        Assert.Equal("TEST-IC/8", Store.Save(Samples.Files("S") with { PcbLib = null }).Symbol);
        Assert.Equal(["S", "F"], Store.List().Select(p => p.Name));
    }

    [Theory, InlineData(@"D:\Tài liệu\x"), InlineData(@"D:\a|b"), InlineData("relative"), InlineData(@"\\server\share")]
    public void Paths_Altium_cannot_use_are_refused(string path) => Assert.Throws<PartException>(() => new PartStore(path).Save(Samples.Files()));

    [Fact]
    public void Password_is_not_readable_in_the_settings_file()
    {
        var file = At(@"new\settings.json");
        new Settings { Email = "me@example.com", Password = "s3cret-é" }.Save(file);
        Assert.DoesNotContain("s3cret", File.ReadAllText(file));
        Assert.Equal("s3cret-é", Settings.Load(file).Password);
        File.WriteAllText(file, "{broken");
        Assert.True(PartStore.IsUsablePath(Settings.Load(file).LibraryFolder));
        Assert.Throws<PartException>(() => new Settings { Proxy = "not a proxy" }.CreateProxy());
    }
}
