using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Miri.Pet;
using WpfPoint = System.Windows.Point;

namespace Miri.App;

/// <summary>
/// Transparent, topmost, tool-window host for the kitten. Clicks on transparent pixels fall through
/// (layered alpha + WM_NCHITTEST → HTTRANSPARENT). Left-drag picks the kitten up; a click raises Clicked;
/// stroking the cursor back and forth over her (no button) pets her.
/// </summary>
public sealed class PetWindow : Window
{
    private readonly PetController _pet;
    private readonly PetView _view;
    private readonly DispatcherTimer _topmostTimer;
    private bool _mouseDown;
    private bool _dragging, _pinching;
    private WpfPoint _downCursor;
    private readonly StrokeDetector _strokes = new();
    private (int X, int Y)? _lastPx;          // where SetWindowPos last put her
    private bool _locked, _displayOff;
    private IntPtr _powerNotification;

    public PetWindow(PetController pet)
    {
        _pet = pet;
        _view = new PetView(pet);

        Title = "Miri";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        AllowDrop = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        Content = _view;
        Left = -10000; Top = -10000;   // until the controller places us

        _pet.PositionChanged += OnPetMoved;
        _pet.ClickThroughChanged += on =>
        {
            if (Handle == IntPtr.Zero) return;
            if (on) Win32.AddExStyle(Handle, Win32.WS_EX_TRANSPARENT); else Win32.RemoveExStyle(Handle, Win32.WS_EX_TRANSPARENT);
        };

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _topmostTimer.Tick += (_, _) => KeepInPlace();
    }

    public IntPtr Handle { get; private set; }
    public PetController Pet => _pet;
    public event Action<string[]>? FilesDropped;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        Win32.AddExStyle(Handle, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
        HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
        ScreenMetrics.UpdateFrom(this);
        _topmostTimer.Start();

        Win32.WTSRegisterSessionNotification(Handle, Win32.NOTIFY_FOR_THIS_SESSION);
        var display = Win32.GUID_CONSOLE_DISPLAY_STATE;
        _powerNotification = Win32.RegisterPowerSettingNotification(Handle, ref display, Win32.DEVICE_NOTIFY_WINDOW_HANDLE);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || Handle == IntPtr.Zero) return;
        // while the HWND is still alive
        Win32.WTSUnRegisterSessionNotification(Handle);
        if (_powerNotification != IntPtr.Zero) Win32.UnregisterPowerSettingNotification(_powerNotification);
        _powerNotification = IntPtr.Zero;
    }

    protected override void OnClosed(EventArgs e)
    {
        _topmostTimer.Stop();
        Handle = IntPtr.Zero;   // dead now: a late move must not reach it
        _lastPx = null;
        base.OnClosed(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _lastPx = null;   // Windows moves the window itself on a DPI change
        ScreenMetrics.SetScale(newDpi.DpiScaleX);
    }

    /// <summary>One move in whole physical pixels, so the sprite never sits between pixels and diagonals step cleanly.</summary>
    private void OnPetMoved()
    {
        var p = _pet.Position;
        if (Handle == IntPtr.Zero)
        {
            Left = p.X;
            Top = p.Y;
            return;
        }
        var px = ScreenMetrics.ToWindowPx(p.X, _pet.FeetY, ScreenMetrics.Scale, _pet.SizePx);
        if (px == _lastPx) return;
        if (Win32.SetWindowPos(Handle, IntPtr.Zero, px.X, px.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE))
            _lastPx = px;
    }

    /// <summary>On top; at bedtime behind all app windows, but in front of the furniture.</summary>
    private void KeepInPlace()
    {
        var every = TimeSpan.FromSeconds(_pet.Bedtime ? 0.5 : 2);   // sooner back when she's needed or the desktop is shown
        if (_topmostTimer.Interval != every) _topmostTimer.Interval = every;
        if (TrayIcon.MenuOpen) return;   // she would be drawn over her own tray menu
        var app = _pet.Bedtime ? Win32.LowestAppWindow() : IntPtr.Zero;
        if (Handle != IntPtr.Zero)
            Win32.SetWindowPos(Handle, app != IntPtr.Zero ? app : Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case Win32.WM_NCHITTEST:
            {
                long lp = lParam.ToInt64();
                int x = unchecked((short)(lp & 0xFFFF));
                int y = unchecked((short)((lp >> 16) & 0xFFFF));
                try
                {
                    var local = PointFromScreen(new WpfPoint(x, y));
                    if (!_pet.HitTest(local))
                    {
                        handled = true;
                        return new IntPtr(Win32.HTTRANSPARENT);
                    }
                }
                catch (InvalidOperationException) { }
                break;
            }
            case Win32.WM_MOUSEACTIVATE:
                handled = true;
                return new IntPtr(Win32.MA_NOACTIVATE);
            case Win32.WM_WTSSESSION_CHANGE:
                if (wParam.ToInt64() is Win32.WTS_SESSION_LOCK or Win32.WTS_SESSION_UNLOCK)
                {
                    _locked = wParam.ToInt64() == Win32.WTS_SESSION_LOCK;
                    _pet.ScreenAway = _locked || _displayOff;
                }
                break;
            case Win32.WM_POWERBROADCAST:
                if (wParam.ToInt64() == Win32.PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
                {
                    var setting = Marshal.PtrToStructure<Win32.POWERBROADCAST_SETTING>(lParam);
                    if (setting.PowerSetting == Win32.GUID_CONSOLE_DISPLAY_STATE)
                    {
                        _displayOff = setting.Data == 0;
                        _pet.ScreenAway = _locked || _displayOff;
                    }
                }
                break;
        }
        return IntPtr.Zero;
    }

    // ------------------------------------------------------------------ mouse

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _strokes.Reset();
        _mouseDown = true;
        _dragging = false;
        _downCursor = ScreenMetrics.CursorDip();
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _pet.Wake();
        var c = ScreenMetrics.CursorDip();
        if (!_mouseDown)
        {
            // only arrives over her opaque pixels (WM_NCHITTEST), so this is the hand on her fur
            if (e.LeftButton == MouseButtonState.Released && e.RightButton == MouseButtonState.Released &&
                _strokes.Add(Environment.TickCount64 / 1000.0, c.X, c.Y))
                _pet.Pet();
            return;
        }
        if (!_dragging && !_pinching && (Math.Abs(c.X - _downCursor.X) > 4 || Math.Abs(c.Y - _downCursor.Y) > 4))
        {
            // right after a tease, pulling sideways on her face pinches her cheek instead of picking her up
            if (Math.Abs(c.X - _downCursor.X) > Math.Abs(c.Y - _downCursor.Y) && _pet.CanPinch(_downCursor))
            {
                _pinching = true;
                _pet.BeginPinch(_downCursor);
            }
            else
            {
                _dragging = true;
                _pet.BeginDrag(_downCursor);
            }
        }
        if (_pinching) _pet.PinchTo(c);
        if (_dragging) _pet.DragTo(c);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_mouseDown) return;
        _mouseDown = false;
        bool wasDragging = _dragging, wasPinching = _pinching;   // ReleaseMouseCapture runs OnLostMouseCapture, which resets them
        _dragging = _pinching = false;
        ReleaseMouseCapture();
        if (wasPinching) _pet.EndPinch();
        else if (wasDragging) _pet.EndDrag();
        else _pet.RaiseClicked();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging) _pet.EndDrag();
        if (_pinching) _pet.EndPinch();
        _mouseDown = _dragging = _pinching = false;
    }

    // ------------------------------------------------------------------ file drop

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        SetDropEffect(e);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        SetDropEffect(e);
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        SetDropEffect(e);
        if (!e.Data.GetDataPresent(HeldChipFormat) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            FilesDropped?.Invoke(paths);
    }

    /// <summary>Marks a drag that came from one of her own held-file chips in the bubble.</summary>
    internal const string HeldChipFormat = "Miri.HeldChip";

    private static void SetDropEffect(DragEventArgs e)
    {
        // she keeps a link; Copy only for sources that don't offer Link. Never Move: the source would delete the file.
        e.Effects = !e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(HeldChipFormat) ? DragDropEffects.None
            : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
            : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }
}
