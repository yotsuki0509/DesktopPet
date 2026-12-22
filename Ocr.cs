using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace DesktopPet;

/// <summary>用 Windows 內建的文字辨識（離線，不會把圖傳到外部）。</summary>
static class TextRecognizer
{
    /// <summary>電腦沒裝任何文字辨識語言時為 null。繁中引擎也認得英文，所以優先用繁中。</summary>
    static OcrEngine? CreateEngine()
    {
        var langs = OcrEngine.AvailableRecognizerLanguages;
        var zh = langs.FirstOrDefault(l => l.LanguageTag.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase))
            ?? langs.FirstOrDefault(l => l.LanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
        return zh != null ? OcrEngine.TryCreateFromLanguage(zh) : OcrEngine.TryCreateFromUserProfileLanguages()
            ?? (langs.Count > 0 ? OcrEngine.TryCreateFromLanguage(langs[0]) : null);
    }

    public const string NoLanguage = "這台電腦沒有安裝 Windows 文字辨識。請到 Windows 設定 → 時間與語言 → 語言與地區 → "
        + "中文（繁體，台灣）的「語言選項」，安裝「光學字元辨識」後再試一次。";

    /// <summary>回傳辨識出的文字（每行一列）；電腦沒有辨識語言時丟出 InvalidOperationException。</summary>
    public static async Task<string> RecognizeAsync(Bitmap source)
    {
        var engine = CreateEngine() ?? throw new InvalidOperationException(NoLanguage);
        // 螢幕上的小字放大後辨識率較好
        float scale = Math.Min(2f, (OcrEngine.MaxImageDimension - 1) / (float)Math.Max(source.Width, source.Height));
        using var bmp = new Bitmap(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)), PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // 轉灰階，彩色字的辨識率較穩定
            float r = .299f, gr = .587f, b = .114f;
            using var gray = new ImageAttributes();
            gray.SetColorMatrix(new ColorMatrix([[r, r, r, 0, 0], [gr, gr, gr, 0, 0], [b, b, b, 0, 0], [0, 0, 0, 1, 0], [0, 0, 0, 0, 1]]));
            g.DrawImage(source, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, gray);
        }
        using var soft = await ToSoftwareBitmap(bmp);
        var result = await engine.RecognizeAsync(soft);
        return string.Join(Environment.NewLine, result.Lines.Select(l => JoinWords(l.Words)));
    }

    static async Task<SoftwareBitmap> ToSoftwareBitmap(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        using var stream = ms.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
    }

    /// <summary>中文字之間不加空白、英文單字之間加，其餘看字在圖上的間距；中文後面的半形標點改成全形。</summary>
    static string JoinWords(IReadOnlyList<OcrWord> words)
    {
        double height = words.Count == 0 ? 0 : words.Max(w => w.BoundingRect.Height);
        var sb = new StringBuilder();
        double prevRight = 0;
        foreach (var w in words)
        {
            var text = w.Text;
            if (text.Length == 0) continue;
            if (sb.Length > 0)
            {
                if (IsWide(sb[^1]) && FullWidth.TryGetValue(text[0], out var full)) text = full + text[1..];
                // 英文單字辨識引擎本來就以空白分開；數字與符號之間看實際間距
                bool space = IsWide(sb[^1]) && IsWide(text[0]) ? false
                    : char.IsAsciiLetter(sb[^1]) && char.IsAsciiLetter(text[0]) || w.BoundingRect.X - prevRight > height * 0.3;
                if (space) sb.Append(' ');
            }
            sb.Append(text);
            prevRight = w.BoundingRect.X + w.BoundingRect.Width;
        }
        return sb.ToString();
    }

    static readonly Dictionary<char, char> FullWidth = new() { [','] = '，', [':'] = '：', [';'] = '；', ['?'] = '？', ['!'] = '！' };

    static bool IsWide(char c) => c is >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF'
        or >= '\uF900' and <= '\uFAFF' or >= '\uFE30' and <= '\uFE4F' or >= '\uFF00' and <= '\uFFEF';
}

/// <summary>點兩下選取整行（Windows 文字框預設只選一個中文字）。</summary>
sealed class LineSelectTextBox : TextBox
{
    bool doubleClicked;

    protected override void WndProc(ref Message m)
    {
        const int LButtonUp = 0x202, LButtonDblClk = 0x203;
        base.WndProc(ref m);
        if (m.Msg == LButtonDblClk) doubleClicked = true;
        else if (m.Msg == LButtonUp && doubleClicked) // 放開時再選，避免被拖曳選取蓋掉
        {
            doubleClicked = false;
            int line = GetLineFromCharIndex(SelectionStart);
            var lines = Lines;
            if (line < lines.Length) Select(GetFirstCharIndexFromLine(line), lines[line].Length);
        }
    }
}

/// <summary>文字辨識結果：可修改、可選取一部分複製。</summary>
sealed class OcrTextForm : Form
{
    readonly LineSelectTextBox box = new()
    {
        Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, AcceptsReturn = true,
        Font = new Font("Microsoft JhengHei UI", 11f), AccessibleName = "辨識出的文字",
    };
    readonly Button copy = new() { Text = "全部複製", AutoSize = true };

    public OcrTextForm(string text, bool copied)
    {
        Text = "文字辨識結果";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(520, 360);
        MinimumSize = new Size(320, 220);
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;

        box.Text = text;
        box.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.A) { box.SelectAll(); e.SuppressKeyPress = true; } };
        var hint = new Label
        {
            AutoSize = true, Margin = new Padding(3, 8, 3, 3),
            Text = copied ? "已全部複製到剪貼簿；也可以選取其中一段（點兩下選整行）按 Ctrl+C。" : "可以選取其中一段（點兩下選整行）按 Ctrl+C，或按「全部複製」。",
        };
        copy.Click += async (_, _) =>
        {
            try { Clipboard.SetText(box.Text); copy.Text = "已複製"; }
            catch (Exception ex) { copy.Text = "複製失敗：" + ex.Message; }
            await Task.Delay(1500);
            if (!IsDisposed) copy.Text = "全部複製";
        };
        var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
        bar.Controls.Add(copy);
        bar.Controls.Add(hint);
        bar.Resize += (_, _) => hint.MaximumSize = new Size(Math.Max(100, bar.ClientSize.Width - copy.Width - 20), 0);

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(box);
        t.Controls.Add(bar);
        Controls.Add(t);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        box.Select(0, 0);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
        base.OnKeyDown(e);
    }
}
