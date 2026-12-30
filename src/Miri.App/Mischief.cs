using System.Windows.Threading;
using Miri.Core;
using Miri.Hands;
using Miri.Pet;
using Drawing = System.Drawing;

namespace Miri.App;

/// <summary>
/// Every 15–40 minutes, when it's safe and you're watching, the kitten teases you: in a Chromium browser she paws
/// at the tab strip and Ctrl+Tabs to the next tab; elsewhere she paws at another app's taskbar button and brings it
/// forward. Then she looks smug. Never types text, clicks content, closes or minimizes anything, or opens the bubble.
/// The gates and the pet run on the UI thread; every UIA or blocking Win32 call runs off it with a timeout.
/// </summary>
public sealed partial class Mischief
{
    public const uint MinIdleMs = 4000;               // not while you're typing / moving the mouse...
    public const uint MaxIdleMs = 10 * 60 * 1000;     // ...but you're there to see it

    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(3);   // window scan, taskbar button, seek bar search
    private static readonly TimeSpan ActTimeout = TimeSpan.FromSeconds(2);    // switch, Ctrl+Tab, one seek bar call
    private static readonly TimeSpan StopRestoreTimeout = TimeSpan.FromSeconds(1);

    private readonly MiriSettings _settings;
    private readonly PetController _pet;
    private readonly Func<bool> _uiBusy;
    private readonly Action? _onTick;
    private readonly DispatcherTimer _timer;
    private readonly Random _rng = new();
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly CancellationTokenSource _cts = new();
    private long _nextAtMs;
    private long _restUntilMs;
    private bool _teasing;

    /// <summary>Raised when a tease actually ran.</summary>
    public event Action? Teased;
    /// <summary>The last off-UI call, maybe abandoned after a timeout. Single-flight: no new call while it runs.</summary>
    private Task _offUi = Task.CompletedTask;
    /// <summary>
    /// A song pulled back and not yet put back. Whoever takes it with Interlocked.Exchange restores it, exactly once:
    /// the tease itself, Stop() at quit, or the follow-up of a pull that answered late.
    /// </summary>
    private PendingRestore? _pendingRestore;
    /// <summary>True from the pull until the restore is done, so Stop() waits for a pull or restore call in flight.</summary>
    private volatile bool _seekInFlight;

    /// <summary>What the off-UI scan saw: the window in front, a player (in front or behind) and the app below.</summary>
    private sealed record TeasePlan(Tease.Window Foreground, Tease.Window? Media, bool Browser, Tease.Window? Below);

    private sealed record PendingRestore(Tease.SeekBar Bar, string Process);

    /// <param name="uiBusy">True while the brain works or the chat bubble / an approval is showing.</param>
    /// <param name="onTick">Optional UI-thread callback invoked on every 5 s tick before mischief gates.</param>
    public Mischief(MiriSettings settings, PetController pet, Func<bool> uiBusy, Action? onTick = null)
    {
        _settings = settings;
        _pet = pet;
        _uiBusy = uiBusy;
        _onTick = onTick;
        _nextAtMs = Environment.TickCount64 + Minutes(10, 25);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += async (_, _) =>
        {
            try { await TickAsync(); }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { /* Stop() during a tease */ }
            catch (Exception ex) { AppShell.Log("Mischief: " + ex); }
        };
    }

    public void Start() => _timer.Start();

    /// <summary>
    /// Stops teasing for good (app exit): no new tease starts and a running one ends at its next wait.
    /// A song she pulled back is put back here, synchronously (≤ 1 s, plus ≤ 1 s for a pull still in flight):
    /// after App.OnExit no dispatcher continuation, so not the tease's own restore, runs any more.
    /// </summary>
    public void Stop()
    {
        _timer.Stop();
        _cts.Cancel();
        if (_seekInFlight && !_offUi.IsCompleted)   // a pull or a restore is running: let it land (≤ 1 s)
            try { _offUi.Wait(StopRestoreTimeout); } catch (Exception) { }
        if (Interlocked.Exchange(ref _pendingRestore, null) is { } p) RestoreNow(p, "at quit");
    }

    /// <summary>Puts a pulled song back from any thread, waiting ≤ 1 s; logs OK or "NOT restored" (FAIL).</summary>
    private static void RestoreNow(PendingRestore p, string when)
    {
        bool ok = false;
        try
        {
            var t = Task.Run(p.Bar.Restore);
            ok = t.Wait(StopRestoreTimeout) && t.Result;
        }
        catch (Exception) { }
        Tease.Log(ok ? $"Mischief: song position restored {when} ({p.Process})"
                     : $"Mischief: song position NOT restored {when} ({p.Process})", ok);
    }

    /// <summary>The user is busy with something else of hers: not in the next 30 seconds.</summary>
    public void Wait() => _nextAtMs = Math.Max(_nextAtMs, Environment.TickCount64 + 30_000);

    /// <summary>Pauses teasing for <paramref name="forHowLong"/>; zero ends the rest immediately.</summary>
    public void Rest(TimeSpan forHowLong) =>
        _restUntilMs = forHowLong <= TimeSpan.Zero ? 0 : Environment.TickCount64 + (long)forHowLong.TotalMilliseconds;

    // Optional hooks for local, uncommitted extensions; without an implementation they compile to nothing.
    partial void SkipGates(ref bool skip);
    partial void ChooseMedia(Tease.Window? media, long started, ref bool goMedia, ref bool stop);


    /// <summary>The pure part of the safety gate (the foreground-window checks live in <see cref="Tease"/>).</summary>
    public static bool MayTease(bool enabled, long nowMs, long nextAtMs, bool petFree, bool uiBusy, uint idleMs, bool mouseDown) =>
        enabled && nowMs >= nextAtMs && petFree && !uiBusy && idleMs >= MinIdleMs && idleMs <= MaxIdleMs && !mouseDown;

    private bool PetFree => IsFree(_pet);

    /// <summary>She has nothing to do: also when <see cref="HouseLife"/> may send her to furniture.</summary>
    internal static bool IsFree(PetController pet) =>
        !pet.Paused && pet.State is PetState.Sitting or PetState.Walking && pet.Mood == PetMood.Idle &&
        pet.CurrentAnimation is PetAnimation.Sit or PetAnimation.Walk;   // not purring, eating, sleepy-grumpy...

    private async Task TickAsync()
    {
        if (!_cts.IsCancellationRequested) _onTick?.Invoke();
        bool skip = false;
        SkipGates(ref skip);
        if (_teasing || _cts.IsCancellationRequested) return;
        if (!skip)
        {
            long now = Environment.TickCount64;
            if (!_settings.Mischief || _pet.CalmDays || now < _nextAtMs || now < _restUntilMs || !PetFree || _uiBusy()) return;
            if (!MayTease(true, now, _nextAtMs, true, false, PetController.IdleMilliseconds(), Tease.AnyMouseButtonDown()))
                return;
        }

        _teasing = true;
        try
        {
            var ct = _cts.Token;
            long started = Environment.TickCount64;
            var scan = await OffUi(Scan, ScanTimeout, "looking at the windows", ct);
            if (!scan.Ok || scan.Value is not { } plan) return;   // timed out, or no normal app window in front: try later
            var fg = plan.Foreground;

            // a player is open (in front or not): half the time she goes for its progress bar instead
            var media = plan.Media;
            bool goMedia = media != null && _rng.NextDouble() < 0.5, stop = false;
            ChooseMedia(media, started, ref goMedia, ref stop);
            if (stop) return;
            if (goMedia && media != null)
            {
                _nextAtMs = started + Minutes(15, 40);   // one try per slot, whatever happens next
                if (!await BringForwardAsync(fg, media, started, ct)) return;
                var found = await OffUi(() => Tease.FindSeekBar(media), ScanTimeout, "finding the progress bar", ct,
                                        abandoned: late => late?.Dispose());
                if (found.Ok && found.Value is { } bar)
                {
                    try { await SeekTeaseAsync(media, bar, started, ct); }
                    finally { DisposeWhenIdle(bar); }
                }
                return;
            }

            Drawing.Rectangle reach;
            var to = plan.Below;
            if (plan.Browser)
            {
                reach = new Drawing.Rectangle(fg.Bounds.X + fg.Bounds.Width / 2 - 120, fg.Bounds.Y, 240, 40);   // tab strip
            }
            else
            {
                if (to == null) { _nextAtMs = started + 60_000; return; }
                var btn = await OffUi(() => Tease.TaskbarButton(to), ScanTimeout, "finding the taskbar button", ct);
                if (!btn.Ok) return;
                reach = btn.Value.IsEmpty ? new Drawing.Rectangle(to.Bounds.X + to.Bounds.Width / 2 - 60, to.Bounds.Y, 120, 30) : btn.Value;
            }
            _nextAtMs = started + Minutes(15, 40);   // one try per slot, whatever happens next

            if (!await ReachAsync(reach, ct)) return;

            // nothing changed while she went over: still allowed, no input since we started, same window in front
            if (!StillOk(fg, started)) return;

            var done = plan.Browser
                ? await OffUi(() => Tease.NextTab(fg.Hwnd), ActTimeout, "Ctrl+Tab", ct)
                : await OffUi(() => Tease.SwitchTo(to!.Hwnd), ActTimeout, "switching windows", ct);
            if (!done.Ok) return;
            bool ok = done.Value;
            if (ok) { _pet.Play(PetAnimation.Smug, 2.5); _pet.OfferCheeks(); Teased?.Invoke(); }   // caught her? pinch those cheeks
            Tease.Log(plan.Browser ? $"Mischief: Ctrl+Tab ({fg.Process})" : $"Mischief: switched from {fg.Process} to {to!.Process}", ok);
        }
        finally
        {
            _teasing = false;
        }
    }

    /// <summary>Off the UI thread: the window in front and what she could go for. Null if nothing in front may be teased.</summary>
    private TeasePlan? Scan()
    {
        if (Tease.Foreground(_ownPid) is not { } fg) return null;   // not a normal app window / fullscreen / elevated
        var media = Tease.IsMedia(fg) ? fg : Tease.FindMediaWindow(fg.Hwnd, _ownPid);
        bool browser = Tease.IsChromium(fg.Process);
        return new TeasePlan(fg, media, browser, browser ? null : Tease.NextBelow(fg.Hwnd, _ownPid));
    }

    /// <summary>Taps the player's taskbar button and brings it in front (no-op if it already is). False if anything changed meanwhile.</summary>
    private async Task<bool> BringForwardAsync(Tease.Window fg, Tease.Window media, long started, CancellationToken ct)
    {
        if (media.Hwnd == fg.Hwnd) return true;
        _nextAtMs = started + Minutes(15, 40);
        var btn = await OffUi(() => Tease.TaskbarButton(media), ScanTimeout, "finding the player's taskbar button", ct);
        if (!btn.Ok) return false;
        var reach = btn.Value.IsEmpty ? new Drawing.Rectangle(media.Bounds.X + media.Bounds.Width / 2 - 60, media.Bounds.Y, 120, 30) : btn.Value;
        if (!await ReachAsync(reach, ct)) return false;
        if (!StillOk(fg, started)) return false;
        var switched = await OffUi(() => Tease.SwitchTo(media.Hwnd), ActTimeout, "bringing the player forward", ct);
        if (!switched.Ok || !switched.Value) return false;
        await Task.Delay(700, ct);   // let it come forward and draw
        return Tease.ForegroundHwnd() == media.Hwnd;
    }

    /// <summary>
    /// Music or YouTube in front: she hops onto the progress dot, pulls it back ~3 s, and under 2 s later puts the song
    /// back where it would have been. Attention, not annoyance: no listening time is lost, also when Miri quits mid-tease.
    /// </summary>
    private async Task SeekTeaseAsync(Tease.Window fg, Tease.SeekBar bar, long started, CancellationToken ct)
    {
        _nextAtMs = started + Minutes(15, 40);
        var dot = await OffUi(bar.Dot, ActTimeout, "reading the progress bar", ct);
        if (!dot.Ok) return;
        if (!await ReachAsync(new Drawing.Rectangle(dot.Value.X - 4, dot.Value.Y - 4, 8, 8), ct, jumpLeftOf: true)) return;
        if (!StillOk(fg, started)) return;

        _pet.HoldPose(PetAnimation.PullDot, 2.3);   // on the bar, gripping the dot; drops down after
        var pending = new PendingRestore(bar, fg.Process);
        bool pulled = false;
        try
        {
            _seekInFlight = true;
            var pull = await OffUi(() =>
            {
                bool p = bar.PullBack();
                if (p)
                {
                    // from here someone must put the song back; a full fence, paired with Stop()'s Cancel → Exchange
                    Interlocked.Exchange(ref _pendingRestore, pending);
                    if (_cts.IsCancellationRequested) RestoreTaken("at quit");   // Stop() already ran: do it here
                }
                return p;
            }, ActTimeout, "pulling the progress dot", ct, abandoned: _ => RestoreTaken("after a late pull"));
            if (!pull.Ok) return;
            pulled = pull.Value;
            if (pulled)
            {
                await Task.Delay(1500, ct);
                if (Interlocked.Exchange(ref _pendingRestore, null) is { } p)   // null: Stop() already put it back
                {
                    var r = await RestoreAsync(p.Bar, ct);
                    // one retry, only after a clear "didn't work": after a timeout the first may still land, and a
                    // retry on top would push the song 3 s ahead
                    if (r.Ok && !r.Value) r = await RestoreAsync(p.Bar, ct);
                    if (!(r.Ok && r.Value)) Tease.Log($"Mischief: song position NOT restored ({fg.Process})", ok: false);
                }
            }
        }
        finally
        {
            _seekInFlight = false;
            // still pulled back after an unexpected exception: put it back now, off the UI thread. The guard includes
            // it, so the seek bar is disposed only after it (DisposeWhenIdle).
            if (Interlocked.Exchange(ref _pendingRestore, null) is { } p)
                _ = (_offUi = Task.WhenAll(_offUi, Task.Run(() => RestoreNow(p, "after an error")))).ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        }
        _pet.Play(PetAnimation.Smug, 2.5);
        if (pulled) { _pet.OfferCheeks(); Teased?.Invoke(); }
        Tease.Log($"Mischief: tugged the progress bar back a moment ({fg.Process})", pulled);
    }

    /// <summary>Off the UI thread: restores the pending song if nobody else took it yet.</summary>
    private void RestoreTaken(string when)
    {
        if (Interlocked.Exchange(ref _pendingRestore, null) is { } p) RestoreNow(p, when);
    }

    private Task<(bool Ok, bool Value)> RestoreAsync(Tease.SeekBar bar, CancellationToken ct) =>
        OffUi(bar.Restore, ActTimeout, "restoring the song position", ct,
              abandoned: late => Tease.Log("Mischief: song position restore answered late", late));

    /// <summary>
    /// Runs <paramref name="work"/> on the pool with a timeout. Single-flight: while an earlier call still runs (abandoned
    /// after a timeout, e.g. a hung UIA target), no new one starts, so hung calls can't pile up. On a timeout or a busy
    /// skip, this tease ends: Ok is false, the next one waits a full slot, and actions.log gets a FAIL line.
    /// <paramref name="abandoned"/> gets a result that arrives after the timeout (to dispose or undo it).
    /// </summary>
    private async Task<(bool Ok, T Value)> OffUi<T>(Func<T> work, TimeSpan timeout, string what, CancellationToken ct,
                                                    Action<T>? abandoned = null)
    {
        if (!_offUi.IsCompleted)
        {
            Skip($"Mischief: {what} skipped, an earlier call is still hung");
            return (false, default!);
        }
        var task = Task.Run(work);
        _offUi = task;
        try
        {
            return (true, await task.WaitAsync(timeout, ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && !task.IsCompleted)
        {
            Abandon(task, abandoned);   // Stop(): the call keeps running; its late result isn't lost
            throw;
        }
        catch (TimeoutException) when (!task.IsCompleted)
        {
            Abandon(task, abandoned);
            Skip($"Mischief: {what} took over {timeout.TotalSeconds:0} s, tease skipped");
            return (false, default!);
        }
        catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            // the work itself threw (e.g. Dot() on a player element that just went away): skip this tease
            AppShell.Log($"Mischief: {what}: {ex}");
            Skip($"Mischief: {what} failed ({ex.GetType().Name}), tease skipped");
            return (false, default!);
        }
    }

    /// <summary>The guard now waits for the abandoned call and its follow-up; a late result goes to <paramref name="abandoned"/>.</summary>
    private void Abandon<T>(Task<T> task, Action<T>? abandoned) =>
        _offUi = task.ContinueWith(t =>
        {
            if (t.IsFaulted) { _ = t.Exception; return; }   // observed: no unobserved-task noise
            if (t.IsCompletedSuccessfully && abandoned != null)
                try { abandoned(t.Result); } catch (Exception) { }
        }, TaskScheduler.Default);

    private void Skip(string note)
    {
        _nextAtMs = Environment.TickCount64 + Minutes(15, 40);
        Tease.Log(note, ok: false);
    }

    /// <summary>Disposes the seek bar's UIA connection now, or after an abandoned call on it finishes.</summary>
    private void DisposeWhenIdle(Tease.SeekBar bar)
    {
        if (_offUi.IsCompleted) bar.Dispose();
        else _offUi.ContinueWith(_ => { try { bar.Dispose(); } catch (Exception) { } }, TaskScheduler.Default);
    }

    /// <summary>Nothing changed while she went over: still allowed, no input since we started, same window in front.
    /// A dev test run skips the "still allowed / no input" part (you just clicked the tray).</summary>
    private bool StillOk(Tease.Window fg, long started)
    {
        bool skip = false;
        SkipGates(ref skip);
        return (skip || (_settings.Mischief && Environment.TickCount64 >= _restUntilMs && !_uiBusy() && !Tease.AnyMouseButtonDown() &&
                         PetController.IdleMilliseconds() >= Environment.TickCount64 - started)) &&
               !_pet.Paused && !_pet.IsDragging && Tease.ForegroundHwnd() == fg.Hwnd;
    }

    /// <summary>True when she reached it (or after 4 s); false if she was picked up.</summary>
    private Task<bool> ReachAsync(Drawing.Rectangle physical, CancellationToken ct, bool jumpLeftOf = false) =>
        AppShell.WaitForReachAsync(_pet, () =>
        {
            if (jumpLeftOf) _pet.JumpLeftOf(ScreenMetrics.ToDip(physical)); else _pet.ReachFor(ScreenMetrics.ToDip(physical));
            return true;
        }, TimeSpan.FromSeconds(4), ct);

    private long Minutes(int lo, int hi) => (long)((lo + _rng.NextDouble() * (hi - lo)) * 60_000);
}
