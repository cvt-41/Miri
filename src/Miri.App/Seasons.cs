using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Miri.Brain;
using Miri.Core;
using Miri.Pet;

namespace Miri.App;

/// <summary>What to wear, from the choice in the tray and the season. Unknown choices count as "auto".</summary>
internal static class Wardrobe
{
    public static Outfit Hers(string? choice, bool inSeason, string? flower) => choice switch
    {
        "none" => Outfit.None,
        "mai" => Outfit.TetMai,
        "dao" => Outfit.TetDao,
        _ when !inSeason => Outfit.None,
        _ => string.Equals(flower, "dao", StringComparison.OrdinalIgnoreCase) ? Outfit.TetDao : Outfit.TetMai,
    };

    public static string Other(string? choice, bool inSeason) =>
        choice == "tet" || choice != "everyday" && inSeason ? "tet" : "normal";
}

/// <summary>Coordinates Tết outfit, calm days, daily notes, lucky envelopes and xin chữ scrolls on the UI thread.</summary>
internal sealed class Seasons
{
    private readonly MiriSettings _settings;
    private readonly PetController _pet;
    private readonly BubbleWindow _bubble;
    private readonly FileShelf _shelf;
    private readonly List<PropWindow> _props = new();
    private SeasonState? _state;

    private bool _dirty = true;
    private DateOnly _lastDay;
    private bool _lastEnabled;
    private bool _lastVietnamese;
    private string _lastFlower = "";
    private string? _lastOutfit;

    public Seasons(MiriSettings settings, PetController pet, BubbleWindow bubble, FileShelf shelf)
    {
        _settings = settings;
        _pet = pet;
        _bubble = bubble;
        _shelf = shelf;
        _bubble.EnvelopeClicked += OpenEnvelope;
        _bubble.ScrollGiveRequested += GiveScroll;
    }

    // Lazy so season.json is never touched when Tết is off or out of season.
    private SeasonState State => _state ??= SeasonState.Load(SeasonState.DefaultPath);

    public bool IsEnabled => _settings.Tet ?? SeasonCalendar.DefaultOn(
        CultureInfo.CurrentCulture.Name,
        CultureInfo.CurrentUICulture.Name,
        TimeZoneInfo.Local.Id);

    /// <summary>The days of the Tết outfit and room, whatever is worn.</summary>
    public bool InSeason { get; private set; }

    private static string OutputFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Miri");

    public void Refresh()
    {
        var now = HouseClock.Now;
        var today = DateOnly.FromDateTime(now);
        bool enabled = IsEnabled;
        bool vi = !_settings.English;
        string flower = _settings.TetFlower ?? "mai";
        if (!_dirty && _settings.Outfit == _lastOutfit && today == _lastDay && enabled == _lastEnabled && vi == _lastVietnamese &&
            string.Equals(flower, _lastFlower, StringComparison.OrdinalIgnoreCase))
            return;

        _dirty = false;
        _lastOutfit = _settings.Outfit;
        _lastDay = today;
        _lastEnabled = enabled;
        _lastVietnamese = vi;
        _lastFlower = flower;

        var tet = enabled ? SeasonCalendar.Tet(now) : null;
        InSeason = tet is { Outfit: true };
        _pet.Outfit = Wardrobe.Hers(_settings.Outfit, InSeason, flower);
        _pet.CalmDays = tet is { CalmDays: true };

        if (tet == null || tet.EnvelopesReady <= 0)
        {
            _bubble.SetEnvelopes(Array.Empty<int>(), vi);
            return;
        }

        var opened = State.Opened(tet.Mung1.Year);
        var ready = new List<int>(tet.EnvelopesReady);
        for (int n = 1; n <= tet.EnvelopesReady; n++)
            if (!opened.Contains(n)) ready.Add(n);
        _bubble.SetEnvelopes(ready, vi);
    }

    public void Tick()
    {
        Refresh();
        if (!IsEnabled) return;
        var now = HouseClock.Now;
        if (SeasonCalendar.Tet(now) is not { } tet) return;

        bool wantCarp = tet.OngTaoDay && PetController.IdleMilliseconds() < 10_000;
        bool wantFireworks = SeasonCalendar.IsGiaoThua(now);
        if (!wantCarp && !wantFireworks) return;
        // Check environment before Once so a blocked prop can still play later the same day.
        if (!SystemParameters.ClientAreaAnimation || !Win32.CanShowProp()) return;

        int year = tet.Mung1.Year;
        if (wantFireworks && State.Once(year, "fireworks")) PlayFireworks();
        if (wantCarp && State.Once(year, "carp")) PlayCarp();
    }

    internal void PlayCarp() => ShowProp(w => w.StartCarp(_pet.Bounds));

    internal void PlayFireworks()
    {
        _pet.StayUp();   // midnight is past her bedtime
        ShowProp(w => w.StartFireworks(_pet.Bounds));
    }

    public void Stop()
    {
        foreach (var w in _props.ToArray())
            w.CloseSafe();
        _props.Clear();
    }

    private void ShowProp(Action<PropWindow> start)
    {
        PropWindow? win = null;
        try
        {
            win = new PropWindow();
            var captured = win;
            _props.Add(captured);
            captured.Closed += (_, _) => _props.Remove(captured);
            start(captured);
        }
        catch (Exception ex)
        {
            Logs.Error($"season: prop failed ({ex.GetType().Name})");
            if (win != null)
            {
                _props.Remove(win);
                win.CloseSafe();
            }
        }
    }

    public void OnBubbleOpened(bool busy, bool approvalPending)
    {
        Refresh();
        if (busy || approvalPending || !IsEnabled) return;
        var now = HouseClock.Now;
        if (SeasonCalendar.Tet(now) is not { } tet) return;
        int year = tet.Mung1.Year;
        bool vi = !_settings.English;

        if (tet.Greeting)
        {
            if (State.Once(year, "greeting"))
                _bubble.AppendNote(TetText.Note("greeting", vi));
        }
        else if (tet.Countdown)
        {
            if (State.Once(year, $"countdown-{DateOnly.FromDateTime(now):yyyy-MM-dd}"))
                _bubble.AppendNote(TetCountdown.Answer(now, vi ? Lang.Vietnamese : Lang.English));
        }
        if (tet.OngTaoDay && State.Once(year, "carpNote"))
            _bubble.AppendNote(TetText.Note("carp", vi));
    }

    public void NoteChatLanguage(string text)
    {
        if (TextUtil.EitherLanguage(text)) return;
        bool english = TextUtil.DetectLanguage(text) == Lang.English;
        if (_settings.TetEnglish == english) return;
        _settings.TetEnglish = english;
        try { _settings.Save(); }
        catch (Exception ex) { Logs.Error($"season: could not save settings ({ex.GetType().Name})"); }
        Refresh();
    }

    public void OpenScroll(string wish)
    {
        if (_bubble.ApprovalPending) return;
        _bubble.ShowAbove(_pet.Bounds, focusInput: true);
        _bubble.ShowScrollCard(wish, ScrollYearLine(HouseClock.Now), !_settings.English);
    }

    private void OpenEnvelope(int number)
    {
        var now = HouseClock.Now;
        if (!IsEnabled || SeasonCalendar.Tet(now) is not { } tet || tet.EnvelopesReady <= 0)
        {
            _dirty = true;
            Refresh();
            return;
        }
        if (!State.Open(tet.Mung1.Year, number, tet.EnvelopesReady))
        {
            _dirty = true;
            Refresh();
            return;
        }
        _dirty = true;
        Refresh();

        bool vi = !_settings.English;
        var (wish, sticker) = TetText.Envelope(number, tet.Mung1.Year, vi);
        _bubble.AppendNote(wish);
        _pet.Play(PetAnimation.Happy, 1.5);
        if (sticker != null)
        {
            SaveToShelf(
                () => ScaleNearest(TetArt.Sticker(sticker), 512),
                sticker,
                now,
                vi,
                "sticker",
                "sticker",
                "Miri không lưu được nhãn dán vào Pictures\\Miri.",
                "Couldn't save the sticker to Pictures\\Miri.");
        }
    }

    private void GiveScroll(string input, int index)
    {
        var now = HouseClock.Now;
        bool vi = !_settings.English;
        var choice = ScrollText.Choose(input, index);
        if (SaveToShelf(
                () => ScrollPainter.Paint(choice.Phrase, choice.For, ScrollYearLine(now)),
                choice.Phrase,
                now,
                vi,
                "scrollReady",
                "scroll",
                "Miri không lưu được tờ chữ vào Pictures\\Miri.",
                "Couldn't save the scroll to Pictures\\Miri."))
        {
            _bubble.CloseScrollCard();
            _pet.Play(PetAnimation.Happy, 1.5);
        }
    }

    private bool SaveToShelf(Func<BitmapSource> render, string label, DateTime now, bool vi,
        string readyKey, string failKind, string failNoteVi, string failNoteEn)
    {
        string folder = OutputFolder;
        string path;
        try
        {
            path = ScrollPainter.Save(render(), folder, label, now);
        }
        catch (Exception ex)
        {
            Logs.Error($"season: could not save {failKind} ({ex.GetType().Name})");
            _bubble.AppendNote(vi ? failNoteVi : failNoteEn);
            return false;
        }
        var r = _shelf.Add(new[] { path });
        _bubble.AppendNote(r.OverLimit > 0
            ? TetText.Note("pawsFull", vi).Replace("{folder}", folder)
            : TetText.Note(readyKey, vi));
        return true;
    }

    private static string ScrollYearLine(DateTime now)
    {
        int y = SeasonCalendar.Tet(now)?.Mung1.Year ?? SeasonCalendar.NextTet(now)?.Year ?? now.Year;
        return $"Xuân {TetText.YearName(y)} {y}";
    }

    // Use raw pixels (not frame.Bitmap) so the alpha=1 grab halo isn't baked into saved stickers.
    private static BitmapSource ScaleNearest(SpriteFrame frame, int size)
    {
        var dst = new uint[size * size];
        for (int y = 0; y < size; y++)
        {
            int sy = y * frame.Height / size * frame.Width;
            int dy = y * size;
            for (int x = 0; x < size; x++)
                dst[dy + x] = frame.Pixels[sy + x * frame.Width / size];
        }
        var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, dst, size * 4);
        bmp.Freeze();
        return bmp;
    }
}
