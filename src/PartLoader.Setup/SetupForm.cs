using System.Diagnostics;
using System.Drawing;
using PartLoader.App;
using PartLoader.Core;

namespace PartLoader.Setup;

/// <summary>The whole installer is this one window.</summary>
sealed class SetupForm : Form
{
    readonly Place place;
    readonly IReadOnlyDictionary<string, byte[]> files;
    readonly string oldLibrary;
    readonly TextBox folder = new() { AccessibleName = "Thư mục cài đặt" }, library = new() { AccessibleName = "Thư mục thư viện" };
    readonly Label libraryState = new() { AutoSize = false, Dock = DockStyle.Fill, Height = 64, Margin = new(3, 3, 3, 8) };
    readonly CheckBox desktop = new() { Text = "Tạo biểu tượng trên màn hình", AutoSize = true, Checked = true };
    readonly CheckBox button = new() { Text = "Thêm nút PartLoader vào Altium (cần đóng Altium)", AutoSize = true };
    readonly TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(12) };

    public SetupForm(Place place, IReadOnlyDictionary<string, byte[]> files)
    {
        (this.place, this.files, oldLibrary) = (place, files, place.Installation.Library);
        Text = "Cài đặt PartLoader " + Application.ProductVersion; Font = Ui.Font; AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new(96, 96);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(600, 330);
        table.ColumnStyles.Add(new(SizeType.Percent, 100)); table.ColumnStyles.Add(new(SizeType.AutoSize));

        Folder("Cài chương trình vào", folder);
        Folder("Thư mục chứa thư viện linh kiện", library);
        Wide(libraryState); Wide(desktop); Wide(button);

        var install = Ui.Button('\uE896', "Cài đặt"); var cancel = Ui.Button('\uE711', "Hủy");
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new(8) };
        bottom.Controls.AddRange([cancel, install]);
        Controls.Add(table); Controls.Add(bottom);
        AcceptButton = install; CancelButton = cancel;

        library.TextChanged += (_, _) => ShowLibrary();
        Load += (_, _) => ShowLibrary(); // the width is known only now
        (folder.Text, library.Text) = (place.Installation.SuggestFolder(place.InstalledFolder), oldLibrary);
        button.Enabled = button.Checked = place.Installation.HasAltium;
        if (!button.Enabled) button.Text = "Thêm nút PartLoader vào Altium (chưa thấy Altium trên máy)";
        install.Click += (_, _) => Ui.Try(this, Install);
        cancel.Click += (_, _) => Close();
    }

    void ShowLibrary()
    {
        string text;
        try
        {
            var path = Installation.CheckFolder(library.Text, "Thư mục thư viện");
            text = Existing(path) is { } parts ? $"Đã có thư viện ở đây{parts}. Bộ cài giữ nguyên và PartLoader dùng tiếp thư viện này."
                : "Chưa có thư viện ở đây. PartLoader sẽ tạo khi bạn thêm linh kiện đầu tiên.";
            if (!path.Equals(oldLibrary, StringComparison.OrdinalIgnoreCase) && Existing(oldLibrary) != null)
                text += $"\nThư viện đang dùng ở {oldLibrary} vẫn còn nguyên nhưng không được chuyển sang đây.";
        }
        catch (PartException e) { text = e.Message; }
        libraryState.Text = Wrap(text, libraryState.Font, libraryState.ClientSize.Width);
    }

    /// <summary>Breaks lines at spaces. Windows itself also breaks them after Vietnamese letters, in the middle of a word.</summary>
    static string Wrap(string text, Font font, int width) => string.Join("\n", text.Split('\n').Select(line =>
        line.Split(' ').Aggregate((done, word) => done + (TextRenderer.MeasureText(done.Substring(done.LastIndexOf('\n') + 1) + " " + word, font).Width > width ? "\n" : " ") + word)));

    /// <summary>How many parts the library in this folder has, or null when there is none.</summary>
    static string? Existing(string path)
    {
        var store = new PartStore(path);
        if (!File.Exists(store.SchLibPath) && !File.Exists(store.PcbLibPath)) return null;
        try { return $" ({store.List().Count} linh kiện)"; }
        catch (Exception e) when (Ui.IsExpected(e)) { return ""; } // open in Altium, or not readable; it is there all the same
    }

    void Install()
    {
        var target = Installation.CheckFolder(folder.Text, "Thư mục cài đặt");
        place.Installation.Install(target, library.Text, files, button.Checked);
        place.Register(target, desktop.Checked);
        if (MessageBox.Show(this, "Đã cài xong. Mở PartLoader ngay?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            using (Process.Start(new ProcessStartInfo(Path.Combine(target, Installation.AppName), place.Arguments) { UseShellExecute = false, WorkingDirectory = target })) { }
        Close();
    }

    void Folder(string text, TextBox box)
    {
        Wide(new Label { Text = text, AutoSize = true, Font = new(Font, FontStyle.Bold), Margin = new(0, 8, 0, 2) });
        box.Dock = DockStyle.Fill; box.Margin = new(3, 5, 3, 3);
        var browse = Ui.Button('\uED25', "Chọn…");
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = box.Text, Description = text };
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
        };
        table.Controls.Add(box); table.Controls.Add(browse);
    }

    void Wide(Control c) { table.Controls.Add(c); table.SetColumnSpan(c, 2); }
}
