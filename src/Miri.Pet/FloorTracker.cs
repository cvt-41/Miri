using System.Text;
using System.Windows;
using static Miri.Pet.NativeMethods;

namespace Miri.Pet;

/// <summary>
/// A horizontal surface the kitten can stand on (DIPs). Hwnd == 0 is the taskbar edge.
/// Key 0 = a window's title bar; Key &gt; 0 = a ledge inside an app (e.g. the bottom of a video player).
/// </summary>
public readonly record struct Floor(IntPtr Hwnd, double Y, double Left, double Right, long Key = 0)
{
    public bool IsLedge => Key != 0;

    public bool Covers(double x) => x >= Left && x <= Right;
}

/// <summary>
/// Collects floors: the top edge of the work area (= top of the taskbar) plus the visible part of the
/// top edge of every visible top-level window title bar, ordered by Z (occluded spans removed).
/// </summary>
internal sealed class FloorTracker
{
    private static readonly HashSet<string> SkipClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
        "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
    };

    private static readonly int RectSize = System.Runtime.InteropServices.Marshal.SizeOf<RECT>();

    private readonly uint _ownPid = (uint)Environment.ProcessId;

    // UI-thread-only scratch state for Refresh/Consider/ClassName (never touched by the background ledge poll).
    private readonly List<Rect> _above = new();
    private readonly StringBuilder _classNameBuf = new(256);
    private readonly EnumWindowsProc _enumCallback;
    private Rect _passWork;
    private double _passPetHeight;
    private List<Floor>? _passFloors;

    public FloorTracker() => _enumCallback = EnumWindow;

    public IReadOnlyList<Floor> Floors { get; private set; } = Array.Empty<Floor>();

    // ---- content ledge (one at a time): set when the kitten is dropped on something like a video player
    // Immutable and swapped whole: the background poll publishes bounds, only the UI thread sets or clears the ledge.
    private sealed record LedgeSnapshot(Miri.Core.ISurface S, long Key, Rect? RectDip, int NullPolls = 0, int Polls = 0, int ContentMisses = 0);
    private LedgeSnapshot? _ledge;
    private CancellationTokenSource? _ledgeCts;

    public bool HasLedge => Volatile.Read(ref _ledge) != null;
    /// <summary>Key of the current ledge's floor, 0 without one.</summary>
    public long LedgeKey => Volatile.Read(ref _ledge)?.Key ?? 0;

    /// <summary>UI thread only. <paramref name="first"/> = bounds already read off the UI thread, so she can land before the first poll.</summary>
    public void SetLedge(Miri.Core.ISurface surface, System.Drawing.Rectangle? first)
    {
        ClearLedge();
        long key = DateTime.UtcNow.Ticks;
        Volatile.Write(ref _ledge, new LedgeSnapshot(surface, key, ToLedgeRect(surface, first)));
        var cts = _ledgeCts = new CancellationTokenSource();
        var token = cts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try { await Task.Delay(250, token).ConfigureAwait(false); } catch { break; }
                PollLedgeOnce(surface, key);
            }
        });
    }

    /// <summary>UI thread only.</summary>
    public void ClearLedge()
    {
        var cts = _ledgeCts;
        _ledgeCts = null;
        if (cts != null)
        {
            try { cts.Cancel(); } finally { cts.Dispose(); }
        }
        Volatile.Write(ref _ledge, null);
    }

    /// <summary>Reads the surface's live bounds (background thread). A ledge cleared or replaced meanwhile is left alone.</summary>
    private void PollLedgeOnce(Miri.Core.ISurface s, long key)
    {
        var rect = ToLedgeRect(s, s.CurrentBounds());
        var current = Volatile.Read(ref _ledge);
        if (current?.Key != key) return;
        int polls = current.Polls + 1;
        bool? same = polls % 4 == 0 ? s.SameContent() : null;   // ~1 Hz
        int misses = LedgeRules.NextContentMisses(same, current.ContentMisses);
        bool gone = LedgeRules.ContentGone(misses);   // another tab or page under her: like a closed tab
        if (gone) rect = null;
        int nulls = rect == null ? current.NullPolls + 1 : 0;
        bool alive = IsWindow(s.Hwnd) && IsWindowVisible(s.Hwnd) && !IsIconic(s.Hwnd);   // closed or minimized: drop at once
        if (!gone && rect == null && LedgeRules.KeepStaleRect(alive, nulls)) rect = current.RectDip;
        var next = current with { RectDip = rect, NullPolls = nulls, Polls = polls, ContentMisses = misses };
        Interlocked.CompareExchange(ref _ledge, next, current);
    }

    /// <summary>The surface's bounds in DIPs, or null when it is gone or hidden behind another window.</summary>
    private Rect? ToLedgeRect(Miri.Core.ISurface s, System.Drawing.Rectangle? bounds)
    {
        if (bounds is not { } r || !Visible(s, r)) return null;
        double k = ScreenMetrics.Scale;
        return new Rect(r.Left / k, r.Top / k, r.Width / k, r.Height / k);
    }

    /// <summary>Sample points just above the ledge must mostly belong to the ledge's window (Miri's own windows are ignored).</summary>
    private bool Visible(Miri.Core.ISurface s, System.Drawing.Rectangle r)
    {
        IntPtr owner = s.Hwnd;
        int y = s.TopEdge ? r.Top + 6 : r.Bottom - 6, mine = 0, other = 0;
        foreach (double f in new[] { 0.15, 0.5, 0.85 })
        {
            int x = r.Left + (int)(r.Width * f);
            var h = WindowFromPoint(new POINT { X = x, Y = y });
            var root = h == IntPtr.Zero ? IntPtr.Zero : GetAncestor(h, GA_ROOT);
            if (root == owner) { mine++; continue; }
            GetWindowThreadProcessId(root, out var pid);
            if (pid == _ownPid) continue;   // the kitten / bubble itself
            other++;
        }
        return mine > 0 && other <= 1;
    }
    public Rect WorkArea { get; private set; }

    /// <param name="petHeight">Kitten height in DIPs (floors without head room are skipped).</param>
    public void Refresh(double petHeight)
    {
        var work = ScreenMetrics.WorkAreaDip();
        WorkArea = work;
        var floors = new List<Floor> { new(IntPtr.Zero, work.Bottom, work.Left, work.Right) };
        _above.Clear();
        _passWork = work;
        _passPetHeight = petHeight;
        _passFloors = floors;

        try
        {
            EnumWindows(_enumCallback, IntPtr.Zero);
        }
        catch { /* keep at least the taskbar floor */ }
        finally
        {
            _passFloors = null;
        }

        // the content ledge goes first so it wins over a title bar at the same spot
        if (Volatile.Read(ref _ledge) is { RectDip: { } lr } ledge)
        {
            double l = Math.Max(lr.Left + 4, work.Left), rr = Math.Min(lr.Right - 4, work.Right);
            double y = ledge.S.TopEdge ? lr.Top : lr.Bottom;
            if (rr - l >= 40 && y - petHeight >= work.Top - 1 && LedgeRules.UsableLedgeY(y, work.Bottom))
                floors.Insert(0, new Floor(ledge.S.Hwnd, y, l, rr, ledge.Key));   // y unrounded: an exact physical-pixel edge
        }

        Floors = floors;
    }

    private void Consider(IntPtr h, Rect work, double petHeight, List<Floor> floors, List<Rect> above)
    {
        if (!IsWindowVisible(h) || IsIconic(h)) return;
        if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return;
        GetWindowThreadProcessId(h, out var pid);
        if (pid == _ownPid) return;

        if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, RectSize) != 0)
            GetWindowRect(h, out r);
        if (r.Right - r.Left <= 0 || r.Bottom - r.Top <= 0) return;
        var rect = new Rect(r.Left / ScreenMetrics.Scale, r.Top / ScreenMetrics.Scale,
                            (r.Right - r.Left) / ScreenMetrics.Scale, (r.Bottom - r.Top) / ScreenMetrics.Scale);

        long style = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
        long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
        bool isFloorCandidate =
            (style & WS_CAPTION) == WS_CAPTION &&
            (ex & WS_EX_TOOLWINDOW) == 0 &&
            GetWindowTextLength(h) > 0 &&
            !IsZoomed(h) &&
            !SkipClasses.Contains(ClassName(h)) &&
            rect.Width >= 160;

        if (isFloorCandidate)
        {
            double y = rect.Top;   // not rounded in DIPs: at 125 % that would miss the physical edge by a pixel
            if (y - petHeight >= work.Top && y < work.Bottom - 8)
            {
                var spans = new List<(double L, double R)> { (Math.Max(rect.Left + 6, work.Left), Math.Min(rect.Right - 6, work.Right)) };
                foreach (var a in above)
                {
                    // a window above hides the edge if it covers the strip just above / at the edge
                    if (a.Top < y + 2 && a.Bottom > y - 6)
                        spans = Subtract(spans, a.Left, a.Right);
                    if (spans.Count == 0) break;
                }
                foreach (var (l, rr) in spans)
                    if (rr - l >= 40) floors.Add(new Floor(h, y, l, rr));
            }
        }

        above.Add(rect);
    }

    private static List<(double L, double R)> Subtract(List<(double L, double R)> spans, double l, double r)
    {
        var res = new List<(double, double)>();
        foreach (var (a, b) in spans)
        {
            if (r <= a || l >= b) { res.Add((a, b)); continue; }
            if (l > a) res.Add((a, l));
            if (r < b) res.Add((r, b));
        }
        return res;
    }

    private bool EnumWindow(IntPtr h, IntPtr _)
    {
        try { Consider(h, _passWork, _passPetHeight, _passFloors!, _above); } catch { }
        return true;
    }

    private string ClassName(IntPtr h)
    {
        _classNameBuf.Clear();
        GetClassName(h, _classNameBuf, _classNameBuf.Capacity);
        return _classNameBuf.ToString();
    }
}
