using System.Drawing;
using PartLoader.Core;
using PartLoader.Core.Bridge;
using PartLoader.Core.Sources;

namespace PartLoader.App;

/// <summary>Changes the given settings only when the user presses "Save".</summary>
sealed class SettingsForm : Form
{
    readonly Settings settings;
    readonly AltiumBridge bridge;
    readonly TextBox email = new(), password = new() { UseSystemPasswordChar = true }, library = new(), downloads = new(), proxy = new();
    readonly ComboBox language = Ui.LanguageBox();
    readonly CheckBox altiumStyle = new() { Text = T("Draw SamacSys symbols in Altium style (yellow box)", "Vẽ symbol SamacSys theo kiểu Altium (khung vàng)"), AutoSize = true };
    readonly CheckBox addToAltium = new() { Text = T("Add the part library to Altium's Installed Libraries automatically", "Tự thêm thư viện linh kiện vào Installed Libraries của Altium"), AutoSize = true };
    readonly Label menuState = new() { AutoSize = true, Margin = new(3, 8, 3, 3) };
    readonly Button addMenu = Ui.Button('\uE710', T("Add button", "Thêm nút")), removeMenu = Ui.Button('\uE74D', T("Remove button", "Gỡ nút"));
    readonly TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new(12), AutoSize = true };

    public SettingsForm(Settings settings, AltiumBridge bridge)
    {
        (this.settings, this.bridge) = (settings, bridge);
        Text = T("Settings", "Cài đặt"); Font = Ui.Font; AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new(96, 96);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        ClientSize = new(640, 610);
        table.ColumnStyles.Add(new(SizeType.AutoSize)); table.ColumnStyles.Add(new(SizeType.Percent, 100)); table.ColumnStyles.Add(new(SizeType.AutoSize));

        Row("Language / Ngôn ngữ", language);
        Heading(T("SamacSys account (Component Search Engine)", "Tài khoản SamacSys (Component Search Engine)"));
        var check = Ui.Button('\uE73E', T("Check", "Kiểm tra")); var register = Ui.Button('\uE8FA', T("Register", "Đăng ký"));
        Row("Email", email, register); Row(T("Password", "Mật khẩu"), password, check);
        Row("", altiumStyle);
        Heading(T("Folders", "Thư mục"));
        Row(T("Part library", "Thư viện linh kiện"), library, Browse(library)); Row(T("Browser downloads", "Trình duyệt tải về"), downloads, Browse(downloads));
        Heading(T("Network", "Mạng"));
        Row(T("Proxy (host:port)", "Proxy (máy:cổng)"), proxy); Row("", new Label { Text = T("Leave empty to use the Windows settings.", "Để trống nếu dùng thiết lập của Windows."), AutoSize = true, ForeColor = SystemColors.GrayText });
        Heading("Altium");
        Row("", addToAltium);
        var menuButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0) };
        menuButtons.Controls.AddRange([addMenu, removeMenu]);
        Row(T("PartLoader button", "Nút PartLoader"), menuState, menuButtons);

        var save = Ui.Button('\uE74E', T("Save", "Lưu")); var cancel = Ui.Button('\uE711', T("Cancel", "Hủy")); cancel.DialogResult = DialogResult.Cancel;
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new(8) };
        bottom.Controls.AddRange([cancel, save]);
        Controls.Add(table); Controls.Add(bottom);
        AcceptButton = save; CancelButton = cancel;

        (email.Text, password.Text, library.Text, downloads.Text, proxy.Text, altiumStyle.Checked, addToAltium.Checked) = (settings.Email, settings.Password, settings.LibraryFolder, settings.DownloadsFolder, settings.Proxy, settings.AltiumStyle, settings.AddToAltium);
        register.Click += (_, _) => Ui.Open(SamacSysClient.RegisterPage);
        check.Click += async (_, _) => await Check(check);
        save.Click += (_, _) => Ui.Try(this, Save);
        addMenu.Click += (_, _) => Ui.Try(this, () => { bridge.WriteScript(); AltiumMenu.ForCurrentUser().Install(bridge.ProjectPath, Path.Combine(Application.StartupPath, "button.png")); ShowMenu(); });
        removeMenu.Click += (_, _) => Ui.Try(this, () => { AltiumMenu.ForCurrentUser().Remove(); ShowMenu(); });
        ShowMenu();
    }

    void ShowMenu()
    {
        var on = AltiumMenu.ForCurrentUser().IsInstalled(bridge.ProjectPath);
        menuState.Text = on ? T("Already in Altium's menu.", "Đã có trong menu của Altium.") : T("Not there yet. Close Altium, then press Add button.", "Chưa có. Đóng Altium rồi bấm Thêm nút.");
        addMenu.Enabled = !on;
    }

    async Task Check(Button button)
    {
        button.Enabled = false;
        try
        {
            using var client = new SamacSysClient(email.Text.Trim(), password.Text, new Settings { Proxy = proxy.Text }.CreateProxy());
            await client.CheckAccount();
            MessageBox.Show(this, T("Signed in successfully.", "Đăng nhập thành công."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (PartException e) { Ui.Warn(this, e.Message); }
        finally { button.Enabled = true; }
    }

    void Save()
    {
        if (!PartStore.IsUsablePath(library.Text.Trim())) throw new PartException(T("The library folder must be a full path without accented letters or special characters.", "Thư mục thư viện phải là đường dẫn đầy đủ, không dấu và không có ký tự đặc biệt."));
        if (!Directory.Exists(downloads.Text.Trim())) throw new PartException(T("The downloads folder was not found.", "Không tìm thấy thư mục tải về."));
        new Settings { Proxy = proxy.Text }.CreateProxy();
        (settings.Email, settings.Password, settings.LibraryFolder, settings.DownloadsFolder, settings.Proxy, settings.AltiumStyle, settings.AddToAltium) = (email.Text.Trim(), password.Text, library.Text.Trim(), downloads.Text.Trim(), proxy.Text.Trim(), altiumStyle.Checked, addToAltium.Checked);
        settings.Language = Ui.ChosenLanguage(language);
        DialogResult = DialogResult.OK;
    }

    Button Browse(TextBox box)
    {
        var b = Ui.Button('\uED25', T("Browse…", "Chọn…"));
        b.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = box.Text };
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
        };
        return b;
    }

    void Heading(string text)
    {
        var l = new Label { Text = text, AutoSize = true, Font = new(Font, FontStyle.Bold), Margin = new(0, 12, 0, 4) };
        table.Controls.Add(l); table.SetColumnSpan(l, 3);
    }

    void Row(string label, Control field, Control? extra = null)
    {
        table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new(3, 8, 12, 3) });
        field.Dock = field is TextBox ? DockStyle.Fill : DockStyle.None;
        if (field is TextBox) field.Margin = new(3, 5, 3, 3);
        table.Controls.Add(field);
        if (extra == null) table.SetColumnSpan(field, 2); else table.Controls.Add(extra);
    }
}
