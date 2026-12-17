using System.Runtime.InteropServices;

namespace DesktopPet;

/// <summary>捷徑圖示：Icon 空字串＝依項目自動、"@key"＝內建圖示、其他＝圖示或圖片檔路徑。</summary>
static class Icons
{
    public record Preset(string Key, string Label, string Dll, int Index);

    // 取自 Windows 內建圖示庫，不必另外附圖檔
    public static readonly Preset[] Presets =
    [
        new("folder", "資料夾", "imageres.dll", 3),
        new("game", "遊戲", "ddores.dll", 29),
        new("web", "網頁", "shell32.dll", 13),
        new("doc", "文件", "imageres.dll", 85),
        new("work", "工作", "imageres.dll", 227),
        new("note", "筆記", "imageres.dll", 247),
        new("mail", "郵件", "imageres.dll", 15),
        new("picture", "圖片", "imageres.dll", 108),
        new("music", "音樂", "imageres.dll", 103),
        new("video", "影片", "imageres.dll", 178),
        new("terminal", "命令列", "imageres.dll", 263),
        new("tool", "工具", "imageres.dll", 109),
        new("computer", "電腦", "imageres.dll", 104),
        new("download", "下載", "imageres.dll", 175),
        new("cloud", "雲端", "imageres.dll", 232),
        new("camera", "相機", "imageres.dll", 52),
        new("key", "密碼", "imageres.dll", 77),
        new("star", "最愛", "imageres.dll", 204),
    ];

    const int Size = 32;
    static readonly Dictionary<string, Image?> cache = [];

    public static Image? For(Shortcut s) => Get(s.Icon != "" ? s.Icon : Auto(s.Path));

    public static string Auto(string path)
    {
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return "@web";
        if (path.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return "@mail";
        if (path.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return "@tool";
        // 指向資料夾（尤其網路磁碟）的捷徑，系統常只給空白文件圖示
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && LinkTarget(path) is { } t
            && (Path.GetExtension(t) == "" || Directory.Exists(t))) return "@folder";
        return path;
    }

    static readonly Dictionary<string, string?> links = [];

    static string? LinkTarget(string lnk)
    {
        if (links.TryGetValue(lnk, out var t)) return t;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            t = (string)shell.CreateShortcut(lnk).TargetPath;
            if (t == "") t = null; // 指向「設定」等虛擬項目的捷徑沒有路徑
        }
        catch { t = null; }
        return links[lnk] = t;
    }

    /// <summary>回傳共用快取，呼叫端不可 Dispose；要交給會自行釋放的控制項時請 Clone。</summary>
    public static Image? Get(string spec)
    {
        if (spec == "") return null;
        if (cache.TryGetValue(spec, out var img)) return img;
        try { img = spec[0] == '@' ? FromPreset(spec[1..]) : FromFile(spec); }
        catch { img = null; } // 圖示只是裝飾，取不到就不顯示
        return cache[spec] = img;
    }

    static Image? FromPreset(string key)
    {
        var p = Presets.FirstOrDefault(p => p.Key == key);
        if (p == null) return null;
        var h = new IntPtr[1];
        var id = new int[1];
        var dll = Path.Combine(Environment.SystemDirectory, p.Dll);
        if (PrivateExtractIcons(dll, p.Index, Size, Size, h, id, 1, 0) < 1 || h[0] == IntPtr.Zero) return null;
        return FromHandle(h[0]);
    }

    static Image? FromFile(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return null;
        if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif")
        {
            using var src = Image.FromFile(path);
            var bmp = new Bitmap(Size, Size);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            float k = Math.Min((float)Size / src.Width, (float)Size / src.Height);
            float w = src.Width * k, hgt = src.Height * k;
            g.DrawImage(src, (Size - w) / 2, (Size - hgt) / 2, w, hgt);
            return bmp;
        }
        // 檔案、資料夾、捷徑都用檔案總管顯示的那個圖示
        var info = new SHFILEINFO();
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 /* SHGFI_ICON */) == IntPtr.Zero
            || info.hIcon == IntPtr.Zero) return null;
        return FromHandle(info.hIcon);
    }

    static Bitmap FromHandle(IntPtr h)
    {
        try { using var icon = Icon.FromHandle(h); return icon.ToBitmap(); }
        finally { DestroyIcon(h); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, int count, int flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);
}
