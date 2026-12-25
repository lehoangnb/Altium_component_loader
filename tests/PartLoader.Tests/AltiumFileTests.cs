using PartLoader.Core;
using PartLoader.Core.Altium;

namespace PartLoader.Tests;

public class AltiumFileTests
{
    [Fact]
    public void Symbol_survives_writing_and_reading()
    {
        var before = Samples.Drawing().Symbol!;
        var after = Assert.Single(SchLib.Read(SchLib.Write(before, @"D:\x.PcbLib")));
        Assert.Equal(("TEST-IC/8", "Op amp, dual", "IC", "SOIC127P600X175-8N"), (after.Name, after.Description, after.Prefix, after.Footprint));
        Assert.Equal(before.Pins, after.Pins);
        Assert.Equal(before.Lines, after.Lines);
        Assert.Equal(before.Arcs, after.Arcs);
        Assert.Equal(before.Rectangles.Count, after.Rectangles.Count);
        Assert.Equal(before.Parameters, after.Parameters);
    }

    [Fact]
    public void Footprint_survives_writing_and_reading()
    {
        var before = Samples.Drawing().Footprint!;
        var after = Assert.Single(PcbLib.Read(PcbLib.Write(before)));
        Assert.Equal(before.Name, after.Name);
        Assert.True(after.Has3D);
        Assert.Equal(before.Pads.Count, after.Pads.Count);
        foreach (var (b, a) in before.Pads.Zip(after.Pads, (b, a) => (b, a)))
        {
            Assert.Equal((b.Name, b.Round, b.Rotation, b.Plated, b.Layer), (a.Name, a.Round, a.Rotation, a.Plated, a.Layer));
            foreach (var (x, y) in new[] { (b.X, a.X), (b.Y, a.Y), (b.Width, a.Width), (b.Height, a.Height), (b.Hole, a.Hole) }) Assert.Equal(x, y, 5);
        }
        Assert.Equal(before.Tracks.Select(t => t.Layer), after.Tracks.Select(t => t.Layer));
        Assert.Equal(before.Arcs.Select(a => (a.Start, a.End, a.Layer)), after.Arcs.Select(a => (a.Start, a.End, a.Layer)));
    }

    /// <summary>Altium refuses the footprint when this block has another length or a value one byte off.</summary>
    [Fact]
    public void Pad_block_has_the_layout_of_Altium()
    {
        var data = CompoundFile.Read(Samples.PcbLibFile()).Storages["SOIC127P600X175-8N"].Streams["Data"];
        var p = 4 + BitConverter.ToInt32(data, 0);
        foreach (var layer in new[] { 0x01000001, 0x01000001, 0x01000001, 0x0103000F, 0x0103000F, 0x0103000F })
        {
            Assert.Equal(2, data[p++]);
            for (var block = 0; block < 6; block++)
            {
                var size = BitConverter.ToInt32(data, p); p += 4;
                if (block == 4)
                {
                    Assert.Equal(202, size);
                    Assert.Equal(layer, BitConverter.ToInt32(data, p + 114));
                    Assert.Equal(int.MaxValue, BitConverter.ToInt32(data, p + 162)); // unused hole tolerances
                    Assert.Equal(int.MaxValue, BitConverter.ToInt32(data, p + 166));
                }
                p += size;
            }
        }
    }

    [Fact]
    public void Model_is_embedded_with_its_check_value()
    {
        var models = CompoundFile.Read(Samples.PcbLibFile()).Storages["Library"].Storages["Models"];
        Assert.Equal(1, BitConverter.ToInt32(models.Streams["Header"], 0));
        Assert.Equal(Samples.Step, Binary.Inflate(models.Streams["0"], 0));
        Assert.Contains($"CHECKSUM={PcbLib.Checksum(Samples.Step)}|", System.Text.Encoding.Default.GetString(models.Streams["Data"]));
        Assert.Equal(1 + 2 * 1 + 3 * 2, PcbLib.Checksum([1, 2, 3]));
    }

    /// <summary>A box of 1 x 2 x 0.5 inch, placed by an assembly that turns it on its side and lifts it by 0.1 inch.</summary>
    static byte[] BoxStep()
    {
        var s = new System.Text.StringBuilder("ISO-10303-21;\nHEADER;\nENDSEC;\nDATA;\n");
        var corners = new[] { "0.,0.,0.", "1.,0.,0.", "1.,2.,0.", "0.,2.,.5E0" };
        for (var i = 0; i < 4; i++) s.Append($"#{10 + i}=CARTESIAN_POINT('a;#99',({corners[i]}));\n#{20 + i}=VERTEX_POINT('',#{10 + i});\n");
        s.Append("#30=LINE('',#10,#31);\n#40=EDGE_CURVE('',#20,#21,#30,.T.);\n#41=EDGE_CURVE('',#22,#23,#30,.T.);\n#42=MANIFOLD_SOLID_BREP('',(#40,#41));\n");
        s.Append("#50=CARTESIAN_POINT('',(0.,0.,0.));\n#51=DIRECTION('',(0.,0.,1.));\n#52=DIRECTION('',(1.,0.,0.));\n#53=AXIS2_PLACEMENT_3D('',#50,#51,#52);\n");
        s.Append("#54=CARTESIAN_POINT('',(0.,0.,1.E-1));\n#55=DIRECTION('',(0.,-1.,0.));\n#56=AXIS2_PLACEMENT_3D('',#54,#55,#52);\n");
        s.Append("#60=(LENGTH_UNIT()NAMED_UNIT(*)SI_UNIT(.MILLI.,.METRE.));\n#61=LENGTH_MEASURE_WITH_UNIT(LENGTH_MEASURE(2.54E1),#60);\n#62=(CONVERSION_BASED_UNIT('INCH',#61)LENGTH_UNIT()NAMED_UNIT(#63));\n");
        s.Append("#64=(GEOMETRIC_REPRESENTATION_CONTEXT(3)GLOBAL_UNIT_ASSIGNED_CONTEXT((#62))REPRESENTATION_CONTEXT('',''));\n");
        s.Append("#70=ADVANCED_BREP_SHAPE_REPRESENTATION('',(#53,#42),#64);\n#71=SHAPE_REPRESENTATION('',(#42),#64);\n#72=SHAPE_REPRESENTATION('',(#56),#64);\n");
        s.Append("#73=ITEM_DEFINED_TRANSFORMATION('','',#53,#56);\n#74=(REPRESENTATION_RELATIONSHIP('','',#70,#72)REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION(#73)SHAPE_REPRESENTATION_RELATIONSHIP());\n");
        return System.Text.Encoding.ASCII.GetBytes(s.Append("#75=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#74,#99);\nENDSEC;\nEND-ISO-10303-21;\n").ToString());
    }

    [Fact]
    public void Size_of_a_model_is_that_of_the_whole_assembly_in_millimetres()
    {
        var b = StepSize.Of(new Model3D("box", BoxStep(), 0, 0, 90, 1, 0, 0))!.Value;
        // On its side the box takes 1 x 0.5 x 2 inch, turned by 90 degrees 0.5 x 1.
        double[] expected = [1, 0, 2.54, 1 + 12.7, 25.4, 2.54 + 50.8], actual = [b.MinX, b.MinY, b.MinZ, b.MaxX, b.MaxY, b.MaxZ];
        foreach (var (e, a) in expected.Zip(actual, (e, a) => (e, a))) Assert.Equal(e, a, 6);
        Assert.Null(StepSize.Of(new Model3D("none", Samples.Step, 0, 0, 0, 0, 0, 0)));
    }

    static string BodyText(byte[] library)
    {
        var data = System.Text.Encoding.Default.GetString(Assert.Single(CompoundFile.Read(library).Storages, s => s.Key != "Library" && s.Value.Streams.ContainsKey("Parameters")).Value.Streams["Data"]);
        return data.Substring(data.IndexOf("V7_LAYER=MECHANICAL1", StringComparison.Ordinal));
    }

    static byte[] LargeStep()
    {
        var step = BoxStep().Concat(System.Text.Encoding.ASCII.GetBytes("/*")).ToList();
        while (PcbLib.Checksum(step.ToArray()) >= 0) step.AddRange(Enumerable.Repeat((byte)'x', 500));
        return step.ToArray();
    }

    [Fact]
    public void Body_names_its_model_by_a_number_without_sign_and_has_its_size()
    {
        var f = Samples.Drawing().Footprint!; f.Model = new("box", LargeStep(), 0, 0, 0, 0, 0, 0);
        var library = PcbLib.Write(f);
        Assert.Contains("|MODEL.CHECKSUM=" + unchecked((uint)PcbLib.Checksum(f.Model.Step)) + "|", BodyText(library));
        Assert.Contains($"|CHECKSUM={PcbLib.Checksum(f.Model.Step)}|", System.Text.Encoding.Default.GetString(CompoundFile.Read(library).Storages["Library"].Storages["Models"].Streams["Data"]));
        Assert.Contains("|STANDOFFHEIGHT=100mil|OVERALLHEIGHT=2100mil|", BodyText(library));
    }

    [Fact]
    public void Bodies_of_older_versions_are_put_right_once()
    {
        var f = Samples.Drawing().Footprint!; f.Model = new("box", LargeStep(), 0, 0, 90, 1, 0, 0);
        var good = PcbLib.Write(f);
        Assert.Null(PcbLib.Repair(good));

        var file = CompoundFile.Read(good);
        var part = file.Storages.Single(s => s.Key != "Library" && s.Value.Streams.ContainsKey("Parameters")).Value;
        var raw = System.Text.Encoding.GetEncoding(28591);
        var data = raw.GetString(part.Streams["Data"]);
        var start = data.IndexOf("V7_LAYER=MECHANICAL1", StringComparison.Ordinal);
        var end = data.IndexOf('\0', start) + 1;
        var old = data.Substring(start, end - start).Replace("|ARCRESOLUTION=0.5mil|BODYCOLOR3D", "|BODYCOLOR3D").Replace("STANDOFFHEIGHT=100mil", "STANDOFFHEIGHT=0mil")
            .Replace("MODEL.CHECKSUM=" + unchecked((uint)PcbLib.Checksum(f.Model.Step)), "MODEL.CHECKSUM=" + PcbLib.Checksum(f.Model.Step));
        string Size(int n) => raw.GetString(BitConverter.GetBytes(n));
        var rest = data.Substring(end);
        part.Streams["Data"] = raw.GetBytes(data.Substring(0, start - 26) + Size(22 + old.Length + rest.Length) + data.Substring(start - 22, 18) + Size(old.Length) + old + rest);
        var damaged = CompoundFile.Write(file);
        Assert.Contains("MODEL.CHECKSUM=-", BodyText(damaged));

        var repaired = PcbLib.Repair(damaged)!;
        Assert.Equal(BodyText(good), BodyText(repaired));
        Assert.Equal(PcbLib.Read(good)[0].Pads, PcbLib.Read(repaired)[0].Pads);
        Assert.Null(PcbLib.Repair(repaired));
        Assert.Equal(BodyText(good), BodyText(PcbLib.Merge(null, damaged).File));
    }

    [Fact]
    public void Text_outside_the_code_page_is_kept()
    {
        var r = AltiumRecord.Parse(new AltiumRecord().Set("Name", "Điện trở 10kΩ ±1%").Set("Next", "a|b").ToBytes());
        Assert.Equal("Điện trở 10kΩ ±1%", r["name"]);
        Assert.Equal("a/b", r["Next"]);
        r.Set("Name", "plain");
        Assert.Equal("plain", AltiumRecord.Parse(r.ToBytes())["Name"]);
    }

    [Fact]
    public void Long_names_are_shortened_for_storage_but_kept_for_the_symbol()
    {
        var s = Samples.Drawing().Symbol!; s.Name = new string('A', 40);
        Assert.Equal(s.Name, Assert.Single(SchLib.Read(SchLib.Write(s, null))).Name);
        Assert.Equal(31, PcbLib.SafeName(new string('B', 40)).Length);
        Assert.Equal("a_b", PcbLib.SafeName("a/b"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Integrated_library_gives_both_libraries(bool packed)
    {
        var (sch, pcb) = IntLib.Extract(Samples.IntLibFile(packed));
        Assert.Equal("TEST-IC/8", Assert.Single(SchLib.Read(sch!)).Name);
        Assert.Equal(6, Assert.Single(PcbLib.Read(pcb!)).Pads.Count);
    }

    [Theory, InlineData("U", "U?"), InlineData("U?", "U?"), InlineData("", "")]
    public void Designators_can_be_numbered(string supplied, string expected)
    {
        var file = CompoundFile.Read(Samples.SchLibFile());
        var streams = file.Storages["TEST-IC_8"].Streams;
        var (old, now) = ("|Text=IC?|", $"|Text={supplied}|");
        // Same record with another text, so its length changes too.
        var data = System.Text.Encoding.GetEncoding(28591).GetString(streams["Data"]);
        var record = data.LastIndexOf("|RECORD=34", StringComparison.Ordinal);
        var size = BitConverter.ToInt32(streams["Data"], record - 4) + now.Length - old.Length;
        data = data.Substring(0, record - 4) + System.Text.Encoding.GetEncoding(28591).GetString(BitConverter.GetBytes(size)) + data.Substring(record).Replace(old, now);
        streams["Data"] = System.Text.Encoding.GetEncoding(28591).GetBytes(data);
        var after = CompoundFile.Read(SchLib.Merge(null, CompoundFile.Write(file), null, new Dictionary<string, string>()).File).Storages["TEST-IC_8"].Streams["Data"];
        Assert.Contains($"|Text={expected}|Name=Designator", System.Text.Encoding.Default.GetString(after));
    }

    [Fact]
    public void Other_files_are_refused_with_a_message() => Assert.Throws<PartException>(() => CompoundFile.Read(new byte[2000]));
}
