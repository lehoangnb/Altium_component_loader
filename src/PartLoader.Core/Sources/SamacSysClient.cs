using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using PartLoader.Core.Altium;

namespace PartLoader.Core.Sources;

public sealed record SamacSysPart(string Id, string PartNumber, string Manufacturer, string Description, bool HasModels, bool Has3D, string Image3D, string Partner)
    : FoundPart(Id, PartNumber, Manufacturer, Description, HasModels, Has3D)
{
    public override string Source => "SamacSys";
    /// <summary>For a part without models, the page where the user can ask SamacSys to draw it.</summary>
    public override string Page => HasModels ? SamacSysClient.PartPage(this) : SamacSysClient.RequestPage(this);
}

/// <summary>Component Search Engine (SamacSys). Every request carries the user's account.</summary>
public sealed class SamacSysClient : IDisposable
{
    public const string DefaultPartner = "ad";
    public const string RegisterPage = "https://ad.componentsearchengine.com/register.php";
    readonly HttpClient http;
    readonly string email, password;

    public SamacSysClient(string email, string password, IWebProxy? proxy = null, HttpMessageHandler? handler = null)
    {
        (this.email, this.password) = (email, password);
        handler ??= proxy == null ? new HttpClientHandler() : new HttpClientHandler { Proxy = proxy, UseProxy = true };
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PartLoader/1.0");
    }

    public bool HasAccount => email != "" && password != "";

    /// <summary>The partner name becomes part of the host that receives the password, so only plain names are accepted.</summary>
    static string Host(string partner) => Regex.IsMatch(partner, "^[A-Za-z0-9-]{1,40}$")
        ? $"https://{partner}.componentsearchengine.com/" : throw new PartException(T("Invalid supplier name: ", "Tên nhà cung cấp không hợp lệ: ") + partner);

    async Task<byte[]> Get(string url, bool signedIn, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (signedIn)
        {
            if (!HasAccount) throw new PartException(T("Enter your SamacSys account in Settings first.", "Hãy nhập tài khoản SamacSys trong phần Cài đặt."));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(email + ":" + password)));
        }
        try
        {
            using var reply = await http.SendAsync(request, cancel).ConfigureAwait(false);
            if (reply.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new PartException(T("SamacSys did not accept the email or password.", "SamacSys không chấp nhận email hoặc mật khẩu."));
            if (!reply.IsSuccessStatusCode) throw new PartException(T($"The SamacSys server reported error {(int)reply.StatusCode}.", $"Máy chủ SamacSys báo lỗi {(int)reply.StatusCode}."));
            return await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }
        catch (HttpRequestException e) { throw new PartException(T("Could not connect to SamacSys. Check the network or the proxy.", "Không kết nối được tới SamacSys. Hãy kiểm tra mạng hoặc proxy."), e); }
        catch (OperationCanceledException e) when (!cancel.IsCancellationRequested) { throw new PartException(T("SamacSys did not answer in time. Try again.", "SamacSys không trả lời kịp. Hãy thử lại."), e); }
    }

    async Task<string> GetText(string url, CancellationToken cancel) => Encoding.UTF8.GetString(await Get(url, true, cancel).ConfigureAwait(false)).TrimStart('\uFEFF');

    /// <summary>Fails with a message for the user when the account is not accepted.</summary>
    public async Task CheckAccount(CancellationToken cancel = default)
    {
        if ((await GetText(Host(DefaultPartner) + "ga/auth.txt", cancel).ConfigureAwait(false)).Trim() != "OK") throw new PartException(T("SamacSys did not accept the email or password.", "SamacSys không chấp nhận email hoặc mật khẩu."));
    }

    public async Task<List<SamacSysPart>> Search(string keywords, string partner = DefaultPartner, CancellationToken cancel = default)
    {
        var json = await GetText($"{Host(partner)}ga/search.php?kws={Uri.EscapeDataString(keywords)}&v=1", cancel).ConfigureAwait(false);
        return ParseSearch(json, partner);
    }

    public static List<SamacSysPart> ParseSearch(string json, string partner = DefaultPartner)
    {
        object? root;
        try { root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { throw new PartException(T("The search results from SamacSys could not be understood.", "Không hiểu kết quả tìm kiếm của SamacSys."), e); }
        var result = new List<SamacSysPart>();
        // Without results the server sends an empty list where the parts would be.
        if (root is not Dictionary<string, object> r || !r.TryGetValue("Parts", out var p) || p is not Dictionary<string, object> parts) return result;
        foreach (var part in parts)
        {
            if (part.Value is not Dictionary<string, object> f) continue;
            string Field(string key) => f.TryGetValue(key, out var v) && v != null && !"null".Equals(v) ? WebUtility.HtmlDecode(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)) : "";
            result.Add(new(part.Key, Field("PartNumber"), Field("Manufacturer"), Field("Description"), Field("Symbol") != "", Field("Have3D") == "1", Field("Image3D"), partner));
        }
        return result.OrderByDescending(x => x.HasModels).ThenByDescending(x => x.Has3D).ToList();
    }

    static string ModelUrl(SamacSysPart part) => $"{Host(part.Partner)}ga/model.php?partID={Uri.EscapeDataString(part.Id)}&st=4&lt=4&pi=2";

    public Task<byte[]> DownloadStep(SamacSysPart part, CancellationToken cancel = default) => Get(ModelUrl(part) + "&step=1", true, cancel);

    /// <param name="altiumStyle">Yellow boxes as Altium draws them, instead of plain black lines.</param>
    public async Task<PartFiles> Download(SamacSysPart part, bool altiumStyle, CancellationToken cancel = default)
    {
        var text = await GetText(ModelUrl(part) + (altiumStyle ? "&ver=2" : ""), cancel).ConfigureAwait(false);
        if (text.Trim() == "") throw new PartException(T("The server sent no data for this part. Try again.", "Máy chủ không gửi dữ liệu cho linh kiện này. Hãy thử lại."));
        if (text.Contains("not released") || text.Contains("not yet complete")) throw new PartException(T("This part has no symbol and footprint yet. You can ask SamacSys to draw it on the part's page.", "Linh kiện này chưa có symbol và footprint. Bạn có thể yêu cầu SamacSys vẽ trên trang của linh kiện."));
        if (Regex.IsMatch(text, @"^\s*Error")) throw new PartException(T("SamacSys reported: ", "SamacSys báo: ") + text.Trim());

        var drawing = SamacSysDrawing.Parse(text);
        byte[]? step = null;
        if (drawing is { Model: { } model, Footprint: { } footprint })
        {
            step = await DownloadStep(part, cancel).ConfigureAwait(false);
            if (!Encoding.ASCII.GetString(step, 0, Math.Min(step.Length, 200)).Contains("ISO-10303")) throw new PartException(T("The downloaded 3D model is not in STEP format. Try again.", "Mô hình 3D tải về không đúng định dạng STEP. Hãy thử lại."));
            footprint.Model = model with { Step = step };
        }
        return new PartFiles(drawing.Name != "" ? drawing.Name : part.PartNumber, "SamacSys",
            drawing.Symbol is { } s ? SchLib.Write(s, null) : null, drawing.Footprint is { } f ? PcbLib.Write(f) : null, PartFiles.Id(Encoding.UTF8.GetBytes(text), step))
        {
            Manufacturer = part.Manufacturer,
            Description = part.Description != "" ? part.Description : drawing.Symbol?.Description ?? "",
            Warnings = drawing.Warnings,
        };
    }

    public Task<byte[]> SymbolImage(SamacSysPart part, CancellationToken cancel) => Get($"{Host(DefaultPartner)}symbol.php?partID={Uri.EscapeDataString(part.Id)}", false, cancel);
    public Task<byte[]> FootprintImage(SamacSysPart part, CancellationToken cancel) => Get($"{Host(DefaultPartner)}footprint.php?partID={Uri.EscapeDataString(part.Id)}", false, cancel);
    public async Task<byte[]> ModelImage(SamacSysPart part, CancellationToken cancel)
    {
        if (!Uri.TryCreate(part.Image3D, UriKind.Absolute, out var url) || url.Scheme is not ("https" or "http")) throw new PartException(T("No 3D picture.", "Không có ảnh 3D."));
        return await Get(url.AbsoluteUri, false, cancel).ConfigureAwait(false);
    }

    public static string PartPage(SamacSysPart part) => $"{Host(DefaultPartner)}part.php?partID={Uri.EscapeDataString(part.Id)}";
    /// <summary>Where the user can ask SamacSys to draw a part that has no models yet.</summary>
    public static string RequestPage(SamacSysPart part) => $"{Host(DefaultPartner)}partRequest.html?partID={Uri.EscapeDataString(part.Id)}";
    public static string View3DPage(SamacSysPart part) => $"{Host(DefaultPartner)}viewer/3D.php?partID={Uri.EscapeDataString(part.Id)}";

    public void Dispose() => http.Dispose();
}
