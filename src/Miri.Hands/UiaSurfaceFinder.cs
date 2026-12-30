using System.Drawing;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using Miri.Core;

namespace Miri.Hands;

/// <summary>
/// Finds a "ledge" under a point with UI Automation: the smallest reasonably large element that contains
/// the point and whose bottom edge is visible (a video player, an image, a panel). Never Miri's own windows.
/// </summary>
public sealed class UiaSurfaceFinder : ISurfaceFinder, IDisposable
{
    private const int MinHeight = 60;        // bottom-edge ledges: panels, players
    private const int MinTopHeight = 24;     // top-edge ledges: toolbars, cards, text boxes
    private const int MaxDocumentDepth = 25; // parents walked when looking for a Document
    private const uint GA_ROOT = 2;
    private static readonly int[] ProbeDown = { 0, 12, 28, 48 };   // physical px below the paws, so a drop just above an edge counts
    private UIA3Automation? _automation;   // created by the first FindAt, on a pool thread (not the UI's STA)
    private int _busy;
    private bool _failureLogged;           // only touched inside the single-flight FindAt
    private readonly uint _ownPid = (uint)Environment.ProcessId;

    /// <summary>
    /// Call off the UI thread. One search at a time: while an earlier one is still stuck in a hung app,
    /// this returns null instead of piling up another.
    /// </summary>
    public ISurface? FindAt(Point paws, int minWidth)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return null;
        try
        {
            var automation = _automation ??= new UIA3Automation();
            foreach (int dy in ProbeDown)
                if (FindAt(automation, paws, new Point(paws.X, paws.Y + dy), minWidth) is { } s) return s;
            return null;
        }
        catch (Exception ex)
        {
            LogFirstFailure(ex);
            return null;   // UIA unavailable: just no ledge
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private ISurface? FindAt(UIA3Automation automation, Point paws, Point p, int minWidth)
    {
        try
        {
            var top = RootWindowAt(p);
            if (top == IntPtr.Zero) return null;
            NativeMethods.GetWindowThreadProcessId(top, out var pid);
            if (pid == _ownPid) return null;
            if (!NativeMethods.GetWindowRect(top, out var wr)) return null;
            var win = Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom);
            long winArea = (long)win.Width * win.Height;

            AutomationElement? el = automation.FromPoint(p);
            var walker = automation.TreeWalkerFactory.GetControlViewWalker();
            for (int depth = 0; el != null && depth < 40; depth++)
            {
                Rectangle r;
                try { r = el.BoundingRectangle; } catch { r = Rectangle.Empty; }
                bool ok = !r.IsEmpty && r.Contains(p) && r.Width >= minWidth &&
                          (long)r.Width * r.Height < winArea * 0.85;          // not the whole window
                // top edge just under the paws and inside the window: stand on it
                if (ok && r.Height >= MinTopHeight && r.Top >= paws.Y - 6 && r.Top <= paws.Y + ProbeDown[^1] + 4 && r.Top >= win.Top + 2)
                {
                    string tn;
                    try { tn = el.Properties.Name.ValueOrDefault ?? ""; } catch { tn = ""; }
                    return new UiaSurface(el, top, tn, automation, topEdge: true);
                }
                if (ok && r.Height >= MinHeight &&
                    r.Bottom > p.Y + 4 &&                              // the ledge is below the paws
                    r.Bottom <= win.Bottom + 2)                              // bottom edge inside the window
                {
                    string name;
                    try { name = el.Properties.Name.ValueOrDefault ?? ""; } catch { name = ""; }
                    return new UiaSurface(el, top, name, automation);
                }
                try { el = walker.GetParent(el); } catch { el = null; }
            }
        }
        catch (Exception ex)
        {
            LogFirstFailure(ex);   // UIA can fail on elevated / dying windows: just no ledge.
        }
        return null;
    }

    /// <summary>RuntimeIds of every Document at or above the element (iframe and outer page). Empty = no content check.
    /// Throws when UIA fails: half a chain could drop her falsely.</summary>
    private static List<int[]> DocumentChain(ITreeWalker walker, AutomationElement el)
    {
        var chain = new List<int[]>();
        AutomationElement? node = el;   // itself too: an iframe's Document can be the ledge
        for (int i = 0; node != null && i <= MaxDocumentDepth; i++, node = walker.GetParent(node))
            if (IsDocument(node) && node.Properties.RuntimeId.ValueOrDefault is { Length: > 0 } id) chain.Add(id);
        return chain;
    }

    private static bool IsDocument(AutomationElement el) => el.Properties.ControlType.ValueOrDefault == ControlType.Document;

    /// <summary>One line per run, so a broken UI Automation shows up in miri-errors.log without flooding it.</summary>
    private void LogFirstFailure(Exception ex)
    {
        if (_failureLogged) return;
        _failureLogged = true;
        Logs.Error("Surface finder (UI Automation) failed, logged once: " + ex);
    }

    public void Dispose()
    {
        // an abandoned FindAt may still be using it: leave it then. Taking the flag also stops later searches.
        if (Interlocked.CompareExchange(ref _busy, 1, 0) == 0) _automation?.Dispose();
    }

    private static IntPtr RootWindowAt(Point p)
    {
        var h = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = p.X, Y = p.Y });
        return h == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetAncestor(h, GA_ROOT);
    }

    private sealed class UiaSurface : ISurface
    {
        private readonly AutomationElement _el;
        private readonly UIA3Automation _automation;
        private ITreeWalker? _walker;      // these two: only SameContent (the ledge poll) touches them
        private List<int[]>? _documents;   // built there, not in FindAt, which has a time budget

        public UiaSurface(AutomationElement el, IntPtr hwnd, string name, UIA3Automation automation, bool topEdge = false)
        {
            TopEdge = topEdge;
            _el = el;
            _automation = automation;
            Hwnd = hwnd;
            Name = name;
        }

        public IntPtr Hwnd { get; }
        public string Name { get; }
        public bool TopEdge { get; }

        public Rectangle? CurrentBounds()
        {
            try
            {
                if (!NativeMethods.IsWindow(Hwnd) || !NativeMethods.IsWindowVisible(Hwnd) || NativeMethods.IsIconic(Hwnd)) return null;
                if (_el.Properties.IsOffscreen.ValueOrDefault) return null;
                var r = _el.BoundingRectangle;
                return r.IsEmpty || r.Width < 40 || r.Height < 40 ? null : r;
            }
            catch (Exception)
            {
                return null;   // element destroyed (page navigated, tab closed)
            }
        }

        /// <summary>Just inside the edge: the middle, or 15 % / 85 % while she covers that herself. Null when another
        /// app's window (a popup or menu) is there, or Miri covers all three.</summary>
        private Point? ProbePoint(Rectangle r)
        {
            int y = TopEdge ? r.Top + 6 : r.Bottom - 6;
            foreach (double f in new[] { 0.5, 0.15, 0.85 })
            {
                var p = new Point(r.Left + (int)(r.Width * f), y);
                var root = RootWindowAt(p);
                if (root == Hwnd) return p;
                NativeMethods.GetWindowThreadProcessId(root, out var pid);
                if (pid != Environment.ProcessId) return null;
            }
            return null;
        }

        public bool? SameContent()
        {
            try
            {
                var walker = _walker ??= _automation.TreeWalkerFactory.GetControlViewWalker();
                var documents = _documents ??= DocumentChain(walker, _el);   // a failed build is retried next time
                if (documents.Count == 0) return null;   // not in a browser
                var r = _el.BoundingRectangle;
                if (r.IsEmpty) return null;
                if (ProbePoint(r) is not { } p) return null;
                AutomationElement? node = _automation.FromPoint(p);
                bool seen = false;   // any Document counts: a child frame (an ad, an embed) may sit under the edge
                for (int i = 0; node != null && i <= MaxDocumentDepth; i++, node = walker.GetParent(node))
                {
                    if (!IsDocument(node)) continue;
                    if (node.Properties.RuntimeId.ValueOrDefault is not { Length: > 0 } id) continue;
                    if (documents.Any(d => d.SequenceEqual(id))) return true;
                    seen = true;
                }
                return seen ? false : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
