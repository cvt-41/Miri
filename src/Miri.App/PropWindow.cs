using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.Pet;

namespace Miri.App;

/// <summary>Short-lived click-through overlay window that plays a seasonal pixel prop (carp or fireworks) via WPF animations.</summary>
internal sealed class PropWindow : Window
{
    private const int Scale = 3;
    private readonly Canvas _canvas = new() { ClipToBounds = true };
    private Storyboard? _storyboard;
    private Image? _looseImg;
    private DispatcherTimer? _slideTimer;
    private (double X, double FromY, double ToY, long StartMs, double DurationMs, bool Fall) _slide;
    private (int X, int Y)? _lastPx;
    private bool _closed;

    public PropWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        IsHitTestVisible = false;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Content = _canvas;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32.AddExStyle(new WindowInteropHelper(this).Handle,
            Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _slideTimer?.Stop();
        StopStoryboard();
        base.OnClosed(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _lastPx = null;
    }

    public void CloseSafe()
    {
        if (_closed) return;
        _closed = true;
        _slideTimer?.Stop();
        StopStoryboard();
        try { Close(); } catch (Exception) { }
    }

    /// <summary>Shows a single loose picture scaled in physical pixels like the pet.</summary>
    public void StartLoose(BitmapSource frame, int pixelScale, double xPx, double yPx)
    {
        if (_closed) return;
        double w = ScreenMetrics.ToDip(frame.PixelWidth * pixelScale);
        double h = ScreenMetrics.ToDip(frame.PixelHeight * pixelScale);
        _canvas.Children.Clear();
        _looseImg = MakeImage(w, h, frame);
        Canvas.SetLeft(_looseImg, 0);
        Canvas.SetTop(_looseImg, 0);
        _canvas.Children.Add(_looseImg);
        Width = w;
        Height = h;
        Left = ScreenMetrics.ToDip(xPx);
        Top = ScreenMetrics.ToDip(yPx);
        Show();
        SetPosPx(xPx, yPx);
    }

    /// <summary>Swaps the picture shown by a loose prop window.</summary>
    public void SetLooseFrame(BitmapSource frame, int pixelScale)
    {
        if (_looseImg == null || _closed) return;
        double w = ScreenMetrics.ToDip(frame.PixelWidth * pixelScale);
        double h = ScreenMetrics.ToDip(frame.PixelHeight * pixelScale);
        _looseImg.Source = frame;
        if (Math.Abs(Width - w) > 0.01 || Math.Abs(Height - h) > 0.01)
        {
            Width = _looseImg.Width = w;
            Height = _looseImg.Height = h;
        }
    }

    /// <summary>Moves the loose prop window immediately to physical coordinates.</summary>
    public void MovePx(double xPx, double yPx)
    {
        _slideTimer?.Stop();
        SetPosPx(xPx, yPx);
    }

    /// <summary>In front of the other topmost windows: the cat's own would cover what it carries.</summary>
    public void Raise()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    /// <summary>Slides the loose prop window vertically between physical Y coordinates.</summary>
    public void SlideY(double xPx, double fromYPx, double toYPx, double seconds, bool fall)
    {
        if (_closed) return;
        _slideTimer?.Stop();
        _slide = (xPx, fromYPx, toYPx, Environment.TickCount64, Math.Max(1, seconds * 1000), fall);
        SetPosPx(xPx, fromYPx);
        if (_slideTimer == null)
        {
            _slideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _slideTimer.Tick += (_, _) =>
            {
                double t = Math.Clamp((Environment.TickCount64 - _slide.StartMs) / _slide.DurationMs, 0, 1);
                double eased = _slide.Fall ? t * t : 1 - (1 - t) * (1 - t);
                SetPosPx(_slide.X, _slide.FromY + (_slide.ToY - _slide.FromY) * eased);
                if (t >= 1) _slideTimer.Stop();
            };
        }
        _slideTimer.Start();
    }

    private void SetPosPx(double xPx, double yPx)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            Left = ScreenMetrics.ToDip(xPx);
            Top = ScreenMetrics.ToDip(yPx);
            return;
        }
        var px = (X: (int)Math.Round(xPx, MidpointRounding.AwayFromZero), Y: (int)Math.Round(yPx, MidpointRounding.AwayFromZero));
        if (px == _lastPx) return;
        if (Win32.SetWindowPos(hwnd, IntPtr.Zero, px.X, px.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE))
            _lastPx = px;
    }

    public void StartCarp(Rect petBounds)
    {
        var frames = TetArt.Prop("Carp");
        var durations = TetArt.PropDurationsMs("Carp");
        if (frames.Count == 0) { CloseSafe(); return; }

        double w = frames[0].Width * Scale;
        double h = frames[0].Height * Scale;
        const double drift = 18;
        var work = ScreenMetrics.WorkAreaDip();

        double startX = petBounds.Right + 6 + w + drift <= work.Right
            ? petBounds.Right + 6
            : petBounds.Left - 6 - w;
        startX = Math.Clamp(startX, work.Left + drift, Math.Max(work.Left + drift, work.Right - w - drift));
        double startY = Math.Clamp(petBounds.Top + (petBounds.Height - h) / 2, work.Top, Math.Max(work.Top, work.Bottom - h));
        double top = Math.Min(0, work.Top);

        Left = startX - drift;
        Top = top;
        Width = w + 2 * drift;
        Height = Math.Max(h, startY + h - top);

        var img = MakeImage(w, h, frames[0].Bitmap);
        double imgTop = startY - top;
        Canvas.SetLeft(img, drift);
        Canvas.SetTop(img, imgTop);
        _canvas.Children.Add(img);

        var duration = TimeSpan.FromSeconds(6);
        var sb = new Storyboard { Duration = duration };
        Timeline.SetDesiredFrameRate(sb, 30);

        var frameAnim = BuildFrameAnim(frames, durations, loop: true);
        Storyboard.SetTarget(frameAnim, img);
        Storyboard.SetTargetProperty(frameAnim, new PropertyPath(Image.SourceProperty));
        sb.Children.Add(frameAnim);

        var rise = new DoubleAnimation(imgTop, -h, duration);
        Storyboard.SetTarget(rise, img);
        Storyboard.SetTargetProperty(rise, new PropertyPath(Canvas.TopProperty));
        sb.Children.Add(rise);

        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        ease.Freeze();
        var sway = new DoubleAnimationUsingKeyFrames();
        sway.KeyFrames.Add(new EasingDoubleKeyFrame(drift, KeyTime.FromTimeSpan(TimeSpan.Zero), ease));
        sway.KeyFrames.Add(new EasingDoubleKeyFrame(2 * drift, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.5)), ease));
        sway.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(3.0)), ease));
        sway.KeyFrames.Add(new EasingDoubleKeyFrame(2 * drift, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4.5)), ease));
        sway.KeyFrames.Add(new EasingDoubleKeyFrame(drift, KeyTime.FromTimeSpan(duration), ease));
        Storyboard.SetTarget(sway, img);
        Storyboard.SetTargetProperty(sway, new PropertyPath(Canvas.LeftProperty));
        sb.Children.Add(sway);

        Begin(sb);
    }

    public void StartFireworks(Rect petBounds)
    {
        var frames = TetArt.Prop("Firework");
        var durations = TetArt.PropDurationsMs("Firework");
        if (frames.Count == 0) { CloseSafe(); return; }

        double bw = frames[0].Width * Scale;
        double bh = frames[0].Height * Scale;
        var work = ScreenMetrics.WorkAreaDip();
        double w = Math.Min(420, work.Width);
        double h = Math.Min(260, work.Height);

        Left = Math.Clamp(petBounds.Left + petBounds.Width / 2 - w / 2, work.Left, Math.Max(work.Left, work.Right - w));
        Top = Math.Clamp(petBounds.Top - h - 12, work.Top, Math.Max(work.Top, work.Bottom - h));
        Width = w;
        Height = h;

        var sb = new Storyboard { Duration = TimeSpan.FromSeconds(8) };
        Timeline.SetDesiredFrameRate(sb, 30);

        (double Rx, double Ry, double At)[] bursts =
        [
            (0.18, 0.55, 0.15),
            (0.76, 0.30, 1.05),
            (0.48, 0.16, 2.00),
            (0.84, 0.65, 2.95),
            (0.24, 0.22, 4.05),
            (0.62, 0.58, 5.15),
            (0.42, 0.34, 6.40),
        ];

        double maxX = Math.Max(0, w - bw);
        double maxY = Math.Max(0, h - bh);
        foreach (var (rx, ry, at) in bursts)
        {
            var img = MakeImage(bw, bh, source: null);
            Canvas.SetLeft(img, rx * maxX);
            Canvas.SetTop(img, ry * maxY);
            _canvas.Children.Add(img);

            var anim = BuildFrameAnim(frames, durations, loop: false, TimeSpan.FromSeconds(at));
            Storyboard.SetTarget(anim, img);
            Storyboard.SetTargetProperty(anim, new PropertyPath(Image.SourceProperty));
            sb.Children.Add(anim);
        }

        Begin(sb);
    }

    private void Begin(Storyboard sb)
    {
        _storyboard = sb;
        sb.Completed += (_, _) => CloseSafe();
        Show();
        sb.Begin(this, isControllable: true);
    }

    private void StopStoryboard()
    {
        try { _storyboard?.Stop(this); } catch (Exception) { }
        _storyboard = null;
    }

    private static Image MakeImage(double width, double height, ImageSource? source)
    {
        var img = new Image
        {
            Width = width,
            Height = height,
            Source = source,
            Stretch = Stretch.Fill,
            SnapsToDevicePixels = true,
            IsHitTestVisible = false,
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        return img;
    }

    private static ObjectAnimationUsingKeyFrames BuildFrameAnim(
        IReadOnlyList<SpriteFrame> frames, IReadOnlyList<int> durations, bool loop, TimeSpan? beginTime = null)
    {
        var anim = new ObjectAnimationUsingKeyFrames();
        int t = 0;
        for (int i = 0; i < frames.Count; i++)
        {
            anim.KeyFrames.Add(new DiscreteObjectKeyFrame(frames[i].Bitmap, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t))));
            t += i < durations.Count && durations[i] > 0 ? durations[i] : 200;
        }
        anim.Duration = TimeSpan.FromMilliseconds(Math.Max(1, t));
        if (loop) anim.RepeatBehavior = RepeatBehavior.Forever;
        else
        {
            anim.FillBehavior = FillBehavior.Stop;
            anim.BeginTime = beginTime;
        }
        return anim;
    }
}
