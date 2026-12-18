using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace DesktopPet;

/// <summary>
/// 偵測「連按兩下 Ctrl+C」。只看 C 鍵與修飾鍵、一律放行不攔截，也不記錄任何按鍵；
/// 放在獨立執行緒，避免畫面忙碌時拖慢打字。
/// </summary>
sealed class DoubleCopyHook : IDisposable
{
    delegate IntPtr HookProc(int code, IntPtr wParam, ref KBD info);
    [StructLayout(LayoutKind.Sequential)] struct KBD { public int Vk, Scan, Flags, Time; public IntPtr Extra; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, int thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wParam, ref KBD info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(int thread, int msg, IntPtr w, IntPtr l);

    const int WithinMs = 600;
    readonly Action<uint> pressed;
    readonly HookProc proc; // 保留參考，避免委派被回收
    int threadId;
    bool cHeld;
    long lastCopy;
    uint firstSeq;

    public bool Active { get; private set; }

    /// <summary>onDoubleCopy 收到第一次按 Ctrl+C 之前的剪貼簿序號，用來確認真的有複製到東西。</summary>
    public DoubleCopyHook(Action<uint> onDoubleCopy)
    {
        pressed = onDoubleCopy;
        proc = OnKey;
        using var ready = new ManualResetEventSlim();
        new Thread(() =>
        {
            threadId = GetCurrentThreadId();
            var hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
            Active = hook != IntPtr.Zero;
            ready.Set();
            if (!Active) return;
            Application.Run();
            UnhookWindowsHookEx(hook);
        }) { IsBackground = true, Name = "DoubleCopyHook" }.Start();
        ready.Wait();
    }

    static bool Down(Keys k) => GetAsyncKeyState((int)k) < 0;

    IntPtr OnKey(int code, IntPtr wParam, ref KBD info)
    {
        if (code == 0)
        {
            bool up = (int)wParam is 0x101 or 0x105;
            var key = (Keys)info.Vk;
            if (key == Keys.C)
            {
                if (up) cHeld = false;
                else if (!cHeld) // 長按的重複訊號不算
                {
                    cHeld = true;
                    bool ctrlOnly = Down(Keys.ControlKey) && !Down(Keys.Menu) && !Down(Keys.ShiftKey)
                        && !Down(Keys.LWin) && !Down(Keys.RWin);
                    long now = Environment.TickCount64;
                    if (ctrlOnly && lastCopy != 0 && now - lastCopy <= WithinMs) { lastCopy = 0; pressed(firstSeq); }
                    else if (ctrlOnly) { lastCopy = now; firstSeq = Native.GetClipboardSequenceNumber(); }
                    else lastCopy = 0;
                }
            }
            else if (!up && key is not (Keys.LControlKey or Keys.RControlKey or Keys.ControlKey))
                lastCopy = 0; // 兩次 Ctrl+C 中間按了別的鍵就不算
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, ref info);
    }

    public void Dispose()
    {
        const int WmQuit = 0x12;
        if (Active) PostThreadMessage(threadId, WmQuit, 0, 0);
        Active = false;
    }
}

/// <summary>透過 Google 翻譯（免金鑰）翻譯文字。</summary>
static class Translator
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static readonly (string Code, string Name)[] Languages =
    [
        ("auto", "自動（中文→英文，其他→繁體中文）"), ("zh-TW", "繁體中文"), ("en", "英文"), ("ja", "日文"),
        ("ko", "韓文"), ("zh-CN", "簡體中文"), ("vi", "越南文"), ("th", "泰文"),
    ];

    /// <summary>漢字數不少於英文字數、且沒有假名時視為中文。</summary>
    public static bool LooksChinese(string text)
    {
        int han = 0, words = 0;
        bool inWord = false;
        foreach (var c in text)
        {
            if (c is >= '぀' and <= 'ヿ') return false; // 日文假名
            if (c is >= '一' and <= '鿿' or >= '㐀' and <= '䶿') han++;
            bool letter = c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
            if (letter && !inWord) words++;
            inWord = letter;
        }
        return han > 0 && han >= words;
    }

    public static async Task<string> TranslateAsync(string text, string to, CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (var part in Chunks(text, 4000)) sb.Append(await Request(part, to, ct));
        return sb.ToString();
    }

    /// <summary>長文依換行切段，每段不超過 max 字。</summary>
    static IEnumerable<string> Chunks(string text, int max)
    {
        int start = 0;
        while (text.Length - start > max)
        {
            int cut = text.LastIndexOf('\n', start + max - 1, max);
            if (cut < start) cut = start + max - 1;
            yield return text[start..(cut + 1)];
            start = cut + 1;
        }
        yield return text[start..];
    }

    static async Task<string> Request(string text, string to, CancellationToken ct)
    {
        var url = "https://clients5.google.com/translate_a/t?client=dict-chrome-ex&sl=auto&tl=" + Uri.EscapeDataString(to);
        using var body = new FormUrlEncodedContent([new("q", text)]);
        using var res = await Http.PostAsync(url, body, ct);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        // 回應格式：[["譯文","來源語言"]] 或 ["譯文"]
        var first = doc.RootElement[0];
        return (first.ValueKind == JsonValueKind.Array ? first[0] : first).GetString() ?? "";
    }
}

/// <summary>翻譯視窗：上方原文（可修改）、下方譯文。</summary>
public class TranslateForm : Form
{
    readonly Settings cfg;
    readonly TextBox source = Box(false), result = Box(true);
    readonly ComboBox target = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Margin = new Padding(3, 5, 3, 3) };
    readonly Button copy = new() { Text = "複製譯文", AutoSize = true };
    CancellationTokenSource? cts;

    public TranslateForm(Settings cfg)
    {
        this.cfg = cfg;
        Text = "翻譯";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 440);
        MinimumSize = new Size(360, 300);
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;

        foreach (var (_, name) in Translator.Languages) target.Items.Add(name);
        int sel = Array.FindIndex(Translator.Languages, l => l.Code == cfg.TranslateTarget);
        target.SelectedIndex = Math.Max(sel, 0);
        target.Width = TextRenderer.MeasureText(Translator.Languages[0].Name, target.Font).Width + 40;
        target.SelectedIndexChanged += (_, _) =>
        {
            cfg.TranslateTarget = Translator.Languages[target.SelectedIndex].Code;
            cfg.Save();
            Run();
        };

        var go = new Button { Text = "翻譯（Ctrl+Enter）", AutoSize = true };
        go.Click += (_, _) => Run();
        copy.Click += async (_, _) =>
        {
            if (result.Text == "") return;
            try { Clipboard.SetText(result.Text); copy.Text = "已複製"; }
            catch (Exception ex) { copy.Text = "複製失敗：" + ex.Message; }
            await Task.Delay(1500);
            if (!IsDisposed) copy.Text = "複製譯文";
        };

        var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        bar.Controls.Add(new Label { Text = "翻譯成", AutoSize = true, Margin = new Padding(3, 9, 3, 3) });
        bar.Controls.Add(target);
        bar.Controls.Add(go);
        bar.Controls.Add(copy);

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        t.Controls.Add(source);
        t.Controls.Add(bar);
        t.Controls.Add(result);
        Controls.Add(t);

        source.AccessibleName = "原文";
        result.AccessibleName = "譯文";
    }

    static TextBox Box(bool readOnly)
    {
        var b = new TextBox
        {
            Multiline = true, ReadOnly = readOnly, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            Font = new Font("Microsoft JhengHei UI", 11f), AcceptsReturn = true,
        };
        if (readOnly) b.BackColor = SystemColors.Window;
        b.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.A) { b.SelectAll(); e.SuppressKeyPress = true; } };
        return b;
    }

    /// <summary>放入原文並翻譯；視窗沒開時在滑鼠旁邊開啟。</summary>
    public void Translate(string text)
    {
        source.Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n").Trim();
        if (!Visible)
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            var p = Cursor.Position + new Size(16, 16);
            Location = new Point(Math.Clamp(p.X, wa.Left, Math.Max(wa.Left, wa.Right - Width)),
                Math.Clamp(p.Y, wa.Top, Math.Max(wa.Top, wa.Bottom - Height)));
            Show();
        }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        source.Select(source.TextLength, 0); // 游標放最後，避免一打字就蓋掉原文
        Run();
    }

    async void Run()
    {
        cts?.Cancel();
        var mine = cts = new CancellationTokenSource();
        var text = source.Text.Trim();
        if (text == "") { result.Text = "沒有抓到選取的文字，可以直接在上面輸入後按 Ctrl+Enter。"; return; }
        var to = Translator.Languages[target.SelectedIndex].Code;
        if (to == "auto") to = Translator.LooksChinese(text) ? "en" : "zh-TW";
        result.Text = "翻譯中…";
        try
        {
            var r = await Translator.TranslateAsync(text, to, mine.Token);
            if (mine == cts) result.Text = r.Replace("\r\n", "\n").Replace("\n", "\r\n");
        }
        catch (OperationCanceledException) when (mine.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (mine == cts) result.Text = "翻譯失敗：" + (ex is TaskCanceledException ? "連線逾時，請稍後再試。" : ex.Message);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
        else if (e.Control && e.KeyCode == Keys.Enter) { Run(); e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }

    protected override void WndProc(ref Message m)
    {
        // 同截圖筆記：工作列「關閉所有視窗」時排到後面再關，避免其他視窗的關閉訊息遺失
        const int WmSysCommand = 0x112, ScClose = 0xF060;
        if (m.Msg == WmSysCommand && ((int)m.WParam & 0xFFF0) == ScClose) { BeginInvoke(Close); return; }
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        cts?.Cancel();
        base.OnFormClosed(e);
    }
}
