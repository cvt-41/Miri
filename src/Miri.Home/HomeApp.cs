using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Miri.Core;
using Forms = System.Windows.Forms;

namespace Miri.Home;

internal sealed partial class HomeApp : System.Windows.Application, IDecorateHost
{
    // Optional hooks for local, uncommitted extensions; they compile to nothing without one.
    partial void SettingsLoaded();
    partial void AddLocalExtras();

    private HouseSettings _settings = new();
    private Wallpaper? _wallpaper;
    private House? _house;
    private Room _lastRoom;
    private bool _shown;
    private string? _paintedWall;

    private HomeTray? _tray;
    private DecorateWindow? _decorate;
    private EventWaitHandle? _quitEvent;
    private RegisteredWaitHandle? _quitWait;
    private DispatcherTimer? _repaintTimer;
    private bool _systemEventsHooked;
    private int _cleaned;

    public string Wall => _settings.Wall;
    public string Floor => _settings.Floor;
    public string Theme => _settings.Theme;
    public bool RoomWallpaper => _settings.RoomWallpaper;
    public bool LampAtDusk => _settings.LampAtDusk;
    public bool Locked => _settings.Locked;
    public bool Reminders => _settings.Reminders;
    public bool MiriHere => _house?.MiriHere ?? false;
    public bool Tet => _house?.Tet ?? _settings.IsTet;
    public event Action? Changed;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Logs.Error("Unobserved task exception: " + args.Exception);
            args.SetObserved();
        };

        _settings = HouseSettings.Load();
        SettingsLoaded();
        var room = ReadScreen();
        _wallpaper = new Wallpaper(new WindowsDesktop(), Wallpaper.DefaultDir, Wallpaper.DefaultWindowsCopy);

        if (_settings.RoomWallpaper && !ShowWallpaper(room))
        {
            // The user keeps their wallpaper: the house opens without its own.
            _settings.RoomWallpaper = false;
            SaveSettings();
        }
        if (!_settings.RoomWallpaper)
        {
            // Restore a room picture left behind by a crash without touching any other wallpaper.
            try { _wallpaper.Restore(); }
            catch (Exception ex) { Logs.Error("HomeApp: restore failed: " + ex); }
            _shown = false;
        }

        _lastRoom = room;

        _house = new House(_settings, room, () => { if (_cleaned == 0) Shutdown(); });
        _house.MiriHereChanged += OnMiriHereChanged;
        _house.ThemeReceived += OnThemeReceived;
        _house.LookChanged += () => { _paintedWall = null; ApplyTheme(); };
        _house.DayNightChanged += OnDayNightChanged;
        _tray = new HomeTray(this, OpenDecorate, Shutdown);

        _quitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, Program.QuitEventName);
        _quitWait = ThreadPool.RegisterWaitForSingleObject(
            _quitEvent,
            (_, timedOut) =>
            {
                if (!timedOut)
                {
                    try { Dispatcher.BeginInvoke(Shutdown); } catch { }
                }
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: true);

        _repaintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _repaintTimer.Tick += (_, _) => OnRepaintTick();

        SystemEvents.DisplaySettingsChanged += OnDisplayOrPreferenceChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _systemEventsHooked = true;

        SessionEnding += (_, _) => { Cleanup(); Shutdown(); };
        AddLocalExtras();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Cleanup();
        base.OnExit(e);
    }

    public void SetWall(string v)
    {
        if (!RoomArt.Walls.Contains(v, StringComparer.OrdinalIgnoreCase)) return;
        _settings.Wall = RoomArt.Walls.First(w => string.Equals(w, v, StringComparison.OrdinalIgnoreCase));
        SaveSettings();
        if (_settings.RoomWallpaper && _shown && !_settings.IsTet) RepaintWallpaper(_lastRoom);
        Changed?.Invoke();
    }

    public void SetFloor(string v)
    {
        if (!RoomArt.Floors.Contains(v, StringComparer.OrdinalIgnoreCase)) return;
        _settings.Floor = RoomArt.Floors.First(f => string.Equals(f, v, StringComparison.OrdinalIgnoreCase));
        SaveSettings();
        if (_settings.RoomWallpaper && _shown && !_settings.IsTet) RepaintWallpaper(_lastRoom);
        Changed?.Invoke();
    }

    public void SetTheme(string v)
    {
        if (!HouseSettings.Themes.Contains(v, StringComparer.OrdinalIgnoreCase)) return;
        _settings.Theme = HouseSettings.Themes.First(t => string.Equals(t, v, StringComparison.OrdinalIgnoreCase));
        _settings.AutoAgain = false;
        SaveSettings();
        ApplyTheme();
    }

    private void OnThemeReceived(string theme)
    {
        if (_cleaned != 0) return;
        string? normalized = HouseSettings.LastThemes.FirstOrDefault(t => string.Equals(t, theme, StringComparison.OrdinalIgnoreCase));
        if (normalized == null) return;
        if (!string.Equals(_settings.LastTheme, normalized, StringComparison.Ordinal))
        {
            _settings.LastTheme = normalized;
            if (_settings.AutoAgain) (_settings.Theme, _settings.AutoAgain) = ("auto", false);
            SaveSettings();
        }
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        bool tet = _settings.IsTet;
        if (_house != null) _house.Tet = tet;
        string wall = EffectiveWall();
        if (_settings.RoomWallpaper && _shown && !string.Equals(_paintedWall, wall, StringComparison.Ordinal))
            RepaintWallpaper(_lastRoom);
        Changed?.Invoke();
    }

    private void OnDayNightChanged()
    {
        if (_cleaned != 0 || !_settings.IsTet || !_settings.RoomWallpaper || !_shown) return;
        if (!string.Equals(_paintedWall, EffectiveWall(), StringComparison.Ordinal))
            RepaintWallpaper(_lastRoom);
    }

    private string EffectiveWall() =>
        _settings.IsTet ? (Layout.IsNight(HouseClock.Now) ? "tet-night" : "tet-day") : _settings.Wall;

    private Dictionary<uint, uint>? Colors => _settings.IsTet ? null : Tint.Parse(_settings.Colors);

    public void SetRoomWallpaper(bool on)
    {
        if (_wallpaper == null) return;

        if (on)
        {
            if (_shown)
            {
                _settings.RoomWallpaper = true;
                SaveSettings();
            }
            else if (ShowWallpaper(_lastRoom))
            {
                _settings.RoomWallpaper = true;
                SaveSettings();
            }
            else
            {
                _settings.RoomWallpaper = false;
            }
        }
        else
        {
            _settings.RoomWallpaper = false;
            SaveSettings();
            if (_shown)
            {
                try
                {
                    if (_wallpaper.Restore())
                    {
                        _shown = false;
                        _paintedWall = null;
                    }
                }
                catch (Exception ex) { Logs.Error("HomeApp: restore failed: " + ex); }
            }
        }

        Changed?.Invoke();
    }

    public void SetLampAtDusk(bool on)
    {
        _settings.LampAtDusk = on;
        SaveSettings();
        Changed?.Invoke();
    }

    public void SetReminders(bool on)
    {
        _settings.Reminders = on;
        _house?.ReportReminders();
        SaveSettings();
        Changed?.Invoke();
    }

    public void SetLocked(bool on)
    {
        if (_house != null) _house.Locked = on;
        else _settings.Locked = on;
        SaveSettings();
        Changed?.Invoke();
    }

    public void Add(string kind) => _house?.Add(kind);

    public void CallMiri() => _house?.CallMiri();

    public void ClearRoom() => _house?.Clear();

    private bool ShowWallpaper(Room room)
    {
        if (_wallpaper == null) return false;
        string wall = EffectiveWall();
        bool declinedSlideshow = false;
        bool ok = _wallpaper.Show(
            path => RoomArt.Save(path, room.W, room.H, room.Floor, room.Scale, wall, _settings.Floor, Colors),
            () =>
            {
                var answer = Forms.MessageBox.Show(
                    "Your current wallpaper is a slideshow, which Miri's House can't fully bring back when it closes.\n\nReplace it with the room anyway?",
                    "Miri's House",
                    Forms.MessageBoxButtons.YesNo,
                    Forms.MessageBoxIcon.Question);
                if (answer == Forms.DialogResult.Yes) return true;
                declinedSlideshow = true;
                return false;
            });

        if (!ok)
        {
            if (!declinedSlideshow)
                Forms.MessageBox.Show(
                    "Miri's House couldn't replace your wallpaper, so nothing was changed.",
                    "Miri's House",
                    Forms.MessageBoxButtons.OK,
                    Forms.MessageBoxIcon.Information);
            return false;
        }

        _shown = true;
        _paintedWall = wall;
        return true;
    }

    private void RepaintWallpaper(Room room)
    {
        string wall = EffectiveWall();
        try
        {
            _wallpaper?.Repaint(path => RoomArt.Save(path, room.W, room.H, room.Floor, room.Scale, wall, _settings.Floor, Colors));
            _paintedWall = wall;
        }
        catch (Exception ex) { Logs.Error("HomeApp: repaint failed: " + ex); }
    }

    private void OpenDecorate()
    {
        if (_cleaned != 0) return;
        if (_decorate != null)
        {
            if (_decorate.WindowState == WindowState.Minimized) _decorate.WindowState = WindowState.Normal;
            _decorate.Show();
            _decorate.Activate();
            var hwnd = new WindowInteropHelper(_decorate).Handle;
            if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
            return;
        }

        _decorate = new DecorateWindow(this);
        _decorate.Closed += (_, _) => _decorate = null;
        _decorate.Show();
        _decorate.Activate();
    }

    private void OnMiriHereChanged() => Changed?.Invoke();

    private void SaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { Logs.Error("HomeApp: could not save settings: " + ex.Message); }
    }

    private void OnDisplayOrPreferenceChanged(object? sender, EventArgs e) => ScheduleRepaint();

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => ScheduleRepaint();

    private void ScheduleRepaint()
    {
        if (_cleaned != 0) return;
        try
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_cleaned != 0 || _repaintTimer == null) return;
                _repaintTimer.Stop();
                _repaintTimer.Start();
            });
        }
        catch { }
    }

    private void OnRepaintTick()
    {
        _repaintTimer?.Stop();
        if (_cleaned != 0 || _wallpaper == null) return;

        // Setting a wallpaper raises UserPreferenceChanged too; ignore it when geometry and scale didn't change.
        var now = ReadScreen();
        if (now == _lastRoom) return;
        _lastRoom = now;

        if (_shown && _settings.RoomWallpaper) RepaintWallpaper(now);
        _house?.OnRoomChanged(now);
    }

    private void Cleanup()
    {
        if (Interlocked.Exchange(ref _cleaned, 1) != 0) return;

        try { _repaintTimer?.Stop(); } catch { }
        if (_systemEventsHooked)
        {
            _systemEventsHooked = false;
            try { SystemEvents.DisplaySettingsChanged -= OnDisplayOrPreferenceChanged; } catch { }
            try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
        }

        try { _quitWait?.Unregister(null); } catch { }
        try { _quitEvent?.Dispose(); } catch { }

        if (_decorate != null)
        {
            try { _decorate.Close(); } catch { }
            _decorate = null;
        }

        if (_house != null)
        {
            _house.MiriHereChanged -= OnMiriHereChanged;
            _house.ThemeReceived -= OnThemeReceived;
            _house.DayNightChanged -= OnDayNightChanged;
            try { _house.Dispose(); } catch { }
            _house = null;
        }

        if (_shown)
        {
            try { _wallpaper?.Restore(); } catch { }
            _shown = false;
            _paintedWall = null;
        }

        try { _tray?.Dispose(); } catch { }
        _tray = null;
    }

    private static Room ReadScreen()
    {
        int scale = Math.Clamp(MiriSettings.Load().Scale, 1, 8);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        IntPtr hMon = MonitorFromPoint(new POINT(0, 0), MonitorDefaultToPrimary);
        if (hMon != IntPtr.Zero && GetMonitorInfo(hMon, ref mi))
        {
            return new Room(
                mi.rcMonitor.Right - mi.rcMonitor.Left,
                mi.rcMonitor.Bottom - mi.rcMonitor.Top,
                mi.rcWork.Bottom - mi.rcMonitor.Top,
                scale);
        }

        var screen = Forms.Screen.PrimaryScreen;
        if (screen != null)
            return new Room(screen.Bounds.Width, screen.Bounds.Height, screen.WorkingArea.Bottom - screen.Bounds.Top, scale);

        return new Room(1920, 1080, 1032, scale);
    }

    private const uint MonitorDefaultToPrimary = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT(int x, int y)
    {
        public int X = x, Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
