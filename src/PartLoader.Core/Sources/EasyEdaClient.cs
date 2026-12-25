using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using PartLoader.Core.Altium;

namespace PartLoader.Core.Sources;

/// <summary>Id is the LCSC number, such as C7593.</summary>
public sealed record EasyEdaPart(string Id, string PartNumber, string Manufacturer, string Description, bool HasModels, bool Has3D, string Datasheet, string Image, string Page)
    : FoundPart(Id, PartNumber, Manufacturer, Description, HasModels, Has3D)
{
    public override string Source => "EasyEDA";
    public override string Page { get; } = Page;
}

/// <summary>
/// EasyEDA's library of the parts sold by LCSC. It needs no account. The server refuses a client for some minutes after a
/// dozen requests in a row, so ask only for what the user is looking at, keep it, and never repeat a refused request.
/// </summary>
public sealed class EasyEdaClient : IDisposable
{
    /// <summary>EasyEDA asks everyone who passes its library on to name this source and both pages.</summary>
    public const string Credit = "JLCEDA/EasyEDA Official Library", ChinesePage = "https://lceda.cn/", HomePage = "https://easyeda.com";
    readonly HttpClient http;
    readonly Dictionary<string, EasyEdaDrawing> drawings = [];

    public EasyEdaClient(IWebProxy? proxy = null, HttpMessageHandler? handler = null)
    {
        if (handler == null)
        {
            var own = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
            if (proxy != null) (own.Proxy, own.UseProxy) = (proxy, true);
            handler = own;
        }
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PartLoader/1.0");
    }

    /// <summary>Null when there is no such thing on the server.</summary>
    async Task<byte[]?> Send(HttpMethod method, string url, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(method, url);
        if (method == HttpMethod.Post) request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        try
        {
            using var reply = await http.SendAsync(request, cancel).ConfigureAwait(false);
            if (reply.StatusCode is HttpStatusCode.Forbidden or (HttpStatusCode)429) throw new PartException(T("EasyEDA has stopped answering for now because of many requests in a row. Wait a few minutes, then try again.", "EasyEDA tạm ngừng trả lời vì nhận nhiều yêu cầu liên tiếp. Hãy đợi vài phút rồi thử lại."));
            if (reply.StatusCode == HttpStatusCode.NotFound) return null;
            if (!reply.IsSuccessStatusCode) throw new PartException(T($"The EasyEDA server reported error {(int)reply.StatusCode}.", $"Máy chủ EasyEDA báo lỗi {(int)reply.StatusCode}."));
            return await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }
        catch (HttpRequestException e) { throw new PartException(T("Could not connect to EasyEDA. Check the network or the proxy.", "Không kết nối được tới EasyEDA. Hãy kiểm tra mạng hoặc proxy."), e); }
        catch (OperationCanceledException e) when (!cancel.IsCancellationRequested) { throw new PartException(T("EasyEDA did not answer in time. Try again.", "EasyEDA không trả lời kịp. Hãy thử lại."), e); }
    }

    /// <summary>Finds parts by manufacturer's number, LCSC number or words.</summary>
    public async Task<List<EasyEdaPart>> Search(string keywords, CancellationToken cancel = default) =>
        ParseSearch(Encoding.UTF8.GetString(await Send(HttpMethod.Post, "https://pro.easyeda.com/api/v2/eda/product/search?keyword=" + Uri.EscapeDataString(keywords), cancel).ConfigureAwait(false) ?? []));

    public static List<EasyEdaPart> ParseSearch(string json)
    {
        var result = new List<EasyEdaPart>();
        foreach (var p in Json.Parse(json, T("The search results from EasyEDA could not be understood.", "Không hiểu kết quả tìm kiếm của EasyEDA.")).List("result", "productList"))
        {
            var id = p.Text("number");
            if (!IsNumber(id)) continue;
            var facts = p.At("device_info", "attributes");
            var package = p.Text("package");
            var description = Regex.Replace(p.Text("device_info", "description"), @"\s+", " ").Trim();
            result.Add(new(id, p.Text("mpn"), EasyEdaDrawing.PlainName(p.Text("manufacturer")), string.Join(", ", new[] { package, id, description }.Where(s => s != "")),
                p.Text("hasDevice") is not ("" or "False"), facts.Text("3D Model") != "",
                WebPage(facts.Text("Datasheet")), WebPage(p.List("image").FirstOrDefault().Text("224x224")), WebPage(p.Text("url") is { } url && url.StartsWith("/", StringComparison.Ordinal) ? "https://www.lcsc.com" + url : p.Text("url"))));
        }
        return result.OrderByDescending(p => p.HasModels).ToList();
    }

    static bool IsNumber(string id) => Regex.IsMatch(id, @"^C\d{1,12}$");
    static string WebPage(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" ? url : "";

    /// <summary>True when the part is the one asked for and not just similar.</summary>
    public static bool IsWanted(EasyEdaPart part, string keywords)
    {
        static string Plain(string s) => Regex.Replace(s, "[^A-Za-z0-9]", "").ToUpperInvariant();
        var wanted = Plain(keywords);
        return wanted != "" && (Plain(part.PartNumber).StartsWith(wanted, StringComparison.Ordinal) || part.Id == wanted);
    }

    /// <summary>Symbol and footprint, without the content of the 3D model. Each is fetched once.</summary>
    public async Task<EasyEdaDrawing> Drawing(EasyEdaPart part, CancellationToken cancel = default)
    {
        if (!IsNumber(part.Id)) throw new PartException(T("Invalid LCSC number: ", "Mã LCSC không hợp lệ: ") + part.Id);
        lock (drawings) if (drawings.TryGetValue(part.Id, out var known)) return known;
        var data = await Send(HttpMethod.Get, $"https://easyeda.com/api/products/{part.Id}/components?version=6.4.19.5", cancel).ConfigureAwait(false);
        var drawing = EasyEdaDrawing.Parse(Encoding.UTF8.GetString(data ?? Encoding.ASCII.GetBytes("{}")));
        lock (drawings) return drawings[part.Id] = drawing;
    }

    static string ModelUrl(string folder, string id) => Regex.IsMatch(id, "^[0-9A-Za-z]{1,64}$") ? $"https://modules.easyeda.com/{folder}/{id}" : throw new PartException(T("Invalid 3D model number.", "Mã mô hình 3D không hợp lệ."));

    public async Task<byte[]> DownloadStep(EasyEdaPart part, CancellationToken cancel = default)
    {
        var id = (await Drawing(part, cancel).ConfigureAwait(false)).ModelId;
        if (id == "") throw new PartException(T("This part has no 3D model.", "Linh kiện này không có mô hình 3D."));
        var step = await Send(HttpMethod.Get, ModelUrl("qAxj6KHrDKw4blvCG8QJPs7Y", id), cancel).ConfigureAwait(false) ?? throw new PartException(T("EasyEDA has no STEP 3D model for this part.", "EasyEDA không có mô hình 3D dạng STEP cho linh kiện này."));
        return Encoding.ASCII.GetString(step, 0, Math.Min(step.Length, 200)).Contains("ISO-10303") ? step : throw new PartException(T("The downloaded 3D model is not in STEP format. Try again.", "Mô hình 3D tải về không đúng định dạng STEP. Hãy thử lại."));
    }

    public async Task<PartFiles> Download(EasyEdaPart part, CancellationToken cancel = default)
    {
        var drawing = await Drawing(part, cancel).ConfigureAwait(false);
        var warnings = drawing.Warnings.ToList();
        byte[]? step = null;
        if (drawing is { Footprint: { } footprint, ModelId: not "" and var id })
        {
            if (footprint.Model == null)
                try
                {
                    var model = await DownloadStep(part, cancel).ConfigureAwait(false);
                    drawing.SetModel(model, Encoding.ASCII.GetString(await Send(HttpMethod.Get, ModelUrl("3dmodel", id), cancel).ConfigureAwait(false) ?? []));
                    warnings = drawing.Warnings.ToList();
                }
                catch (Exception e) when (e is PartException or FormatException) { warnings.Add(T("Could not get the 3D model", "Không lấy được mô hình 3D") + (e is PartException ? ": " + e.Message : ".")); }
            step = footprint.Model?.Step;
        }

        var symbol = drawing.Symbol;
        var name = part.PartNumber != "" ? part.PartNumber : drawing.Name;
        symbol.Name = name;
        if (part.Description != "") symbol.Description = part.Description;
        symbol.Parameters.Clear();
        foreach (var (key, value) in new[]
        {
            ("Manufacturer_Name", part.Manufacturer != "" ? part.Manufacturer : drawing.Manufacturer), ("Manufacturer_Part_Number", name), ("LCSC Part Number", part.Id), ("Datasheet Link", part.Datasheet),
            ("Library Source", $"{Credit}, {ChinesePage}, {HomePage}"), ("Library License", drawing.License),
        }) if (value != "") symbol.Parameters.Add(new(key, value));
        if (drawing.Footprint != null) drawing.Footprint.Description = $"{Credit}, {ChinesePage}, {HomePage}";

        return new PartFiles(name, "EasyEDA", SchLib.Write(symbol, null), drawing.Footprint is { } f ? PcbLib.Write(f) : null, PartFiles.Id(Encoding.ASCII.GetBytes(drawing.ContentId), step))
        {
            Manufacturer = part.Manufacturer != "" ? part.Manufacturer : drawing.Manufacturer, Description = symbol.Description, Warnings = warnings,
        };
    }

    /// <summary>A photo of the part.</summary>
    public async Task<byte[]> Photo(EasyEdaPart part, CancellationToken cancel = default) =>
        part.Image != "" && await Send(HttpMethod.Get, part.Image, cancel).ConfigureAwait(false) is { } image ? image : throw new PartException(T("No picture.", "Không có ảnh."));

    public void Dispose() => http.Dispose();
}
