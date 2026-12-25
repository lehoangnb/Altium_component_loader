using System.Drawing;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace PartLoader.App;

/// <summary>
/// The SnapEDA site inside PartLoader. The user searches, signs in and presses download as in any browser; SnapEDA's
/// terms forbid programs to do that for them (section 5.1 j), so this class must not click or read the pages.
/// It only takes over the files the user downloads.
/// </summary>
sealed class SnapEdaView : UserControl
{
    readonly string profile;
    readonly WebView2 web = new() { Dock = DockStyle.Fill };
    readonly CheckBox place = new() { Text = T("Place in schematic right after downloading", "Đặt vào schematic ngay sau khi tải"), AutoSize = true, Checked = true, Margin = new(12, 7, 3, 3) };
    readonly Button back = Ui.Button('\uE72B', T("Back", "Quay lại"));

    /// <summary>A finished download, in a folder of its own that the receiver deletes.</summary>
    public event Action<string>? Downloaded;
    public event Action<string>? Message;
    public bool PlaceAtOnce => place.Checked;

    /// <param name="profile">Folder for cookies, so that the user stays signed in.</param>
    public SnapEdaView(string profile)
    {
        this.profile = profile;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        bar.Controls.AddRange([back, place]);
        Controls.Add(web); Controls.Add(bar);
        back.Click += (_, _) => { if (web.CoreWebView2?.CanGoBack == true) web.CoreWebView2.GoBack(); };
    }

    /// <summary>Shows the page. Fails with WebView2RuntimeNotFoundException where Windows lacks the browser component.</summary>
    public async Task Open(string url)
    {
        if (web.CoreWebView2 == null)
        {
            await web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, profile));
            web.ZoomFactor = 0.8; // the site is made for wider windows
            web.CoreWebView2!.DownloadStarting += Take;
            // Links meant for a new tab stay here, where downloads are noticed. Real pop-ups, such as sign-in, stay pop-ups.
            web.CoreWebView2.NewWindowRequested += (_, e) => { if (!e.WindowFeatures.HasSize) { e.Handled = true; web.CoreWebView2.Navigate(e.Uri); } };
        }
        web.CoreWebView2.Navigate(url);
    }

    void Take(object sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var name = Path.GetFileName(e.ResultFilePath);
        if (Path.GetExtension(name).ToLowerInvariant() is not (".zip" or ".intlib")) return; // a datasheet, for example, is saved as usual
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "PartLoader", Guid.NewGuid().ToString("N"))).FullName, name);
        e.ResultFilePath = file;
        e.Handled = true;
        Message?.Invoke(T("Downloading ", "Đang tải ") + name + "…");
        var download = e.DownloadOperation;
        download.StateChanged += (_, _) =>
        {
            if (download.State == CoreWebView2DownloadState.Completed) Downloaded?.Invoke(file);
            else if (download.State == CoreWebView2DownloadState.Interrupted) Message?.Invoke(T("The download failed. Try again on the SnapEDA page.", "Tải không thành công. Hãy thử lại trên trang SnapEDA."));
        };
    }
}
