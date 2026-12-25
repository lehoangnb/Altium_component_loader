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
    readonly TextBox folder = new() { AccessibleName = T("Program folder", "Thư mục cài đặt") }, library = new() { AccessibleName = T("Library folder", "Thư mục thư viện") };
    readonly Label libraryState = new() { AutoSize = false, Dock = DockStyle.Fill, Height = 64, Margin = new(3, 3, 3, 8) };
    readonly CheckBox desktop = new() { Text = T("Create a desktop shortcut", "Tạo biểu tượng trên màn hình"), AutoSize = true, Checked = true };
    readonly CheckBox button = new() { Text = T("Add the PartLoader button to Altium (Altium must be closed)", "Thêm nút PartLoader vào Altium (cần đóng Altium)"), AutoSize = true };
    readonly ComboBox language = Ui.LanguageBox();
    readonly TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(12) };

    /// <summary>The same window in the language just chosen, or null when the installer is done.</summary>
    public SetupForm? Next { get; private set; }

    /// <param name="last">The window that this one replaces, with what the user has filled in.</param>
    public SetupForm(Place place, IReadOnlyDictionary<string, byte[]> files, SetupForm? last)
    {
        (this.place, this.files, oldLibrary) = (place, files, place.Installation.Library);
        Text = T("PartLoader Setup ", "Cài đặt PartLoader ") + Application.ProductVersion; Font = Ui.Font; AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new(96, 96);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(600, 370);
        table.ColumnStyles.Add(new(SizeType.Percent, 100)); table.ColumnStyles.Add(new(SizeType.AutoSize));

        var languages = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0) };
        languages.Controls.AddRange([new Label { Text = "Language / Ngôn ngữ", AutoSize = true, Margin = new(0, 8, 3, 3) }, language]);
        Wide(languages);
        Folder(T("Install the program in", "Cài chương trình vào"), folder);
        Folder(T("Folder for the part library", "Thư mục chứa thư viện linh kiện"), library);
        Wide(libraryState); Wide(desktop); Wide(button);

        var install = Ui.Button('\uE896', T("Install", "Cài đặt")); var cancel = Ui.Button('\uE711', T("Cancel", "Hủy"));
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new(8) };
        bottom.Controls.AddRange([cancel, install]);
        Controls.Add(table); Controls.Add(bottom);
        AcceptButton = install; CancelButton = cancel;

        library.TextChanged += (_, _) => ShowLibrary();
        Load += (_, _) => ShowLibrary(); // the width is known only now
        (folder.Text, library.Text) = (place.Installation.SuggestFolder(place.InstalledFolder), oldLibrary);
        button.Enabled = button.Checked = place.Installation.HasAltium;
        if (!button.Enabled) button.Text = T("Add the PartLoader button to Altium (Altium not found on this computer)", "Thêm nút PartLoader vào Altium (chưa thấy Altium trên máy)");
        if (last != null)
        {
            (folder.Text, library.Text, desktop.Checked, button.Checked) = (last.folder.Text, last.library.Text, last.desktop.Checked, last.button.Checked);
            var at = last.Location;
            Load += (_, _) => Location = at;
        }
        language.SelectedIndexChanged += (_, _) =>
        {
            Texts.Language = Ui.ChosenLanguage(language);
            Next = new SetupForm(place, files, this);
            Close();
        };
        install.Click += (_, _) => Ui.Try(this, Install);
        cancel.Click += (_, _) => Close();
    }

    void ShowLibrary()
    {
        string text;
        try
        {
            var path = Installation.CheckFolder(library.Text, T("The library folder", "Thư mục thư viện"));
            text = Existing(path) is { } parts ? T($"There is a library here already{parts}. Setup leaves it as it is, and PartLoader goes on using it.", $"Đã có thư viện ở đây{parts}. Bộ cài giữ nguyên và PartLoader dùng tiếp thư viện này.")
                : T("There is no library here yet. Setup will create an empty one.", "Chưa có thư viện ở đây. Bộ cài sẽ tạo một thư viện trống.");
            if (!path.Equals(oldLibrary, StringComparison.OrdinalIgnoreCase) && Existing(oldLibrary) != null)
                text += T($"\nThe library in use in {oldLibrary} stays as it is, but is not moved here.", $"\nThư viện đang dùng ở {oldLibrary} vẫn còn nguyên nhưng không được chuyển sang đây.");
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
        try { return T($" ({Parts(store.List().Count)})", $" ({store.List().Count} linh kiện)"); }
        catch (Exception e) when (Ui.IsExpected(e)) { return ""; } // open in Altium, or not readable; it is there all the same
    }

    void Install()
    {
        var target = Installation.CheckFolder(folder.Text, T("The program folder", "Thư mục cài đặt"));
        place.Installation.Install(target, library.Text, files, button.Checked);
        place.Register(target, desktop.Checked);
        if (MessageBox.Show(this, T("Installation finished. Open PartLoader now?", "Đã cài xong. Mở PartLoader ngay?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            using (Process.Start(new ProcessStartInfo(Path.Combine(target, Installation.AppName), place.Arguments) { UseShellExecute = false, WorkingDirectory = target })) { }
        Close();
    }

    void Folder(string text, TextBox box)
    {
        Wide(new Label { Text = text, AutoSize = true, Font = new(Font, FontStyle.Bold), Margin = new(0, 8, 0, 2) });
        box.Dock = DockStyle.Fill; box.Margin = new(3, 5, 3, 3);
        var browse = Ui.Button('\uED25', T("Browse…", "Chọn…"));
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = box.Text, Description = text };
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
        };
        table.Controls.Add(box); table.Controls.Add(browse);
    }

    void Wide(Control c) { table.Controls.Add(c); table.SetColumnSpan(c, 2); }
}
