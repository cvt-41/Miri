using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.Brain;
using Miri.Core;
using Miri.Pet;

namespace Miri.App;

/// <summary>Pixel speech bubble above (or, near the top of the screen, below) the kitten: input, streaming reply, status line, approval card.</summary>
public partial class BubbleWindow : Window
{
    private readonly FileShelf? _shelf;
    private readonly MiriSettings _settings;
    private readonly FontFamily _font;
    private bool? _lastEnglish;
    private SpriteFrame? _envelopeFrame;
    private readonly DispatcherTimer _scrollPaintTimer;
    private int _scrollIndex;
    private string _scrollYearLine = "";
    private (Point Start, ChipItem Item)? _drag;
    private int _heldGen; // newest RefreshHeldFiles; older background checks are dropped
    private Run? _replyRun;
    private TaskCompletionSource<ApprovalDecision>? _approval;
    private CancellationTokenRegistration _approvalReg;
    private bool _yesNoCard;
    private Rect _anchor;           // kitten bounds (DIPs)
    private bool _below;            // bubble under her paws, tail pointing up
    private (int X, int Y)? _lastPx;

    private bool English => _settings.English;
    private string T(string en, string vi) => English ? en : vi;

    public BubbleWindow(FileShelf? shelf = null, MiriSettings? settings = null)
    {
        InitializeComponent();
        _font = FontFamily;
        _settings = settings ?? new MiriSettings();
        _shelf = shelf;
        if (_shelf != null)
        {
            _shelf.Changed += OnShelfChanged;
            RefreshHeldFiles();
        }
        Relabel();
        _scrollPaintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _scrollPaintTimer.Tick += (_, _) =>
        {
            _scrollPaintTimer.Stop();
            if (ScrollCardOpen) PaintScrollPreview();
        };

        Input.KeyDown += OnInputKeyDown;
        Input.TextChanged += (_, _) => Placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CloseButton.Click += (_, _) => HideBubble();
        ScrollInput.TextChanged += (_, _) =>
        {
            ScrollPlaceholder.Visibility = ScrollInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!ScrollCardOpen) return;
            _scrollIndex = 0;
            if (!_scrollPaintTimer.IsEnabled) _scrollPaintTimer.Start();
        };
        ScrollNextButton.Click += (_, _) =>
        {
            _scrollIndex++;
            _scrollPaintTimer.Stop();
            PaintScrollPreview();
        };
        ScrollGiveButton.Click += (_, _) =>
        {
            _scrollPaintTimer.Stop();
            ScrollGiveRequested?.Invoke(ScrollInput.Text, _scrollIndex);
        };
        ScrollCloseButton.Click += (_, _) => CloseScrollCard();
        YesButton.Click += (_, _) => Answer(ApprovalDecision.Yes);
        NoButton.Click += (_, _) => Answer(ApprovalDecision.No);
        YesAllButton.Click += (_, _) => Answer(ApprovalDecision.YesToAllForTask);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (ScrollCardOpen) CloseScrollCard();
            else HideBubble();
            e.Handled = true;
        };
        SizeChanged += (_, _) => Reposition();

        // Screen readers: announce the reply once streaming pauses, not on every token.
        _announceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _announceTimer.Tick += (_, _) =>
        {
            _announceTimer.Stop();
            var text = new TextRange(ReplyText.ContentStart, ReplyText.ContentEnd).Text.Trim();
            AutomationProperties.SetName(ReplyText, text);
            if (text.Length == 0) return;
            var peer = UIElementAutomationPeer.FromElement(ReplyText) ?? UIElementAutomationPeer.CreatePeerForElement(ReplyText);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        };
    }

    private readonly DispatcherTimer _announceTimer;

    /// <summary>Mirrors the reply text into AutomationProperties.Name (TextBlock Inlines aren't exposed to UIA otherwise).</summary>
    private void UpdateReplyAutomation()
    {
        _announceTimer.Stop();
        if (ReplyText.Inlines.Count == 0)
        {
            AutomationProperties.SetName(ReplyText, "");
            return;
        }
        _announceTimer.Start();
    }

    /// <summary>User pressed Enter with some text.</summary>
    public event Action<string>? Submitted;
    /// <summary>Visibility changed (shown / hidden by the user).</summary>
    public event Action<bool>? BubbleVisibilityChanged;
    /// <summary>User clicked a ready lucky envelope (1..14).</summary>
    public event Action<int>? EnvelopeClicked;
    /// <summary>User clicked "Give me the scroll" with the current input text and phrase index.</summary>
    public event Action<string, int>? ScrollGiveRequested;

    public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();
    public bool AllowClose { get; set; }
    public bool ApprovalPending => _approval != null;
    /// <summary>There is an unsent message of the user's in the box.</summary>
    public bool Typing => Input.Text != "" && Input.Text != _lead;
    public bool ScrollCardOpen => ScrollCard.Visibility == Visibility.Visible;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32.AddExStyle(new WindowInteropHelper(this).Handle, Win32.WS_EX_TOOLWINDOW);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideBubble();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _scrollPaintTimer.Stop();
        _announceTimer.Stop();
        if (_shelf != null) _shelf.Changed -= OnShelfChanged;
        base.OnClosed(e);
    }

    // ------------------------------------------------------------------ show / place

    public void ShowAbove(Rect kittenBounds, bool focusInput)
    {
        _anchor = kittenBounds;
        RefreshHeldFiles();
        bool wasVisible = IsVisible;
        if (!wasVisible)
        {
            _lastPx = null;
            ShowActivated = focusInput;   // a line of their own never takes the focus
            Show();
            BubbleVisibilityChanged?.Invoke(true);
        }
        Reposition();
        if (focusInput)
        {
            Activate();
            Win32.SetForegroundWindow(Handle);
            if (!ApprovalPending)
            {
                var target = ScrollCardOpen ? ScrollInput : Input;
                target.Focus();
                Keyboard.Focus(target);
            }
        }
    }

    public void HideBubble()
    {
        if (ApprovalPending) Answer(ApprovalDecision.No);   // closing the bubble never approves anything
        CloseScrollCard(focusInput: false);
        if (!IsVisible) return;
        Hide();
        BubbleVisibilityChanged?.Invoke(false);
    }

    /// <summary>Follow the kitten.</summary>
    public void Reposition(Rect kittenBounds)
    {
        _anchor = kittenBounds;
        if (IsVisible) Reposition();
    }

    private void Reposition()
    {
        if (_anchor.IsEmpty || _anchor.Width <= 0) return;
        var work = ScreenMetrics.WorkAreaDip();
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : 120;
        double catCenter = _anchor.Left + _anchor.Width / 2;
        double headTop = _anchor.Top + _anchor.Height * 3 / 32.0;   // ear tips are on sprite row 3

        double left = Math.Clamp(catCenter - w * 0.5, work.Left + 4, Math.Max(work.Left + 4, work.Right - w - 4));
        double above = headTop - h + 2, below = _anchor.Bottom + 2;
        bool fitsAbove = above >= work.Top + 2, fitsBelow = below + h <= work.Bottom - 2;
        // hysteresis: only switch sides when the current one no longer fits (no flicker mid-jump)
        if (_below ? !fitsBelow && fitsAbove : !fitsAbove && fitsBelow) _below = !_below;
        MoveTo(left, Math.Clamp(_below ? below : above, work.Top + 2, Math.Max(work.Top + 2, work.Bottom - h - 2)));
        Frame.TailOnTop = _below;
        Frame.TailX = catCenter - left;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _lastPx = null;
    }

    /// <summary>One move in whole physical pixels (Left and Top set apart would be two moves).</summary>
    private void MoveTo(double left, double top)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            Left = left;
            Top = top;
            return;
        }
        double s = ScreenMetrics.Scale;
        var px = (X: (int)Math.Round(left * s), Y: (int)Math.Round(top * s));
        if (px == _lastPx) return;
        if (Win32.SetWindowPos(hwnd, IntPtr.Zero, px.X, px.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE))
            _lastPx = px;
    }

    // ------------------------------------------------------------------ conversation

    public void BeginExchange(string userText)
    {
        ReplyText.Inlines.Clear();
        ReplyText.Inlines.Add(new Run("> " + userText) { Foreground = _muted });
        ReplyText.Inlines.Add(new LineBreak());
        _replyRun = null;
        ReplyScroll.Visibility = Visibility.Visible;
        UpdateReplyAutomation();
    }

    public void AppendToken(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_replyRun == null)
        {
            // a note landed mid-reply: carry on below it
            if (ReplyText.Inlines.LastInline is not (null or LineBreak)) ReplyText.Inlines.Add(new LineBreak());
            _replyRun = new Run();
            ReplyText.Inlines.Add(_replyRun);
            text = text.TrimStart('\r', '\n');
        }
        _replyRun.Text += text;
        ReplyScroll.Visibility = Visibility.Visible;
        ReplyScroll.ScrollToEnd();
        UpdateReplyAutomation();
    }

    /// <summary>Empties the message log.</summary>
    public void ClearReply()
    {
        ReplyText.Inlines.Clear();
        _replyRun = null;
        ReplyScroll.Visibility = Visibility.Collapsed;
        UpdateReplyAutomation();
    }

    /// <summary>A side note from Miri herself (stop notices, errors).</summary>
    public void AppendNote(string text)
    {
        if (ReplyText.Inlines.Count > 0) ReplyText.Inlines.Add(new LineBreak());
        ReplyText.Inlines.Add(new Run(text) { FontStyle = FontStyles.Italic, Foreground = _muted });
        _replyRun = null;
        ReplyScroll.Visibility = Visibility.Visible;
        ReplyScroll.ScrollToEnd();
        UpdateReplyAutomation();
    }

    private string _lead = "";

    /// <summary>What the next message begins with, unless something else is typed already.</summary>
    public void Begin(string lead)
    {
        if (Input.Text != "" && Input.Text != _lead) return;
        Input.Text = _lead = lead;
        Input.CaretIndex = lead.Length;
    }

    /// <summary>Whose bubble it is now, and what theirs looks like; null = hers.</summary>
    internal void SetSpeaker(string name, ExtrasBubble? look = null)
    {
        SpeakerText.Text = name;
        if (look != _look) SetLook(look);
        Relabel();
    }

    private ExtrasBubble? _look;
    private Brush _muted = Palette.Muted, _outline = Palette.Outline;

    private void SetLook(ExtrasBubble? look)
    {
        _look = look;
        Brush Of(string? color, SolidColorBrush hers)
        {
            if (color == null) return hers;
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            b.Freeze();
            return b;
        }
        _outline = Of(look?.Outline, Palette.Outline);
        _muted = Of(look?.Muted, Palette.Muted);
        Resources["OutlineBrush"] = Frame.Outline = _outline;
        Resources["MutedBrush"] = _muted;
        Resources["TextBrush"] = Of(look?.Text, Palette.Text);
        Frame.Fill = Of(look?.Fill, Palette.Fur);
        Frame.Shade = Of(look?.Shade, Palette.Shade);
        Frame.Trim = look == null ? null : Of(look.Trim, Palette.Outline);
        FontFamily = look == null ? _font : new FontFamily(look.Font);
    }

    private void Relabel()
    {
        Placeholder.Text = T($"Ask {SpeakerText.Text}... (Enter sends, Esc closes)", $"Hỏi {SpeakerText.Text}... (Enter gửi, Esc đóng)");
        CloseButton.ToolTip = T("Close (Esc)", "Đóng (Esc)");
        AutomationProperties.SetName(CloseButton, T("Close", "Đóng"));
        YesAllButton.Content = T("Yes to all for this task", "Đồng ý tất cả cho việc này");
        if (_lastEnglish != English)
        {
            _lastEnglish = English;
            if (_shelf?.Items.Count > 0) RefreshHeldFiles();
        }
    }

    public void SetStatus(string text) => StatusText.Text = text ?? "";

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter && e.Key != Key.Return) return;
        e.Handled = true;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
        var text = Input.Text.Trim();
        if (text.Length == 0) return;
        Input.Clear();
        Submitted?.Invoke(text);
    }

    // ------------------------------------------------------------------ approval card

    public Task<ApprovalDecision> AskApproval(ApprovalRequest request, CancellationToken ct)
    {
        Answer(ApprovalDecision.No);   // never leave an older card dangling
        CloseScrollCard(focusInput: false);

        bool danger = request.Risk.Level == RiskLevel.Dangerous;
        string reason = HandsText.In(English ? Lang.English : Lang.Vietnamese, request.Risk.Reason ?? "");
        ApprovalTitle.Text = string.IsNullOrWhiteSpace(request.Description) ? Describe(request.Action) : request.Description;
        ApprovalReason.Text = danger
            ? T("Careful: ", "Cẩn thận: ") + (string.IsNullOrWhiteSpace(reason) ? T("this can't be undone.", "việc này không hoàn tác được.") : reason)
            : reason;
        ApprovalReason.Visibility = string.IsNullOrWhiteSpace(ApprovalReason.Text) ? Visibility.Collapsed : Visibility.Visible;
        ApprovalReason.Foreground = danger ? Palette.Danger : Palette.Muted;
        YesAllButton.Visibility = danger ? Visibility.Collapsed : Visibility.Visible;
        YesButton.Content = T("Yes", "Đồng ý");
        NoButton.Content = T("No", "Không");
        NoButton.BorderBrush = Palette.Outline;
        YesButton.Background = danger ? Palette.DangerShade : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE3, 0xE6, 0xB8));
        YesButton.BorderBrush = danger ? Palette.Danger : Palette.Outline;
        ApprovalCard.Outline = danger ? Palette.Danger : Palette.Outline;
        ApprovalCard.Shade = danger ? Palette.DangerShade : Palette.Shade;
        Frame.Outline = danger ? Palette.Danger : Palette.Outline;
        ApprovalCard.Visibility = Visibility.Visible;

        var tcs = new TaskCompletionSource<ApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        _approval = tcs;
        _yesNoCard = false;
        _approvalReg = ct.Register(() => Dispatcher.BeginInvoke(() =>
        {
            if (_approval == tcs) CloseCard();
            tcs.TrySetCanceled(ct);
        }));
        NoButton.Focus();   // a stray Enter means "no"
        return tcs.Task;
    }

    /// <summary>Shows a plain Yes/No question on the approval card without stealing focus; timeout or closing returns false.</summary>
    public async Task<bool> AskYesNo(string text, string yes, string no, CancellationToken ct)
    {
        Answer(ApprovalDecision.No);
        CloseScrollCard(focusInput: false);

        ApprovalTitle.Text = text;
        ApprovalReason.Text = "";
        ApprovalReason.Visibility = Visibility.Collapsed;
        YesAllButton.Visibility = Visibility.Collapsed;
        YesButton.Content = yes;
        NoButton.Content = no;
        NoButton.BorderBrush = _outline;
        YesButton.Background = new SolidColorBrush(Color.FromRgb(0xE3, 0xE6, 0xB8));
        YesButton.BorderBrush = _outline;
        ApprovalCard.Outline = _outline;
        ApprovalCard.Shade = Palette.Shade;
        Frame.Outline = _outline;
        ApprovalCard.Visibility = Visibility.Visible;

        var tcs = new TaskCompletionSource<ApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        _approval = tcs;
        _yesNoCard = true;
        _approvalReg = ct.Register(() => Dispatcher.BeginInvoke(() =>
        {
            if (_approval == tcs) CloseCard();
            tcs.TrySetResult(ApprovalDecision.No);
        }));
        return await tcs.Task == ApprovalDecision.Yes;
    }

    /// <summary>Dismisses an active Yes/No question as No without touching a real approval.</summary>
    public void CancelYesNo()
    {
        if (_yesNoCard && _approval != null) Answer(ApprovalDecision.No);
    }

    private void Answer(ApprovalDecision decision)
    {
        var tcs = _approval;
        if (tcs == null) return;
        CloseCard();
        tcs.TrySetResult(decision);
    }

    private void CloseCard()
    {
        _approval = null;
        _yesNoCard = false;
        _approvalReg.Dispose();
        ApprovalCard.Visibility = Visibility.Collapsed;
        Frame.Outline = _outline;
        if (IsVisible && IsActive) Input.Focus();
    }

    private string Describe(UiAction a) => a.Kind switch
    {
        ActionKind.Click => T($"Click element #{a.ElementId}?", $"Bấm phần tử #{a.ElementId}?"),
        ActionKind.TypeText => T($"Type \"{a.Text}\" into #{a.ElementId}?", $"Gõ \"{a.Text}\" vào #{a.ElementId}?"),
        ActionKind.PressKeys => T($"Press {a.Keys}?", $"Nhấn {a.Keys}?"),
        ActionKind.Scroll => T($"Scroll #{a.ElementId} by {a.ScrollAmount}?", $"Cuộn #{a.ElementId} {a.ScrollAmount} nấc?"),
        ActionKind.FocusWindow => T($"Switch to \"{a.Target}\"?", $"Chuyển sang \"{a.Target}\"?"),
        ActionKind.OpenApp => T($"Open {a.Target}?", $"Mở {a.Target}?"),
        _ => a.Kind + "?",
    };

    // ------------------------------------------------------------------ envelopes & scroll card

    public void SetEnvelopes(IReadOnlyList<int> numbers, bool vietnamese)
    {
        Relabel();
        if (numbers.Count == 0)
        {
            Envelopes.ItemsSource = null;
            Envelopes.Visibility = Visibility.Collapsed;
            return;
        }
        var frame = _envelopeFrame ??= TetArt.Prop("Envelope")[0];
        double w = frame.Width * 2, h = frame.Height * 2;
        var items = new List<EnvelopeItem>(numbers.Count);
        foreach (int n in numbers)
            items.Add(new EnvelopeItem(n, vietnamese ? $"Lì xì {n}" : $"Lucky envelope {n}", frame.Bitmap, w, h));
        Envelopes.ItemsSource = items;
        Envelopes.Visibility = Visibility.Visible;
    }

    private void OnEnvelopeClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int number })
            EnvelopeClicked?.Invoke(number);
    }

    public void ShowScrollCard(string initialWish, string yearLine, bool vietnamese)
    {
        if (ApprovalPending) return;
        _scrollYearLine = yearLine;
        _scrollIndex = 0;

        string hint = vietnamese ? "Tên hoặc điều ước" : "Name or wish";
        ScrollPlaceholder.Text = hint;
        AutomationProperties.SetName(ScrollInput, hint);
        ScrollNextButton.Content = vietnamese ? "Chữ khác" : "Another phrase";
        ScrollGiveButton.Content = vietnamese ? "Cho mình tờ này" : "Give me the scroll";
        ScrollCloseButton.ToolTip = vietnamese ? "Đóng (Esc)" : "Close (Esc)";
        AutomationProperties.SetName(ScrollCloseButton, vietnamese ? "Đóng" : "Close");

        var wish = (initialWish ?? "").Trim();
        if (wish.Length > ScrollText.MaxLength) wish = wish[..ScrollText.MaxLength];
        ScrollInput.Text = wish;
        ScrollPlaceholder.Visibility = wish.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _scrollPaintTimer.Stop();
        ScrollCard.Visibility = Visibility.Visible;
        PaintScrollPreview();
        ScrollInput.CaretIndex = ScrollInput.Text.Length;
        ScrollInput.Focus();
        Keyboard.Focus(ScrollInput);
    }

    public void CloseScrollCard() => CloseScrollCard(focusInput: true);

    private void CloseScrollCard(bool focusInput)
    {
        _scrollPaintTimer.Stop();
        if (ScrollCard.Visibility == Visibility.Collapsed) return;
        ScrollCard.Visibility = Visibility.Collapsed;
        ScrollPreview.Source = null;
        if (focusInput && IsVisible && !ApprovalPending)
        {
            Input.Focus();
            Keyboard.Focus(Input);
        }
    }

    private void PaintScrollPreview()
    {
        var choice = ScrollText.Choose(ScrollInput.Text, _scrollIndex);
        try
        {
            ScrollPreview.Source = ScrollPainter.Paint(choice.Phrase, choice.For, _scrollYearLine);
            AutomationProperties.SetName(ScrollPreview, choice.Phrase);
        }
        catch (Exception ex)
        {
            Logs.Error($"season: scroll preview failed ({ex.GetType().Name})");
        }
    }

    private sealed record EnvelopeItem(int Number, string Label, BitmapSource Icon, double IconWidth, double IconHeight);

    // ------------------------------------------------------------------ held files

    private void OnShelfChanged()
    {
        if (Dispatcher.CheckAccess()) RefreshHeldFiles();
        else Dispatcher.BeginInvoke(RefreshHeldFiles);
    }

    private void RefreshHeldFiles()
    {
        int gen = ++_heldGen;
        var items = _shelf?.Items ?? [];
        if (items.Count == 0)
        {
            HeldFiles.ItemsSource = null;
            HeldFiles.Visibility = Visibility.Collapsed;
            return;
        }
        // Show chips at once, assuming they exist; offline drives/shares can take seconds per check.
        var guess = items.Select(f => (Exists: true, IsDir: !Path.HasExtension(f.Path))).ToArray();
        HeldFiles.ItemsSource = BuildChips(items, guess);
        HeldFiles.Visibility = Visibility.Visible;

        Task.Run(() => items.Select(f => (Exists: FileShelf.Exists(f), IsDir: Directory.Exists(f.Path))).ToArray())
            .ContinueWith(t =>
            {
                if (gen != _heldGen || !t.IsCompletedSuccessfully || t.Result.SequenceEqual(guess)) return;
                HeldFiles.ItemsSource = BuildChips(items, t.Result);
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private List<ChipItem> BuildChips(IReadOnlyList<HeldFile> items, (bool Exists, bool IsDir)[] state)
    {
        var chips = new List<ChipItem>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var f = items[i];
            bool exists = state[i].Exists;
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(f.Path));
            if (string.IsNullOrEmpty(name)) name = f.Path;
            chips.Add(new ChipItem
            {
                Path = f.Path,
                Name = name,
                ToolTip = exists ? f.Path : $"{f.Path} {T("(moved or deleted)", "(đã di chuyển hoặc xóa)")}",
                ForgetToolTip = T("Forget this file", "Quên tệp này"),
                ForgetLabel = T($"Forget {name}", $"Quên {name}"),
                Exists = exists,
                Icon = ShellIcons.Get(f.Path, exists && state[i].IsDir),
            });
        }
        return chips;
    }

    private void OnForgetChipClick(object sender, RoutedEventArgs e)
    {
        _drag = null;
        if (sender is FrameworkElement { Tag: string path })
            _shelf?.Remove(path);
    }

    private void OnChipMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ChipItem item } && item.Exists)
            _drag = (e.GetPosition(this), item);
        else
            _drag = null;
    }

    private void OnChipMouseUp(object sender, MouseButtonEventArgs e) => _drag = null;

    private void OnChipMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag is not { } drag || e.LeftButton != MouseButtonState.Pressed)
        {
            _drag = null;
            return;
        }
        if (sender is not DependencyObject chip ||
            sender is not FrameworkElement { DataContext: ChipItem item } ||
            !ReferenceEquals(item, drag.Item) ||
            !item.Exists)
            return;
        var pos = e.GetPosition(this);
        if (Math.Abs(pos.X - drag.Start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - drag.Start.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _drag = null;
        var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
        data.SetData(PetWindow.HeldChipFormat, true); // she refuses her own chips
        DragDropEffects result;
        try
        {
            result = DragDrop.DoDragDrop(chip, data,
                DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        catch (ExternalException ex)
        {
            Logs.Error($"held-files: drag-out failed ({ex.GetType().Name})");
            return;
        }
        if (result != DragDropEffects.None)
            _shelf?.Remove(item.Path);
        else
            ForgetIfGone(item.Path);
    }

    // Explorer's optimized move can report None, so also remove when the original is gone (checked off the UI thread).
    private async void ForgetIfGone(string path)
    {
        try
        {
            if (!await Task.Run(() => File.Exists(path) || Directory.Exists(path)))
                _shelf?.Remove(path);
        }
        catch (Exception ex) { Logs.Error($"held-files: check failed ({ex.GetType().Name})"); }
    }

    private sealed class ChipItem
    {
        public required string Path { get; init; }
        public required string Name { get; init; }
        public required string ToolTip { get; init; }
        public required string ForgetToolTip { get; init; }
        public required string ForgetLabel { get; init; }
        public required bool Exists { get; init; }
        public ImageSource? Icon { get; init; }
        public double Opacity => Exists ? 1.0 : 0.5;
        public Cursor Cursor => Exists ? Cursors.Hand : Cursors.Arrow;
    }

    private static class ShellIcons
    {
        private static readonly Dictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

        public static BitmapSource? Get(string path, bool isDir)
        {
            string ext = isDir ? "" : Path.GetExtension(path);
            string key = isDir ? "<dir>" : (ext.Length > 0 ? ext : "<file>");
            if (Cache.TryGetValue(key, out var cached)) return cached;

            BitmapSource? icon = null;
            var info = new SHFILEINFO();
            uint attrs = isDir ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;
            string query = isDir ? "folder" : "file" + ext;
            try
            {
                if (SHGetFileInfo(query, attrs, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(),
                        SHGFI_ICON | SHGFI_SMALLICON | SHGFI_USEFILEATTRIBUTES) != IntPtr.Zero &&
                    info.hIcon != IntPtr.Zero)
                {
                    icon = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    icon.Freeze();
                }
            }
            catch (Exception)
            {
                icon = null;
            }
            finally
            {
                if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon);
            }
            Cache[key] = icon;
            return icon;
        }

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_SMALLICON = 0x000000001;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
