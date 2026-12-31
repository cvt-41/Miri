using System.Runtime.InteropServices;

namespace Miri.App;

internal static class Win32
{
    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TRANSPARENT = 0x00000020L, WS_EX_TOOLWINDOW = 0x00000080L,
                      WS_EX_LAYERED = 0x00080000L, WS_EX_NOACTIVATE = 0x08000000L;
    public const int WM_NCHITTEST = 0x0084, WM_HOTKEY = 0x0312, WM_DPICHANGED = 0x02E0, WM_MOUSEACTIVATE = 0x0021;
    public const int HTTRANSPARENT = -1, MA_NOACTIVATE = 3;
    public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    // session lock and display on/off (the pet ticks slowly while nobody can see her)
    public const int WM_WTSSESSION_CHANGE = 0x02B1, WTS_SESSION_LOCK = 7, WTS_SESSION_UNLOCK = 8, NOTIFY_FOR_THIS_SESSION = 0;
    public const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013, DEVICE_NOTIFY_WINDOW_HANDLE = 0;
    public static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    [StructLayout(LayoutKind.Sequential)]
    public struct POWERBROADCAST_SETTING { public Guid PowerSetting; public uint DataLength; public int Data; }   // 0 = display off

    [DllImport("wtsapi32.dll")] public static extern bool WTSRegisterSessionNotification(IntPtr h, int flags);
    [DllImport("wtsapi32.dll")] public static extern bool WTSUnRegisterSessionNotification(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid setting, int flags);
    [DllImport("user32.dll")] public static extern bool UnregisterPowerSettingNotification(IntPtr notification);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);

    public const int QUNS_ACCEPTS_NOTIFICATIONS = 5, QUNS_QUIET_TIME = 6;

    private const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

    /// <summary>Stops idle sleep and screen-off. UI thread only: the request belongs to its thread, and Windows drops it when Miri exits.</summary>
    public static bool KeepAwake(bool on) =>
        SetThreadExecutionState(on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED : ES_CONTINUOUS) != 0;

    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);

    /// <summary>True only when Windows allows unobtrusive desktop animations (not fullscreen, presentation or locked).</summary>
    public static bool CanShowProp()
    {
        try
        {
            return SHQueryUserNotificationState(out int state) == 0 &&
                   state is QUNS_ACCEPTS_NOTIFICATIONS or QUNS_QUIET_TIME;
        }
        catch (Exception) { return false; }
    }

    private delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc each, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
    private const long WS_EX_TOPMOST = 0x00000008L;
    private const int DWMWA_CLOAKED = 14;

    /// <summary>The app window furthest back that is still in front of the desktop; zero: none, the desktop is showing.</summary>
    public static IntPtr LowestAppWindow()
    {
        IntPtr lowest = IntPtr.Zero;
        EnumWindows((h, _) =>   // front to back
        {
            if (!IsWindowVisible(h)) return true;
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return false;
            if (!IsIconic(h) && (GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64() & (WS_EX_TOPMOST | WS_EX_TOOLWINDOW)) == 0 &&
                !(DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)) lowest = h;
            return true;
        }, IntPtr.Zero);
        return lowest;
    }

    public static void RemoveExStyle(IntPtr hwnd, long bits)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex & ~bits));
    }

    public static void AddExStyle(IntPtr hwnd, long bits)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex | bits));
    }
}
