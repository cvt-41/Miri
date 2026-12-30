using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Miri.Home;

internal sealed class DesktopLayer : IDisposable
{
    private readonly Func<List<IntPtr>> _getOrderedHandles;
    private readonly uint _selfPid = (uint)Environment.ProcessId;
    private readonly WinEventDelegate _winEventProc;
    private readonly DispatcherTimer _timer;
    private readonly HwndSource _helper;
    private readonly IntPtr _helperHwnd;

    private IntPtr _desktopHwnd;
    private IntPtr _winEventHook;
    private bool _desktopShown;
    private bool _disposed;

    public DesktopLayer(Func<List<IntPtr>> getOrderedHandles)
    {
        _getOrderedHandles = getOrderedHandles;

        var p = new HwndSourceParameters("MiriHouseHelper")
        {
            Width = 0,
            Height = 0,
            WindowStyle = unchecked((int)WS_POPUP),
            ExtendedWindowStyle = (int)(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE),
        };
        _helper = new HwndSource(p);
        _helperHwnd = _helper.Handle;
        SetWindowPos(_helperHwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        _winEventProc = OnWinEvent;
        _winEventHook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _winEventProc,
            0,
            0,
            WINEVENT_OUTOFCONTEXT);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => CheckDesktop();
        _timer.Start();

        CheckDesktop();
    }

    public bool DesktopShown => _desktopShown;
    public event Action? DesktopShownChanged;

    public void ApplyOrder()
    {
        if (_disposed) return;
        IntPtr desktopHwnd = FindDesktopWindow();
        var (desktopAboveHelper, _) = ProbeDesktop(desktopHwnd, null);
        ApplyOrderCore(leavingTopmost: false, desktopAboveHelper, desktopHwnd);
    }

    public List<(int Left, int Top, int Right, int Bottom)> GetAppBlockers()
    {
        var result = new List<(int Left, int Top, int Right, int Bottom)>();
        if (_disposed || _desktopShown) return result;

        IntPtr desktopHwnd = FindDesktopWindow();
        var miriPidCache = new Dictionary<uint, bool>();

        EnumWindows((hwnd, _) =>
        {
            if (hwnd == desktopHwnd) return false;
            if (hwnd == _helperHwnd) return true;
            if (IsIgnoredBlocker(hwnd, miriPidCache, ignoreSelf: true)) return true;

            if (TryGetWindowBounds(hwnd, out var r) && r.Right > r.Left && r.Bottom > r.Top)
                result.Add((r.Left, r.Top, r.Right, r.Bottom));
            return true;
        }, IntPtr.Zero);

        return result;
    }

    /// <summary>Where the desktop icons are, in screen pixels; only looks. Slow (asks Explorer), so not for the UI thread.</summary>
    public static List<(int Left, int Top, int Right, int Bottom)> Icons()
    {
        IntPtr list = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            IntPtr view = FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) list = FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
            return list == IntPtr.Zero;
        }, IntPtr.Zero);
        var icons = new List<(int Left, int Top, int Right, int Bottom)>();
        if (list == IntPtr.Zero || !IsWindowVisible(list)) return icons;   // "Show desktop icons" is off
        var items = AutomationElement.FromHandle(list).FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
        foreach (AutomationElement item in items)
        {
            var r = item.Current.BoundingRectangle;
            if (!r.IsEmpty) icons.Add(((int)r.Left, (int)r.Top, (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom)));
        }
        return icons;
    }

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint time)
    {
        if (_disposed) return;
        CheckDesktop();
    }

    private void CheckDesktop()
    {
        if (_disposed || _helperHwnd == IntPtr.Zero) return;
        IntPtr desktopHwnd = FindDesktopWindow();
        if (desktopHwnd == IntPtr.Zero) return;

        var miriPidCache = new Dictionary<uint, bool>();
        var (desktopAboveHelper, appAboveDesktop) = ProbeDesktop(desktopHwnd, miriPidCache);
        bool wantTopmost = desktopAboveHelper && !appAboveDesktop;

        if (PropWindow.AnyMenuOpen && wantTopmost) return;
        if (wantTopmost == _desktopShown)
        {
            // Raised with an app still above it, the desktop covers the furniture without a change of state.
            if (Buried(WindowsAbove(desktopHwnd), _getOrderedHandles().Where(IsWindowVisible)))
                ApplyOrderCore(leavingTopmost: false, desktopAboveHelper, desktopHwnd);
            return;
        }

        _desktopShown = wantTopmost;
        ApplyOrderCore(leavingTopmost: !wantTopmost, desktopAboveHelper, desktopHwnd);
        DesktopShownChanged?.Invoke();
    }

    internal static bool Buried(HashSet<IntPtr> aboveDesktop, IEnumerable<IntPtr> furniture) => furniture.Any(h => !aboveDesktop.Contains(h));

    private static HashSet<IntPtr> WindowsAbove(IntPtr desktopHwnd)
    {
        var above = new HashSet<IntPtr>();
        EnumWindows((hwnd, _) => hwnd != desktopHwnd && above.Add(hwnd), IntPtr.Zero);
        return above;
    }

    /// <summary>Stays visible while Windows peeks at the desktop or at one window (a taskbar preview); others turn to glass.</summary>
    public static void KeepInPeek(IntPtr hwnd)
    {
        int on = 1;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_EXCLUDED_FROM_PEEK, ref on, sizeof(int));
    }

    private (bool DesktopAboveHelper, bool AppAboveDesktop) ProbeDesktop(IntPtr desktopHwnd, Dictionary<uint, bool>? miriPidCache)
    {
        if (desktopHwnd == IntPtr.Zero || _helperHwnd == IntPtr.Zero)
            return (false, false);

        bool sawHelper = false;
        bool desktopAboveHelper = false;
        bool appAboveDesktop = false;

        EnumWindows((hwnd, _) =>
        {
            if (hwnd == desktopHwnd)
            {
                desktopAboveHelper = !sawHelper;
                return false;
            }
            if (hwnd == _helperHwnd)
            {
                sawHelper = true;
                return false;
            }

            if (miriPidCache != null && !appAboveDesktop && IsRealAppWindow(hwnd, miriPidCache))
                appAboveDesktop = true;

            return true;
        }, IntPtr.Zero);

        return (desktopAboveHelper, appAboveDesktop);
    }

    private void ApplyOrderCore(bool leavingTopmost, bool desktopAboveHelper, IntPtr desktopHwnd)
    {
        var handles = _getOrderedHandles();
        if (handles.Count == 0) return;

        if (_desktopShown)
        {
            // Topmost, but below everything else that is: Miri, her bubble, the taskbar.
            IntPtr below = LowestOtherTopmost([.. handles]);
            for (int i = handles.Count - 1; i >= 0; i--)
            {
                if ((GetWindowLongPtr(handles[i], GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) == 0)
                    SetWindowPos(handles[i], HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                if (below != IntPtr.Zero)
                    SetWindowPos(handles[i], below, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                below = handles[i];
            }
            return;
        }

        if (leavingTopmost)
        {
            foreach (var h in handles)
                SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        if (desktopAboveHelper && desktopHwnd != IntPtr.Zero)
        {
            // App opened while the desktop was still raised: sit below it and above the desktop.
            var own = new HashSet<IntPtr>(handles) { _helperHwnd };
            IntPtr after = GetWindow(desktopHwnd, GW_HWNDPREV);
            while (after != IntPtr.Zero && own.Contains(after))
                after = GetWindow(after, GW_HWNDPREV);

            if (after != IntPtr.Zero && (GetWindowLongPtr(after, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0)
                after = HWND_TOP;   // nothing normal in between; the bottom would be under the desktop
            for (int i = handles.Count - 1; i >= 0; i--)
            {
                SetWindowPos(handles[i], after, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                after = handles[i];
            }
            return;
        }

        for (int i = handles.Count - 1; i >= 0; i--)
            SetWindowPos(handles[i], HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private static IntPtr LowestOtherTopmost(HashSet<IntPtr> own)
    {
        IntPtr lowest = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (own.Contains(hwnd)) return true;
            if ((GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) == 0) return !IsWindowVisible(hwnd);
            if (IsWindowVisible(hwnd)) lowest = hwnd;
            return true;
        }, IntPtr.Zero);
        return lowest;
    }

    private IntPtr FindDesktopWindow()
    {
        if (_desktopHwnd != IntPtr.Zero && IsWindow(_desktopHwnd) &&
            FindWindowEx(_desktopHwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            return _desktopHwnd;

        IntPtr progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            return _desktopHwnd = progman;

        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        _desktopHwnd = found;
        return found;
    }

    private bool IsRealAppWindow(IntPtr hwnd, Dictionary<uint, bool> miriPidCache)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((ex & (WS_EX_TOPMOST | WS_EX_TOOLWINDOW)) != 0) return false;
        // DecorateWindow is a normal window in our process; props and helper are tool windows excluded above.
        if (IsIgnoredBlocker(hwnd, miriPidCache, ignoreSelf: false)) return false;
        return TryGetWindowBounds(hwnd, out var r) && r.Right > r.Left && r.Bottom > r.Top;
    }

    private bool IsIgnoredBlocker(IntPtr hwnd, Dictionary<uint, bool> miriPidCache, bool ignoreSelf)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;

        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((ex & WS_EX_TRANSPARENT) != 0) return true;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return true;

        string cls = ClassName(hwnd);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            return true;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || (ignoreSelf && pid == _selfPid)) return true;

        if (!miriPidCache.TryGetValue(pid, out bool isMiri))
        {
            isMiri = IsMiriAppProcess(pid);
            miriPidCache[pid] = isMiri;
        }
        return isMiri;
    }

    private static bool IsMiriAppProcess(uint pid)
    {
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return false;
        try
        {
            var sb = new StringBuilder(512);
            int size = sb.Capacity;
            if (!QueryFullProcessImageName(hProc, 0, sb, ref size)) return false;
            return string.Equals(Path.GetFileNameWithoutExtension(sb.ToString(0, size)), "Miri.App", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
        finally { CloseHandle(hProc); }
    }

    private static bool TryGetWindowBounds(IntPtr hwnd, out RECT r)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<RECT>()) == 0)
            return true;
        return GetWindowRect(hwnd, out r);
    }

    private static string ClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        if (_winEventHook != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventHook);
            _winEventHook = IntPtr.Zero;
        }
        _helper.Dispose();
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    private const uint WS_POPUP = 0x80000000u;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOPMOST = 0x00000008L;
    private const long WS_EX_TRANSPARENT = 0x00000020L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint GW_HWNDPREV = 3;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_EXCLUDED_FROM_PEEK = 12;
    private const int DWMWA_CLOAKED = 14;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private static readonly IntPtr HWND_BOTTOM = new(1);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowTitle);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr hObject);
}
