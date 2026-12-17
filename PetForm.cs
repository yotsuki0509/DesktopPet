using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DesktopPet;

/// <summary>桌面上的寵物本體。圖檔規格：每格 192x208、8 欄，列 0~8 為動作、列 9~10 為 16 個注視方向。</summary>
public class PetForm : Form
{
    const int CellW = 192, CellH = 208;

    record Anim(int Row, int[] Ms);
    static readonly Anim Idle = new(0, [280, 110, 110, 140, 140, 1800]);
    static readonly Anim RunRight = new(1, [120, 120, 120, 120, 120, 120, 120, 120]);
    static readonly Anim RunLeft = new(2, [120, 120, 120, 120, 120, 120, 120, 120]);
    static readonly Anim Wave = new(3, [140, 140, 140, 280]);
    static readonly Anim Jump = new(4, [140, 140, 140, 140, 280]);

    readonly Settings cfg;
    readonly System.Windows.Forms.Timer frameTimer = new() { Interval = 30 };
    readonly System.Windows.Forms.Timer topTimer = new() { Interval = 3000 };
    readonly ContextMenuStrip menu = new();
    Bitmap? sheet;
    string sheetName = "";

    Anim anim = Idle;
    int frame;
    long frameEnd, lastMouseMove;
    Point lastMouse, location, dragOffset, downAt;
    Size drawnSize; // 視窗剛建立時 Form.Width 仍是預設值，位置計算一律用實際繪製尺寸
    bool mouseDown, dragging;
    (int, int, int, int, int) drawn;
    SettingsForm? settingsForm;

    public static string PetDir => Path.Combine(AppContext.BaseDirectory, "pets");
    public static string[] PetNames => Directory.Exists(PetDir)
        ? [.. Directory.GetFiles(PetDir, "*.png").Select(f => Path.GetFileNameWithoutExtension(f)!)] : [];

    public PetForm(Settings settings)
    {
        cfg = settings;
        Text = "桌面寵物";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;

        frameTimer.Tick += (_, _) => Step();
        topTimer.Tick += (_, _) => { if (cfg.TopMost) Native.EnsureTopMost(Handle); };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int Layered = 0x80000, ToolWindow = 0x80, NoActivate = 0x8000000;
            var cp = base.CreateParams;
            cp.ExStyle |= Layered | ToolWindow | NoActivate;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    // ---- 顯示／隱藏 ----

    const int ToggleId = 1, CaptureId = 2;
    readonly Dictionary<int, KeyHook> keyHooks = [];
    readonly HashSet<int> activeHotkeys = [];

    Hotkey HotkeyOf(int id) => id == ToggleId ? cfg.ToggleHotkey : cfg.CaptureHotkey;
    int IdOf(Hotkey k) => ReferenceEquals(k, cfg.CaptureHotkey) ? CaptureId : ToggleId;
    public bool HotkeyActive(Hotkey k) => activeHotkeys.Contains(IdOf(k));
    public bool HotkeyOverrides(Hotkey k) => keyHooks.ContainsKey(IdOf(k));
    public bool HotkeysDuplicated => cfg.CaptureHotkey.VirtualKey != null
        && cfg.CaptureHotkey.ToString() == cfg.ToggleHotkey.ToString();

    void RunHotkey(int id)
    {
        if (id == ToggleId) SetShown(!Visible);
        else StartCapture();
    }

    public void ApplyHotkeys()
    {
        foreach (var h in keyHooks.Values) h.Dispose();
        keyHooks.Clear();
        activeHotkeys.Clear();
        foreach (var id in new[] { ToggleId, CaptureId })
        {
            // 兩組設成一樣時只保留顯示／隱藏
            var k = id == CaptureId && HotkeysDuplicated ? new Hotkey { Key = "" } : HotkeyOf(id);
            if (Native.SetHotkey(Handle, id, k)) { activeHotkeys.Add(id); continue; }
            if (k.VirtualKey is not { } vk) continue;
            var hook = new KeyHook(k, vk, () => BeginInvoke(() => RunHotkey(id)));
            if (hook.Active) { keyHooks[id] = hook; activeHotkeys.Add(id); }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyHotkeys();
    }

    protected override void WndProc(ref Message m)
    {
        const int WmHotkey = 0x312;
        if (m.Msg == WmHotkey) RunHotkey((int)m.WParam);
        else base.WndProc(ref m);
    }

    // ---- 截圖筆記 ----

    bool capturing;

    public async void StartCapture()
    {
        if (capturing) return;
        capturing = true;
        try
        {
            var desk = SystemInformation.VirtualScreen;
            bool wasShown = Visible;
            if (wasShown) Hide(); // 寵物不入鏡
            await Task.Delay(200);
            Bitmap shot;
            try { shot = CaptureForm.Grab(desk); }
            finally { if (wasShown) Show(); }
            using (shot)
            using (var pick = new CaptureForm(shot, desk))
            {
                if (pick.ShowDialog() != DialogResult.OK || pick.Result == null) return;
                var note = new NoteForm(cfg, pick.Result, pick.ResultBounds);
                note.Show();
                note.Activate();
            }
            if (Visible) Play(Jump);
        }
        catch (Exception ex)
        {
            MessageBox.Show("截圖失敗：" + ex.Message, "桌面寵物");
        }
        finally { capturing = false; }
    }

    public void SetShown(bool show)
    {
        if (show == Visible) return;
        if (!show)
        {
            frameTimer.Stop();
            topTimer.Stop();
            mouseDown = dragging = false;
            Hide();
            return;
        }
        Show();
        drawn = default;
        Play(Wave);
        KeepOnScreen();
        frameTimer.Start();
        topTimer.Start();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!LoadSheet()) { Close(); return; }
        TopMost = cfg.TopMost;
        var area = Screen.PrimaryScreen!.WorkingArea;
        location = cfg.X is int x && cfg.Y is int y
            ? new Point(x, y) : new Point(area.Right - 260, area.Bottom - 240);
        Play(Wave);
        KeepOnScreen();
        frameTimer.Start();
        topTimer.Start();
    }

    /// <summary>設定變更後立即套用。</summary>
    public void ApplySettings()
    {
        if (cfg.Pet != sheetName) LoadSheet();
        if (TopMost != cfg.TopMost) TopMost = cfg.TopMost;
        Render();
        KeepOnScreen();
        cfg.Save();
    }

    bool LoadSheet()
    {
        var names = PetNames;
        if (names.Length == 0)
        {
            MessageBox.Show($"找不到寵物圖檔：{PetDir}", "桌面寵物");
            return false;
        }
        if (!names.Contains(cfg.Pet)) cfg.Pet = names[0];
        using var src = new Bitmap(Path.Combine(PetDir, cfg.Pet + ".png"));
        if (src.Width != CellW * 8 || src.Height < CellH * 9)
        {
            MessageBox.Show($"「{cfg.Pet}」的圖檔尺寸不符（需要 1536x1872 或 1536x2288）。", "桌面寵物");
            if (sheet == null) return false;
            cfg.Pet = sheetName;
            return true;
        }
        var copy = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(copy)) g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height));
        sheet?.Dispose();
        sheet = copy;
        sheetName = cfg.Pet;
        drawn = default;
        return true;
    }

    // ---- 動畫 ----

    void Play(Anim a)
    {
        anim = a;
        frame = 0;
        frameEnd = Environment.TickCount64 + a.Ms[0];
        Render();
    }

    void Step()
    {
        long now = Environment.TickCount64;
        var mouse = Cursor.Position;
        if (mouse != lastMouse) { lastMouse = mouse; lastMouseMove = now; }

        if (now >= frameEnd)
        {
            frame++;
            if (frame >= anim.Ms.Length)
            {
                frame = 0;
                if (!dragging) anim = Idle;
            }
            frameEnd = now + anim.Ms[frame];
        }
        Render();
    }

    (int Row, int Col) CurrentCell()
    {
        if (anim == Idle && cfg.LookAtMouse && sheet!.Height >= CellH * 11
            && Environment.TickCount64 - lastMouseMove < 2000)
        {
            double dx = lastMouse.X - (location.X + drawnSize.Width / 2.0), dy = lastMouse.Y - (location.Y + drawnSize.Height / 2.0);
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist > drawnSize.Width * 0.6 && dist < 700)
            {
                double deg = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
                int i = (int)Math.Round(deg / 22.5) % 16;
                return (9 + i / 8, i % 8);
            }
        }
        return (anim.Row, frame);
    }

    void Render()
    {
        if (sheet == null || !IsHandleCreated) return;
        var (row, col) = CurrentCell();
        var key = (row, col, cfg.Width, cfg.Opacity, DeviceDpi);
        if (key == drawn) return;
        drawn = key;

        float scale = DeviceDpi / 96f;
        int petW = (int)(cfg.Width * scale), petH = petW * CellH / CellW;
        int w = petW, h = petH;

        drawnSize = new Size(w, h);
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawImage(sheet, new Rectangle(0, 0, petW, petH),
                new Rectangle(col * CellW, row * CellH, CellW, CellH), GraphicsUnit.Pixel);
        }
        Native.SetLayeredBitmap(Handle, bmp, location, (byte)(cfg.Opacity * 255 / 100));
    }

    // ---- 滑鼠 ----

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        mouseDown = true;
        downAt = Cursor.Position;
        dragOffset = new Point(downAt.X - location.X, downAt.Y - location.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!mouseDown) return;
        var p = Cursor.Position;
        if (!dragging && Math.Abs(p.X - downAt.X) + Math.Abs(p.Y - downAt.Y) < 5) return;
        int dx = p.X - dragOffset.X - location.X;
        dragging = true;
        location = new Point(p.X - dragOffset.X, p.Y - dragOffset.Y);
        Location = location;
        var want = dx > 0 ? RunRight : dx < 0 ? RunLeft : anim == RunLeft ? RunLeft : RunRight;
        if (want != anim) Play(want);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            BuildMenu();
            Native.SetForegroundWindow(Handle); // 沒取得前景時，點別處選單不會關閉
            menu.Show(Cursor.Position);
            return;
        }
        if (e.Button != MouseButtons.Left || !mouseDown) return;
        mouseDown = false;
        if (dragging)
        {
            dragging = false;
            KeepOnScreen();
            cfg.X = location.X;
            cfg.Y = location.Y;
            cfg.Save();
            Play(Idle);
        }
        else Play(Wave);
    }

    /// <summary>外接螢幕拔掉或縮放改變時，把寵物拉回可見範圍。</summary>
    void KeepOnScreen()
    {
        var a = Screen.FromPoint(new Point(location.X + drawnSize.Width / 2, location.Y + drawnSize.Height / 2)).WorkingArea;
        location = new Point(
            Math.Clamp(location.X, a.Left, Math.Max(a.Left, a.Right - drawnSize.Width)),
            Math.Clamp(location.Y, a.Top, Math.Max(a.Top, a.Bottom - drawnSize.Height)));
        Location = location;
    }

    // ---- 右鍵選單 ----

    void BuildMenu()
    {
        while (menu.Items.Count > 0) menu.Items[0].Dispose();
        foreach (var s in cfg.Shortcuts)
            menu.Items.Add(new ToolStripMenuItem(s.Name.Replace("&", "&&"), Icons.For(s)?.Clone() as Image, (_, _) => Launch(s)));
        if (cfg.Shortcuts.Count == 0)
            menu.Items.Add("新增快捷程式…", null, (_, _) => OpenSettings(1));
        menu.Items.Add(new ToolStripSeparator());

        var capture = new ToolStripMenuItem("截圖筆記", null, (_, _) => StartCapture());
        if (HotkeyActive(cfg.CaptureHotkey)) capture.ShortcutKeyDisplayString = cfg.CaptureHotkey.ToString();
        menu.Items.Add(capture);
        menu.Items.Add("設定…", null, (_, _) => OpenSettings(0));
        if (HotkeyActive(cfg.ToggleHotkey)) // 快捷鍵沒生效時不提供，避免隱藏後叫不回來
            menu.Items.Add(new ToolStripMenuItem("隱藏寵物", null, (_, _) => SetShown(false))
                { ShortcutKeyDisplayString = cfg.ToggleHotkey.ToString() });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"檢查更新（目前 v{Updater.Current}）…", null, (_, _) => CheckUpdate()) { Enabled = !updating });
        menu.Items.Add("結束", null, (_, _) => Close());
    }

    bool updating;

    async void CheckUpdate()
    {
        updating = true;
        try { if (await Updater.CheckAsync()) Close(); }
        finally { updating = false; }
    }

    void Launch(Shortcut s)
    {
        try
        {
            var info = new ProcessStartInfo(s.Path, s.Args) { UseShellExecute = true };
            if (File.Exists(s.Path)) info.WorkingDirectory = Path.GetDirectoryName(s.Path)!;
            Process.Start(info)?.Dispose();
            Play(Jump);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"無法開啟「{s.Name}」\n{s.Path}\n\n{ex.Message}", "桌面寵物");
        }
    }

    void OpenSettings(int tab)
    {
        if (settingsForm == null || settingsForm.IsDisposed) settingsForm = new SettingsForm(cfg, this);
        settingsForm.ShowTab(tab);
    }

}
