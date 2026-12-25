using PartLoader.App;
using PartLoader.Core;

namespace PartLoader.Setup;

static class Uninstaller
{
    public static void Run(Place place, IEnumerable<string> files)
    {
        var folder = place.InstalledFolder;
        if (folder == null) { MessageBox.Show("PartLoader chưa được cài bằng bộ cài này.", "PartLoader", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        if (MessageBox.Show($"Gỡ PartLoader khỏi máy?\n\nThư viện linh kiện và thiết lập được giữ lại. Thư viện ở:\n{place.Installation.Library}", "Gỡ PartLoader", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            place.Installation.Uninstall(folder, files);
            place.Unregister();
        }
        catch (Exception e) when (Ui.IsExpected(e)) { MessageBox.Show(e.Message, "Gỡ PartLoader", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        MessageBox.Show("Đã gỡ PartLoader.", "Gỡ PartLoader", MessageBoxButtons.OK, MessageBoxIcon.Information);
        Place.DeleteUninstaller(folder);
    }
}
