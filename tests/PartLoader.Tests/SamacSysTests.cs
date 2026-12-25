using System.Net;
using System.Net.Http;
using System.Text;
using PartLoader.Core;
using PartLoader.Core.Altium;
using PartLoader.Core.Sources;

namespace PartLoader.Tests;

public class SamacSysTests
{
    static (HttpStatusCode, byte[]) Ok(string text) => Server.Ok(text);
    static SamacSysClient Client(Server s) => new("me@example.com", "secrét", null, s);
    static readonly SamacSysPart Part = new("42", "TEST-IC/8", "ACME", "Op amp", true, true, "", "ad");

    [Fact]
    public void Drawing_is_understood()
    {
        var d = Samples.Drawing(false);
        Assert.Equal("TEST-IC/8", d.Name);
        Assert.Empty(d.Warnings);
        Assert.Equal(1.75, d.Footprint!.Height);
        Assert.Equal("SO8, narrow", d.Footprint.Description);
        Assert.Equal([PcbLayer.TopCopper, PcbLayer.TopCopper, PcbLayer.TopCopper, PcbLayer.MultiLayer, PcbLayer.MultiLayer, PcbLayer.MultiLayer], d.Footprint.Pads.Select(p => p.Layer));
        Assert.False(d.Footprint.Pads[5].Plated);
        Assert.Equal(new SymbolPin(0, 0, 200, 180, "1", "OUT, A", PinType.Passive, true), d.Symbol!.Pins[0]);
        Assert.Equal([180, 180, 0, 90, 270], d.Symbol.Pins.Select(p => p.Rotation));
        Assert.Equal("box.stp", d.Model!.Name);
    }

    [Fact]
    public void Pins_that_differ_from_their_pads_are_mapped()
    {
        var d = SamacSysDrawing.Parse("X\nCreateComponentInLib, X, d, U\nAssignFootprint, F, (1:1),(2:A3)");
        Assert.Equal(new KeyValuePair<string, string>("2", "A3"), Assert.Single(d.Symbol!.PinMap));
        Assert.Equal("A3", Assert.Single(SchLib.Read(SchLib.Write(d.Symbol, null))[0].PinMap).Value);
    }

    [Fact]
    public void An_empty_text_at_the_end_does_not_spoil_the_name()
    {
        var d = SamacSysDrawing.Parse("X\nCreateFootprintInLib, SOIC8, \nCreateComponentInLib, X, d, U\nAddParameter, Arrow, \nAssignFootprint, SOIC8, ");
        Assert.Equal("SOIC8", d.Footprint!.Name);
        Assert.Equal("SOIC8", d.Symbol!.Footprint);
        Assert.Equal(("Arrow", ""), (d.Symbol.Parameters.Single().Key, d.Symbol.Parameters.Single().Value));
    }

    [Theory]
    [InlineData("CreateRectangularSMD, 1, oops, 1, 1, 0, 1, False, 0")]
    [InlineData("CreateRectangularSMD, 1")]
    public void A_damaged_pad_stops_the_import(string line) => Assert.Throws<PartException>(() => SamacSysDrawing.Parse("X\nCreateFootprintInLib, F, d\n" + line));

    [Fact]
    public void A_new_kind_of_drawing_command_is_reported() =>
        Assert.Contains("CreateHologram", Assert.Single(SamacSysDrawing.Parse("X\nCreateFootprintInLib, F, d\nCreateHologram, 1").Warnings));

    [Fact]
    public async Task Search_sends_the_account_and_reads_the_list()
    {
        var server = new Server(_ => Ok("""{"PartCount":2,"Parts":{"1":{"PartNumber":"A&amp;B","Manufacturer":"M","Description":"D","Symbol":"null","Image3D":null,"Have3D":0},"2":{"PartNumber":"C","Symbol":"x","Image3D":"https://e.com/i.png","Have3D":1}}}"""));
        using var c = Client(server);
        var parts = await c.Search("ne 555&x");
        Assert.Equal(["C", "A&B"], parts.Select(p => p.PartNumber)); // usable ones first
        Assert.True(parts[0] is { HasModels: true, Has3D: true }); Assert.False(parts[1].HasModels);
        Assert.Equal("https://ad.componentsearchengine.com/ga/search.php?kws=ne%20555%26x&v=1", server.Asked[0].Url);
        Assert.Equal("me@example.com:secrét", Encoding.UTF8.GetString(Convert.FromBase64String(server.Asked[0].Account!)));
        Assert.Empty(SamacSysClient.ParseSearch("""{"PartCount":0,"Parts":[]}"""));
        Assert.Throws<PartException>(() => SamacSysClient.ParseSearch("<html>"));
    }

    [Fact]
    public async Task Download_gives_both_libraries_with_the_3D_model()
    {
        var server = new Server(url => url.Contains("step=1") ? (HttpStatusCode.OK, Samples.Step) : Ok(Samples.DrawingText));
        using var c = Client(server);
        var files = await c.Download(Part, true);
        Assert.Equal(("TEST-IC/8", "SamacSys", "ACME"), (files.Name, files.Source, files.Manufacturer));
        Assert.True(Assert.Single(PcbLib.Read(files.PcbLib!)).Has3D);
        Assert.Contains("&ver=2", server.Asked[0].Url);
        Assert.Equal(files.ContentId, (await c.Download(Part, true)).ContentId);
    }

    [Theory]
    [InlineData("Error: This part ID is not released", "chưa có symbol")]
    [InlineData("Error: quota", "quota")]
    [InlineData("", "Hãy thử lại")]
    public async Task Refusals_are_explained(string answer, string message)
    {
        using var c = Client(new Server(_ => Ok(answer)));
        Assert.Contains(message, (await Assert.ThrowsAsync<PartException>(() => c.Download(Part, false))).Message);
    }

    [Fact]
    public async Task A_page_instead_of_a_model_is_refused()
    {
        using var c = Client(new Server(url => Ok(url.Contains("step=1") ? "<html>" : Samples.DrawingText)));
        await Assert.ThrowsAsync<PartException>(() => c.Download(Part, false));
    }

    [Fact]
    public async Task Wrong_password_is_explained()
    {
        using var c = Client(new Server(_ => (HttpStatusCode.Unauthorized, [])));
        Assert.Contains("mật khẩu", (await Assert.ThrowsAsync<PartException>(() => c.CheckAccount())).Message);
    }

    [Theory, InlineData("evil.com/"), InlineData("a@b"), InlineData("")]
    public async Task The_password_never_goes_to_another_host(string partner)
    {
        var server = new Server(_ => Ok("{}"));
        using var c = Client(server);
        await Assert.ThrowsAsync<PartException>(() => c.Search("x", partner));
        Assert.Empty(server.Asked);
    }

    [Fact]
    public async Task Pictures_are_fetched_without_the_account()
    {
        var server = new Server(_ => Ok("png"));
        using var c = Client(server);
        await c.SymbolImage(Part, default); await c.FootprintImage(Part, default); await c.ModelImage(Part with { Image3D = "https://other.example.com/3d.png" }, default);
        Assert.All(server.Asked, a => Assert.Null(a.Account));
        await Assert.ThrowsAsync<PartException>(() => c.ModelImage(Part, default));
    }
}
