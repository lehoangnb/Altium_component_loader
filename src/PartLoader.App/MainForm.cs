using System.Drawing;
using PartLoader.Core;
using PartLoader.Core.Altium;
using PartLoader.Core.Bridge;
using PartLoader.Core.Sources;

namespace PartLoader.App;

/// <summary>
/// The main window: the search results and the user's library in one tab each, and a preview of the
/// selected part. SnapEDA has no list of results; its site takes the place of the list. Rows carry their FoundPart or StoredPart in Tag.
/// </summary>
sealed class MainForm : Form
{
    readonly string settingsFile;
    readonly Settings settings;
    readonly AltiumBridge bridge = new(Path.Combine(Application.StartupPath, "altium"), Application.ExecutablePath);
    SamacSysClient samacSys;
    EasyEdaClient easyEda;
    PartStore store;
    DownloadWatcher? watcher; // only used where the built-in browser is missing
    CancellationTokenSource? preview;
    bool busy, showsSite;

    readonly TextBox query = new() { Dock = DockStyle.Fill, Margin = new(3, 5, 3, 3) };
    /// <summary>Where to search, in the order of the cases in SearchChosen. Every start begins with SamacSys.</summary>
    readonly ComboBox source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Width = 110, Margin = new(3, 5, 3, 3), AccessibleName = T("Search source", "Nguồn tìm kiếm") };
    readonly Button search = Ui.Button('\uE721', T("Search", "Tìm")), openFile = Ui.Button('\uE8E5', T("Open downloaded file…", "Mở file tải về…")), options = Ui.Button('\uE713', T("Settings…", "Cài đặt…"));
    readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    readonly ListView results = List(T("Part number", "Mã linh kiện"), T("Manufacturer", "Hãng"), T("Description", "Mô tả"), T("Available", "Có sẵn")), stored = List(T("Part number", "Mã linh kiện"), T("Manufacturer", "Hãng"), T("Description", "Mô tả"), T("Source", "Nguồn"));
    readonly DrawingView symbol = NewView(), footprint = NewView(), model = NewView();
    readonly Button place = Ui.Button('\uE710', T("Place in schematic", "Đặt vào schematic")), save = Ui.Button('\uE74E', T("Save only", "Chỉ lưu")), step = Ui.Button('\uE896', T("Download 3D model…", "Tải mô hình 3D…")), view3D = Ui.Button('\uF158', T("View 3D", "Xem 3D")), page = Ui.Button('\uE774', T("Part page", "Trang linh kiện")), folder = Ui.Button('\uED25', T("Open folder", "Mở thư mục")),
        remove = Ui.Button('\uE74D', T("Delete…", "Xóa…")), import = Ui.Button('\uE8B5', T("Import old library…", "Nhập thư viện cũ…"));
    readonly SnapEdaView snapEda;
    // EasyEDA's notice asks for its name and both pages wherever its library is shown, and only clears commercial use inside EasyEDA.
    readonly LinkLabel credit = new()
    {
        Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new(4), Visible = false,
        Text = T($"Source: {EasyEdaClient.Credit}, {EasyEdaClient.ChinesePage} and {EasyEdaClient.HomePage}. The license only clears commercial use for designs made in EasyEDA; copyright belongs to JLCEDA/EasyEDA.", $"Nguồn: {EasyEdaClient.Credit}, {EasyEdaClient.ChinesePage} và {EasyEdaClient.HomePage}. Giấy phép chỉ nêu rõ quyền dùng thương mại khi thiết kế trong EasyEDA; bản quyền thuộc JLCEDA/EasyEDA."),
    };
    readonly TableLayoutPanel middle = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(8, 0, 4, 0) };
    readonly ToolStripStatusLabel status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    /// <summary>Set when the window closed only to open again in another language.</summary>
    public bool Reopen { get; private set; }

    public MainForm(string settingsFile)
    {
        this.settingsFile = settingsFile;
        settings = Settings.Load(settingsFile);
        (samacSys, easyEda, store) = Connect();
        snapEda = new SnapEdaView(Path.Combine(Path.GetDirectoryName(settingsFile)!, "Browser")) { Dock = DockStyle.Fill };

        Text = "PartLoader"; Font = Ui.Font; AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new(96, 96);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new(1040, 640); MinimumSize = new(820, 520); StartPosition = FormStartPosition.CenterScreen; AllowDrop = true;

        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 5, Padding = new(8, 8, 8, 4) };
        top.ColumnStyles.Add(new(SizeType.Percent, 100));
        source.Items.AddRange(["SamacSys", "EasyEDA", "SnapEDA"]); source.SelectedIndex = 0;
        top.Controls.AddRange([query, source, search, openFile, options]);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new(0, 22, 4, 0) };
        foreach (var (v, share) in new[] { (symbol, 36), (footprint, 36), (model, 28) }) { right.RowStyles.Add(new(SizeType.Percent, share)); right.Controls.Add(v); }
        tabs.TabPages.Add(T("Search results", "Kết quả tìm kiếm")); tabs.TabPages.Add(T("My library", "Thư viện của tôi"));
        foreach (var page in new[] { EasyEdaClient.ChinesePage, EasyEdaClient.HomePage }) credit.Links.Add(credit.Text.IndexOf(page, StringComparison.Ordinal), page.Length, page);
        credit.LinkClicked += (_, e) => Ui.Try(this, () => Ui.Open((string)e.Link.LinkData));
        tabs.TabPages[0].Controls.AddRange([results, credit, snapEda]); tabs.TabPages[1].Controls.Add(stored);
        snapEda.Visible = false;
        middle.ColumnStyles.Add(new(SizeType.Percent, 68)); middle.ColumnStyles.Add(new(SizeType.Percent, 32));
        middle.Controls.Add(tabs); middle.Controls.Add(right);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(8, 4, 8, 4) };
        place.Font = new(Font, FontStyle.Bold);
        actions.Controls.AddRange([place, save, step, view3D, page, remove, import, folder]);
        var bar = new StatusStrip(); bar.Items.Add(status);
        Controls.AddRange([middle, actions, top, bar]);

        stored.MultiSelect = true; // to remove many at once

        AcceptButton = search;
        search.Click += async (_, _) => await Run(SearchChosen);
        source.DropDownClosed += (_, _) => query.Focus(); // so that Enter searches
        snapEda.Message += Say;
        snapEda.Downloaded += async file => await ImportDownload(file, true);
        openFile.Click += async (_, _) => { using var d = new OpenFileDialog { Filter = LibraryFile.DialogFilter, InitialDirectory = settings.DownloadsFolder }; if (d.ShowDialog(this) == DialogResult.OK) await Run(() => Import(d.FileName)); };
        options.Click += (_, _) => ChangeSettings();
        results.SelectedIndexChanged += async (_, _) => await ShowSelected();
        stored.SelectedIndexChanged += async (_, _) => await ShowSelected();
        tabs.SelectedIndexChanged += async (_, _) => await ShowSelected();
        results.ItemActivate += async (_, _) => { if (place.Enabled) await Run(PlaceSelected); };
        stored.ItemActivate += async (_, _) => { if (place.Enabled) await Run(PlaceSelected); };
        place.Click += async (_, _) => await Run(PlaceSelected);
        save.Click += async (_, _) => await Run(async () => ShowStored(await Download((FoundPart)Selected!)));
        step.Click += async (_, _) => await Run(SaveStep);
        view3D.Click += (_, _) => Ui.Try(this, () => Ui.Open(SamacSysClient.View3DPage((SamacSysPart)Selected!)));
        page.Click += (_, _) => Ui.Try(this, () => Ui.Open(((FoundPart)Selected!).Page));
        folder.Click += (_, _) => Ui.Try(this, () => { Directory.CreateDirectory(store.Root); Ui.Open(store.Root); });
        remove.Click += async (_, _) => await Run(RemoveSelected);
        stored.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Delete && remove.Enabled) await Run(RemoveSelected); else if (e.KeyData == (Keys.Control | Keys.A)) foreach (ListViewItem i in stored.Items) i.Selected = true; };
        import.Click += async (_, _) => await Run(ImportOld);
        DragEnter += (_, e) => e.Effect = Dropped(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => { if (Dropped(e) is { } file) await Run(() => Import(file)); };
        Shown += async (_, _) =>
        {
            var news = OpenLibrary();
            await ShowSelected();
            query.Focus();
            Say(news != "" ? news : samacSys.HasAccount ? T("Type a part number and press Enter.", "Nhập mã linh kiện rồi bấm Enter.") : T("Enter your SamacSys account in Settings, or choose EasyEDA or SnapEDA as the source, which do not need this step.", "Nhập tài khoản SamacSys trong Cài đặt, hoặc chọn nguồn EasyEDA hay SnapEDA, không cần bước này."));
        };
    }

    static ListView List(params string[] columns)
    {
        var l = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, ShowItemToolTips = true, BorderStyle = BorderStyle.None };
        foreach (var (c, w) in columns.Zip(new[] { 170, 130, 270, 90 }, (c, w) => (c, w))) l.Columns.Add(c, w);
        return l;
    }

    static DrawingView NewView() => new() { Dock = DockStyle.Fill, Margin = new(4) };

    (SamacSysClient, EasyEdaClient, PartStore) Connect()
    {
        System.Net.IWebProxy? proxy = null;
        try { proxy = settings.CreateProxy(); } catch (PartException) { } // a damaged setting; the settings window reports it
        return (new(settings.Email, settings.Password, proxy), new(proxy), new(settings.LibraryFolder));
    }

    public void ComeToFront()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        query.Focus();
        query.SelectAll();
    }

    void Say(string text) => status.Text = text;

    /// <summary>The selected FoundPart or StoredPart of the visible tab.</summary>
    object? Selected => (tabs.SelectedIndex == 1 ? stored : showsSite ? null : results)?.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.Tag;

    /// <summary>Runs one job at a time and shows its error, if any.</summary>
    async Task Run(Func<Task> job)
    {
        if (busy) return;
        busy = true; UseWaitCursor = true; UpdateButtons();
        try { await job(); LinkLibrary(); }
        catch (Exception e) when (Ui.IsExpected(e)) { Say(e.Message.Replace("\n", " ")); Ui.Warn(this, e.Message); }
        finally { busy = false; UseWaitCursor = false; UpdateButtons(); }
    }

    string[] LinkedLibraries => settings.AddToAltium && settingsFile == Settings.DefaultFile ? store.Libraries : [];

    /// <summary>Has Altium list the library. Not when trying things out with "--data".</summary>
    void LinkLibrary()
    {
        if (settingsFile != Settings.DefaultFile) return;
        var files = LinkedLibraries;
        bridge.WriteLibraries(files);
        if (!AltiumLibraries.ForCurrentUser().Add(files)) bridge.AddLibraries(files);
    }

    void UpdateButtons()
    {
        var found = Selected as FoundPart; var part = Selected as StoredPart;
        source.Enabled = search.Enabled = openFile.Enabled = options.Enabled = !busy;
        place.Enabled = !busy && (found is { HasModels: true } || part is { Symbol: not "" } && stored.SelectedItems.Count == 1);
        remove.Enabled = !busy && part != null; import.Enabled = !busy;
        save.Enabled = !busy && found is { HasModels: true };
        step.Enabled = !busy && found is { Has3D: true };
        view3D.Enabled = found is SamacSysPart { Has3D: true };
        page.Enabled = found is { Page: not "" };
        page.Text = found is SamacSysPart { HasModels: false } ? T("Request this part", "Yêu cầu vẽ linh kiện") : T("Part page", "Trang linh kiện");
        var site = showsSite && tabs.SelectedIndex == 0;
        save.Visible = step.Visible = view3D.Visible = page.Visible = tabs.SelectedIndex == 0 && !site;
        place.Visible = !site;
        folder.Visible = remove.Visible = import.Visible = tabs.SelectedIndex == 1;
        // The site needs the room, and there is nothing to preview.
        middle.ColumnStyles[1].Width = site ? 0 : 32;
    }

    /// <summary>Shows the first tab, with either the SnapEDA site or the list of results in it.</summary>
    void ShowFound(bool site)
    {
        showsSite = snapEda.Visible = site;
        results.Visible = !site;
        credit.Visible = !site && results.Items.Cast<ListViewItem>().Any(i => i.Tag is EasyEdaPart);
        tabs.SelectedIndex = 0;
        UpdateButtons();
    }

    async Task SearchChosen()
    {
        var text = query.Text.Trim();
        if (source.SelectedIndex == 2) await SearchSnapEda();
        else if (text == "") return;
        else if (source.SelectedIndex == 1) await SearchEasyEda(text);
        else await SearchSamacSys(text);
    }

    async Task SearchSamacSys(string text)
    {
        if (!samacSys.HasAccount) throw new PartException(T("Enter your SamacSys account in Settings first.", "Hãy nhập tài khoản SamacSys trong phần Cài đặt."));
        Say(T("Searching for ", "Đang tìm ") + text + "…");
        var parts = await samacSys.Search(text);
        ShowResults(parts);
        if (parts.Any(p => p.HasModels)) { Say(T($"Found {Parts(parts.Count)}.", $"Tìm thấy {parts.Count} linh kiện.")); return; }
        var reason = parts.Count == 0 ? T($"SamacSys does not have “{text}”. ", $"SamacSys không có “{text}”. ") : T($"SamacSys has “{text}”, but no symbol and footprint for it yet. ", $"SamacSys có “{text}” nhưng chưa có symbol và footprint. ");
        // EasyEDA gives the part at once, while SnapEDA needs its own download steps. Similar parts do not count.
        try { if (await SearchEasyEda(text, reason)) return; }
        catch (PartException) { }
        await SearchSnapEda(reason);
    }

    /// <param name="reason">Given when the user did not ask for EasyEDA. Only a part of that very name is then shown.</param>
    async Task<bool> SearchEasyEda(string text, string? reason = null)
    {
        Say(reason + T($"Searching for {text} on EasyEDA…", $"Đang tìm {text} trên EasyEDA…"));
        var parts = await easyEda.Search(text);
        if (reason != null) parts = parts.Where(p => p.HasModels && EasyEdaClient.IsWanted(p, text)).ToList();
        if (reason != null && parts.Count == 0) return false;
        ShowResults(parts);
        Say(reason + (parts.Count == 0 ? T($"EasyEDA does not have “{text}”.", $"EasyEDA không có “{text}”.") : T($"Found {Parts(parts.Count)} on EasyEDA.", $"Tìm thấy {parts.Count} linh kiện trên EasyEDA.")));
        return true;
    }

    void ShowResults(IReadOnlyList<FoundPart> parts)
    {
        results.Items.Clear();
        results.Items.AddRange(parts.Select(p => new ListViewItem([p.PartNumber, p.Manufacturer, p.Description, !p.HasModels ? T("none yet", "chưa có") : p.Has3D ? "symbol, 3D" : "symbol"]) { Tag = p, ToolTipText = p.Description, ForeColor = p.HasModels ? SystemColors.WindowText : SystemColors.GrayText }).ToArray());
        ShowFound(false);
        if (results.Items.Count > 0) { results.Items[0].Selected = true; results.Focus(); }
        UpdateButtons();
    }

    /// <param name="reason">Shown first when the user did not ask for SnapEDA.</param>
    async Task SearchSnapEda(string reason = "")
    {
        var url = SnapEda.SearchPage(query.Text.Trim());
        ShowFound(true);
        try
        {
            await snapEda.Open(url);
            Say(reason + T("On SnapEDA: choose a part, press Download, then choose Altium. The downloaded file goes into the library by itself.", "Trên SnapEDA: chọn linh kiện, bấm Download rồi chọn Altium. File tải về tự vào thư viện."));
        }
        catch (Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException)
        {
            // Watching starts here, so that unrelated downloads are left alone until SnapEDA is used.
            if (watcher == null)
            {
                watcher = new DownloadWatcher(settings.DownloadsFolder);
                watcher.Found += file => { try { BeginInvoke(new Action(async () => await ImportDownload(file, false))); } catch (InvalidOperationException) { } };
            }
            ShowFound(false);
            Ui.Open(url);
            Say(reason + T("Download the Altium format from SnapEDA in your browser. The downloaded file goes into the library by itself.", "Tải định dạng Altium từ SnapEDA trong trình duyệt. File tải về tự vào thư viện."));
        }
    }

    /// <param name="ours">True for a file in a temporary folder made for it, which is then removed.</param>
    async Task ImportDownload(string file, bool ours)
    {
        while (busy) { await Task.Delay(200); if (IsDisposed) return; }
        await Run(async () =>
        {
            try { await Import(file); if (ours && snapEda.PlaceAtOnce && Selected is StoredPart { Symbol: not "" }) await PlaceSelected(); }
            finally { if (ours) try { Directory.Delete(Path.GetDirectoryName(file)!, true); } catch (IOException) { } }
        });
    }

    static string? Dropped(DragEventArgs e) => (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(f => Path.GetExtension(f).ToLowerInvariant() is ".zip" or ".intlib" or ".schlib" or ".pcblib" or ".epw");

    /// <summary>Adds a downloaded file. SamacSys files only name the part, which is then fetched from their server.</summary>
    async Task Import(string file)
    {
        Say(T("Reading ", "Đang đọc ") + Path.GetFileName(file) + "…");
        if (await Task.Run(() => LibraryFile.ReadTicket(file)) is { } ticket)
        {
            if (ticket.PartId != null) ShowStored(await Download(new SamacSysPart(ticket.PartId, "", "", "", true, true, "", ticket.Partner)));
            else if (ticket.PartNumber != null)
            {
                if (!samacSys.HasAccount) throw new PartException(T("Enter your SamacSys account in Settings first.", "Hãy nhập tài khoản SamacSys trong phần Cài đặt."));
                query.Text = ticket.PartNumber;
                ShowResults(await samacSys.Search(ticket.PartNumber, ticket.Partner));
                Say(T("Choose the part you want.", "Chọn linh kiện cần lấy."));
            }
            else throw new PartException(T("The .epw file does not name a part.", "File .epw không cho biết linh kiện nào."));
            return;
        }
        ShowStored(await Store(await Task.Run(() => LibraryFile.Read(file))));
    }

    async Task<StoredPart> Download(FoundPart part)
    {
        Say(T("Downloading ", "Đang tải ") + (part.PartNumber != "" ? part.PartNumber : T("part", "linh kiện")) + "…");
        return await Store(await Task.Run(() => part is EasyEdaPart e ? easyEda.Download(e) : samacSys.Download((SamacSysPart)part, settings.AltiumStyle)));
    }

    /// <summary>Puts the part in the library. The user decides when another part of that name is there already.</summary>
    async Task<StoredPart> Store(PartFiles files)
    {
        var old = await Task.Run(() => store.Find(files));
        if (old != null && old.ContentId != files.ContentId && MessageBox.Show(this,
            T($"“{files.Name}” is already in the library, but differs from the one just downloaded.\n\nYes: use the one in the library.\nNo: add the downloaded one as a part with another name.", $"“{files.Name}” đã có trong thư viện, nhưng khác với bản vừa tải.\n\nCó: dùng bản đang có.\nKhông: thêm bản vừa tải thành một linh kiện khác tên."),
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            Say(T($"Using {old.Name} from the library.", $"Dùng {old.Name} đang có trong thư viện."));
            return old;
        }
        var part = await Task.Run(() => store.Save(files));
        FillStored(null);
        Say((part.Symbol != "" ? part.Symbol : part.Name) + T($" is in {store.Root}.", $" đã có trong {store.Root}.") + (part.Footprint != "" ? "" : T(" It has no footprint.", " Không có footprint."))
            + (files.Warnings.Count > 0 ? " " + string.Join(" ", files.Warnings.Distinct()) : ""));
        return part;
    }

    async Task PlaceSelected()
    {
        var part = Selected as StoredPart;
        if (Selected is FoundPart found)
            // A part taken before is placed from the library, with whatever the user has changed in it.
            part = store.List().FirstOrDefault(p => p.Symbol != "" && p.Source == found.Source && p.Name == found.PartNumber && p.Manufacturer == found.Manufacturer) ?? await Download(found);
        bridge.Place(part!.Symbol, store.SchLibPath, LinkedLibraries);
        Say(T($"Click in the schematic to place {part.Name}. Space rotates, Esc ends.", $"Bấm vào schematic để đặt {part.Name}. Phím Space xoay, Esc kết thúc."));
    }

    async Task RemoveSelected()
    {
        var parts = stored.SelectedItems.Cast<ListViewItem>().Select(i => (StoredPart)i.Tag).ToList();
        var names = parts.Select(p => p.Symbol != "" ? p.Symbol : p.Footprint).ToList();
        var shown = names.Count == 1 ? $"“{names[0]}”?" : T($"{names.Count} parts:\n", $"{names.Count} linh kiện:\n") + string.Join("\n", names.Take(10)) + (names.Count > 10 ? T($"\n… and {names.Count - 10} more", $"\n… và {names.Count - 10} linh kiện khác") : "");
        if (MessageBox.Show(this, T(
            $"Delete from the library {shown}\n\nFootprints and 3D models that no other part uses are deleted too. Parts already placed in drawings stay, but can no longer be updated from the library.",
            $"Xóa khỏi thư viện {shown}\n\nFootprint và mô hình 3D không còn linh kiện nào dùng cũng bị xóa. Linh kiện đã đặt trên bản vẽ vẫn còn, nhưng không cập nhật từ thư viện được nữa."),
            Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        Say(T("Deleting…", "Đang xóa…"));
        await Task.Run(() => store.Remove(parts));
        FillStored(null);
        await ShowSelected();
        Say(names.Count == 1 ? T($"Deleted {names[0]}.", $"Đã xóa {names[0]}.") : T($"Deleted {Parts(names.Count)}.", $"Đã xóa {names.Count} linh kiện."));
    }

    async Task ImportOld()
    {
        using var form = new ImportForm(store);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        Say(T($"Importing {Parts(form.Chosen.Count)}…", $"Đang nhập {form.Chosen.Count} linh kiện…"));
        var added = await Task.Run(() => store.Import(form.Chosen));
        FillStored(null);
        await ShowSelected();
        var without = added.Where(p => p.Footprint == "").Select(p => p.Symbol).ToList();
        var shown = string.Join(", ", without.Take(5)) + (without.Count > 5 ? "…" : "");
        Say(T($"Imported {Parts(added.Count)}.", $"Đã nhập {added.Count} linh kiện.") + (without.Count == 0 ? "" : T($" {Parts(without.Count)} without a footprint in the old library: {shown}", $" {without.Count} linh kiện không có footprint trong thư viện cũ: {shown}")));
    }

    async Task SaveStep()
    {
        var part = (FoundPart)Selected!;
        using var d = new SaveFileDialog { Filter = T("3D model (*.stp)|*.stp", "Mô hình 3D (*.stp)|*.stp"), FileName = string.Concat(part.PartNumber.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".stp" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        Say(T("Downloading the 3D model…", "Đang tải mô hình 3D…"));
        File.WriteAllBytes(d.FileName, await (part is EasyEdaPart e ? easyEda.DownloadStep(e) : samacSys.DownloadStep((SamacSysPart)part)));
        Say(T("Saved ", "Đã lưu ") + d.FileName);
    }

    void ShowStored(StoredPart part) { FillStored(part); tabs.SelectedIndex = 1; stored.Focus(); }

    void FillStored(StoredPart? select)
    {
        select ??= stored.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.Tag as StoredPart;
        stored.BeginUpdate();
        stored.Items.Clear();
        foreach (var p in store.List())
        {
            var item = stored.Items.Add(new ListViewItem([p.Symbol != "" ? p.Symbol : p.Footprint, p.Manufacturer, p.Description, OldLibrary.SourceName(p.Source)]) { Tag = p, ToolTipText = p.Description });
            if (select != null && p.Symbol == select.Symbol && p.Footprint == select.Footprint) { item.Selected = true; item.EnsureVisible(); }
        }
        stored.EndUpdate();
        UpdateButtons();
    }

    async Task ShowSelected()
    {
        UpdateButtons();
        preview?.Cancel();
        var cancel = (preview = new()).Token;
        switch (Selected)
        {
            // Reading the library for every row while many are being selected would take long.
            case StoredPart when stored.SelectedItems.Count > 1:
                symbol.Show(T($"{Parts(stored.SelectedItems.Count)} selected", $"Đã chọn {stored.SelectedItems.Count} linh kiện")); footprint.Show(null); model.Show(null); break;
            case StoredPart p: ShowFiles(p); break;
            case SamacSysPart { HasModels: true } p:
                foreach (var v in new[] { symbol, footprint, model }) v.Show(T("Loading…", "Đang tải…"));
                await Task.WhenAll(
                    ShowPicture(symbol, samacSys.SymbolImage(p, cancel), T("No symbol picture", "Không có ảnh symbol"), cancel),
                    ShowPicture(footprint, samacSys.FootprintImage(p, cancel), T("No footprint picture", "Không có ảnh footprint"), cancel),
                    p.Has3D ? ShowPicture(model, samacSys.ModelImage(p, cancel), T("No 3D picture", "Không có ảnh 3D"), cancel) : ShowText(model, T("No 3D model", "Không có mô hình 3D")));
                break;
            case EasyEdaPart { HasModels: true } p:
                foreach (var v in new[] { symbol, footprint, model }) v.Show(T("Loading…", "Đang tải…"));
                // The server does not take many requests, so rows that are only passed over are not asked for.
                try { await Task.Delay(600, cancel); } catch (OperationCanceledException) { break; }
                await Task.WhenAll(ShowDrawing(p, cancel), ShowPicture(model, easyEda.Photo(p, cancel), T("No picture", "Không có ảnh"), cancel));
                break;
            case FoundPart:
                symbol.Show(T("No symbol and footprint yet", "Chưa có symbol và footprint")); footprint.Show(null); model.Show(null); break;
            default:
                symbol.Show("Symbol"); footprint.Show("Footprint"); model.Show(T("3D model", "Mô hình 3D")); break;
        }
    }

    async Task ShowDrawing(EasyEdaPart part, CancellationToken cancel)
    {
        object? s, f;
        try { var d = await easyEda.Drawing(part, cancel); (s, f) = (d.Symbol, d.Footprint as object ?? T("No footprint", "Không có footprint")); }
        catch (Exception e) when (e is PartException or OperationCanceledException) { (s, f) = (e.Message, null); }
        if (cancel.IsCancellationRequested) return;
        symbol.Show(s); footprint.Show(f);
    }

    static Task ShowText(DrawingView view, string text) { view.Show(text); return Task.CompletedTask; }

    static async Task ShowPicture(DrawingView view, Task<byte[]> download, string missing, CancellationToken cancel)
    {
        object shown;
        try { using var stream = new MemoryStream(await download); using var image = Image.FromStream(stream); shown = new Bitmap(image); }
        catch (Exception e) when (e is PartException or ArgumentException or OperationCanceledException) { shown = missing; }
        if (!cancel.IsCancellationRequested) view.Show(shown);
    }

    void ShowFiles(StoredPart part)
    {
        T? Read<T>(string file, Func<byte[], List<T>> read, Func<T, bool> wanted) where T : class
        {
            try { return File.Exists(file) ? read(File.ReadAllBytes(file)).FirstOrDefault(wanted) : null; }
            catch (Exception e) when (Ui.IsExpected(e)) { return null; }
        }
        var s = Read(store.SchLibPath, SchLib.Read, x => x.Name == part.Symbol);
        var f = Read(store.PcbLibPath, PcbLib.Read, x => x.Name.Equals(part.Footprint, StringComparison.OrdinalIgnoreCase));
        symbol.Show(s as object ?? T("No symbol", "Không có symbol"));
        footprint.Show(f as object ?? T("No footprint", "Không có footprint"));
        model.Show(f is { Has3D: true } ? T("The footprint includes a 3D model.\nPress 3 in Altium to see it.", "Footprint có kèm mô hình 3D.\nXem trong Altium bằng phím 3.") : T("No 3D model", "Không có mô hình 3D"));
    }

    void ChangeSettings()
    {
        using var form = new SettingsForm(settings, bridge);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        Ui.Try(this, () => { settings.Save(settingsFile); Reopen = settings.Language != Texts.Language; });
        if (Reopen) { Close(); return; }
        samacSys.Dispose(); easyEda.Dispose();
        (samacSys, easyEda, store) = Connect();
        watcher?.Dispose(); watcher = null; // starts again, in the right folder, with the next SnapEDA search
        var news = OpenLibrary();
        Say(T("Settings saved. ", "Đã lưu cài đặt. ") + news);
    }

    /// <summary>Returns what the user should know about changes to the library, or an empty text.</summary>
    string OpenLibrary()
    {
        var (adopted, repaired) = (0, false);
        Ui.Try(this, () => { adopted = store.AdoptFolders(); FillStored(null); });
        Ui.Try(this, () => repaired = store.Repair());
        Ui.Try(this, store.Create);
        Ui.Try(this, LinkLibrary);
        return (adopted > 0 ? T($"Merged {Parts(adopted)} saved earlier into the shared library in {store.Root}. The old folders are still there. ", $"Đã gộp {adopted} linh kiện đã lưu trước đây vào thư viện chung trong {store.Root}. Các thư mục cũ vẫn còn. ") : "")
            + (repaired ? T("Repaired 3D models in the library. For parts already on a PCB, use Tools > Update From PCB Libraries.", "Đã sửa mô hình 3D trong thư viện. Với linh kiện đã đặt lên PCB, hãy dùng Tools > Update From PCB Libraries.") : "");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { preview?.Cancel(); watcher?.Dispose(); samacSys?.Dispose(); easyEda?.Dispose(); }
        base.Dispose(disposing);
    }
}
