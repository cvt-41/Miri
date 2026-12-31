using System.IO;
using System.Windows;
using System.Windows.Threading;
using Miri.Brain;
using Miri.Core;
using Miri.Pet;
using WpfPoint = System.Windows.Point;

namespace Miri.App;

/// <summary>
/// The glue between the brain and the UI: implements <see cref="IMiriEvents"/> and <see cref="IApprovalGate"/>
/// (both may be called from background threads – everything is marshalled to the WPF dispatcher),
/// runs one brain task at a time on a background task and cancels it on the stop hotkey.
/// </summary>
internal sealed class AppShell : IMiriEvents, IApprovalGate
{
    private readonly Dispatcher _ui;
    private readonly MiriSettings _settings;
    private readonly PetController _pet;
    private readonly BubbleWindow _bubble;
    private readonly HighlightWindow _highlight;
    private readonly FileShelf _shelf;
    private readonly Seasons? _seasons;
    private readonly DispatcherTimer _idleMoodTimer;
    private IMiriBrain? _brain;
    private CancellationTokenSource? _cts;
    private bool _busy;

    public AppShell(MiriSettings settings, PetController pet, PetWindow petWindow, BubbleWindow bubble, HighlightWindow highlight, FileShelf shelf, Seasons? seasons = null)
    {
        _ui = Dispatcher.CurrentDispatcher;
        _settings = settings;
        _pet = _over = _talker = pet;
        _bubble = bubble;
        _shelf = shelf;
        _seasons = seasons;
        _shelf.Changed += OnShelfChanged;
        _pet.Holding = _shelf.Items.Count > 0;
        petWindow.FilesDropped += OnFilesDropped;
        _pet.ClickThroughChanged += on =>   // the bubble can sit on the click target too
        {
            if (on) Win32.AddExStyle(_bubble.Handle, Win32.WS_EX_TRANSPARENT); else Win32.RemoveExStyle(_bubble.Handle, Win32.WS_EX_TRANSPARENT);
        };
        _highlight = highlight;

        _bubble.Submitted += OnSubmitted;
        _bubble.BubbleVisibilityChanged += visible =>
        {
            _over.HoldStill = visible;
            if (!visible)
            {
                _ownWords.Stop();
                _over = _pet;
            }
            if (visible) _seasons?.OnBubbleOpened(_busy, _bubble.ApprovalPending);
        };
        _pet.PositionChanged += () => Follow(_pet);
        _pet.Clicked += () => ToggleChat(_pet);
        _pet.Says += (en, vi, fresh) =>
        {
            string text = T(en, vi);
            if (fresh && !_busy) _bubble.ClearReply();   // never wipe a running exchange   // each pinch starts a clean bubble, so the lines don't pile up
            if (!_busy && (fresh || !BubbleOpen)) Say(text);   // closes again by itself
            else ShowNote(text);
        };

        _ownWords.Tick += (_, _) =>
        {
            if (_bubble.IsMouseOver && !_busy) return;   // still reading: look again
            _ownWords.Stop();
            if (!_busy && !_bubble.ApprovalPending && !_bubble.IsActive) _bubble.HideBubble();
        };
        _idleMoodTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _idleMoodTimer.Tick += (_, _) =>
        {
            _idleMoodTimer.Stop();
            if (!_busy) _talker.SetMood(PetMood.Idle);
        };
    }

    /// <summary>Hears what she's told first, when it matters.</summary>
    public Extras? Extras { get; set; }
    /// <summary>Handles a command before chat or Extras sees it; true = handled.</summary>
    public Func<string, bool>? GuestCommand { get; set; }

    private PetController _over;      // whose head the bubble is over
    private PetController _talker;    // who answers, or did last
    private PetController? _asker;    // who has a pending approval / yes-no card
    private int _askGen;
    private Guest? _guest;

    /// <summary>Another receiver for messages, or null.</summary>
    public Guest? Guest
    {
        get => _guest;
        set
        {
            if (_guest?.Pet is { } gone)
            {
                if (_asker == gone) _asker = null;
                if (_over == gone) _bubble.HideBubble();
                if (_talker == gone) _talker = _pet;
            }
            _guest = value;
            if (value?.Pet is not { } pet) return;
            pet.PositionChanged += () => Follow(pet);
            pet.Clicked += () => ToggleChat(pet);
        }
    }

    private void Follow(PetController pet)
    {
        if (_over == pet) _bubble.Reposition(pet.Bounds);
    }

    private string T(string en, string vi) => _settings.English ? en : vi;
    private string SpeakerOf(PetController pet) => _guest is { } g && g.Pet == pet ? g.Who.NameIn(_settings.English) : "Miri";
    private void SetSpeaker(PetController pet) => _bubble.SetSpeaker(SpeakerOf(pet), _guest is { } g && g.Pet == pet ? g.Who.Bubble : null);

    public void OnLanguageChanged()
    {
        SetSpeaker(_over);
        if (_bubble.IsVisible) _bubble.Begin(GuestLead(_over));
    }

    private void Show(PetController pet, bool focusInput)
    {
        if (_over != pet && _bubble.IsVisible)
        {
            _over.HoldStill = false;
            pet.HoldStill = true;
        }
        _over = pet;
        SetSpeaker(pet);
        _bubble.ShowAbove(pet.Bounds, focusInput);
    }

    public void CloseBubble()
    {
        if (!_bubble.ApprovalPending) _bubble.HideBubble();
    }

    /// <summary>Closes the bubble if there is only a line of their own in it.</summary>
    public void EndSaying()
    {
        if (!_ownWords.IsEnabled || _busy || _bubble.IsActive || _bubble.ApprovalPending) return;
        _ownWords.Stop();
        CloseBubble();
    }

    public IMiriBrain? Brain => _brain;
    public bool IsBusy => _busy;
    public bool Typing => _bubble.Typing;
    /// <summary>The chat bubble (or an approval in it) is showing.</summary>
    public bool BubbleOpen => _bubble.IsVisible || _bubble.ApprovalPending;
    /// <summary>The user is using the bubble (busy, pending card, or visible and active / not only own words).</summary>
    public bool BubbleInUse => _busy || _bubble.ApprovalPending || (_bubble.IsVisible && (_bubble.IsActive || !_ownWords.IsEnabled));

    public void AttachBrain(IMiriBrain brain) => _brain = brain;

    public void ReportStartupError(string what, Exception ex, string? whatVi = null)
    {
        Log($"{what}: {ex}");
        Show(_pet, focusInput: false);
        _bubble.AppendNote($"{(_settings.English || whatVi == null ? what : whatVi)}: {ex.Message}");
        _pet.SetMood(PetMood.Confused);
        _idleMoodTimer.Start();
    }

    /// <summary>In the language of the chat.</summary>
    public string In(ExtrasText text) => string.Join("\n", _settings.English ? text.En : text.Vi);

    /// <summary>A line of her own, in a bubble that closes again unless you're using it.</summary>
    public void Say(string text, PetController? who = null)
    {
        if (_ownWords.IsEnabled || !_bubble.IsVisible)   // starts empty: no older lines, no old name
        {
            _bubble.ClearReply();
            _bubble.Begin(GuestLead(who ?? _pet));
        }
        ShowNote(text, who);
        _ownWords.Stop();
        _ownWords.Interval = TimeSpan.FromSeconds(10);
        _ownWords.Start();
    }

    private readonly DispatcherTimer _ownWords = new();

    /// <summary>Shows an informational note in the bubble without stealing focus.</summary>
    public void ShowNote(string text, PetController? who = null)
    {
        Show(who ?? _pet, focusInput: false);
        _bubble.AppendNote(text);
    }

    // ------------------------------------------------------------------ chat

    public void OpenChat() => OpenChat(_pet);

    private void OpenChat(PetController pet)
    {
        _ownWords.Stop();
        _bubble.Begin(GuestLead(pet));
        Show(pet, focusInput: true);
    }

    /// <summary>The name that the next message begins with.</summary>
    private string GuestLead(PetController pet) => _guest is { } g && g.Pet == pet ? g.Who.NameIn(_settings.English) + ", " : "";

    private void ToggleChat(PetController pet)
    {
        if (_bubble.ApprovalPending) Show(_asker ?? _pet, focusInput: true);
        else if (_bubble.IsVisible && _over == pet) _bubble.HideBubble();
        else OpenChat(pet);
    }

    private void OnShelfChanged()
    {
        if (_ui.CheckAccess()) _pet.Holding = _shelf.Items.Count > 0;
        else _ui.BeginInvoke(() => _pet.Holding = _shelf.Items.Count > 0);
    }

    private void OnFilesDropped(string[] paths)
    {
        var r = _shelf.Add(paths);
        Log($"File holder: +{r.Added} (dup {r.Duplicates}, over {r.OverLimit})");
        if (r.OverLimit > 0)
        {
            _pet.Play(PetAnimation.Sad, 1.5);
            ShowNote(T($"My paws are full: I can hold {FileShelf.Max} files.", $"Tay Miri đầy rồi: Miri chỉ giữ được {FileShelf.Max} tệp thôi."));
        }
        else if (r.Added > 0)
        {
            _pet.Play(PetAnimation.Happy, 1.2);
        }
    }

    private async void OnSubmitted(string text)
    {
        _ownWords.Stop();
        if (ScrollText.TryCommand(text, out var wish))
        {
            _seasons?.OpenScroll(wish);
            return;
        }
        if (_busy)
        {
            _bubble.SetStatus(T($"Still busy... ({_settings.StopHotkey} stops me)", $"vẫn đang bận... (bấm {_settings.StopHotkey} để dừng)"));
            return;
        }
        var guest = _guest is { } g && g.IsMeant(text) ? g : null;
        string said = guest?.Without(text) ?? text;
        _seasons?.NoteChatLanguage(said);
        SetSpeaker(_over);
        _bubble.BeginExchange(text);
        var talker = guest?.Pet ?? _pet;
        if (_over != talker) Show(talker, focusInput: true);
        _bubble.Begin(GuestLead(talker));
        if (guest != null && GuestCommand?.Invoke(said) == true) return;
        if (Extras is { Listening: true } extras && !_pet.Sulking)
        {
            _busy = true;
            bool right = false;
            try { right = await extras.OnWords(text); }
            catch (Exception ex) { Log("extras: " + ex.GetType().Name); }
            finally { _busy = false; }
            if (right) return;
        }
        if (guest == null && Extras?.Answer(text) is { } answer)
        {
            _bubble.AppendNote(In(answer));
            return;
        }
        var brain = _brain;
        if (brain == null)
        {
            _bubble.AppendNote(T("My brain isn't connected, meow. (Check the error log in the data folder.)", "Não Miri chưa kết nối được, meo. (Bạn kiểm tra tệp nhật ký lỗi trong thư mục dữ liệu nhé.)"));
            _talker.SetMood(PetMood.Confused);
            _idleMoodTimer.Start();
            return;
        }

        _busy = true;
        _idleMoodTimer.Stop();
        var cts = new CancellationTokenSource();
        _cts = cts;
        if (_talker != talker) _talker.SetMood(PetMood.Idle);
        _talker = talker;
        _talker.SetMood(PetMood.Thinking);
        _bubble.SetStatus(T("thinking...", "đang nghĩ..."));
        try
        {
            await Task.Run(() => guest == null ? brain.HandleAsync(text, cts.Token) : brain.HandleAsync(said, TextUtil.LanguageOf(said, _settings) == Lang.Vietnamese ? guest.Who.PersonaVi : guest.Who.PersonaEn, cts.Token), cts.Token);
            if (!cts.IsCancellationRequested) _bubble.SetStatus("");
        }
        catch (OperationCanceledException)
        {
            // the stop hotkey already said so
        }
        catch (Exception ex)
        {
            Log("HandleAsync: " + ex);
            _bubble.AppendNote(T("Mrrp... something went wrong: ", "Meo... có gì đó trục trặc rồi: ") + ex.Message);
            _bubble.SetStatus("");
            _talker.SetMood(PetMood.Confused);
        }
        finally
        {
            _busy = false;
            if (ReferenceEquals(_cts, cts)) _cts = null;
            cts.Dispose();
            _highlight.HideHighlight();
            _idleMoodTimer.Start();
        }
    }

    /// <summary>Stop hotkey: cancel whatever Miri is doing and say so.</summary>
    public void StopCurrent()
    {
        var cts = _cts;
        Show(_talker, focusInput: false);
        if (cts == null || !_busy)
        {
            _bubble.SetStatus(T("nothing to stop, meow", "không có gì để dừng đâu, meo"));
            return;
        }
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
        _highlight.HideHighlight();
        _bubble.AppendNote(T("Okay, I stopped. Paws off.", "Được rồi, dừng lại rồi đó. Không đụng gì nữa."));
        _bubble.SetStatus(T("stopped", "đã dừng"));
        _talker.SetMood(PetMood.Confused);
        _idleMoodTimer.Start();
    }

    /// <summary>App exit: cancels a running chat and hides the highlight.</summary>
    public void Shutdown()
    {
        _shelf.Changed -= OnShelfChanged;
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        _highlight.HideHighlight();
    }

    // ------------------------------------------------------------------ IMiriEvents (any thread)

    public void OnToken(string text) => _ui.BeginInvoke(() =>
    {
        if (_cts?.IsCancellationRequested == true) return;
        _bubble.AppendToken(text);
        if (!_bubble.IsVisible) Show(_talker, focusInput: false);
    });

    public void OnMood(PetMood mood) => _ui.BeginInvoke(() =>
    {
        if (_cts?.IsCancellationRequested == true) return;
        _talker.SetMood(mood);
    });

    public void OnPointAt(System.Drawing.Rectangle screenBounds) => _ui.BeginInvoke(() => PointAt(screenBounds));

    /// <summary>Completes when she's in the reach pose, is picked up, or after 6 s.</summary>
    public Task PointAtAsync(System.Drawing.Rectangle screenBounds) => _ui.InvokeAsync(async () =>
    {
        bool started = false;
        await WaitForReachAsync(_pet, () => started = PointAt(screenBounds) && !_pet.IsDragging, TimeSpan.FromSeconds(6));
        if (started) _pet.PassClicksFor(TimeSpan.FromSeconds(2.5));   // the executor clicks right under her paw next
    }).Task.Unwrap();

    internal static async Task<bool> WaitForReachAsync(PetController pet, Func<bool> start, TimeSpan timeout, CancellationToken ct = default)
    {
        var there = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Reached() => there.TrySetResult(true);
        void Moved() { if (pet.IsDragging) there.TrySetResult(false); }
        pet.ReachedTarget += Reached;
        pet.PositionChanged += Moved;
        try
        {
            if (!start()) return false;
            try
            {
                bool reached = await there.Task.WaitAsync(timeout, ct);
                ct.ThrowIfCancellationRequested();
                return reached;
            }
            catch (TimeoutException)
            {
                ct.ThrowIfCancellationRequested();
                return true;
            }
        }
        finally
        {
            pet.ReachedTarget -= Reached;
            pet.PositionChanged -= Moved;
        }
    }

    private bool PointAt(System.Drawing.Rectangle screenBounds)
    {
        var r = ScreenMetrics.ToDip(screenBounds);   // UIA bounds are physical pixels
        if (r.Width <= 0 || r.Height <= 0) return false;
        _pet.ReachFor(r);
        if (!_bubble.ApprovalPending) _highlight.ShowAt(r, danger: false, TimeSpan.FromSeconds(5));
        return true;
    }

    public void OnStatus(string text) => _ui.BeginInvoke(() => _bubble.SetStatus(text));

    // ------------------------------------------------------------------ IApprovalGate (any thread)

    public Task<ApprovalDecision> RequestAsync(ApprovalRequest request, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromCanceled<ApprovalDecision>(ct);
        return _ui.InvokeAsync(() => AskOnUiAsync(request, ct)).Task.Unwrap();
    }

    private async Task<ApprovalDecision> AskOnUiAsync(ApprovalRequest request, CancellationToken ct)
    {
        bool danger = request.Risk.Level == RiskLevel.Dangerous;
        if (request.TargetBounds is { } b && b.Width > 0 && b.Height > 0)
        {
            var r = ScreenMetrics.ToDip(b);
            _highlight.ShowAt(r, danger);
            _pet.WalkTo(new WpfPoint(r.Left + r.Width / 2, r.Top + r.Height / 2));
        }
        _pet.SetMood(PetMood.Pointing);
        int gen = ++_askGen;
        _asker = _pet;
        Show(_pet, focusInput: true);
        _bubble.SetStatus(danger ? T("needs a careful yes", "cần bạn xác nhận kỹ") : T("may I?", "cho Miri làm nhé?"));
        try
        {
            var decision = await _bubble.AskApproval(request, ct);
            _bubble.SetStatus(decision == ApprovalDecision.No ? T("okay, not doing that", "được rồi, không làm nữa") : T("on it", "làm ngay nè"));
            return decision;
        }
        finally
        {
            if (gen == _askGen) _asker = null;
            _highlight.HideHighlight();
            if (_busy) _pet.SetMood(PetMood.Thinking);
        }
    }

    /// <summary>Asks a Yes/No question in <paramref name="who"/>'s bubble without stealing focus, then hides it.</summary>
    public async Task<bool> Ask(string text, PetController who, string yes, string no, TimeSpan most)
    {
        int gen = ++_askGen;
        if (!_bubble.IsVisible || _ownWords.IsEnabled) _bubble.ClearReply();
        _ownWords.Stop();
        _asker = who;
        Show(who, focusInput: false);
        using var cts = new CancellationTokenSource(most);
        try
        {
            return await _bubble.AskYesNo(text, yes, no, cts.Token);
        }
        finally
        {
            if (gen == _askGen)
            {
                _asker = null;
                if (!_bubble.ApprovalPending && !_busy) _bubble.HideBubble();
            }
        }
    }

    /// <summary>Cancels a pending Yes/No question (never a real approval).</summary>
    public void CancelAsk()
    {
        _askGen++;   // Ask() ends later and must not hide what is said next
        _asker = null;
        _bubble.CancelYesNo();
        if (!_bubble.ApprovalPending && !_busy) _bubble.HideBubble();
    }

    // ------------------------------------------------------------------ misc

    /// <summary>miri-errors.log, rate-limited per first line (≤ 120 chars) and capped at 20 lines/min and 1 MB.</summary>
    public static void Log(string text) => Logs.Error(text);
}
