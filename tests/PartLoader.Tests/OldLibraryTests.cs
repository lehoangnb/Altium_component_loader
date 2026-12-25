using System.Text;
using PartLoader.Core;
using PartLoader.Core.Altium;
using PartLoader.Core.Bridge;
using PartLoader.Core.Sources;

namespace PartLoader.Tests;

/// <summary>Removing parts, and adding those of older loaders.</summary>
public class OldLibraryTests : WithFolder
{
    PartStore Store => new(At("Store"));
    string Old => Directory.CreateDirectory(At("Old")).FullName;
    static readonly IReadOnlyDictionary<string, string> NoNames = new Dictionary<string, string>();
    List<Symbol> Symbols => SchLib.Read(File.ReadAllBytes(Store.SchLibPath));
    string[] Footprints => PcbLib.Read(File.ReadAllBytes(Store.PcbLibPath)).Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    static PartFiles Part(string name, int number, string? footprint = null, params (string, string)[] parameters)
    {
        var d = Samples.Drawing();
        d.Symbol!.Name = name;
        d.Footprint!.Name = d.Symbol.Footprint = footprint ?? "FP-" + name;
        d.Footprint.Pads[0] = d.Footprint.Pads[0] with { X = d.Footprint.Pads[0].X + number };
        d.Footprint.Model = d.Footprint.Model! with { Step = Encoding.ASCII.GetBytes("model of " + d.Footprint.Name) };
        d.Symbol.Parameters.Clear();
        foreach (var (k, v) in parameters) d.Symbol.Parameters.Add(new(k, v));
        return new(name, "SnapEDA", SchLib.Write(d.Symbol, @"C:\old\other.PcbLib"), PcbLib.Write(d.Footprint), name + number);
    }

    /// <summary>One pair of libraries with all the parts, as the SamacSys loader has it.</summary>
    void WriteOld(string name, params PartFiles[] parts)
    {
        byte[]? sch = null, pcb = null;
        foreach (var p in parts) { sch = SchLib.Merge(sch, p.SchLib!, null, NoNames).File; pcb = PcbLib.Merge(pcb, p.PcbLib!).File; }
        File.WriteAllBytes(Path.Combine(Old, name + ".SchLib"), sch!); File.WriteAllBytes(Path.Combine(Old, name + ".PcbLib"), pcb!);
    }

    static Dictionary<string, byte[]> Streams(CompoundStorage s, string path = "") => s.Streams.ToDictionary(x => path + x.Key, x => x.Value)
        .Concat(s.Storages.SelectMany(x => Streams(x.Value, path + x.Key + "/"))).ToDictionary(x => x.Key, x => x.Value);

    /// <summary>Every footprint finds its own model: the number of the line that has its ID is also that of the model.</summary>
    static void CheckModels(byte[] pcbLib)
    {
        var file = CompoundFile.Read(pcbLib);
        var models = file.Storages["Library"].Storages["Models"].Streams;
        var lines = Encoding.Default.GetString(models["Data"]).Split(["EMBED="], StringSplitOptions.None).Skip(1).ToList();
        Assert.Equal(lines.Count, BitConverter.ToInt32(models["Header"], 0));
        Assert.Equal(lines.Count + 2, models.Count);
        foreach (var f in PcbLib.Read(pcbLib))
        {
            var id = System.Text.RegularExpressions.Regex.Match(Encoding.Default.GetString(file.Storages[f.Name].Streams["Data"]), @"\|MODELID=([^|]+)").Groups[1].Value;
            Assert.Equal("model of " + f.Name, Encoding.ASCII.GetString(Binary.Inflate(models[lines.FindIndex(l => l.Contains(id)).ToString()], 0)));
        }
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void Removing_is_the_reverse_of_adding(int gone)
    {
        // The long name needs an entry in the list of section names.
        string Name(int i) => i == 2 ? "PART2-WITH-A-NAME-LONGER-THAN-A-STORAGE" : "PART" + i;
        for (var i = 1; i <= 3; i++) Store.Save(Part(Name(i), i, "FP" + i));
        var before = (Sch: Streams(CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath))), Pcb: Streams(CompoundFile.Read(File.ReadAllBytes(Store.PcbLibPath))));
        Store.Remove([Store.List().Single(p => p.Symbol == Name(gone))]);

        var left = Enumerable.Range(1, 3).Where(i => i != gone).ToArray();
        Assert.Equal(left.Select(Name), Symbols.Select(s => s.Name).OrderBy(n => n));
        Assert.Equal(left.Select(i => "FP" + i), Footprints);
        Assert.Equal(left.Select(Name), Store.List().Select(p => p.Name).OrderBy(n => n));
        CheckModels(File.ReadAllBytes(Store.PcbLibPath));

        var (sch, pcb) = (CompoundFile.Read(File.ReadAllBytes(Store.SchLibPath)), CompoundFile.Read(File.ReadAllBytes(Store.PcbLibPath)));
        foreach (var s in Streams(sch).Where(s => s.Key.EndsWith("/Data"))) Assert.Equal(before.Sch[s.Key], s.Value);
        foreach (var s in Streams(pcb).Where(s => s.Key.StartsWith("FP"))) Assert.Equal(before.Pcb[s.Key], s.Value);
        var header = Encoding.Default.GetString(sch.Streams["FileHeader"]);
        Assert.Contains("|CompCount=2|", header); Assert.DoesNotContain("LibRef2=", header); Assert.DoesNotContain("PartCount2=", header);
        for (var i = 0; i < 2; i++) Assert.Contains($"|LibRef{i}={Name(left[i])}|", header);
        Assert.Equal(gone != 2, sch.Streams.ContainsKey("SectionKeys"));
        var library = pcb.Storages["Library"];
        var at = 4 + BitConverter.ToInt32(library.Streams["Data"], 0);
        Assert.Equal(2, BitConverter.ToInt32(library.Streams["Data"], at));
        Assert.Equal(at + 4 + 2 * (4 + 1 + 3), library.Streams["Data"].Length);
        var toc = library.Storages["ComponentParamsTOC"].Streams["Data"];
        Assert.Equal(toc.Length - 4, BitConverter.ToInt32(toc, 0));
        Assert.DoesNotContain($"Name=FP{gone}|", Encoding.Default.GetString(toc));

        // And the part can come back.
        Assert.Equal(Name(gone), Store.Save(Part(Name(gone), gone, "FP" + gone)).Symbol);
        CheckModels(File.ReadAllBytes(Store.PcbLibPath));
        Assert.Equal(3, Store.List().Count);
    }

    [Fact]
    public void A_long_footprint_name_listed_by_Altium_is_removed_too()
    {
        byte[] Entry(string s) => Binary.Build(w => w.Block(Binary.ShortText(s)));
        var file = CompoundFile.Read(PcbLib.Merge(Part("A", 1, "FP1").PcbLib, Part("B", 2, "FP2").PcbLib!).File);
        file.Streams["SectionKeys"] = Binary.Build(w => { w.Write(2); foreach (var s in new[] { "FP1", "S1", "FP2", "S2" }) w.Write(Entry(s)); });
        var after = CompoundFile.Read(PcbLib.Remove(CompoundFile.Write(file), new HashSet<string> { "FP1" })!);
        Assert.Equal(new byte[] { 1, 0, 0, 0 }.Concat(Entry("FP2")).Concat(Entry("S2")), after.Streams["SectionKeys"]);
    }

    [Fact]
    public void A_footprint_stays_while_another_part_uses_it()
    {
        Store.Save(Part("A", 1, "SOIC8")); Store.Save(Part("B", 1, "SOIC8"));
        Store.Save(Part("ONLY", 5, "ONLY") with { SchLib = null });
        Store.Remove(Store.List().Where(p => p.Name == "A").ToList());
        Assert.Equal(["ONLY", "SOIC8"], Footprints);
        Store.Remove(Store.List().Where(p => p.Name == "ONLY").ToList());
        Assert.Equal(["SOIC8"], Footprints);
        Assert.Equal(["B"], Store.List().Select(p => p.Name));
    }

    [Fact]
    public void Removing_the_last_part_leaves_only_the_backup()
    {
        Store.Save(Part("A", 1));
        Store.Remove(Store.List());
        Assert.Empty(Store.List());
        Assert.False(File.Exists(Store.SchLibPath)); Assert.False(File.Exists(Store.PcbLibPath));
        Assert.Equal(["A"], SchLib.Names(File.ReadAllBytes(Store.SchLibPath + ".bak")));
        Assert.Equal("A", Store.Save(Part("A", 1)).Symbol);
    }

    [Fact]
    public void Nothing_is_removed_while_one_library_is_in_use()
    {
        Store.Save(Part("A", 1)); Store.Save(Part("B", 2));
        var before = File.ReadAllBytes(Store.SchLibPath);
        using (File.Open(Store.PcbLibPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Contains("Altium", Assert.Throws<PartException>(() => Store.Remove(Store.List())).Message);
        Assert.Equal(before, File.ReadAllBytes(Store.SchLibPath));
        Assert.Equal(2, Store.List().Count);
    }

    [Fact]
    public void Only_the_chosen_parts_are_taken_from_an_old_library()
    {
        WriteOld("SamacSys", Part("A", 1, null, ("Manufacturer_Name", "TI")), Part("B", 2), Part("C", 3, null, ("MF", "{'manufacturer': u'Taiwan Semiconductor'}")));
        var before = Directory.GetFiles(Old).ToDictionary(f => f, File.ReadAllBytes);
        var (parts, damaged) = OldLibrary.Read(Old, Store.Root);
        Assert.Empty(damaged);
        Assert.Equal([("A", "TI", "SamacSys"), ("B", "", "Thư viện cũ"), ("C", "Taiwan Semiconductor", "SnapEDA")], parts.Select(p => (p.Name, p.Manufacturer, p.Source)));
        Assert.All(parts, p => Assert.True(p.HasFootprint));

        Store.Save(Part("A", 9));
        var added = Store.Import(parts.Where(p => p.Name != "B").ToList());
        Assert.Equal([("A", "A_2", "FP-A_2"), ("C", "C", "FP-C")], added.Select(p => (p.Name, p.Symbol, p.Footprint)));
        Assert.Equal(["FP-A", "FP-A_2", "FP-C"], Footprints);
        Assert.Equal(["A", "A_2", "C"], Symbols.Select(s => s.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(SchLib.Links(File.ReadAllBytes(Store.SchLibPath)), l => Assert.Equal(Store.PcbLibPath, l.Library));
        Assert.Equal(3, Store.List().Count);
        Assert.All(before, f => Assert.Equal(f.Value, File.ReadAllBytes(f.Key)));
    }

    [Fact]
    public void Many_files_are_added_at_once()
    {
        for (var i = 1; i <= 4; i++) WriteOld("P" + i, Part("P" + i, i));
        File.Delete(Path.Combine(Old, "P2.PcbLib"));
        var added = Store.Import(OldLibrary.Read(Old, Store.Root).Parts);
        Assert.Equal([("P1", "FP-P1"), ("P2", ""), ("P3", "FP-P3"), ("P4", "FP-P4")], added.Select(p => (p.Symbol, p.Footprint)).OrderBy(p => p.Symbol));
        CheckModels(File.ReadAllBytes(Store.PcbLibPath));
        // Its footprint may be in a library of the user's, so the link still names that.
        Assert.Equal(@"C:\old\other.PcbLib", SchLib.Links(File.ReadAllBytes(Store.SchLibPath)).Single(l => l.Symbol == "P2").Library);
    }

    [Fact]
    public void A_link_to_another_library_does_not_remove_a_footprint_of_that_name()
    {
        WriteOld("X", Part("X", 1, "SOT23"));
        File.Delete(Path.Combine(Old, "X.PcbLib"));
        Store.Import(OldLibrary.Read(Old, Store.Root).Parts);
        Store.Save(Part("Y", 1, "SOT23"));
        File.WriteAllBytes(Store.SchLibPath, SchLib.Remove(File.ReadAllBytes(Store.SchLibPath), new HashSet<string> { "Y" })!); // in Altium
        Store.Remove(Store.List());
        Assert.Equal(["SOT23"], Footprints);
    }

    [Fact]
    public void Copies_damaged_files_and_the_own_library_are_left_out()
    {
        Directory.CreateDirectory(Path.Combine(Old, "SnapEDA", "B")); Directory.CreateDirectory(Path.Combine(Old, "Backup_2026")); Directory.CreateDirectory(Path.Combine(Old, "History"));
        WriteOld("A", Part("A", 1)); WriteOld(@"SnapEDA\B\B", Part("B", 2)); WriteOld(@"Backup_2026\C", Part("C", 3)); WriteOld(@"History\D", Part("D", 4));
        File.WriteAllText(Path.Combine(Old, "bad.SchLib"), "damaged");
        new PartStore(Path.Combine(Old, "Mine")).Save(Part("E", 5));
        var (parts, damaged) = OldLibrary.Read(Old, Path.Combine(Old, "Mine"));
        Assert.Equal(["A", "B"], parts.Select(p => p.Name).OrderBy(n => n));
        Assert.Equal(["bad.SchLib"], damaged.Select(Path.GetFileName));
    }

    [Fact]
    public void Older_loaders_are_found_by_their_buttons()
    {
        WriteOld("SamacSys", Part("A", 1));
        var version = Directory.CreateDirectory(At(@"Altium\Altium Designer {1}")).FullName;
        File.WriteAllText(Path.Combine(version, "DXP.RCS"), $"PL X Command='ScriptingSystem:RunScript' Params='ProjectName={Old}\\AltiumLL.PrjScr|ProcName=Run' End\r\nPL Y Params='ProjectName={At("gone")}\\a.PrjScr|ProcName=b' End\r\n");
        var folders = new AltiumMenu(At("Altium"), () => false).ScriptFolders;
        Assert.Equal([Old, At("gone")], folders);
        var found = OldLibrary.Find(folders);
        Assert.Equal(Old, found[0]); Assert.DoesNotContain(At("gone"), found);
    }
}
