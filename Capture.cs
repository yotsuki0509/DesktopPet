using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DesktopPet;

/// <summary>凍結整個桌面讓使用者框選範圍；單擊不拖曳＝截整個螢幕。</summary>
sealed class CaptureForm : Form
{
    readonly Bitmap shot, dim;
    readonly Rectangle desk;
    Point start;
    Rectangle sel;
    bool dragging;

    public Bitmap? Result { get; private set; }
    /// <summary>截圖範圍的螢幕座標，用來把編輯視窗開在同一個螢幕。</summary>
    public Rectangle ResultBounds { get; private set; }

    public static Bitmap Grab(Rectangle desk)
    {
        var bmp = new Bitmap(desk.Width, desk.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(desk.Location, Point.Empty, desk.Size);
        return bmp;
    }

    public CaptureForm(Bitmap shot, Rectangle desk)
    {
        this.shot = shot;
        this.desk = desk;
        dim = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(dim))
        {
            var all = new Rectangle(Point.Empty, shot.Size);
            g.DrawImage(shot, all, all, GraphicsUnit.Pixel);
            using var shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0));
            g.FillRectangle(shade, all);
        }
        Text = "截圖";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        Bounds = desk;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = desk; // 跨不同縮放比例的螢幕時，建立過程可能被系統調整過大小
        Activate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImage(dim, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        if (sel.Width > 0 && sel.Height > 0)
        {
            g.DrawImage(shot, sel, sel, GraphicsUnit.Pixel);
            using var pen = new Pen(Color.FromArgb(0, 150, 255), 2) { Alignment = PenAlignment.Inset };
            g.DrawRectangle(pen, sel);
            DrawLabel(g, $"{sel.Width} × {sel.Height}", new Point(sel.X, sel.Y > 40 ? sel.Y - 34 : sel.Y + 6));
        }
        else if (!dragging)
        {
            var scr = Screen.FromPoint(Cursor.Position).Bounds;
            var text = "拖曳選取範圍　・　單擊截整個螢幕　・　Esc 或右鍵取消";
            var size = TextRenderer.MeasureText(text, Font);
            DrawLabel(g, text, new Point(scr.X - desk.X + (scr.Width - size.Width) / 2, scr.Y - desk.Y + 40));
        }
    }

    void DrawLabel(Graphics g, string text, Point at)
    {
        var size = TextRenderer.MeasureText(text, Font);
        var box = new Rectangle(at, new Size(size.Width + 16, size.Height + 10));
        using var bg = new SolidBrush(Color.FromArgb(210, 30, 30, 30));
        g.FillRectangle(bg, box);
        TextRenderer.DrawText(g, text, Font, box, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    static Rectangle Dirty(Rectangle r) => Rectangle.FromLTRB(r.Left - 10, r.Top - 50, Math.Max(r.Right, r.Left + 220) + 10, r.Bottom + 50);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { Close(); return; }
        if (e.Button != MouseButtons.Left) return;
        start = e.Location;
        dragging = true;
        sel = Rectangle.Empty;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        var old = sel;
        sel = Rectangle.Intersect(new Rectangle(Point.Empty, shot.Size), Rectangle.FromLTRB(
            Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y)));
        Invalidate(Rectangle.Union(Dirty(old), Dirty(sel)));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!dragging || e.Button != MouseButtons.Left) return;
        dragging = false;
        var r = sel;
        if (r.Width < 5 || r.Height < 5)
        {
            var scr = Screen.FromPoint(PointToScreen(e.Location)).Bounds;
            r = Rectangle.Intersect(new Rectangle(Point.Empty, shot.Size),
                new Rectangle(scr.X - desk.X, scr.Y - desk.Y, scr.Width, scr.Height));
        }
        if (r.Width < 1 || r.Height < 1) { Close(); return; }
        Result = shot.Clone(r, PixelFormat.Format32bppArgb);
        ResultBounds = new Rectangle(r.X + desk.X, r.Y + desk.Y, r.Width, r.Height);
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) dim.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>在截圖上畫框線、箭頭、文字；每次修改後自動存成 PNG。</summary>
sealed class NoteForm : Form, IMessageFilter
{
    enum Tool { Rect, Arrow, Text, Pen }
    sealed record Mark(Tool Kind, Color Color, float Width, Point A, Point B, Point[]? Points = null, string Text = "", float FontPx = 0);

    sealed class Canvas : Panel
    {
        public Canvas() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    /// <summary>點到畫布或文字框時不要自動捲回左上角。</summary>
    sealed class ScrollPanel : Panel
    {
        protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;
    }

    const string FontName = "Microsoft JhengHei UI";
    static readonly Color[] Colors = [Color.FromArgb(230, 40, 40), Color.FromArgb(0, 110, 230), Color.FromArgb(20, 150, 60), Color.FromArgb(240, 150, 0), Color.Black];
    static readonly string[] ColorNames = ["紅", "藍", "綠", "橘", "黑"];
    static readonly Graphics Measure = Graphics.FromImage(new Bitmap(1, 1));

    readonly Settings cfg;
    readonly Bitmap image;
    readonly Rectangle near;
    readonly string file;
    readonly Canvas canvas = new();
    readonly ScrollPanel scroller = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(64, 64, 64) };
    readonly ToolStrip bar = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 3), LayoutStyle = ToolStripLayoutStyle.Flow };
    readonly Label status = new() { Dock = DockStyle.Bottom, AutoSize = false, Padding = new Padding(6, 3, 6, 3) };
    readonly List<ToolStripButton> toolButtons = [], colorButtons = [];
    readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 800 };
    readonly Stack<List<Mark>> undo = new();
    List<Mark> marks = [];
    Tool tool = Tool.Rect;
    Color color = Colors[0];
    bool dirty, deleted;

    Mark? draft, moving, editing;
    List<Point>? stroke;
    Point moveFrom, editAt;
    bool moved;
    TextBox? editor;
    Font? editorFont;
    float editorFontPx;
    double zoomStep;
    float Zoom => (float)Math.Pow(2, zoomStep / 4);

    float Dpi => DeviceDpi / 96f;
    bool sideSpace; // 每張各自決定，預設不加，框多少就是多少
    int Side => sideSpace ? (int)(420 * Dpi) : 0;
    Size CanvasSize => new(image.Width + Side, Side > 0 ? Math.Max(image.Height, (int)(320 * Dpi)) : image.Height);
    float FontPx => cfg.CaptureFontSize * Dpi;

    public NoteForm(Settings cfg, Bitmap image, Rectangle near)
    {
        this.cfg = cfg;
        this.image = image;
        this.near = near;
        var now = DateTime.Now;
        file = Unique(Path.Combine(cfg.CaptureFolder, $"{now:yyyy-MM-dd}", $"{now:yyyy-MM-dd_HHmmss}.png"));
        Text = $"截圖筆記　{now:yyyy/MM/dd HH:mm:ss}";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        MinimumSize = new Size(300, 200);

        BuildToolbar();
        scroller.Controls.Add(canvas);
        Controls.Add(scroller);
        Controls.Add(bar);
        Controls.Add(status);
        status.TextChanged += (_, _) => FitStatus();
        status.Resize += (_, _) => FitStatus();
        scroller.Resize += (_, _) => CenterCanvas();

        canvas.Paint += (_, e) =>
        {
            e.Graphics.ScaleTransform(Zoom, Zoom);
            Draw(e.Graphics, true);
        };
        canvas.MouseDown += CanvasDown;
        canvas.MouseMove += CanvasMove;
        canvas.MouseUp += CanvasUp;
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        DpiChanged += (_, _) => ResizeCanvas();
        Application.AddMessageFilter(this);
    }

    static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (int i = 2; ; i++) if (!File.Exists($"{stem}_{i}.png")) return $"{stem}_{i}.png";
    }

    // ---- 工具列 ----

    void BuildToolbar()
    {
        void ToolBtn(string text, Tool t, string tip)
        {
            var b = new ToolStripButton(text) { Tag = t, Checked = t == tool, ToolTipText = tip };
            b.Click += (_, _) =>
            {
                CommitText();
                tool = t;
                foreach (var x in toolButtons) x.Checked = (Tool)x.Tag! == t;
            };
            toolButtons.Add(b);
            bar.Items.Add(b);
        }
        ToolBtn("框線", Tool.Rect, "拖曳畫方框");
        ToolBtn("箭頭", Tool.Arrow, "從起點拖到要指的地方");
        ToolBtn("文字", Tool.Text, "點一下開始打字；已寫好的文字可拖曳移動、點一下修改");
        ToolBtn("畫筆", Tool.Pen, "自由畫線");
        bar.Items.Add(new ToolStripSeparator());

        for (int i = 0; i < Colors.Length; i++)
        {
            var c = Colors[i];
            var swatch = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(swatch))
            {
                using var b = new SolidBrush(c);
                g.FillRectangle(b, 1, 1, 14, 14);
                g.DrawRectangle(Pens.Gray, 1, 1, 13, 13);
            }
            var btn = new ToolStripButton(ColorNames[i], swatch) { DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = ColorNames[i] + "色", Checked = i == 0, Tag = c };
            btn.Click += (_, _) =>
            {
                color = c;
                foreach (var x in colorButtons) x.Checked = x == btn;
                if (editor != null) editor.ForeColor = c;
            };
            colorButtons.Add(btn);
            bar.Items.Add(btn);
        }
        bar.Items.Add(new ToolStripSeparator());

        bar.Items.Add(new ToolStripLabel("字級"));
        var size = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 56 };
        foreach (var s in new[] { 12, 14, 16, 18, 20, 24, 28, 32, 40, 48 }) size.Items.Add(s);
        size.SelectedItem = cfg.CaptureFontSize;
        if (size.SelectedIndex < 0) size.SelectedItem = 18;
        size.SelectedIndexChanged += (_, _) =>
        {
            cfg.CaptureFontSize = (int)size.SelectedItem!;
            cfg.Save();
            if (editor != null)
            {
                editorFontPx = FontPx;
                LayoutEditor();
            }
        };
        bar.Items.Add(size);

        var side = new ToolStripButton("右側留白") { CheckOnClick = true, ToolTipText = "在截圖右邊加一塊白底，用來寫筆記" };
        side.CheckedChanged += (_, _) =>
        {
            sideSpace = side.Checked;
            ResizeCanvas();
            Changed();
        };
        bar.Items.Add(side);
        bar.Items.Add(new ToolStripSeparator());
        AddButton("復原", "Ctrl+Z", Undo);
        AddButton("複製", "Ctrl+C，複製整張圖", Copy);
        AddButton("文字辨識", "辨識截圖裡的文字，可以直接複製（Windows 內建，不連網）", RecognizeText);
        AddButton("開啟資料夾", "", OpenFolder);
        AddButton("刪除這張", "", Delete);
    }

    bool recognizing;

    async void RecognizeText()
    {
        if (recognizing) return;
        recognizing = true;
        var before = status.Text;
        status.Text = "辨識文字中…";
        try
        {
            var text = (await TextRecognizer.RecognizeAsync(image)).Trim();
            if (IsDisposed) return;
            if (text == "") { status.Text = "沒有辨識到文字　" + before; return; }
            bool copied = true;
            try { Clipboard.SetText(text); } catch { copied = false; }
            if (copied) status.Text = "已複製辨識出的文字（剪貼簿裡的圖已換成文字）　" + before.Replace("已複製到剪貼簿　", "");
            else status.Text = before;
            var f = new OcrTextForm(text, copied) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual };
            f.Location = new Point(Left + Math.Max(0, (Width - f.Width) / 2), Top + Math.Max(0, (Height - f.Height) / 2));
            f.Show(this); // 跟著這張截圖，截圖關掉時一起關
        }
        catch (InvalidOperationException ex) when (ex.Message == TextRecognizer.NoLanguage)
        {
            status.Text = before;
            MessageBox.Show(this, ex.Message, "文字辨識");
        }
        catch (Exception ex) { if (!IsDisposed) status.Text = "文字辨識失敗：" + ex.Message; }
        finally { recognizing = false; }
    }

    void AddButton(string text, string tip, Action click)
    {
        var b = new ToolStripButton(text) { ToolTipText = tip };
        b.Click += (_, _) => click();
        bar.Items.Add(b);
    }

    // ---- 視窗 ----

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ResizeCanvas();
        status.Text = $"已複製到剪貼簿　已自動存檔 {DateTime.Now:HH:mm:ss}　{Path.GetFileName(file)}"; // 先放同長度文字，視窗高度才算得準
        var wa = Screen.FromRectangle(near).WorkingArea;
        var extra = Size - ClientSize;
        int maxW = wa.Width * 9 / 10, maxH = wa.Height * 9 / 10;
        // 視窗貼齊截圖；工具列放不下就換行，只有超出螢幕才留捲軸的位置
        int w = Math.Clamp(canvas.Width + extra.Width, MinimumSize.Width, maxW);
        Size = new Size(w, Height);
        PerformLayout();
        int h = canvas.Height + bar.Height + status.Height + extra.Height;
        if (h > maxH) w = Math.Min(w + SystemInformation.VerticalScrollBarWidth, maxW);
        if (canvas.Width + extra.Width > maxW) h += SystemInformation.HorizontalScrollBarHeight;
        Size = new Size(w, Math.Clamp(h, MinimumSize.Height, maxH));
        Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Save(); // 先存原圖，之後每次修改再覆蓋
        try
        {
            using var bmp = Render();
            Clipboard.SetImage(bmp);
            status.Text = "已複製到剪貼簿　" + status.Text;
        }
        catch (Exception ex) { status.Text = "複製失敗：" + ex.Message; }
    }

    void ResizeCanvas()
    {
        var size = CanvasSize;
        var scroll = scroller.AutoScrollPosition;
        scroller.SuspendLayout();
        scroller.AutoScrollPosition = Point.Empty;
        canvas.Location = Point.Empty;
        canvas.Size = new Size((int)Math.Ceiling(size.Width * Zoom), (int)Math.Ceiling(size.Height * Zoom));
        scroller.ResumeLayout();
        scroller.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
        CenterCanvas();
        canvas.Invalidate();
    }

    /// <summary>縮放後的截圖比視窗窄時水平置中。</summary>
    void CenterCanvas()
    {
        int free = scroller.ClientSize.Width - canvas.Width;
        canvas.Left = free > 0 ? free / 2 : scroller.AutoScrollPosition.X;
    }

    public bool PreFilterMessage(ref Message m)
    {
        const int WmMouseWheel = 0x020A, MkControl = 0x0008;
        if (m.Msg != WmMouseWheel || ((long)m.WParam & MkControl) == 0 ||
            Control.FromChildHandle(m.HWnd)?.FindForm() != this) return false;

        long coords = (long)m.LParam;
        var pointer = new Point((short)coords, (short)(coords >> 16));
        var viewportPoint = scroller.PointToClient(pointer);
        if (!scroller.ClientRectangle.Contains(viewportPoint)) return false;

        if (draft == null && moving == null)
        {
            int delta = (short)((long)m.WParam >> 16);
            ZoomAt(viewportPoint, delta);
        }
        return true;
    }

    void ZoomAt(Point viewportPoint, int delta)
    {
        double nextStep = Math.Clamp(zoomStep + delta / (double)SystemInformation.MouseWheelScrollDelta, -8, 8);
        if (nextStep == zoomStep) return;

        var size = CanvasSize;
        float imageX = Math.Clamp((viewportPoint.X - canvas.Left) / Zoom, 0, size.Width);
        float imageY = Math.Clamp((viewportPoint.Y - canvas.Top) / Zoom, 0, size.Height);
        zoomStep = nextStep;
        ResizeCanvas();
        scroller.AutoScrollPosition = new Point(
            Math.Max(0, (int)Math.Round(imageX * Zoom) - viewportPoint.X),
            Math.Max(0, (int)Math.Round(imageY * Zoom) - viewportPoint.Y));
        CenterCanvas();
        LayoutEditor();
    }

    /// <summary>狀態文字依寬度換行，不截斷。</summary>
    void FitStatus()
    {
        int w = Math.Max(1, status.ClientSize.Width - status.Padding.Horizontal);
        int h = TextRenderer.MeasureText(status.Text == "" ? " " : status.Text, status.Font, new Size(w, 0), TextFormatFlags.WordBreak).Height;
        int want = h + status.Padding.Vertical;
        if (status.Height != want) status.Height = want;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (editor != null || !e.Control) return;
        switch (e.KeyCode)
        {
            case Keys.Z: Undo(); break;
            case Keys.C: Copy(); break;
            case Keys.S: Save(); break;
            default: return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override void WndProc(ref Message m)
    {
        // 工作列「關閉所有視窗」一次對每個視窗送 SC_CLOSE；當場關閉會讓其餘視窗的 SC_CLOSE 遺失，所以排到後面再關
        const int WmSysCommand = 0x112, ScClose = 0xF060;
        if (m.Msg == WmSysCommand && ((int)m.WParam & 0xFFF0) == ScClose) { BeginInvoke(Close); return; }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        CommitText();
        saveTimer.Stop();
        if (!deleted && dirty && !Save()
            && MessageBox.Show(this, "存檔失敗，仍要關閉嗎？\n" + status.Text, "截圖筆記", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.No)
            e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.RemoveMessageFilter(this);
            editorFont?.Dispose();
            image.Dispose();
            saveTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    // ---- 繪製 ----

    void Draw(Graphics g, bool live)
    {
        var size = CanvasSize;
        g.Clear(Color.White);
        var img = new Rectangle(0, 0, image.Width, image.Height);
        g.DrawImage(image, img, img, GraphicsUnit.Pixel);
        if (Side > 0)
        {
            using var line = new Pen(Color.FromArgb(200, 200, 200));
            g.DrawLine(line, image.Width, 0, image.Width, size.Height);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        foreach (var m in marks) DrawMark(g, m);
        if (live && draft != null) DrawMark(g, draft);
    }

    static void DrawMark(Graphics g, Mark m)
    {
        if (m.Kind == Tool.Text)
        {
            using var font = new Font(FontName, m.FontPx, GraphicsUnit.Pixel);
            var box = TextRect(m);
            using var bg = new SolidBrush(Color.FromArgb(225, Color.White));
            g.FillRectangle(bg, box);
            using var brush = new SolidBrush(m.Color);
            g.DrawString(m.Text, font, brush, m.A.X + Pad(m), m.A.Y + Pad(m));
            return;
        }
        using var pen = new Pen(m.Color, m.Width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        switch (m.Kind)
        {
            case Tool.Rect:
                g.DrawRectangle(pen, Rectangle.FromLTRB(Math.Min(m.A.X, m.B.X), Math.Min(m.A.Y, m.B.Y), Math.Max(m.A.X, m.B.X), Math.Max(m.A.Y, m.B.Y)));
                break;
            case Tool.Arrow:
                using (var cap = new AdjustableArrowCap(4, 4, true))
                {
                    pen.CustomEndCap = cap;
                    g.DrawLine(pen, m.A, m.B);
                }
                break;
            case Tool.Pen when m.Points is { Length: > 1 }:
                g.DrawLines(pen, m.Points);
                break;
        }
    }

    static float Pad(Mark m) => m.FontPx * 0.25f;

    static RectangleF TextRect(Mark m)
    {
        using var font = new Font(FontName, m.FontPx, GraphicsUnit.Pixel);
        var s = Measure.MeasureString(m.Text, font);
        return new RectangleF(m.A.X, m.A.Y, s.Width + Pad(m) * 2, s.Height + Pad(m) * 2);
    }

    Mark? HitText(Point p) => marks.LastOrDefault(m => m.Kind == Tool.Text && TextRect(m).Contains(p));

    // ---- 滑鼠 ----

    Point ImagePoint(Point viewPoint) => new((int)Math.Floor(viewPoint.X / Zoom), (int)Math.Floor(viewPoint.Y / Zoom));

    void CanvasDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (editor != null) { CommitText(); if (tool == Tool.Text) return; }
        var at = ImagePoint(e.Location);
        if (HitText(at) is { } hit) { moving = hit; moveFrom = at; moved = false; return; }
        float w = 3 * Dpi;
        switch (tool)
        {
            case Tool.Text: StartText(at, null); break;
            case Tool.Pen:
                stroke = [at];
                draft = new Mark(Tool.Pen, color, w, at, at, [.. stroke]);
                break;
            default: draft = new Mark(tool, color, w, at, at); break;
        }
    }

    void CanvasMove(object? sender, MouseEventArgs e)
    {
        var at = ImagePoint(e.Location);
        if (moving != null) // 依按下時的狀態判斷，不看 e.Button，移出畫布外也不會斷
        {
            var d = new Size(at.X - moveFrom.X, at.Y - moveFrom.Y);
            if (!moved && (Math.Abs(d.Width) + Math.Abs(d.Height)) * Zoom < 4) return;
            if (!moved) { PushUndo(); moved = true; }
            int i = marks.FindIndex(x => ReferenceEquals(x, moving));
            moving = marks[i] = moving with { A = moving.A + d, B = moving.B + d };
            moveFrom = at;
            canvas.Invalidate();
            return;
        }
        canvas.Cursor = HitText(at) != null ? Cursors.SizeAll : tool == Tool.Text ? Cursors.IBeam : Cursors.Cross;
        if (draft == null) return;
        if (stroke != null) { stroke.Add(at); draft = draft with { Points = [.. stroke] }; }
        else draft = draft with { B = at };
        canvas.Invalidate();
    }

    void CanvasUp(object? sender, MouseEventArgs e)
    {
        if (moving != null)
        {
            var m = moving;
            moving = null;
            if (moved) Changed();
            else StartText(m.A, m); // 點一下＝修改這段文字
            return;
        }
        if (draft == null) return;
        var d = draft;
        draft = null;
        stroke = null;
        bool tiny = d.Kind == Tool.Pen ? d.Points!.Length < 2 : (Math.Abs(d.B.X - d.A.X) + Math.Abs(d.B.Y - d.A.Y)) * Zoom < 4;
        if (!tiny) { PushUndo(); marks.Add(d); Changed(); }
        canvas.Invalidate();
    }

    // ---- 文字 ----

    void StartText(Point at, Mark? existing)
    {
        editing = existing;
        editAt = at;
        editorFontPx = existing?.FontPx ?? FontPx;
        if (existing != null)
        {
            PushUndo();
            marks.RemoveAll(x => ReferenceEquals(x, existing));
            canvas.Invalidate();
        }
        editor = new TextBox
        {
            Multiline = true, AcceptsReturn = true, WordWrap = false, BorderStyle = BorderStyle.FixedSingle,
            ForeColor = existing?.Color ?? color, BackColor = Color.White,
            Text = existing?.Text.Replace("\n", "\r\n") ?? "",
        };
        var box = editor;
        LayoutEditor();
        box.TextChanged += (_, _) => GrowEditor();
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter && e.Control)
            {
                e.SuppressKeyPress = true;
                CommitText();
            }
        };
        box.Leave += (_, _) => CommitText();
        canvas.Controls.Add(box);
        box.Focus();
        box.SelectionStart = box.Text.Length;
    }

    void LayoutEditor()
    {
        if (editor == null) return;
        var oldFont = editorFont;
        editorFont = new Font(FontName, editorFontPx * Zoom, GraphicsUnit.Pixel);
        editor.Font = editorFont;
        oldFont?.Dispose();
        editor.Location = new Point((int)Math.Round(editAt.X * Zoom), (int)Math.Round(editAt.Y * Zoom));
        GrowEditor();
    }

    void GrowEditor()
    {
        if (editor == null) return;
        var lines = editor.Lines.Length == 0 ? [""] : editor.Lines;
        int w = lines.Max(l => TextRenderer.MeasureText(l + "M", editor.Font).Width);
        int h = lines.Length * editor.Font.Height;
        editor.Size = new Size(Math.Max(w + 12, (int)(160 * Dpi * Zoom)), h + 10);
    }

    void CommitText()
    {
        if (editor == null) return;
        var box = editor;
        var font = editorFont;
        editor = null;
        editorFont = null;
        var text = box.Text.Replace("\r\n", "\n").TrimEnd();
        if (text != "")
        {
            if (editing == null) PushUndo(); // 修改舊文字時，開始編輯前已記錄
            marks.Add(new Mark(Tool.Text, box.ForeColor, 0, editAt, editAt, null, text, editorFontPx));
        }
        if (text != "" || editing != null) Changed();
        editing = null;
        box.Visible = false;
        box.Disposed += (_, _) => font?.Dispose();
        BeginInvoke(() => { canvas.Controls.Remove(box); box.Dispose(); });
        canvas.Invalidate();
    }

    // ---- 復原、存檔 ----

    void PushUndo() => undo.Push([.. marks]);

    void Undo()
    {
        CommitText();
        if (undo.Count == 0) return;
        marks = undo.Pop();
        Changed();
    }

    void Changed()
    {
        dirty = true;
        status.Text = "編輯中…";
        saveTimer.Stop();
        saveTimer.Start();
        canvas.Invalidate();
    }

    Bitmap Render()
    {
        var size = CanvasSize;
        var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        Draw(g, false);
        return bmp;
    }

    bool Save()
    {
        if (deleted) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var bmp = Render();
            var tmp = file + ".tmp";
            bmp.Save(tmp, ImageFormat.Png);
            File.Move(tmp, file, true);
            dirty = false;
            status.Text = $"已自動存檔 {DateTime.Now:HH:mm:ss}　{Path.GetFileName(file)}";
            return true;
        }
        catch (Exception ex)
        {
            status.Text = "存檔失敗：" + ex.Message;
            return false;
        }
    }

    void Copy()
    {
        CommitText();
        using var bmp = Render();
        Clipboard.SetImage(bmp);
        status.Text = "已複製到剪貼簿";
    }

    void OpenFolder()
    {
        Save();
        if (File.Exists(file)) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{file}\"")?.Dispose();
        else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cfg.CaptureFolder) { UseShellExecute = true })?.Dispose();
    }

    void Delete()
    {
        if (MessageBox.Show(this, $"要刪除這張截圖嗎？\n{file}", "截圖筆記", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        saveTimer.Stop();
        try { File.Delete(file); }
        catch (Exception ex) { MessageBox.Show(this, "刪除失敗：" + ex.Message, "截圖筆記"); return; }
        deleted = true;
        Close();
    }
}
