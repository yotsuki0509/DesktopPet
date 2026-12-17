using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace DesktopPet;

/// <summary>從 GitHub Releases 檢查並安裝新版；發行檔是含 DesktopPet.exe 與 pets 的 DesktopPet.zip。</summary>
static class Updater
{
    public const string Repo = "yotsuki0509/DesktopPet";
    const string AssetName = "DesktopPet.zip";

    public static Version Current
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    static HttpClient NewClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopPet-Updater");
        return c;
    }

    /// <summary>回傳 true 代表已安裝新版、程式需要結束。</summary>
    public static async Task<bool> CheckAsync()
    {
        string tag, notes, url;
        try
        {
            using var http = NewClient();
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
            var root = doc.RootElement;
            tag = root.GetProperty("tag_name").GetString() ?? "";
            notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            url = root.GetProperty("assets").EnumerateArray()
                .Where(a => a.GetProperty("name").GetString() == AssetName)
                .Select(a => a.GetProperty("browser_download_url").GetString())
                .FirstOrDefault() ?? "";
        }
        catch (Exception ex)
        {
            MessageBox.Show("無法檢查更新，請確認網路連線。\n\n" + ex.Message, "檢查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest) || url == "")
        {
            MessageBox.Show($"最新發行版本「{tag}」格式不正確或沒有附檔案。", "檢查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
        if (latest <= Current)
        {
            MessageBox.Show($"目前已是最新版 v{Current}。", "檢查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        var ask = $"有新版 v{latest}（目前 v{Current}）。\n\n{notes.Trim()}\n\n要現在下載並更新嗎？更新後會自動重新開啟。";
        if (MessageBox.Show(ask, "檢查更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;

        try
        {
            await Install(url);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show("更新失敗，原本的版本仍可繼續使用。\n\n" + ex.Message, "檢查更新", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    static async Task Install(string url)
    {
        var exe = Environment.ProcessPath!;
        var dir = AppContext.BaseDirectory;
        var work = Path.Combine(Path.GetTempPath(), "DesktopPet-update");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);

        var zip = Path.Combine(work, AssetName);
        using (var http = NewClient())
        await using (var src = await http.GetStreamAsync(url))
        await using (var dst = File.Create(zip))
            await src.CopyToAsync(dst);

        var unpacked = Path.Combine(work, "files");
        ZipFile.ExtractToDirectory(zip, unpacked);
        var newExe = Path.Combine(unpacked, Path.GetFileName(exe));
        if (!File.Exists(newExe)) throw new InvalidDataException($"下載的檔案裡沒有 {Path.GetFileName(exe)}。");

        // 執行中的 exe 不能覆蓋但可以改名：先改名再放新檔，下次啟動時清掉舊檔
        var old = exe + ".old";
        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);
        try { File.Copy(newExe, exe); }
        catch { File.Move(old, exe); throw; }

        foreach (var f in Directory.GetFiles(unpacked, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(unpacked, f);
            if (rel.Equals(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(dir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, true);
        }

        Process.Start(new ProcessStartInfo(exe, $"--updated {Environment.ProcessId}") { UseShellExecute = false })?.Dispose();
    }

    /// <summary>啟動時呼叫：剛更新完就等舊程序結束；有上次更新留下的舊檔就清掉。</summary>
    public static bool AfterUpdate(string[] args)
    {
        bool updated = args.Length >= 2 && args[0] == "--updated";
        if (updated && int.TryParse(args[1], out var pid))
        {
            try { using var p = Process.GetProcessById(pid); p.WaitForExit(15000); } catch { }
        }
        try { File.Delete(Environment.ProcessPath! + ".old"); } catch { }
        return updated;
    }
}
