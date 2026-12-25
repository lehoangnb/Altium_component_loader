namespace PartLoader.Core.Sources;

/// <summary>
/// SnapEDA (SnapMagic Search). Its terms forbid programs to search or download on their own, and the official API is
/// only given out on request. So the user does both on the site, and this program picks up the file.
/// </summary>
public static class SnapEda
{
    public static string SearchPage(string keywords) => "https://www.snapeda.com/search/?q=" + Uri.EscapeDataString(keywords);
}
