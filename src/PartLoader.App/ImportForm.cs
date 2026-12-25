using System.Drawing;
using PartLoader.Core;
using PartLoader.Core.Bridge;
using PartLoader.Core.Sources;

namespace PartLoader.App;

/// <summary>Lets the user choose parts from the libraries of older loaders. The caller adds the Chosen ones.</summary>
sealed class ImportForm : Form
{
    readonly PartStore store;
    readonly ComboBox place = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new(3, 5, 3, 3), AccessibleName = T("Folder of the old library", "Thư mục thư viện cũ") };
    readonly Button browse = Ui.Button('\uED25', T("Choose folder…", "Chọn thư mục…")), ok = Ui.Button('\uE8B5', T("Import", "Nhập")), cancel = Ui.Button('\uE711', T("Cancel", "Hủy"));
    readonly ListView list = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, ShowItemToolTips = true };
    readonly CheckBox all = new() { Text = T("Select all parts not yet in the library", "Chọn mọi linh kiện chưa có"), AutoSize = true, Margin = new(3, 8, 12, 3) };
    readonly Label state = new() { AutoSize = true, Margin = new(3, 9, 3, 3) };
    bool filling;

    /// <summary>The new ones, by the first of each name; the box above selects these.</summary>
    readonly HashSet<ListViewItem> fresh = [];

    public List<OldPart> Chosen => list.CheckedItems.Cast<ListViewItem>().Select(i => (OldPart)i.Tag).ToList();

    public ImportForm(PartStore store)
    {
        this.store = store;
        Text = T("Import parts from an old library", "Nhập linh kiện từ thư viện cũ"); Font = Ui.Font; AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new(96, 96);
        MinimizeBox = ShowInTaskbar = ShowIcon = false; StartPosition = FormStartPosition.CenterParent; ClientSize = new(860, 540); MinimumSize = new(600, 360);
        foreach (var (c, w) in new[] { (T("Part number", "Mã linh kiện"), 190), (T("Manufacturer", "Hãng"), 140), ("Footprint", 200), ("File", 150), (T("Status", "Trạng thái"), 140) }) list.Columns.Add(c, w);

        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new(8, 8, 8, 4) };
        top.ColumnStyles.Add(new(SizeType.Percent, 100));
        top.Controls.AddRange([place, browse]);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 4, Padding = new(8, 4, 8, 8) };
        bottom.ColumnStyles.Add(new(SizeType.AutoSize)); bottom.ColumnStyles.Add(new(SizeType.Percent, 100));
        cancel.DialogResult = DialogResult.Cancel; ok.DialogResult = DialogResult.OK;
        bottom.Controls.AddRange([all, state, ok, cancel]);
        Controls.AddRange([list, top, bottom]);
        AcceptButton = ok; CancelButton = cancel;

        place.SelectedIndexChanged += async (_, _) => await Fill();
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = T("Folder with .SchLib and .PcbLib files", "Thư mục có file .SchLib và .PcbLib"), ShowNewFolderButton = false, SelectedPath = place.Text };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (!place.Items.Contains(d.SelectedPath)) place.Items.Add(d.SelectedPath);
            place.SelectedItem = d.SelectedPath;
        };
        all.Click += (_, _) => { filling = true; foreach (ListViewItem i in list.Items) i.Checked = all.Checked && fresh.Contains(i); filling = false; Count(); };
        list.ItemChecked += (_, _) => { if (!filling) Count(); };
        Shown += (_, _) =>
        {
            Ui.Try(this, () => place.Items.AddRange(OldLibrary.Find(AltiumMenu.ForCurrentUser().ScriptFolders).ToArray()));
            if (place.Items.Count > 0) place.SelectedIndex = 0;
            else state.Text = T("No older loader found. Choose the folder that has the library.", "Không tìm thấy loader cũ. Hãy chọn thư mục chứa thư viện.");
        };
        ok.Enabled = all.Enabled = false;
    }

    async Task Fill()
    {
        var folder = place.Text;
        fresh.Clear(); list.Items.Clear();
        place.Enabled = browse.Enabled = ok.Enabled = all.Enabled = false; UseWaitCursor = true;
        state.Text = T("Reading…", "Đang đọc…");
        List<OldPart> parts = []; List<string> damaged = [], present = [];
        try { ((parts, damaged), present) = await Task.Run(() => (OldLibrary.Read(folder, store.Root), store.List().SelectMany(p => new[] { p.Name, p.Symbol }).ToList())); }
        catch (Exception e) when (Ui.IsExpected(e)) { if (!IsDisposed) Ui.Warn(this, e.Message); }
        if (IsDisposed) return; // closed in the meantime

        var have = new HashSet<string>(present, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        filling = true;
        list.Items.AddRange(parts.Select(p =>
        {
            var note = have.Contains(p.Name) ? T("in library", "đã có") : !seen.Add(p.Name) ? T("duplicate, older file", "trùng mã, file cũ hơn") : "";
            var item = new ListViewItem([p.Name, p.Manufacturer, p.HasFootprint ? p.Footprint : p.Footprint == "" ? T("none", "không có") : p.Footprint + T(" (other library)", " (thư viện khác)"), Path.GetFileName(p.SchLib), note])
                { Tag = p, ToolTipText = p.Description, Checked = note == "", ForeColor = note == "" ? SystemColors.WindowText : SystemColors.GrayText };
            if (note == "") fresh.Add(item);
            return item;
        }).ToArray());
        filling = false;
        place.Enabled = browse.Enabled = true; UseWaitCursor = false;
        Count();
        if (damaged.Count > 0) Ui.Warn(this, T($"Could not read {damaged.Count} file(s):\n", $"Không đọc được {damaged.Count} file:\n") + string.Join("\n", damaged.Take(10)));
    }

    void Count()
    {
        var chosen = list.CheckedItems.Count;
        state.Text = T($"{chosen} of {Parts(list.Items.Count)} selected.", $"Đã chọn {chosen} trong {list.Items.Count} linh kiện.");
        ok.Enabled = chosen > 0;
        all.Enabled = fresh.Count > 0;
        all.Checked = fresh.Count > 0 && fresh.All(i => i.Checked);
    }
}
