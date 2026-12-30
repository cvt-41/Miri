using System.Diagnostics;
using System.IO;
using Miri.Core;
using Miri.Pet;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Miri.App;

/// <summary>Notification-area icon: Talk, Feed, Model ▸, Pause/Resume pet, Let Miri tease me, Open data folder, Quit.</summary>
internal sealed partial class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Drawing.Font _talkFont;
    private readonly Forms.ToolStripMenuItem _modelMenu;
    private readonly Forms.ToolStripMenuItem _pauseItem;
    private readonly Forms.ToolStripMenuItem _tetMenu;
    private readonly Forms.ToolStripMenuItem _tetOnItem;
    private readonly Forms.ToolStripMenuItem _maiItem;
    private readonly Forms.ToolStripMenuItem _daoItem;
    private readonly MiriSettings _settings;
    private readonly PetController _pet;
    private readonly Func<IMiriBrain?> _brain;
    private readonly Seasons _seasons;
    private readonly Drawing.Icon _image;
    private readonly IntPtr _hIcon;

    /// <summary>True while the tray menu is up, so the kitten doesn't re-assert topmost over it.</summary>
    internal static bool MenuOpen { get; private set; }

    private readonly Forms.ToolStripMenuItem _feedGuest;
    private readonly Forms.ToolStripMenuItem _duoMenu;
    private readonly Forms.ToolStripMenuItem _paceLively;
    private readonly Forms.ToolStripMenuItem _paceCalm;
    private readonly Forms.ToolStripMenuItem _paceOff;
    private readonly Forms.ToolStripMenuItem _smallHelpItem;
    private readonly Forms.ToolStripMenuItem _otherOutfit;
    private PetController? _guest;

    private string T(string en, string vi) => _settings.English ? en : vi;

    /// <summary>Shows or hides the menu entries that depend on it; null = hide.</summary>
    public void SetGuest(ExtrasVisitor? who, PetController? guest)
    {
        _guest = guest;
        _guestIs = who;
        NameGuest();
        _feedGuest.Visible = guest != null;
        _duoMenu.Visible = guest != null;
        _smallHelpItem.Visible = guest != null;
        _otherOutfit.Visible = guest != null;
    }

    public event Action? LanguageChanged;

    private ExtrasVisitor? _guestIs;

    /// <summary>The name depends on the language, which can change with any message.</summary>
    private void NameGuest()
    {
        if (_guestIs?.NameIn(_settings.English) is not { } name) return;
        _feedGuest.Text = "Feed " + name;
        _duoMenu.Text = $"{name} and Miri";
        _smallHelpItem.Text = $"{name} helps a little";
        _otherOutfit.Text = $"{name}'s outfit";
    }

    public TrayIcon(SpriteSheet sheet, MiriSettings settings, PetController pet, Func<IMiriBrain?> brain,
                    Action openChat, Seasons seasons, HouseLife house, Action quit)
    {
        _settings = settings;
        _pet = pet;
        _brain = brain;
        _seasons = seasons;
        _quit = quit;

        (_image, _hIcon) = MakeIcon(sheet[PetAnimation.Sit].Frames[0]);

        var menu = _menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        menu.Opening += (_, _) => { UpdateTetMenu(); UpdateDuoMenu(); NameGuest(); };
        menu.Opened += (_, _) => MenuOpen = true;
        menu.Closed += (_, _) => MenuOpen = false;
        _talkFont = new Drawing.Font(Forms.Control.DefaultFont, Drawing.FontStyle.Bold);
        var talk = new Forms.ToolStripMenuItem($"Talk to Miri  ({settings.ChatHotkey})", null, (_, _) => Safe("Talk to Miri", openChat))
        {
            Font = _talkFont,
        };
        _modelMenu = new Forms.ToolStripMenuItem("Model");
        _modelMenu.DropDownItems.Add(new Forms.ToolStripMenuItem("(loading...)") { Enabled = false });
        _modelMenu.DropDownOpening += async (_, _) => await FillModelsAsync();
        _pauseItem = new Forms.ToolStripMenuItem("Pause pet", null, (_, _) => Safe("Pause pet", TogglePause));
        var feed = new Forms.ToolStripMenuItem("Feed Miri", null, (_, _) => Safe("Feed Miri", () => { if (!house.Fed()) pet.Feed(); }));
        _feedGuest = new Forms.ToolStripMenuItem { Visible = false };
        _feedGuest.Click += (_, _) => Safe("Feed guest", () => _guest?.Feed());
        var play = new Forms.ToolStripMenuItem("Play with Miri", null, (_, _) => Safe("Play with Miri", () => { if (pet.Playing) pet.StopPlay(); else pet.StartPlay(); }));
        var tease = new Forms.ToolStripMenuItem("Let Miri tease me") { Checked = settings.Mischief, CheckOnClick = true };
        tease.CheckedChanged += (_, _) => Safe("Let Miri tease me", () =>
        {
            _settings.Mischief = tease.Checked;
            _settings.Save();
        });
        var houseItem = new Forms.ToolStripMenuItem("Miri's house") { Checked = settings.House, CheckOnClick = true };
        houseItem.CheckedChanged += (_, _) => Safe("Miri's house", () =>
        {
            _settings.House = houseItem.Checked;
            _settings.Save();
            if (!houseItem.Checked) house.Stop(closeHouse: true);
            else if (!house.Start()) ShowBalloon(T("Miri's house", "Nhà của Miri"), T("The house app isn't installed with me. Open it yourself and I'll move in, meow.", "Chưa có ứng dụng nhà cài cùng Miri. Bạn tự mở lên là Miri dọn vào ngay nhé, meo."));
        });
        _duoMenu = new Forms.ToolStripMenuItem { Visible = false };
        _paceLively = new Forms.ToolStripMenuItem("Lively") { CheckOnClick = false };
        _paceCalm = new Forms.ToolStripMenuItem("Calm") { CheckOnClick = false };
        _paceOff = new Forms.ToolStripMenuItem("Off") { CheckOnClick = false };
        _paceLively.Click += (_, _) => Safe("Duo pace", () => SetPace("lively"));
        _paceCalm.Click += (_, _) => Safe("Duo pace", () => SetPace("calm"));
        _paceOff.Click += (_, _) => Safe("Duo pace", () => SetPace("off"));
        _duoMenu.DropDownItems.AddRange(new Forms.ToolStripItem[] { _paceLively, _paceCalm, _paceOff });
        _smallHelpItem = new Forms.ToolStripMenuItem { Visible = false, CheckOnClick = false };
        _smallHelpItem.Click += (_, _) => Safe("Small help", () =>
        {
            _settings.SmallHelp = !_settings.SmallHelp;
            _smallHelpItem.Checked = _settings.SmallHelp;
            _settings.Save();
        });
        UpdateDuoMenu();
        var outfit = ChoiceMenu("Miri's outfit", () => _settings.Outfit, c => { _settings.Outfit = c; _seasons.Refresh(); },
            ("auto", "Automatic (Tết outfit at Tết)"), ("none", "None"), ("mai", "Tết, mai (yellow)"), ("dao", "Tết, đào (pink)"));
        _otherOutfit = ChoiceMenu("", () => _settings.OtherOutfit, c => _settings.OtherOutfit = c,
            ("auto", "Automatic (Tết outfit at Tết)"), ("everyday", "Everyday"), ("tet", "Tết"));
        _otherOutfit.Visible = false;
        var language = ChoiceMenu("Language", () => _settings.Language, c => { _settings.Language = c; _seasons.Refresh(); LanguageChanged?.Invoke(); },
            ("auto", "Automatic (follows your messages)"), ("vi", "Tiếng Việt"), ("en", "English"));
        _tetMenu = new Forms.ToolStripMenuItem("Tết");
        _tetOnItem = new Forms.ToolStripMenuItem("Celebrate Tết") { CheckOnClick = false };
        _tetOnItem.Click += (_, _) => Safe("Celebrate Tết", () =>
        {
            bool on = !_tetOnItem.Checked;
            _tetOnItem.Checked = on;
            _settings.Tet = on;
            _seasons.Refresh();
            _settings.Save();
        });
        var flowerMenu = new Forms.ToolStripMenuItem("Flower");
        _maiItem = new Forms.ToolStripMenuItem("Mai (yellow)") { CheckOnClick = false };
        _daoItem = new Forms.ToolStripMenuItem("Đào (pink)") { CheckOnClick = false };
        _maiItem.Click += (_, _) => Safe("Tết flower", () =>
        {
            _settings.TetFlower = "mai";
            _maiItem.Checked = true;
            _daoItem.Checked = false;
            _seasons.Refresh();
            _settings.Save();
        });
        _daoItem.Click += (_, _) => Safe("Tết flower", () =>
        {
            _settings.TetFlower = "dao";
            _maiItem.Checked = false;
            _daoItem.Checked = true;
            _seasons.Refresh();
            _settings.Save();
        });
        flowerMenu.DropDownItems.AddRange(new Forms.ToolStripItem[] { _maiItem, _daoItem });
        var scrollItem = new Forms.ToolStripMenuItem("Xin chữ (calligraphy scroll)…", null, (_, _) => Safe("Xin chữ", () => _seasons.OpenScroll("")));
        _tetMenu.DropDownItems.AddRange(new Forms.ToolStripItem[] { _tetOnItem, flowerMenu, scrollItem });
        UpdateTetMenu();
        var loc = new Forms.ToolStripMenuItem("Use my location for weather") { Checked = settings.WeatherUseLocation, CheckOnClick = true };
        loc.CheckedChanged += (_, _) => Safe("Use my location for weather", () =>
        {
            _settings.WeatherUseLocation = loc.Checked;
            _settings.Save();
        });
        var awake = new Forms.ToolStripMenuItem("Keep laptop awake") { Checked = settings.KeepAwake };
        awake.Click += (_, _) => Safe("Keep laptop awake", () =>
        {
            bool on = !awake.Checked;
            if (!Win32.KeepAwake(on)) throw new InvalidOperationException("Windows refused the request.");
            awake.Checked = _settings.KeepAwake = on;
            _settings.Save();
        });
        if (settings.KeepAwake && !Win32.KeepAwake(true)) AppShell.Log("Keep laptop awake: Windows refused the request");
        var pick = new Forms.ToolStripMenuItem("Choose models…", null, (_, _) => Safe("Choose models", () => new ModelSetupWindow(_settings, brain).Show()));
        var startup = new Forms.ToolStripMenuItem("Start with Windows") { Checked = StartsWithWindows, CheckOnClick = true };
        startup.CheckedChanged += (_, _) => Safe("Start with Windows", () => SetStartWithWindows(startup.Checked));
        var updates = new Forms.ToolStripMenuItem("Check for updates…", null, async (_, _) => await CheckForUpdatesAsync(quietIfNone: false));
        var data = new Forms.ToolStripMenuItem("Open data folder", null, (_, _) => Safe("Open data folder", OpenDataFolder));
        var exit = new Forms.ToolStripMenuItem("Quit", null, (_, _) => Safe("Quit", quit));

        menu.Items.AddRange(new Forms.ToolStripItem[]
        {
            talk, feed, _feedGuest, play, new Forms.ToolStripSeparator(), _modelMenu, _pauseItem, tease, houseItem, outfit, _otherOutfit, language, _duoMenu, _smallHelpItem, _tetMenu, loc, awake, startup, pick, updates, data, new Forms.ToolStripSeparator(), exit,
        });

        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "Miri - pixel kitten assistant",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.BalloonTipClicked += async (_, _) => await UpdateClickedAsync();
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Safe("Talk to Miri", openChat); };
    }

    /// <summary>Runs a tray handler: a failure is logged and said in a balloon instead of escaping into the menu's message loop.</summary>
    private void Safe(string what, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            AppShell.Log($"Tray, {what}: {ex}");
            ShowBalloon(T($"{what} didn't work", $"Không làm được: {what}"), string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message);
        }
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Per-user autostart entry (HKCU Run): no admin needed, removed by the uninstaller.</summary>
    private static bool StartsWithWindows
    {
        get { try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Miri") != null; } catch { return false; } }
    }

    private static void SetStartWithWindows(bool on)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue("Miri", $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue("Miri", throwOnMissingValue: false);
    }

    private UpdateChecker.Release? _update;
    private readonly Action _quit;
    private bool _installing;

    /// <summary>Asks GitHub for a newer release; a balloon says so (click it to open the download page).</summary>
    public async Task CheckForUpdatesAsync(bool quietIfNone)
    {
        try
        {
            var newer = await UpdateChecker.NewerReleaseAsync();
            _settings.LastUpdateCheck = DateTime.Now;
            try { _settings.Save(); } catch { }
            if (newer != null)
            {
                _update = newer;
                ShowBalloon(T($"Miri {newer.Version} is out!", $"Đã có Miri {newer.Version}!"),
                    T($"You have {UpdateChecker.Current.ToString(3)}. Click here to " + (newer.SetupUrl != null ? "update, meow." : "open the download page, meow."),
                      $"Bạn đang dùng {UpdateChecker.Current.ToString(3)}. Bấm vào đây để " + (newer.SetupUrl != null ? "cập nhật nhé, meo." : "mở trang tải về nhé, meo.")));
            }
            else if (!quietIfNone) { _update = null; ShowBalloon(T("Miri is up to date", "Miri đã là bản mới nhất"), T($"Version {UpdateChecker.Current.ToString(3)} is the newest, meow.", $"Phiên bản {UpdateChecker.Current.ToString(3)} đã là mới nhất rồi, meo.")); }
        }
        catch (Exception ex)
        {
            AppShell.Log("Update check failed: " + ex.Message);
            if (!quietIfNone) ShowBalloon(T("Couldn't check for updates", "Không kiểm tra được bản cập nhật"), T("Is the internet on? Try again later.", "Mạng có bật không? Bạn thử lại sau nhé."));
        }
    }

    /// <summary>Balloon clicked: with the user's OK, download the release's Miri-Setup.exe and run it in update mode.</summary>
    private async Task UpdateClickedAsync()
    {
        if (_update is not { } u || _installing) return;
        if (u.SetupUrl == null) { OpenUpdatePage(); return; }   // release without an installer attached
        var ok = Forms.MessageBox.Show(
            T($"Update Miri to {u.Version} now?\n\nMiri downloads the installer from GitHub (about 80 MB), closes, and comes back updated. Your chats and settings are kept.",
              $"Cập nhật Miri lên bản {u.Version} ngay bây giờ?\n\nMiri sẽ tải bộ cài từ GitHub (khoảng 80 MB), tự đóng rồi mở lại bản mới. Tin nhắn và cài đặt của bạn vẫn được giữ nguyên."),
            T("Update Miri", "Cập nhật Miri"), Forms.MessageBoxButtons.YesNo, Forms.MessageBoxIcon.Question);
        if (ok != Forms.DialogResult.Yes) return;
        _installing = true;
        try
        {
            ShowBalloon(T("Downloading the update…", "Đang tải bản cập nhật…"), T("Miri will restart by herself when it's ready, meow.", "Xong là Miri sẽ tự mở lại nhé, meo."));
            var setup = await UpdateChecker.DownloadSetupAsync(u);
            // Inno Setup silent update: no wizard, no Ollama, Start with Windows left as it was; it restarts Miri when done
            var psi = new ProcessStartInfo(setup, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=\"\"") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
            psi.Environment["MIRI_UPDATE"] = "1";   // still understood by installers up to v0.3.2 (PowerShell)
            Process.Start(psi)?.Dispose();
            _quit();
        }
        catch (Exception ex)
        {
            AppShell.Log("Update failed: " + ex.Message);
            ShowBalloon(T("Update failed", "Cập nhật thất bại"), T("Opening the download page instead, meow.", "Miri mở trang tải về để bạn tự tải nhé, meo."));
            OpenUpdatePage();
        }
        finally { _installing = false; }
    }

    private void OpenUpdatePage()
    {
        var url = _update?.Url;
        if (url == null || !url.StartsWith($"https://github.com/{UpdateChecker.Repo}/", StringComparison.OrdinalIgnoreCase)) return;   // only ever our own release page
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch { }
    }

    public void ShowBalloon(string title, string text)
    {
        try { _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.Info); } catch { }
    }

    private async Task FillModelsAsync()
    {
        Forms.ToolStripMenuItem? loading = null;
        try
        {
            var brain = _brain();
            var oldItems = _modelMenu.DropDownItems.Cast<Forms.ToolStripItem>().ToArray();
            _modelMenu.DropDownItems.Clear();
            foreach (var old in oldItems) old.Dispose();
            if (brain == null)
            {
                _modelMenu.DropDownItems.Add(new Forms.ToolStripMenuItem("(brain not loaded)") { Enabled = false });
                return;
            }
            loading = new Forms.ToolStripMenuItem("(asking Ollama...)") { Enabled = false };
            _modelMenu.DropDownItems.Add(loading);

            IReadOnlyList<string> models;
            try { models = await brain.AvailableModelsAsync(); }
            catch { models = Array.Empty<string>(); }

            // never empty the open dropdown here: it would jump to the screen's top-left
            if (!_modelMenu.DropDownItems.Contains(loading)) return;   // reopened meanwhile: the newer call fills it
            if (models.Count == 0)
            {
                loading.Text = "(Ollama not reachable)";
                return;
            }
            string active = brain.ActiveModel;
            foreach (var m in models)
            {
                var name = m;
                var item = new Forms.ToolStripMenuItem(name)
                {
                    Checked = string.Equals(name, active, StringComparison.OrdinalIgnoreCase),
                    CheckOnClick = false,
                };
                item.Click += (_, _) => Safe("Switch model", () =>
                {
                    brain.ActiveModel = name;
                    _settings.ChatModel = name;
                    foreach (Forms.ToolStripMenuItem other in _modelMenu.DropDownItems.OfType<Forms.ToolStripMenuItem>())
                        other.Checked = ReferenceEquals(other, item);
                    _settings.Save();   // last: the switch and its tick mark stand even if saving fails
                });
                _modelMenu.DropDownItems.Add(item);
            }
            _modelMenu.DropDownItems.Remove(loading);
            loading.Dispose();
            loading = null;
        }
        catch (Exception ex)
        {
            AppShell.Log("Tray, Model menu: " + ex);
            if (loading is { IsDisposed: false }) loading.Text = "(couldn't list models)";
        }
    }

    /// <summary>A submenu where one choice is ticked; the first one also for a value it doesn't know.</summary>
    private Forms.ToolStripMenuItem ChoiceMenu(string text, Func<string?> current, Action<string> set, params (string Id, string Label)[] choices)
    {
        var menu = new Forms.ToolStripMenuItem(text);
        foreach (var (id, label) in choices)
            menu.DropDownItems.Add(new Forms.ToolStripMenuItem(label, null, (_, _) => Safe(string.IsNullOrEmpty(menu.Text) ? "Outfit" : menu.Text, () => { set(id); _settings.Save(); })) { Tag = id });
        menu.DropDownOpening += (_, _) =>
        {
            string on = Array.Exists(choices, c => c.Id == current()) ? current()! : choices[0].Id;
            foreach (Forms.ToolStripMenuItem item in menu.DropDownItems) item.Checked = (string?)item.Tag == on;
        };
        return menu;
    }

    private void SetPace(string pace)
    {
        _settings.Pace = pace;
        UpdateDuoMenu();
        _settings.Save();
    }

    private void UpdateDuoMenu()
    {
        string pace = _settings.Pace is "calm" or "off" ? _settings.Pace : "lively";
        _paceLively.Checked = pace == "lively";
        _paceCalm.Checked = pace == "calm";
        _paceOff.Checked = pace == "off";
        _smallHelpItem.Checked = _settings.SmallHelp;
    }

    private void UpdateTetMenu()
    {
        _tetMenu.Visible = SeasonCalendar.Tet(HouseClock.Now) != null;
        _tetOnItem.Checked = _seasons.IsEnabled;
        bool dao = string.Equals(_settings.TetFlower, "dao", StringComparison.OrdinalIgnoreCase);
        _maiItem.Checked = !dao;
        _daoItem.Checked = dao;
    }

    private void TogglePause()
    {
        _pet.Paused = !_pet.Paused;
        _pauseItem.Text = _pet.Paused ? "Resume pet" : "Pause pet";
        _pauseItem.Checked = _pet.Paused;
    }

    private static void OpenDataFolder() =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{MiriSettings.DataDir}\"") { UseShellExecute = true })?.Dispose();

    /// <summary>Tray icon = the kitten's head from the first Sit frame, scaled 2x with nearest neighbour.</summary>
    private static (Drawing.Icon, IntPtr) MakeIcon(SpriteFrame frame)
    {
        // head region: columns 5..22, rows 2..19 (18x18)
        const int cx = 5, cy = 2, n = 18, s = 2;
        using var bmp = new Drawing.Bitmap(n * s, n * s, Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int sx = cx + x, sy = cy + y;
                uint c = (sx < frame.Width && sy < frame.Height) ? frame.Pixels[sy * frame.Width + sx] : 0;
                var color = Drawing.Color.FromArgb(unchecked((int)c));
                for (int dy = 0; dy < s; dy++)
                    for (int dx = 0; dx < s; dx++)
                        bmp.SetPixel(x * s + dx, y * s + dy, color);
            }
        IntPtr h = bmp.GetHicon();
        return (Drawing.Icon.FromHandle(h), h);
    }

    private int _disposed;

    /// <summary>Idempotent and thread-safe: also called from ProcessExit / unhandled-exception paths.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _icon.Visible = false; } catch { }   // removes the notification-area icon (no stale ghost)
        try { _icon.Dispose(); } catch { }
        try { _menu.Dispose(); } catch { }
        try { _talkFont.Dispose(); } catch { }
        try { _image.Dispose(); } catch { }
        Win32.DestroyIcon(_hIcon);
    }
}
