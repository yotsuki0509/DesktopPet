using System.Runtime.InteropServices;

namespace DesktopPet;

/// <summary>
/// 快捷鍵被 Windows 保留（如 Win+Shift+A）而無法註冊時的替代做法：攔截指定組合鍵。
/// 只比對設定的那一組，不記錄任何按鍵；放在獨立執行緒，避免畫面忙碌時拖慢打字。
/// </summary>
sealed class KeyHook : IDisposable
{
    delegate IntPtr HookProc(int code, IntPtr wParam, ref KBD info);
    [StructLayout(LayoutKind.Sequential)] struct KBD { public int Vk, Scan, Flags, Time; public IntPtr Extra; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, int thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr wParam, ref KBD info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
    [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(int thread, int msg, IntPtr w, IntPtr l);

    readonly Hotkey combo;
    readonly int vk;
    readonly Action pressed;
    readonly HookProc proc; // 保留參考，避免委派被回收
    int threadId;
    bool held;

    public bool Active { get; private set; }

    public KeyHook(Hotkey k, Keys key, Action onPressed)
    {
        combo = new Hotkey { Win = k.Win, Ctrl = k.Ctrl, Alt = k.Alt, Shift = k.Shift, Key = k.Key };
        vk = (int)key;
        pressed = onPressed;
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
        }) { IsBackground = true, Name = "KeyHook" }.Start();
        ready.Wait();
    }

    static bool Down(Keys k) => GetAsyncKeyState((int)k) < 0;

    IntPtr OnKey(int code, IntPtr wParam, ref KBD info)
    {
        if (code == 0 && info.Vk == vk)
        {
            bool up = (int)wParam is 0x101 or 0x105;
            if (up && held) { held = false; return 1; }
            if (!up && held) return 1; // 長按的重複訊號
            if (!up && (Down(Keys.LWin) || Down(Keys.RWin)) == combo.Win && Down(Keys.ControlKey) == combo.Ctrl
                && Down(Keys.Menu) == combo.Alt && Down(Keys.ShiftKey) == combo.Shift)
            {
                held = true;
                // 送一個無作用的鍵，否則放開 Win 時會跳出開始功能表
                keybd_event(0xFF, 0, 0, 0);
                keybd_event(0xFF, 0, 2, 0);
                pressed();
                return 1;
            }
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
