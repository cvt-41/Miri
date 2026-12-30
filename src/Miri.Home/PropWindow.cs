using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.App;
using Forms = System.Windows.Forms;

namespace Miri.Home;

internal sealed class PropSprite
{
    private static readonly Dictionary<(string Name, bool Tet, bool Dim, bool Plain), PropSprite> Cache = new();
    private static Dictionary<uint, uint>? _colors;

    /// <summary>Other colours for the everyday sprites.</summary>
    public static Dictionary<uint, uint>? Colors
    {
        set
        {
            _colors = value;
            Cache.Clear();
        }
    }

    public PropSprite(BitmapSource bitmap, uint[] pixels, int w, int h)
    {
        Bitmap = bitmap;
        Pixels = pixels;
        W = w;
        H = h;
    }

    public BitmapSource Bitmap { get; }
    public uint[] Pixels { get; }
    public int W { get; }
    public int H { get; }
    /// <summary>So many pixels on each side lie outside the piece itself.</summary>
    public int Margin { get; init; }

    public bool IsOpaque(int x, int y) =>
        (uint)x < (uint)W && (uint)y < (uint)H && (Pixels[y * W + x] >> 24) != 0;

    /// <param name="plain">In the normal colours, whatever look there is.</param>
    public static PropSprite Load(string name, bool tet = false, bool dim = false, bool plain = false)
    {
        var key = (name, tet, dim, plain);
        if (Cache.TryGetValue(key, out var cached)) return cached;

        string path = Path.Combine(AppContext.BaseDirectory, "assets", "house", name + ".png");
        if (tet)
        {
            string tetPath = Path.Combine(AppContext.BaseDirectory, "assets", "house", "tet", name + ".png");
            if (File.Exists(tetPath)) path = tetPath;
        }

        using var fs = File.OpenRead(path);
        var decoder = new PngBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        BitmapSource src = decoder.Frames[0];
        if (src.Format != PixelFormats.Bgra32)
            src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);

        int w = src.PixelWidth;
        int h = src.PixelHeight;
        var pixels = new uint[w * h];
        src.CopyPixels(pixels, w * 4, 0);

        if (!tet && !plain) Tint.Apply(pixels, _colors);
        if (dim) DimPixels(pixels, tet);

        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        bmp.Freeze();

        var sprite = new PropSprite(bmp, pixels, w, h);
        Cache[key] = sprite;
        return sprite;
    }

    // Night: the drawings blend 25% towards #3E1424 in the Tết room and 28% towards #3E3960 in the everyday one, alpha kept.
    internal static void DimPixels(uint[] pixels, bool tet)
    {
        var (keep, r1, g1, b1) = tet ? (75u, 0x3Eu, 0x14u, 0x24u) : (72u, 0x3Eu, 0x39u, 0x60u);
        for (int i = 0; i < pixels.Length; i++)
        {
            uint p = pixels[i];
            uint a = p & 0xFF000000u;
            if (a == 0) continue;
            uint r = (keep * ((p >> 16) & 0xFF) + (100 - keep) * r1) / 100;
            uint g = (keep * ((p >> 8) & 0xFF) + (100 - keep) * g1) / 100;
            uint b = (keep * (p & 0xFF) + (100 - keep) * b1) / 100;
            pixels[i] = a | (r << 16) | (g << 8) | b;
        }
    }
}

internal sealed class PropWindow : Window
{
    private static readonly int[] WobbleSteps = [-1, 1, -1, 1, 0];
    private static int _openMenuCount;

    private readonly Image _image;
    private PropSprite _sprite;
    private int _baseX;
    private int _baseY;
    private int _scale;
    private int _wobbleOffsetPx;
    private int _wobbleIndex;
    private DispatcherTimer? _wobbleTimer;

    private bool _mouseDown;
    private bool _dragging;
    private bool _menuOpen;
    private POINT _downPx;
    private POINT _lastPx;
    private Forms.ContextMenuStrip? _menu;
    private Forms.ToolStripMenuItem? _putAwayItem;

    public static bool AnyMenuOpen => Volatile.Read(ref _openMenuCount) > 0;
    public bool Locked { get; set; }
    public bool Dragging => _dragging;

    public PropWindow(PropState state, PropSprite sprite, int scale)
    {
        State = state;
        _sprite = sprite;
        _scale = Math.Max(1, scale);
        _baseX = (int)Math.Round(state.X);
        _baseY = (int)Math.Round(state.Y);

        Title = "Miri's House prop";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        MinWidth = 0;
        MinHeight = 0;

        _image = new Image
        {
            Source = sprite.Bitmap,
            Stretch = Stretch.Fill,
            UseLayoutRounding = false,
            SnapsToDevicePixels = false,
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Content = _image;

        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi <= 0) dpi = 1;
        Left = -10000;
        Top = -10000;
        Width = sprite.W * _scale / dpi;
        Height = sprite.H * _scale / dpi;
    }

    public PropState State { get; }
    public PropSprite CurrentSprite => _sprite;
    /// <summary>Where the mouse went down last, in art pixels from the left.</summary>
    public double ClickX => (_downPx.X - _baseX - _wobbleOffsetPx) / (double)_scale;
    public IntPtr Handle { get; private set; }

    public event Action<PropWindow>? Clicked;
    public event Action<PropWindow>? DragStarted;
    public event Action<PropWindow, int, int>? Dragged;
    public event Action<PropWindow>? DragEnded;
    public event Action<PropWindow>? PutAwayRequested;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        long ex = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
        DesktopLayer.KeepInPeek(Handle);
        ApplyBounds();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        ApplyBounds();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyBounds();
    }

    protected override void OnClosed(EventArgs e)
    {
        _wobbleTimer?.Stop();
        _wobbleTimer = null;
        if (_menuOpen)
        {
            _menuOpen = false;
            Interlocked.Decrement(ref _openMenuCount);
        }
        _menu?.Dispose();
        _menu = null;
        Handle = IntPtr.Zero;
        base.OnClosed(e);
    }

    public void SetPosition(int x, int y, int scale)
    {
        scale = Math.Max(1, scale);
        if (x == _baseX && y == _baseY && scale == _scale) return;
        _baseX = x;
        _baseY = y;
        _scale = scale;
        ApplyBounds();
    }

    public void UpdateSprite(PropSprite sprite)
    {
        bool sizeChanged = sprite.W != _sprite.W || sprite.H != _sprite.H;
        _sprite = sprite;
        _image.Source = sprite.Bitmap;
        if (sizeChanged) ApplyBounds();
    }

    public void SetBitmapOverride(BitmapSource? bitmap) =>
        _image.Source = bitmap ?? _sprite.Bitmap;

    public void Wobble()
    {
        _wobbleIndex = 0;
        _wobbleOffsetPx = WobbleSteps[0] * _scale;
        ApplyBounds();

        if (_wobbleTimer == null)
        {
            _wobbleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(65) };
            _wobbleTimer.Tick += OnWobbleTick;
        }
        _wobbleTimer.Start();
    }

    private void OnWobbleTick(object? sender, EventArgs e)
    {
        _wobbleIndex++;
        if (_wobbleIndex >= WobbleSteps.Length)
        {
            _wobbleTimer?.Stop();
            _wobbleOffsetPx = 0;
            ApplyBounds();
            return;
        }
        _wobbleOffsetPx = WobbleSteps[_wobbleIndex] * _scale;
        ApplyBounds();
    }

    private void ApplyBounds()
    {
        if (Handle == IntPtr.Zero) return;
        SetWindowPos(
            Handle,
            IntPtr.Zero,
            _baseX + _wobbleOffsetPx - _sprite.Margin * _scale,
            _baseY - _sprite.Margin * _scale,
            _sprite.W * _scale,
            _sprite.H * _scale,
            SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                handled = true;
                return new IntPtr(MA_NOACTIVATE);

            case WM_NCHITTEST:
            {
                long lp = lParam.ToInt64();
                int sx = unchecked((short)(lp & 0xFFFF));
                int sy = unchecked((short)((lp >> 16) & 0xFFFF));
                int dx = sx - (_baseX + _wobbleOffsetPx - _sprite.Margin * _scale);
                int dy = sy - (_baseY - _sprite.Margin * _scale);
                if (dx < 0 || dy < 0 || dx >= _sprite.W * _scale || dy >= _sprite.H * _scale ||
                    !_sprite.IsOpaque(dx / _scale, dy / _scale))
                {
                    handled = true;
                    return new IntPtr(HTTRANSPARENT);
                }
                break;
            }
        }
        return IntPtr.Zero;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        GetCursorPos(out _downPx);
        _lastPx = _downPx;
        _mouseDown = true;
        _dragging = false;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_mouseDown) return;

        GetCursorPos(out var pt);
        if (!_dragging)
        {
            if (Locked && State.Kind != "yarn") return;
            if (Math.Abs(pt.X - _downPx.X) <= 4 && Math.Abs(pt.Y - _downPx.Y) <= 4) return;
            _dragging = true;
            DragStarted?.Invoke(this);
        }

        int dx = pt.X - _lastPx.X;
        int dy = pt.Y - _lastPx.Y;
        _lastPx = pt;
        if (dx != 0 || dy != 0) Dragged?.Invoke(this, dx, dy);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_mouseDown) return;

        // Reset before ReleaseMouseCapture so OnLostMouseCapture does not raise DragEnded a second time.
        bool wasDragging = _dragging;
        _mouseDown = false;
        _dragging = false;
        ReleaseMouseCapture();

        if (wasDragging) DragEnded?.Invoke(this);
        else Clicked?.Invoke(this);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        bool wasDragging = _dragging;
        _mouseDown = false;
        _dragging = false;
        if (wasDragging) DragEnded?.Invoke(this);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        e.Handled = true;

        if (_menu == null)
        {
            _menu = new Forms.ContextMenuStrip { ShowImageMargin = false };
            _putAwayItem = new Forms.ToolStripMenuItem("Put away", null, (_, _) => Dispatcher.BeginInvoke(() => { if (!Locked) PutAwayRequested?.Invoke(this); }));
            _menu.Items.Add(_putAwayItem);
            _menu.Opened += (_, _) => { if (!_menuOpen) { _menuOpen = true; Interlocked.Increment(ref _openMenuCount); } };
            _menu.Closed += (_, _) => { if (_menuOpen) { _menuOpen = false; Interlocked.Decrement(ref _openMenuCount); } };
        }

        if (_putAwayItem != null) _putAwayItem.Enabled = !Locked;
        GetCursorPos(out var pt);
        _menu.Show(pt.X, pt.Y);
        SetForegroundWindow(_menu.Handle);   // or it stays open when the user clicks in another app
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int HTTRANSPARENT = -1;
    private const int MA_NOACTIVATE = 3;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr h);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

internal sealed class OverlayWindow : Window
{
    private readonly Image _image;
    private BitmapSource _bitmap;
    private int _x;
    private int _y;
    private int _scale;

    public OverlayWindow(BitmapSource bitmap, int x, int y, int scale)
    {
        _bitmap = bitmap;
        _x = x;
        _y = y;
        _scale = Math.Max(1, scale);

        Title = "Miri's House overlay";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
        MinWidth = 0;
        MinHeight = 0;

        _image = new Image
        {
            Source = bitmap,
            Stretch = Stretch.Fill,
            UseLayoutRounding = false,
            SnapsToDevicePixels = false,
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Content = _image;

        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi <= 0) dpi = 1;
        Left = -10000;
        Top = -10000;
        Width = bitmap.PixelWidth * _scale / dpi;
        Height = bitmap.PixelHeight * _scale / dpi;
    }

    public IntPtr Handle { get; private set; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        long ex = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT));
        HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
        DesktopLayer.KeepInPeek(Handle);
        ApplyBounds();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        ApplyBounds();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyBounds();
    }

    protected override void OnClosed(EventArgs e)
    {
        Handle = IntPtr.Zero;
        base.OnClosed(e);
    }

    public void SetPosition(int x, int y, int scale)
    {
        scale = Math.Max(1, scale);
        if (x == _x && y == _y && scale == _scale) return;
        _x = x;
        _y = y;
        _scale = scale;
        ApplyBounds();
    }

    public void SetBitmap(BitmapSource bitmap)
    {
        if (ReferenceEquals(_bitmap, bitmap)) return;
        bool sizeChanged = bitmap.PixelWidth != _bitmap.PixelWidth || bitmap.PixelHeight != _bitmap.PixelHeight;
        _bitmap = bitmap;
        _image.Source = bitmap;
        if (sizeChanged) ApplyBounds();
    }

    private void ApplyBounds()
    {
        if (Handle == IntPtr.Zero) return;
        SetWindowPos(Handle, IntPtr.Zero, _x, _y, _bitmap.PixelWidth * _scale, _bitmap.PixelHeight * _scale, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(MA_NOACTIVATE); }
        if (msg == WM_NCHITTEST) { handled = true; return new IntPtr(HTTRANSPARENT); }
        return IntPtr.Zero;
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x00000020L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int HTTRANSPARENT = -1;
    private const int MA_NOACTIVATE = 3;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

internal static class OverlayArt
{
    private static readonly BitmapSource NormalGlow = BuildGlow(255, 224, 138, [(62, 22), (46, 30), (30, 40)]);
    private static readonly BitmapSource TetGlow = BuildGlow(255, 150, 80, [(62, 24), (46, 32), (30, 42)], stacked: false);
    private static readonly BitmapSource HaloA = LanternHalo(n => n % 2 == 0);
    private static readonly BitmapSource HaloB = LanternHalo(n => n % 2 != 0);
    private static readonly BitmapSource KumquatDay = BuildKumquat(dim: false);
    private static readonly BitmapSource KumquatNight = BuildKumquat(dim: true);
    private static readonly BitmapSource PinkPetal = BuildPetal(pink: true);
    private static readonly BitmapSource GoldPetal = BuildPetal(pink: false);

    public static BitmapSource LampGlow(bool tet) => tet ? TetGlow : NormalGlow;
    public static BitmapSource LanternHalo(int phase) => (phase & 1) == 0 ? HaloA : HaloB;
    public static BitmapSource Kumquat(bool dim) => dim ? KumquatNight : KumquatDay;
    public static BitmapSource Petal(bool pink) => pink ? PinkPetal : GoldPetal;

    private static BitmapSource BuildGlow(int cr, int cg, int cb, (int R, int A)[] rings, bool stacked = true)
    {
        const int size = 125;
        const int center = 62;
        var pixels = new uint[size * size];

        for (int y = 0; y < size; y++)
        {
            int dy = y - center;
            for (int x = 0; x < size; x++)
            {
                int dx = x - center;
                int d2 = dx * dx + dy * dy;

                double da = 0, dr = 0, dg = 0, db = 0;
                foreach (var (r, a) in rings)
                {
                    if (d2 > r * r) continue;
                    if (!stacked) da = dr = dg = db = 0;   // draw_tet.py's inner rings replace the outer ones
                    double sa = a / 255.0;
                    double inv = 1.0 - sa;
                    dr = (cr / 255.0) * sa + dr * inv;
                    dg = (cg / 255.0) * sa + dg * inv;
                    db = (cb / 255.0) * sa + db * inv;
                    da = sa + da * inv;
                }

                if (da <= 0) continue;
                uint pa = (uint)Math.Clamp((int)Math.Round(da * 255), 0, 255);
                uint pr = (uint)Math.Clamp((int)Math.Round(dr * 255), 0, 255);
                uint pg = (uint)Math.Clamp((int)Math.Round(dg * 255), 0, 255);
                uint pb = (uint)Math.Clamp((int)Math.Round(db * 255), 0, 255);
                pixels[y * size + x] = (pa << 24) | (pr << 16) | (pg << 8) | pb;
            }
        }

        var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        bmp.Freeze();
        return bmp;
    }

    // Matches draw_tet.py scene(): discs centered at x=8+17n, y=8, radius=11, RGB(255,150,80), alpha=34.
    public static BitmapSource LanternHalo(Func<int, bool> lit)
    {
        const int w = 159; // local art x in [-3, 155]
        const int h = 23;  // local art y in [-3, 19]
        const int r = 11;
        const int r2 = r * r;
        const uint col = (34u << 24) | (34u << 16) | (20u << 8) | 11u;

        var pixels = new uint[w * h];
        for (int n = 0, lx = 8; lx < 150; n++, lx += 17)
        {
            if (!lit(n)) continue;
            int cx = lx + 3;
            const int cy = 8 + 3;
            for (int y = Math.Max(0, cy - r); y <= Math.Min(h - 1, cy + r); y++)
            {
                int dy = y - cy;
                for (int x = Math.Max(0, cx - r); x <= Math.Min(w - 1, cx + r); x++)
                {
                    int dx = x - cx;
                    if (dx * dx + dy * dy <= r2) pixels[y * w + x] = col;
                }
            }
        }

        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
        bmp.Freeze();
        return bmp;
    }

    // Matches kumquat() in draw_tet.py: 4x4 outline, 3x3 orange, top-left highlight.
    private static BitmapSource BuildKumquat(bool dim)
    {
        const uint o = 0xFF5A5E6Bu, f = 0xFFFF9A2Eu, hi = 0xFFFFEFA8u;
        uint[] px =
        [
            hi, f, f, o,
            f,  f, f, o,
            f,  f, f, o,
            o,  o, o, o,
        ];
        if (dim) PropSprite.DimPixels(px, tet: true);
        var bmp = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, px, 16);
        bmp.Freeze();
        return bmp;
    }

    private static BitmapSource BuildPetal(bool pink)
    {
        uint main = pink ? 0xFFFFB8CBu : 0xFFFFD84Au;
        uint shade = pink ? 0xFFE8799Au : 0xFFF2B632u;
        uint[] px = [main, main, main, shade];
        var bmp = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, px, 8);
        bmp.Freeze();
        return bmp;
    }
}

internal sealed class WishWindow : Window
{
    private static readonly SolidColorBrush TextDark = CreateBrush(0x3A, 0x3D, 0x47);

    private readonly PixelPanel _panel;
    private double _anchorX;
    private double _anchorY;
    private double _anchorW;
    private double _anchorH;
    private Room _room;

    public WishWindow(string wish, double anchorX, double anchorY, double anchorW, double anchorH, Room room)
    {
        _anchorX = anchorX;
        _anchorY = anchorY;
        _anchorW = anchorW;
        _anchorH = anchorH;
        _room = room;

        Title = "Miri's House wish";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _panel = new PixelPanel
        {
            Pixel = 3,
            Padding = new Thickness(10, 8, 8, 8),
            TailX = 40,
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = wish,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 260,
                FontFamily = new FontFamily("Cascadia Mono, Consolas, Segoe UI"),
                FontSize = 13,
                LineHeight = 18,
                Foreground = TextDark,
                IsHitTestVisible = false,
            },
        };
        Content = _panel;

        Left = -10000;
        Top = -10000;
        SizeChanged += (_, _) => Reposition();
    }

    public IntPtr Handle { get; private set; }

    public void UpdateAnchor(double x, double y, double w, double h, Room room)
    {
        _anchorX = x;
        _anchorY = y;
        _anchorW = w;
        _anchorH = h;
        _room = room;
        Reposition();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        long ex = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT));
        HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
        DesktopLayer.KeepInPeek(Handle);
        Reposition();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Reposition();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Reposition();
    }

    protected override void OnClosed(EventArgs e)
    {
        Handle = IntPtr.Zero;
        base.OnClosed(e);
    }

    private void Reposition()
    {
        if (Handle == IntPtr.Zero) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        double dpiX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double dpiY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        double wDip = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
        double hDip = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
        if (wDip <= 0 || hDip <= 0)
        {
            _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            wDip = _panel.DesiredSize.Width;
            hDip = _panel.DesiredSize.Height;
        }
        if (wDip <= 0 || hDip <= 0) return;

        int wPx = (int)Math.Ceiling(wDip * dpiX);
        int hPx = (int)Math.Ceiling(hDip * dpiY);
        int padPx = (int)Math.Ceiling(4 * dpiX);
        int gapPx = (int)Math.Round(2 * dpiY);

        double centerPx = _anchorX + _anchorW / 2.0;
        int leftPx = Math.Clamp((int)Math.Round(centerPx - wPx / 2.0), padPx, Math.Max(padPx, _room.W - wPx - padPx));
        int abovePx = (int)Math.Round(_anchorY) - hPx - gapPx;
        int belowPx = (int)Math.Round(_anchorY + _anchorH) + gapPx;

        bool fitsAbove = abovePx >= padPx;
        bool fitsBelow = belowPx + hPx <= _room.Floor - padPx;
        bool tailOnTop = !fitsAbove && fitsBelow;
        int topPx = Math.Clamp(tailOnTop ? belowPx : abovePx, padPx, Math.Max(padPx, _room.Floor - hPx - padPx));

        _panel.TailOnTop = tailOnTop;
        _panel.TailX = (centerPx - leftPx) / dpiX;

        SetWindowPos(Handle, IntPtr.Zero, leftPx, topPx, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(MA_NOACTIVATE); }
        if (msg == WM_NCHITTEST) { handled = true; return new IntPtr(HTTRANSPARENT); }
        return IntPtr.Zero;
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x00000020L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int HTTRANSPARENT = -1;
    private const int MA_NOACTIVATE = 3;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
