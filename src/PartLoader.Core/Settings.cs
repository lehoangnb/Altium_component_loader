using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PartLoader.Core;

/// <summary>The user's choices, kept in %APPDATA%\PartLoader\settings.json. The password is encrypted for this Windows account.</summary>
public sealed class Settings
{
    public string Email { get; set; } = "";
    public string ProtectedPassword { get; set; } = "";
    public string LibraryFolder { get; set; } = "";
    public string DownloadsFolder { get; set; } = "";
    public bool AltiumStyle { get; set; } = true;
    /// <summary>Whether the library goes into Altium's Installed Libraries by itself.</summary>
    public bool AddToAltium { get; set; } = true;
    /// <summary>Empty to use the Windows proxy settings, else host:port.</summary>
    public string Proxy { get; set; } = "";
    /// <summary>"en" or "vi"; see <see cref="Texts"/>.</summary>
    public string Language { get; set; } = Texts.English;

    [ScriptIgnore]
    public string Password
    {
        get
        {
            try { return ProtectedPassword == "" ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) when (e is CryptographicException or FormatException) { return ""; } // copied from another account
        }
        set => ProtectedPassword = value == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    }

    public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PartLoader", "settings.json");

    public static Settings Load(string file)
    {
        Settings? s = null;
        try { s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { }
        s ??= new Settings();
        if (string.IsNullOrEmpty(s.LibraryFolder))
        {
            var documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PartLoader");
            s.LibraryFolder = PartStore.IsUsablePath(documents) ? documents : @"C:\Users\Public\Documents\PartLoader";
        }
        if (string.IsNullOrEmpty(s.DownloadsFolder)) s.DownloadsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return s;
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
    }

    public IWebProxy? CreateProxy()
    {
        if (Proxy.Trim() == "") return null;
        try { return new WebProxy(Proxy.Trim()); }
        catch (UriFormatException e) { throw new PartException(T("The proxy address must have the form host:port, for example 192.168.1.1:8080", "Địa chỉ proxy phải có dạng máy:cổng, ví dụ 192.168.1.1:8080"), e); }
    }
}
