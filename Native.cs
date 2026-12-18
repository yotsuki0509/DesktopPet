using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DesktopPet;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref POINT pos, ref SIZE size,
        IntPtr src, ref POINT srcPos, int key, ref BLEND blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>最上層旗標被其他程式拿掉時補回（不搶焦點、不移動）。</summary>
    public static void EnsureTopMost(IntPtr h)
    {
        const int ExStyle = -20, TopMostFlag = 0x8;
        const uint NoSize = 0x1, NoMove = 0x2, NoActivate = 0x10;
        if ((GetWindowLong(h, ExStyle) & TopMostFlag) == 0)
            SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, NoSize | NoMove | NoActivate);
    }

    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);

    public static bool KeyDown(Keys k) => GetAsyncKeyState((int)k) < 0;

    /// <summary>送出按鍵；按鍵由本程式送出後，本程式才有權把視窗帶到最前面。</summary>
    public static void Tap(Keys k, bool up) => keybd_event((byte)k, 0, up ? 2 : 0, 0);

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int modifiers, int vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    /// <summary>註冊全域快捷鍵；被其他程式占用時回傳 false。</summary>
    public static bool SetHotkey(IntPtr hwnd, int id, Hotkey k)
    {
        UnregisterHotKey(hwnd, id);
        if (k.VirtualKey is not { } vk) return false;
        const int NoRepeat = 0x4000;
        int mod = NoRepeat | (k.Alt ? 1 : 0) | (k.Ctrl ? 2 : 0) | (k.Shift ? 4 : 0) | (k.Win ? 8 : 0);
        return RegisterHotKey(hwnd, id, mod, (int)vk);
    }

    public static void SetLayeredBitmap(IntPtr hwnd, Bitmap bmp, Point location, byte alpha)
    {
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
        IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hbmp);
        try
        {
            var pos = new POINT { X = location.X, Y = location.Y };
            var size = new SIZE { W = bmp.Width, H = bmp.Height };
            var zero = new POINT();
            var blend = new BLEND { Alpha = alpha, Format = 1 };
            UpdateLayeredWindow(hwnd, screen, ref pos, ref size, mem, ref zero, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(hbmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
