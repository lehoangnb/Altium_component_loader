using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using PartLoader.Core;
using PartLoader.Core.Altium;
using PartLoader.Core.Sources;

namespace PartLoader.Tests;

/// <summary>The part is made up; only its form is EasyEDA's.</summary>
public class EasyEdaTests
{
    const string Notice = "版权/Copyright EasyEDA. Prominently declare the source.";

    static string Pin(string number, string name, double x, double y, int turn, string line, string type = "0", string dot = "0", string clock = "0") =>
        FormattableString.Invariant($"P~show~{type}~{number}~{x}~{y}~{turn}~id~0^^{x}~{y}^^{line}~#880000^^1~0~0~0~{name}~start~~~#00F^^1~0~0~0~{number}~end~~~#00F^^{dot}~0~0^^{clock}~M 0 0");

    static readonly string[] SymbolShapes =
    [
        "R~360~270~2~2~80~60~#880000~1~0~none~g1~0~",
        "E~365~275~1.5~1.5~#880000~1~0~#880000~g2~0",
        Pin("1", "IN", 350, 285, 180, "M350,285h10", "1", "1", "1"),
        Pin("2", "GND", 350, 305, 180, "M 360 305 h -10", "4"),
        Pin("3", "OUT", 450, 285, 0, "M450,285h-10", "2"),
        Pin("4", "EN", 400, 255, 90, "M 400 255 v 15"),
        "PL~370 300 380 300 380 310~#0000FF~1~0~none~g3~0",
        "PG~390 300 400 300 395 310~#880000~1~0~#FF0000~g4~0",
        "A~M 410 300 A 4 4 0 1 1 410 292~~#880000~1~0~none~g5~0",
    ];

    static readonly string[] FootprintShapes =
    [
        "PAD~RECT~3990~3005~2~6~1~~1~0~3989 3008 3989 3002 3991 3002 3991 3008~0~p1~0~~Y~0~0~0.2~3990,3005",
        "PAD~OVAL~4000~3005~2~6~1~~2~0~4000 3003 4000 3007~0~p2~0~~Y~0~0~0.2~4000,3005",
        "PAD~OVAL~4010~3000~10~6~11~~3~2~4008 3000 4012 3000~0~p3~8~4008 3000 4012 3000~Y~0~0~0.2~4010,3000",
        "PAD~POLYGON~3990~2990~10~10~1~~4~0~3985 2985 3995 2985 3995 2989 3999 2989 3999 2991 3995 2991 3995 2995 3985 2995~0~p4~0~~Y~0~0~0.2~3990,2990",
        "HOLE~4020~3000~2~h1~0",
        "VIA~4000~3004~1~~0.25~v1~0",
        "TRACK~0.6~3~~3980 2980 4020 2980 4020 3020~t1~0",
        "ARC~0.6~3~~M 3980 3004 A 4 4 0 0 0 3980 2996~~a1~0",
        "CIRCLE~3975~3005~0.5~1~12~c1~0~~",
        "SOLIDREGION~99~~M 3981 2981 L 4019 2981 L 4019 3019 L 3981 3019 Z ~solid~s1~~~~0",
        "SOLIDREGION~3~~M 3970 3000 L 3972 3000 L 3971 3002 Z ~solid~s2~~~~0",
        "SOLIDREGION~100~~M 3981 2981 L 4019 2981 L 4019 3019 Z ~cutout~s3~~~~0",
        """SVGNODE~{"gId":"g1","attrs":{"c_rotation":"0,0,90","z":"-10","c_origin":"608,-320","uuid":"abc123","c_etype":"outline3D","title":"BOX"},"childNodes":[{"attrs":{"points":"3990 2980 4010 2980 4010 3020 3990 3020"}}]}""",
    ];

    static Dictionary<string, object> Drawing(IEnumerable<string> shapes, double x, double y, Dictionary<string, object>? facts = null) => new()
    {
        ["head"] = new Dictionary<string, object> { ["x"] = x, ["y"] = y, ["c_para"] = facts ?? [], ["license"] = Notice }, ["shape"] = shapes.ToArray(),
    };

    static string Json(IEnumerable<string>? symbol = null, IEnumerable<string>? footprint = null, params object[] units) => new JavaScriptSerializer().Serialize(new Dictionary<string, object>
    {
        ["success"] = true,
        ["result"] = new Dictionary<string, object>
        {
            ["title"] = "T", ["description"] = "", ["subparts"] = units,
            ["dataStr"] = Drawing(symbol ?? SymbolShapes, 400, 300, new() { ["pre"] = "U?", ["name"] = "TEST1", ["Manufacturer"] = "ACME(某某)", ["Manufacturer Part"] = "TEST1" }),
            ["packageDetail"] = new Dictionary<string, object> { ["title"] = "SOT-X", ["dataStr"] = Drawing(footprint ?? FootprintShapes, 4000, 3000) },
        },
    });

    static readonly EasyEdaPart Part = new("C42", "TEST1", "ACME", "SOT, C42", true, true, "https://example.com/d.pdf", "", "");
    // A box from 0 to 4 by 2 by 3 mm, lying 1 mm below zero.
    const string Mesh = "# box\nv 0 0 -1\nv 4 0 -1\r\nv 4 2 2\nv 0 2 2\n";

    static Server Everything() => new(url => url.Contains("/products/") ? Server.Ok(Json()) : url.Contains("/3dmodel/") ? Server.Ok(Mesh) : Server.Ok("ISO-10303-21; made up"));

    static void Near(double expected, double actual) => Assert.Equal(expected, actual, 4);

    [Fact]
    public void Symbol_is_understood()
    {
        var s = EasyEdaDrawing.Parse(Json()).Symbol;
        Assert.Equal(("TEST1", "U", "SOT-X"), (s.Name, s.Prefix, s.Footprint));
        // The pins are at y 285, 305 and 255 around an origin at 300, which moves by half a grid step.
        Assert.Equal(new SymbolPin(-400, 200, 100, 180, "1", "IN", PinType.Input, true) { Inverted = true, Clock = true }, s.Pins[0]);
        Assert.Equal(new SymbolPin(-400, 0, 100, 180, "2", "GND", PinType.Power, true), s.Pins[1]);
        Assert.Equal(new SymbolPin(400, 200, 100, 0, "3", "OUT", PinType.Output, true), s.Pins[2]);
        Assert.Equal((90, 150), (s.Pins[3].Rotation, s.Pins[3].Length));
        Assert.Equal((-400, 350, 400, -250), (s.Rectangles.Single().X1, s.Rectangles[0].Y1, s.Rectangles[0].X2, s.Rectangles[0].Y2));
        Assert.Equal(2, s.Lines.Count);
        Assert.All(s.Lines, l => Assert.Equal(0xFF0000, l.Color));
        Assert.Equal([0x000088, 0x0000FF], s.Polygons.Select(p => p.Fill));
        Assert.Equal(3, s.Polygons[1].Points.Count);
        // SVG's sweep flag 1 is clockwise on screen, Altium draws anticlockwise.
        var arc = Assert.Single(s.Arcs);
        Near(40, arc.Radius); Near(90, arc.Start); Near(270, arc.End);
    }

    [Fact]
    public void Footprint_is_understood()
    {
        var d = EasyEdaDrawing.Parse(Json());
        var f = d.Footprint!;
        var p = f.Pads;
        Assert.Equal(["1", "2", "3", "4", "", "2"], p.Select(x => x.Name));
        Near(-2.54, p[0].X); Near(-1.27, p[0].Y);
        // Corners win over the size fields: width lies along the first side.
        Assert.False(p[0].Round);
        Assert.Equal((0.508, 1.524, 0), (p[0].Width, p[0].Height, p[0].Rotation));
        Assert.True(p[1].Round);
        Assert.Equal((0.508, 1.524, 0), (p[1].Width, p[1].Height, p[1].Rotation));
        Assert.Equal(PcbLayer.MultiLayer, p[2].Layer);
        Near(1.016, p[2].Hole); Near(2.032, p[2].Slot); Near(0, p[2].SlotRotation);
        Assert.Equal((false, 1.016), (p[4].Plated, p[4].Hole));
        Assert.True(p[5].Plated); // the via belongs to the pad around it
        // The odd shape: a round pad and three areas.
        Assert.True(p[3].Round); Near(2.54, p[3].Width);
        Assert.Equal([PcbLayer.TopCopper, PcbLayer.TopSolder, PcbLayer.TopPaste, PcbLayer.TopOverlay], f.Regions.Select(r => r.Layer));
        Assert.Contains("Pad 4", Assert.Single(d.Warnings));
        Assert.Equal(2, f.Tracks.Count(t => t.Layer == PcbLayer.TopOverlay));
        Assert.Equal(4, f.Tracks.Count(t => t.Layer == PcbLayer.Assembly));
        // Flag 0 from below to above runs by the right side.
        var arc = f.Arcs.Single(a => a.Layer == PcbLayer.TopOverlay);
        Near(-5.08, arc.X); Near(270, arc.Start); Near(90, arc.End);
        Assert.Single(f.Arcs, a => a.Layer == PcbLayer.Assembly);
    }

    [Theory]
    [InlineData("4000 2990 4000 3010", 90)]   // straight up
    [InlineData("3990 3010 4010 2990", 45)]   // up to the right on screen
    [InlineData("3990 2990 4010 3010", 135)]
    public void Turned_pads_follow_their_drawing(string ends, double turn)
    {
        var pad = EasyEdaDrawing.Parse(Json(footprint: [$"PAD~OVAL~4000~3000~30~6~1~~1~0~{ends}~77~p~0~~Y"])).Footprint!.Pads.Single();
        Assert.Equal(turn, pad.Rotation);
    }

    [Fact]
    public void Model_stands_where_its_outline_is()
    {
        var d = EasyEdaDrawing.Parse(Json());
        Assert.Equal("abc123", d.ModelId);
        d.SetModel([1], Mesh);
        var m = d.Footprint!.Model!;
        Assert.Equal((0, 0, 90), (m.RotX, m.RotY, m.RotZ));
        // Turned, the box reaches from -2 to 0 and from 0 to 4; its middle belongs at 0, 0 and its bottom at -2.54.
        Near(1, m.X); Near(-2, m.Y); Near(-1.54, m.Z);
        Near(3 - 2.54, d.Footprint.Height);
    }

    [Fact]
    public void Units_are_joined_into_one_symbol()
    {
        object unit(string a, string b) => new Dictionary<string, object> { ["dataStr"] = Drawing([Pin(a, "A", 350, 300, 180, "M350,300h10"), Pin(b, "B", 450, 310, 0, "M450,310h-10"), Pin("8", "VCC", 400, 260, 90, "M400,260v10")], 400, 300) };
        var d = EasyEdaDrawing.Parse(Json(symbol: [], units: [unit("1", "2"), unit("3", "4")]));
        Assert.Equal(["1", "2", "8", "3", "4"], d.Symbol.Pins.Select(p => p.Designator));
        Assert.True(d.Symbol.Pins[3].Y < d.Symbol.Pins[1].Y);
        Assert.Equal(0, d.Symbol.Pins[3].Y % 100);
        Assert.Contains("2 units", d.Warnings[0]);
    }

    [Fact]
    public void Drawings_that_would_be_incomplete_are_refused()
    {
        Assert.Throws<PartException>(() => EasyEdaDrawing.Parse(Json(footprint: ["PAD~RECT~x~3005~2~6~1~~1~0~~0~p1~0~~Y"])));
        Assert.Throws<PartException>(() => EasyEdaDrawing.Parse(Json(symbol: ["R~360~270~2~2~80~60~#880000~1~0~none~g1~0~"])));
        Assert.Throws<PartException>(() => EasyEdaDrawing.Parse("{\"success\":false,\"code\":404}"));
        Assert.Throws<PartException>(() => EasyEdaDrawing.Parse("<html>"));
        Assert.Contains("NEW", EasyEdaDrawing.Parse(Json(footprint: [.. FootprintShapes, "NEW~1"])).Warnings.Last());
    }

    [Fact]
    public async Task Download_gives_libraries_that_keep_the_notice()
    {
        var files = await new EasyEdaClient(null, Everything()).Download(Part);
        Assert.Equal(("TEST1", "EasyEDA", "ACME"), (files.Name, files.Source, files.Manufacturer));
        var s = SchLib.Read(files.SchLib!).Single();
        string Parameter(string key) => s.Parameters.Single(p => p.Key == key).Value;
        Assert.Equal(Notice, Parameter("Library License"));
        Assert.Contains("JLCEDA/EasyEDA Official Library", Parameter("Library Source"));
        Assert.Contains("https://lceda.cn/", Parameter("Library Source"));
        Assert.Contains("https://easyeda.com", Parameter("Library Source"));
        Assert.Equal("C42", Parameter("LCSC Part Number"));
        // Everything new in the files comes back as it was.
        var drawn = EasyEdaDrawing.Parse(Json());
        Assert.Equal(drawn.Symbol.Pins, s.Pins);
        Assert.Equal(drawn.Symbol.Polygons.SelectMany(p => p.Points), s.Polygons.SelectMany(p => p.Points));
        var f = PcbLib.Read(files.PcbLib!).Single();
        Assert.True(f.Has3D);
        Assert.Equal(drawn.Footprint!.Regions.Select(r => (r.Layer, r.Points.Count)), f.Regions.Select(r => (r.Layer, r.Points.Count)));
        Near(drawn.Footprint.Regions[0].Points[2].X, f.Regions[0].Points[2].X);
        Assert.Equal(drawn.Footprint.Pads.Select(p => (p.Name, p.Layer, Math.Round(p.Slot, 3), p.SlotRotation)), f.Pads.Select(p => (p.Name, p.Layer, Math.Round(p.Slot, 3), p.SlotRotation)));
    }

    [Fact]
    public async Task A_drawing_is_asked_for_once()
    {
        var server = Everything();
        var client = new EasyEdaClient(null, server);
        await client.Drawing(Part);
        var first = await client.Download(Part);
        Assert.Equal(first.ContentId, (await client.Download(Part)).ContentId);
        Assert.Equal(3, server.Asked.Count);
        Assert.Equal("https://easyeda.com/api/products/C42/components?version=6.4.19.5", server.Asked[0].Url);
        await Assert.ThrowsAsync<PartException>(() => client.Drawing(Part with { Id = "../x" }));
        Assert.Equal(3, server.Asked.Count);
    }

    [Fact]
    public async Task A_missing_model_does_not_stop_the_part()
    {
        var files = await new EasyEdaClient(null, new Server(url => url.Contains("/products/") ? Server.Ok(Json()) : (HttpStatusCode.NotFound, []))).Download(Part);
        Assert.False(PcbLib.Read(files.PcbLib!).Single().Has3D);
        Assert.Contains("3D", files.Warnings.Last());
    }

    [Fact]
    public async Task A_refusal_is_explained_and_not_repeated()
    {
        var server = new Server(_ => (HttpStatusCode.Forbidden, Encoding.ASCII.GetBytes("<html>Request blocked.")));
        var e = await Assert.ThrowsAsync<PartException>(() => new EasyEdaClient(null, server).Download(Part));
        Assert.Contains("Wait a few minutes", e.Message);
        Assert.Single(server.Asked);
    }

    [Fact]
    public async Task Search_results_are_read()
    {
        var server = new Server(_ => Server.Ok("""
            {"result":{"total":3,"productList":[
              {"mpn":"AB-1X","number":"C1","package":"SOT","manufacturer":"ACME(某某)","url":"/product-detail/x_C1.html","hasDevice":"","device_info":null},
              {"mpn":"AB-1","number":"C2","package":"SOT","manufacturer":"ACME","url":"/product-detail/x_C2.html","hasDevice":"abc","image":[{"224x224":"https://assets.example.com/2.jpg"}],
               "device_info":{"description":"a  b","attributes":{"3D Model":"m","Datasheet":"javascript:alert(1)"}}},
              {"mpn":"bad","number":"../C3"}]}}
            """));
        var parts = await new EasyEdaClient(null, server).Search("ab 1&x");
        Assert.EndsWith("?keyword=ab%201%26x", server.Asked.Single().Url);
        Assert.Equal(["C2", "C1"], parts.Select(p => p.Id)); // those with a drawing first
        Assert.Equal(("ACME", "SOT, C2, a b", true, true, "", "https://assets.example.com/2.jpg", "https://www.lcsc.com/product-detail/x_C2.html"),
            (parts[0].Manufacturer, parts[0].Description, parts[0].HasModels, parts[0].Has3D, parts[0].Datasheet, parts[0].Image, parts[0].Page));
        Assert.Equal(("ACME", false), (parts[1].Manufacturer, parts[1].HasModels));
        Assert.Empty(EasyEdaClient.ParseSearch("""{"result":{"total":0,"productList":[]}}"""));
    }

    [Theory]
    [InlineData("ab-1", true)]
    [InlineData("AB1", true)]
    [InlineData("c77", true)]
    [InlineData("AB-2", false)]
    [InlineData("B1", false)]
    [InlineData("--", false)]
    public void Only_the_named_part_counts_as_found(string asked, bool wanted) => Assert.Equal(wanted, EasyEdaClient.IsWanted(Part with { Id = "C77", PartNumber = "AB-1X" }, asked));
}
