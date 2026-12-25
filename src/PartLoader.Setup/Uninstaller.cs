using PartLoader.App;
using PartLoader.Core;

namespace PartLoader.Setup;

static class Uninstaller
{
    public static void Run(Place place, IEnumerable<string> files)
    {
        var folder = place.InstalledFolder;
        if (folder == null) { MessageBox.Show(T("PartLoader was not installed with this installer.", "PartLoader chưa được cài bằng bộ cài này."), "PartLoader", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        if (MessageBox.Show(T($"Remove PartLoader from this computer?\n\nThe part library and the settings are kept. The library is in:\n{place.Installation.Library}", $"Gỡ PartLoader khỏi máy?\n\nThư viện linh kiện và thiết lập được giữ lại. Thư viện ở:\n{place.Installation.Library}"), T("Remove PartLoader", "Gỡ PartLoader"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            place.Installation.Uninstall(folder, files);
            place.Unregister();
        }
        catch (Exception e) when (Ui.IsExpected(e)) { MessageBox.Show(e.Message, T("Remove PartLoader", "Gỡ PartLoader"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        MessageBox.Show(T("PartLoader was removed.", "Đã gỡ PartLoader."), T("Remove PartLoader", "Gỡ PartLoader"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        Place.DeleteUninstaller(folder);
    }
}
