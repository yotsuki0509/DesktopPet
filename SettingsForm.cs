namespace DesktopPet;

public class SettingsForm : Form
{
    readonly Settings cfg;
    readonly PetForm pet;
    readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        AccessibleName = "快捷程式清單",
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BorderStyle = BorderStyle.None,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
    };

    public SettingsForm(Settings cfg, PetForm pet)
    {
        this.cfg = cfg;
        this.pet = pet;
        Text = "桌面寵物設定";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 470);
        MinimumSize = new Size(560, 440);
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        tabs.TabPages.Add(LookPage());
        tabs.TabPages.Add(ShortcutPage());
        tabs.TabPages.Add(CapturePage());
        tabs.TabPages.Add(TranslatePage());
        Controls.Add(tabs);
    }

    public void ShowTab(int i)
    {
        Show();
        tabs.SelectedIndex = i;
        Activate();
    }

    TabPage LookPage()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(14) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var pets = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 180 };
        pets.Items.AddRange(PetForm.PetNames);
        pets.SelectedItem = cfg.Pet;
        pets.SelectedIndexChanged += (_, _) => { cfg.Pet = (string)pets.SelectedItem!; pet.ApplySettings(); };
        t.Controls.Add(Caption("寵物"));
        t.Controls.Add(pets);
        t.SetColumnSpan(pets, 2);

        Slider(t, "大小", 50, 400, cfg.Width, " px", v => cfg.Width = v);
        Slider(t, "不透明度", 20, 100, cfg.Opacity, "%", v => cfg.Opacity = v);

        HotkeyRow(t, "顯示／隱藏", cfg.ToggleHotkey);
        Check(t, "永遠顯示在最上層", cfg.TopMost, v => cfg.TopMost = v);
        Check(t, "看向滑鼠", cfg.LookAtMouse, v => cfg.LookAtMouse = v);
        Check(t, "登入 Windows 時自動啟動", Settings.AutoStart, v => Settings.AutoStart = v);
        return new TabPage("外觀與行為") { Controls = { t } };
    }

    static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 8, 12, 8) };

    void Slider(TableLayoutPanel t, string text, int min, int max, int value, string unit, Action<int> set)
    {
        var bar = new TrackBar
        {
            Minimum = min, Maximum = max, Value = value, TickStyle = TickStyle.None,
            Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 32, AutoSize = false, AccessibleName = text,
        };
        var num = new Label { Text = value + unit, AutoSize = true, MinimumSize = new Size(60, 0), Margin = new Padding(3, 8, 3, 8) };
        bar.ValueChanged += (_, _) => { num.Text = bar.Value + unit; set(bar.Value); pet.ApplySettings(); };
        t.Controls.Add(Caption(text));
        t.Controls.Add(bar);
        t.Controls.Add(num);
    }

    readonly List<Action> hotkeyStatus = [];

    void HotkeyRow(TableLayoutPanel t, string caption, Hotkey hk)
    {
        const string None = "不使用";
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        var status = new Label { AutoSize = true, Margin = new Padding(10, 8, 3, 8) };
        var key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 90, Margin = new Padding(3, 5, 3, 3) };
        key.Items.Add(None);
        for (char c = 'A'; c <= 'Z'; c++) key.Items.Add(c.ToString());
        for (char c = '0'; c <= '9'; c++) key.Items.Add(c.ToString());
        for (int i = 1; i <= 12; i++) key.Items.Add("F" + i);
        key.SelectedItem = hk.Key == "" ? None : hk.Key;

        void ShowStatus()
        {
            bool ok = pet.HotkeyActive(hk);
            status.Text = hk.Key == "" ? "已停用" : hk.VirtualKey == null ? "需勾選 Win、Ctrl 或 Alt"
                : !ok && pet.HotkeyDuplicated(hk) ? "和另一組快捷鍵重複"
                : !ok ? "無法使用，請換一組" : pet.HotkeyOverrides(hk) ? "已生效（取代原有功能）" : "已生效";
            status.ForeColor = hk.Key == "" || ok ? SystemColors.ControlText : Color.IndianRed;
        }
        void Changed() { pet.ApplyHotkeys(); cfg.Save(); foreach (var a in hotkeyStatus) a(); }
        hotkeyStatus.Add(ShowStatus);
        void Mod(string text, bool value, Action<bool> set)
        {
            var c = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(3, 7, 3, 3) };
            c.CheckedChanged += (_, _) => { set(c.Checked); Changed(); };
            row.Controls.Add(c);
        }
        Mod("Win", hk.Win, v => hk.Win = v);
        Mod("Ctrl", hk.Ctrl, v => hk.Ctrl = v);
        Mod("Alt", hk.Alt, v => hk.Alt = v);
        Mod("Shift", hk.Shift, v => hk.Shift = v);
        key.SelectedIndexChanged += (_, _) => { hk.Key = (string)key.SelectedItem! == None ? "" : (string)key.SelectedItem!; Changed(); };
        row.Controls.Add(key);
        row.Controls.Add(status);
        ShowStatus();
        t.Controls.Add(Caption(caption));
        t.Controls.Add(row);
        t.SetColumnSpan(row, 2);
    }

    void Check(TableLayoutPanel t, string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(6, 5, 3, 5) };
        c.CheckedChanged += (_, _) => { set(c.Checked); pet.ApplySettings(); };
        t.Controls.Add(c);
        t.SetColumnSpan(c, 3);
    }

    // ---- 截圖筆記 ----

    TabPage CapturePage()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(14) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        HotkeyRow(t, "截圖快捷鍵", cfg.CaptureHotkey);

        var folder = new TextBox { Text = cfg.CaptureFolder, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(3, 6, 3, 3) };
        void SetFolder(string path)
        {
            path = path.Trim().Trim('"');
            if (path == "") path = Settings.DefaultCaptureFolder;
            folder.Text = cfg.CaptureFolder = path;
            cfg.Save();
        }
        folder.Validated += (_, _) => SetFolder(folder.Text);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        var pick = new Button { Text = "選擇…", AutoSize = true };
        pick.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { InitialDirectory = Directory.Exists(cfg.CaptureFolder) ? cfg.CaptureFolder : "" };
            if (d.ShowDialog(this) == DialogResult.OK) SetFolder(d.SelectedPath);
        };
        var open = new Button { Text = "開啟", AutoSize = true };
        open.Click += (_, _) =>
        {
            SetFolder(folder.Text);
            Directory.CreateDirectory(cfg.CaptureFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cfg.CaptureFolder) { UseShellExecute = true })?.Dispose();
        };
        buttons.Controls.Add(pick);
        buttons.Controls.Add(open);
        t.Controls.Add(Caption("存放資料夾"));
        t.Controls.Add(folder);
        t.Controls.Add(buttons);

        var help = new Label
        {
            AutoSize = true, Margin = new Padding(3, 14, 3, 3), MaximumSize = new Size(LogicalToDeviceUnits(680), 0),
            Text = "按快捷鍵或寵物右鍵選「截圖筆記」：拖曳選範圍（單擊＝整個螢幕），接著可以畫框線、箭頭、寫文字。按住 Ctrl 並滾動滑鼠滾輪可縮放預覽。"
                + "需要在旁邊寫筆記時，可按工具列的「右側留白」加一塊白底。截圖後會自動複製到剪貼簿；畫完標註要貼別處，按 Ctrl+C 複製含標註的版本。要複製截圖裡的文字，按工具列的「文字辨識」（Windows 內建，不連網）。每次修改都會自動存成 PNG，依截圖日期放在各自的資料夾（例如 2026-12-17），檔名是截圖的日期時間。",
        };
        t.Controls.Add(help);
        t.SetColumnSpan(help, 3);
        return new TabPage("截圖筆記") { Controls = { t } };
    }

    // ---- 翻譯 ----

    TabPage TranslatePage()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(14) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var dbl = new CheckBox { Text = "連按兩下 Ctrl+C 翻譯選取的文字", Checked = cfg.TranslateDoubleCopy, AutoSize = true, Margin = new Padding(6, 5, 3, 5) };
        var dblStatus = new Label { AutoSize = true, Margin = new Padding(10, 6, 3, 5), ForeColor = Color.IndianRed };
        void ShowDbl() => dblStatus.Text = cfg.TranslateDoubleCopy && !pet.DoubleCopyActive ? "無法啟用" : "";
        dbl.CheckedChanged += (_, _) => { cfg.TranslateDoubleCopy = dbl.Checked; pet.ApplyDoubleCopy(); cfg.Save(); ShowDbl(); };
        ShowDbl();
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        row.Controls.Add(dbl);
        row.Controls.Add(dblStatus);
        t.Controls.Add(row);
        t.SetColumnSpan(row, 3);

        HotkeyRow(t, "翻譯快捷鍵", cfg.TranslateHotkey);

        var help = new Label
        {
            AutoSize = true, Margin = new Padding(3, 14, 3, 3), MaximumSize = new Size(LogicalToDeviceUnits(680), 0),
            Text = "選取文字後連按兩下 Ctrl+C（或按翻譯快捷鍵），會在滑鼠旁跳出翻譯視窗。預設自動判斷：中文翻成英文、其他語言翻成繁體中文，"
                + "可在翻譯視窗改成固定語言；原文可以修改，按 Ctrl+Enter 重新翻譯，按 Esc 關閉。\n\n"
                + "翻譯透過 Google 翻譯，文字會傳送到 Google 的伺服器，公司機密內容請勿使用。"
                + "兩種方式都不想用時，取消上方勾選並把快捷鍵設為「不使用」。",
        };
        t.Controls.Add(help);
        t.SetColumnSpan(help, 3);
        return new TabPage("翻譯") { Controls = { t } };
    }

    // ---- 右鍵快捷程式 ----

    const int ColIcon = 0, ColName = 1, ColPath = 2, ColArgs = 3;
    int ArrowW => LogicalToDeviceUnits(22);

    TabPage ShortcutPage()
    {
        var icon = new DataGridViewImageColumn
        {
            HeaderText = "圖示", ImageLayout = DataGridViewImageCellLayout.Zoom, Resizable = DataGridViewTriState.False,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = LogicalToDeviceUnits(52),
        };
        icon.DefaultCellStyle.NullValue = null; // 沒圖示時留白，不顯示紅叉
        icon.DefaultCellStyle.Padding = new Padding(LogicalToDeviceUnits(8));
        grid.Columns.Add(icon);
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "名稱", FillWeight = 30 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "程式、資料夾或網址", FillWeight = 48 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "參數", FillWeight = 26 });
        grid.Columns[ColArgs].DefaultCellStyle.Padding = new Padding(0, 0, ArrowW, 0);
        foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        grid.EnableHeadersVisualStyles = false;
        grid.BackgroundColor = SystemColors.Window;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = SystemColors.Control, ForeColor = SystemColors.ControlText,
            SelectionBackColor = SystemColors.Control, SelectionForeColor = SystemColors.ControlText,
        };
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = SystemColors.Window, ForeColor = SystemColors.WindowText, WrapMode = DataGridViewTriState.True,
            SelectionBackColor = Color.FromArgb(0, 95, 184), SelectionForeColor = Color.White,
        };
        grid.ColumnWidthChanged += (_, _) => grid.AutoResizeRows(); // 長路徑折行，不裁字
        grid.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < ColName || e.Value is not string text || e.CellStyle == null) return;
            int w = grid.Columns[e.ColumnIndex].Width - e.CellStyle.Padding.Horizontal - LogicalToDeviceUnits(10);
            e.Value = Wrap(text, e.CellStyle.Font ?? grid.Font, w);
            e.FormattingApplied = true;
        };
        // 顯示用的換行不能帶進編輯框
        grid.EditingControlShowing += (_, e) => e.Control.Text = grid.CurrentCell?.Value as string ?? "";
        foreach (var s in cfg.Shortcuts) AddRow(s);
        grid.CellEndEdit += (_, e) =>
        {
            if (e.ColumnIndex == ColPath) RefreshIcon(grid.Rows[e.RowIndex]);
            SaveShortcuts();
        };
        grid.CellPainting += PaintArrow;
        grid.CellMouseClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            var row = grid.Rows[e.RowIndex];
            var rect = grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
            if (e.ColumnIndex == ColIcon && e.Button == MouseButtons.Left) ShowMenu(IconMenu(row), rect);
            else if (e.ColumnIndex == ColArgs && (e.Button == MouseButtons.Right || e.X >= rect.Width - ArrowW))
                ShowMenu(ArgsMenu(row), rect);
        };
        grid.KeyDown += (_, e) => // 跟下拉選單一樣用 Alt+↓ 打開
        {
            if (e.Alt && e.KeyCode == Keys.Down && grid.CurrentCell is { ColumnIndex: ColArgs } c)
            {
                ShowMenu(ArgsMenu(grid.Rows[c.RowIndex]), grid.GetCellDisplayRectangle(ColArgs, c.RowIndex, false));
                e.Handled = true;
            }
        };
        grid.CellMouseMove += (_, e) =>
        {
            bool hot = e.RowIndex >= 0 && (e.ColumnIndex == ColIcon
                || e.ColumnIndex == ColArgs && e.X >= grid.Columns[ColArgs].Width - ArrowW);
            grid.Cursor = hot ? Cursors.Hand : Cursors.Default;
        };
        grid.CellMouseLeave += (_, _) => grid.Cursor = Cursors.Default;
        grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            if (e.ColumnIndex == ColIcon) e.ToolTipText = "點一下換圖示";
            else if (e.ColumnIndex == ColArgs) e.ToolTipText = "點右側 ▾ 選常用參數，也可以直接輸入";
        };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8) };
        AddButton(bar, "新增程式…", AddPrograms);
        AddButton(bar, "新增資料夾…", AddFolder);
        AddButton(bar, "新增網址", () =>
        {
            grid.CurrentCell = AddRow(new Shortcut { Name = "新網址", Path = "https://" }).Cells[ColPath];
            grid.BeginEdit(false);
        });
        AddButton(bar, "上移", () => MoveRow(-1));
        AddButton(bar, "下移", () => MoveRow(1));
        AddButton(bar, "移除", () =>
        {
            if (grid.CurrentRow is not { } r) return;
            grid.Rows.Remove(r);
            SaveShortcuts();
        });
        return new TabPage("右鍵快捷程式") { Controls = { grid, bar } };
    }

    static void AddButton(FlowLayoutPanel bar, string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => click();
        bar.Controls.Add(b);
    }

    DataGridViewRow AddRow(Shortcut s)
    {
        var r = grid.Rows[grid.Rows.Add(Icons.For(s)!, s.Name, s.Path, s.Args)];
        r.Tag = s.Icon;
        return r;
    }

    void RefreshIcon(DataGridViewRow r) => r.Cells[ColIcon].Value = Icons.For(ToShortcut(r));

    void PaintArrow(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex != ColArgs || e.RowIndex < 0 || e.Graphics == null) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.All);
        bool sel = (e.State & DataGridViewElementStates.Selected) != 0;
        int w = ArrowW, cx = e.CellBounds.Right - w / 2 - 1, cy = e.CellBounds.Top + e.CellBounds.Height / 2;
        int a = LogicalToDeviceUnits(4);
        using var brush = new SolidBrush(sel ? Color.White : SystemColors.GrayText);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.FillPolygon(brush, [new Point(cx - a, cy - a / 2), new Point(cx + a, cy - a / 2), new Point(cx, cy + a / 2 + 1)]);
        e.Handled = true;
    }

    void ShowMenu(ContextMenuStrip m, Rectangle cell)
    {
        m.Closed += (_, _) => BeginInvoke(m.Dispose);
        m.Show(grid, new Point(cell.Left, cell.Bottom));
    }

    ContextMenuStrip IconMenu(DataGridViewRow row)
    {
        var cur = row.Tag as string ?? "";
        var m = new ContextMenuStrip();
        void Item(string text, string spec, string look) =>
            m.Items.Add(new ToolStripMenuItem(text, Icons.Get(look)?.Clone() as Image, (_, _) => SetIcon(row, spec))
                { Checked = cur == spec });
        Item("自動（跟著項目）", "", Icons.Auto(Cell(row, ColPath)));
        m.Items.Add(new ToolStripSeparator());
        foreach (var p in Icons.Presets) Item(p.Label, "@" + p.Key, "@" + p.Key);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem("從檔案選擇…", null, (_, _) =>
        {
            using var d = new OpenFileDialog
            {
                Title = "選擇圖示或圖片",
                Filter = "圖示或圖片|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.exe|所有檔案|*.*",
            };
            if (d.ShowDialog(this) == DialogResult.OK) SetIcon(row, d.FileName);
        }) { Checked = cur != "" && cur[0] != '@' });
        return m;
    }

    void SetIcon(DataGridViewRow row, string spec)
    {
        row.Tag = spec;
        RefreshIcon(row);
        SaveShortcuts();
    }

    ContextMenuStrip ArgsMenu(DataGridViewRow row)
    {
        var m = new ContextMenuStrip();
        var path = Cell(row, ColPath);
        var exe = Path.GetFileName(path).ToLowerInvariant();
        bool url = path.Contains("://");

        void Header(string text) => m.Items.Add(new ToolStripMenuItem(text) { Enabled = false });
        void Flag(string label, string value) =>
            m.Items.Add(new ToolStripMenuItem(label, null, (_, _) => AddArg(row, value)) { ShortcutKeyDisplayString = value });
        void Type(string label, string value) => // 還要補內容的參數：加上後直接進入編輯
            m.Items.Add(new ToolStripMenuItem(label, null, (_, _) => { AddArg(row, value); EditArgs(row); })
                { ShortcutKeyDisplayString = value + "…" });
        void Pick(string label, string hint, bool folder, Func<string, string> fmt, string filter = "所有檔案|*.*") =>
            m.Items.Add(new ToolStripMenuItem(label, null, (_, _) =>
            {
                if ((folder ? PickFolder() : PickFile(filter)) is { } p) AddArg(row, fmt(p));
            }) { ShortcutKeyDisplayString = hint });
        void Switch(string label, string? exePath, string args)
        {
            if (exePath != null)
                m.Items.Add(new ToolStripMenuItem(label, Icons.Get(exePath)?.Clone() as Image, (_, _) => SetTarget(row, exePath, args)));
        }

        if (url)
        {
            Header("改用指定瀏覽器開啟這個網址");
            string? chrome = AppPath("chrome.exe"), edge = AppPath("msedge.exe");
            Switch("Chrome 無痕視窗", chrome, "--incognito " + Q(path));
            Switch("Chrome 獨立 App 視窗", chrome, "--app=" + Q(path));
            Switch("Edge InPrivate 視窗", edge, "--inprivate " + Q(path));
            Switch("Edge 獨立 App 視窗", edge, "--app=" + Q(path));
            Switch("Firefox 私密視窗", AppPath("firefox.exe"), "-private-window " + Q(path));
        }
        else if (path != "" && Directory.Exists(path))
        {
            Header("改用其他程式開啟這個資料夾");
            Switch("命令提示字元", Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/k cd /d " + Q(path));
            Switch("PowerShell", Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), PsCd(path));
            Switch("Windows Terminal", WindowsTerminal(), "-d " + Q(path));
            Switch("VS Code", AppPath("code.exe"), Q(path));
        }
        else
        {
            switch (exe)
            {
                case "chrome.exe" or "brave.exe" or "msedge.exe":
                    if (exe == "msedge.exe") Flag("InPrivate 視窗", "--inprivate");
                    else Flag("無痕視窗", "--incognito");
                    Flag("開新視窗", "--new-window");
                    Flag("最大化開啟", "--start-maximized");
                    Flag("訪客模式", "--guest");
                    Type("用獨立 App 視窗開網址", "--app=https://");
                    Type("使用其他設定檔", "--profile-directory=\"Profile 1\"");
                    break;
                case "firefox.exe":
                    Flag("私密視窗", "-private-window");
                    Flag("開新視窗", "-new-window");
                    Flag("選擇設定檔", "-ProfileManager");
                    break;
                case "code.exe":
                    Pick("開啟資料夾…", "資料夾", true, Q);
                    Pick("開啟檔案…", "檔案", false, Q);
                    Flag("開新視窗", "--new-window");
                    Flag("沿用目前視窗", "--reuse-window");
                    Flag("停用擴充套件", "--disable-extensions");
                    break;
                case "cmd.exe":
                    Pick("開在指定資料夾…", "/k cd /d", true, p => "/k cd /d " + Q(p));
                    Type("執行指令後保留視窗", "/k ");
                    break;
                case "powershell.exe" or "pwsh.exe":
                    Pick("開在指定資料夾…", "Set-Location", true, PsCd);
                    Pick("執行腳本…", "-File", false, p => "-ExecutionPolicy Bypass -File " + Q(p), "PowerShell 腳本|*.ps1");
                    Flag("執行後保留視窗", "-NoExit");
                    Flag("不載入設定檔", "-NoProfile");
                    break;
                case "wt.exe":
                    Pick("開在指定資料夾…", "-d", true, p => "-d " + Q(p));
                    Flag("最大化", "--maximized");
                    Flag("全螢幕", "--fullscreen");
                    break;
                case "mstsc.exe":
                    Type("連線到指定電腦", "/v:");
                    Flag("全螢幕", "/f");
                    Flag("使用所有螢幕", "/multimon");
                    Flag("系統管理模式", "/admin");
                    break;
                case "excel.exe" or "winword.exe" or "powerpnt.exe":
                    Pick("開啟檔案…", "檔案", false, Q);
                    if (exe == "excel.exe") Pick("唯讀開啟檔案…", "/r", false, p => "/r " + Q(p));
                    Flag("安全模式（不載入增益集）", "/safe");
                    break;
                case "explorer.exe":
                    Pick("開啟資料夾…", "資料夾", true, Q);
                    Pick("開啟並選取檔案…", "/select", false, p => "/select," + Q(p));
                    break;
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            Pick("加入檔案路徑…", "", false, Q);
            Pick("加入資料夾路徑…", "", true, Q);
        }

        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("自己輸入", null, (_, _) => EditArgs(row));
        m.Items.Add(new ToolStripMenuItem("清除參數", null, (_, _) =>
        {
            grid.EndEdit();
            row.Cells[ColArgs].Value = "";
            SaveShortcuts();
        }) { Enabled = Cell(row, ColArgs) != "" });
        return m;
    }

    void AddArg(DataGridViewRow row, string value)
    {
        grid.EndEdit();
        var a = Cell(row, ColArgs);
        if (!a.Contains(value.Trim())) a = (a + " " + value).TrimStart();
        row.Cells[ColArgs].Value = a;
        SaveShortcuts();
    }

    void EditArgs(DataGridViewRow row)
    {
        grid.CurrentCell = row.Cells[ColArgs];
        grid.BeginEdit(false); // 游標放在最後，接著打
    }

    void SetTarget(DataGridViewRow row, string exePath, string args)
    {
        grid.EndEdit();
        row.Cells[ColPath].Value = exePath;
        row.Cells[ColArgs].Value = args;
        RefreshIcon(row);
        SaveShortcuts();
    }

    string? PickFolder()
    {
        using var d = new FolderBrowserDialog();
        return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
    }

    string? PickFile(string filter)
    {
        using var d = new OpenFileDialog { Filter = filter, DereferenceLinks = false };
        return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
    }

    /// <summary>路徑沒有空白可折，Windows 只會裁掉；改在 \ / 空白後自行斷行，還太長就逐字斷。</summary>
    static string Wrap(string text, Font font, int width)
    {
        if (width <= 0) return text;
        const TextFormatFlags F = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        bool Fits(string s) => TextRenderer.MeasureText(s, font, Size.Empty, F).Width <= width;
        if (Fits(text)) return text;
        var parts = System.Text.RegularExpressions.Regex.Split(text, @"(?<=[\\/ ])");
        var lines = new List<string>();
        var cur = "";
        foreach (var part in parts)
        {
            if (Fits(cur + part)) { cur += part; continue; }
            if (cur != "") lines.Add(cur);
            cur = "";
            foreach (var ch in part)
            {
                if (cur != "" && !Fits(cur + ch)) { lines.Add(cur); cur = ""; }
                cur += ch;
            }
        }
        if (cur != "") lines.Add(cur);
        return string.Join("\n", lines);
    }

    /// <summary>路徑加引號；結尾是 \ 時補一個，避免 \" 被當成跳脫字元。</summary>
    static string Q(string p) => p.EndsWith('\\') ? $"\"{p}\\\"" : $"\"{p}\"";

    static string PsCd(string dir) => $"-NoExit -Command \"Set-Location -LiteralPath '{dir.Replace("'", "''")}'\"";

    static string? AppPath(string exe)
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe);
            if (k?.GetValue("") is string p && File.Exists(p = p.Trim('"'))) return p;
        }
        return null;
    }

    static string? WindowsTerminal()
    {
        // 用 WindowsApps 的執行別名，Terminal 更新換版本資料夾後仍可用
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
        return File.Exists(alias) ? alias : null;
    }

    void AddPrograms()
    {
        using var d = new OpenFileDialog
        {
            Title = "選擇要加入的程式", Multiselect = true, DereferenceLinks = false,
            Filter = "程式與捷徑|*.exe;*.lnk;*.bat;*.cmd;*.url|所有檔案|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        foreach (var f in d.FileNames) AddRow(new Shortcut { Name = Path.GetFileNameWithoutExtension(f), Path = f });
        SaveShortcuts();
    }

    void AddFolder()
    {
        using var d = new FolderBrowserDialog();
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var name = Path.GetFileName(d.SelectedPath);
        AddRow(new Shortcut { Name = name == "" ? d.SelectedPath : name, Path = d.SelectedPath });
        SaveShortcuts();
    }

    void MoveRow(int delta)
    {
        if (grid.CurrentRow is not { } r) return;
        int to = r.Index + delta;
        if (to < 0 || to >= grid.Rows.Count) return;
        grid.Rows.Remove(r);
        grid.Rows.Insert(to, r);
        grid.CurrentCell = r.Cells[ColName];
        SaveShortcuts();
    }

    static Shortcut ToShortcut(DataGridViewRow r) => new()
        { Name = Cell(r, ColName), Path = Cell(r, ColPath), Args = Cell(r, ColArgs), Icon = r.Tag as string ?? "" };

    void SaveShortcuts()
    {
        cfg.Shortcuts = [.. grid.Rows.Cast<DataGridViewRow>().Select(ToShortcut)
            .Where(s => s.Path != "" && s.Path != "https://")];
        foreach (var s in cfg.Shortcuts.Where(s => s.Name == "")) s.Name = s.Path;
        cfg.Save();
    }

    static string Cell(DataGridViewRow r, int i)
    {
        var v = (r.Cells[i].Value as string ?? "").Trim();
        return i == ColPath ? v.Trim('"') : v;
    }
}
