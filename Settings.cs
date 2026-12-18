using System.Text.Json;
using Microsoft.Win32;

namespace DesktopPet;

public class Shortcut
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Args { get; set; } = "";
    /// <summary>空字串＝依項目自動；"@key"＝內建圖示；其他＝圖示或圖片檔路徑。</summary>
    public string Icon { get; set; } = "";
}

public class Hotkey
{
    public bool Win { get; set; } = true;
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; } = true;
    /// <summary>A~Z、0~9、F1~F12；空字串＝不使用。</summary>
    public string Key { get; set; } = "A";

    /// <summary>組合不完整（沒有主鍵，或沒有 Win／Ctrl／Alt）時為 null。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Keys? VirtualKey => Key != "" && (Win || Ctrl || Alt)
        && Enum.TryParse<Keys>(char.IsDigit(Key[0]) ? "D" + Key : Key, out var vk) ? vk : null;

    public override string ToString() => Key == "" ? ""
        : (Win ? "Win+" : "") + (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;
}

public class Settings
{
    public string Pet { get; set; } = "北極狐";
    public int Width { get; set; } = 110;
    public int Opacity { get; set; } = 100;
    public bool TopMost { get; set; } = true;
    public bool LookAtMouse { get; set; } = true;
    public Hotkey ToggleHotkey { get; set; } = new();
    public Hotkey CaptureHotkey { get; set; } = new() { Win = true, Alt = true, Shift = false, Key = "S" };
    public string CaptureFolder { get; set; } = DefaultCaptureFolder;
    public int CaptureFontSize { get; set; } = 18;
    public bool TranslateDoubleCopy { get; set; } = true;
    public Hotkey TranslateHotkey { get; set; } = new() { Win = false, Ctrl = true, Alt = true, Shift = false, Key = "" };
    public string TranslateTarget { get; set; } = "auto";
    public int? X { get; set; }
    public int? Y { get; set; }
    public List<Shortcut> Shortcuts { get; set; } = [];

    public static string DefaultCaptureFolder => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "截圖筆記");

    static readonly string FilePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopPet", "settings.json");
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static Settings Load()
    {
        if (!File.Exists(FilePath)) return new Settings();
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            s.Width = Math.Clamp(s.Width, 50, 400);
            s.Opacity = Math.Clamp(s.Opacity, 20, 100);
            s.CaptureFontSize = Math.Clamp(s.CaptureFontSize, 10, 60);
            if (string.IsNullOrWhiteSpace(s.CaptureFolder)) s.CaptureFolder = DefaultCaptureFolder;
            return s;
        }
        catch (Exception ex)
        {
            // 設定檔壞掉時保留原檔，避免捷徑清單被預設值蓋掉
            File.Copy(FilePath, FilePath + ".bad", true);
            MessageBox.Show($"設定檔讀取失敗，已改用預設值。\n原檔備份：{FilePath}.bad\n\n{ex.Message}", "桌面寵物");
            return new Settings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, true);
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool AutoStart
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("DesktopPet") != null;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("DesktopPet", $"\"{Environment.ProcessPath}\"");
            else k.DeleteValue("DesktopPet", false);
        }
    }
}
