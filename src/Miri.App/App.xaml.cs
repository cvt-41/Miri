using System.IO;
using System.Windows;
using System.Windows.Threading;
using Miri.Core;
using Miri.Pet;

namespace Miri.App;

public partial class App : System.Windows.Application
{
    /// <summary>Optional hook for local, uncommitted extensions; compiles to nothing without one.</summary>
    partial void AddLocalExtras();

    private Mutex? _mutex;
    private PetController? _pet;
    private PetWindow? _petWindow;
    private BubbleWindow? _bubble;
    private HighlightWindow? _highlight;
    private AppShell? _shell;
    private TrayIcon? _tray;
    private HotkeyManager? _hotkeys;
    private Composition.Parts? _parts;
    private Miri.Hands.UiaSurfaceFinder? _surfaces;
    private Mischief? _mischief;
    private Seasons? _seasons;
    private HouseLife? _house;
    private Visitor? _visitor;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _mutex = new Mutex(true, @"Local\Miri.PixelKitten.SingleInstance" + MiriSettings.DevSuffix, out bool first);
        if (!first)
        {
            _mutex.Dispose();
            _mutex = null;
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            AppShell.Log("Unhandled UI exception: " + args.Exception);
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppShell.Log("Unobserved task exception: " + args.Exception);
            args.SetObserved();
        };

        PetController.RestorePointer();   // in case a crash mid-hug left the pointer hidden
        Step("settings");
        var settings = MiriSettings.Load();
        string exeDir = AppContext.BaseDirectory;

        // sprites: user-edited png+json next to the exe wins; otherwise generate and export once
        string exportDir = SpriteFactory.FindRepoSpriteDir(exeDir) ?? Path.Combine(exeDir, "assets", "sprites");
        Step("sprites");
        var sheet = SpriteFactory.LoadOrCreate(exeDir, exportDir);

        Step("pet");
        var pet = _pet = new PetController(sheet, settings.Scale);
        pet.SurfaceFinder = _surfaces = new Miri.Hands.UiaSurfaceFinder();   // drop onto video players etc.
        Step("pet window");
        _petWindow = new PetWindow(pet);
        _petWindow.Show();                       // sets ScreenMetrics from the real DPI

        Step("bubble");
        var shelf = FileShelf.Load(FileShelf.DefaultPath);
        _bubble = new BubbleWindow(shelf, settings);
        IntPtr bubbleHwnd = _bubble.Handle;      // created now so the brain can exclude it
        _highlight = new HighlightWindow();

        Step("shell + brain");
        _seasons = new Seasons(settings, pet, _bubble, shelf);
        _shell = new AppShell(settings, pet, _petWindow, _bubble, _highlight, shelf, _seasons);
        try
        {
            _parts = Composition.Create(settings, _shell, _shell, bubbleHwnd);
            _shell.AttachBrain(_parts.Brain);
        }
        catch (Exception ex)
        {
            _shell.ReportStartupError("My brain didn't start", ex, "Não Miri không khởi động được");
        }

        Step("tray");
        var (shell, seasons) = (_shell, _seasons);
        var extras = LoadExtras();
        _shell.Extras = extras;
        _house = new HouseLife(pet, () => shell.IsBusy || shell.BubbleOpen || _visitor?.Playing == true, () => seasons.InSeason, extras);
        _house.Touched += () => _mischief?.Wait();
        _house.PapersOpened += papers => NotebookWindow.Open(papers, extras!.Backs, settings);
        if (extras != null)
        {
            _visitor = new Visitor(pet, _house, extras, shell, settings, () => seasons.InSeason);
            extras.Said += t => shell.Say(shell.In(t));
            extras.Advanced += s =>
            {
                if (s.Note is not { } note) return;
                pet.Play(PetAnimation.Happy, 2);
                shell.ShowNote(shell.In(note));
            };
        }
        _tray = new TrayIcon(sheet, settings, pet, () => _shell.Brain, _shell.OpenChat, _seasons, _house, Quit);
        _tray.LanguageChanged += shell.OnLanguageChanged;
        if (_visitor is { } visitor) visitor.Changed += () => _tray.SetGuest(extras?.Visitor, visitor.Pet);
        // Best effort: never leave a stale tray icon behind when the process dies without OnExit.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { DisposeTray(); PetController.RestorePointer(); };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            AppShell.Log("Unhandled exception: " + args.ExceptionObject);
            if (args.IsTerminating) DisposeTray();
        };

        Step("hotkeys");
        _hotkeys = new HotkeyManager(_petWindow.Handle);
        bool en = settings.English;
        var problems = new List<string>();
        if (!_hotkeys.Register(settings.ChatHotkey, _shell.OpenChat, out var err1, en))
            problems.Add(en
                ? $"Chat hotkey: {err1} Click me or the tray icon to chat instead."
                : $"Phím tắt trò chuyện: {err1} Bạn bấm vào Miri hoặc biểu tượng khay để trò chuyện nhé.");
        if (!_hotkeys.Register(settings.StopHotkey, _shell.StopCurrent, out var err2, en))
            problems.Add(en ? $"Stop hotkey: {err2}" : $"Phím tắt dừng: {err2}");
        if (problems.Count > 0)
        {
            string fix = en
                ? $"To pick another combo, edit \"ChatHotkey\" / \"StopHotkey\" in {MiriSettings.SettingsPath} and restart Miri."
                : $"Để đổi tổ hợp khác, bạn sửa \"ChatHotkey\" / \"StopHotkey\" trong {MiriSettings.SettingsPath} rồi mở lại Miri nhé.";
            _tray.ShowBalloon(en ? "Miri: hotkey problem" : "Miri: lỗi phím tắt", string.Join("\n", problems) + "\n" + fix);
            _shell.ShowNote(string.Join(" ", problems) + " " + fix);
            AppShell.Log("Hotkey registration failed: " + string.Join(" | ", problems));
        }

        Step("start");
        _seasons.Refresh();
        pet.Start();
        _mischief = new Mischief(settings, pet, () => shell.IsBusy || shell.BubbleOpen || _visitor?.Playing == true, _seasons.Tick);
        _visitor?.Watch(_mischief);
        _mischief.Start();
        if (settings.House)
        {
            Step("house");
            try { _house.Start(); } catch (Exception ex) { AppShell.Log("House: " + ex); }
        }
        AddLocalExtras();
        if (!settings.ModelSetupDone) { Step("model picker"); new ModelSetupWindow(settings, () => shell.Brain).Show(); }
        Step("ready");
        if (settings.CheckForUpdates && DateTime.Now - settings.LastUpdateCheck > TimeSpan.FromDays(1))
            _ = _tray.CheckForUpdatesAsync(quietIfNone: true);   // once a day; only speaks up when there is something new   // first start: pick models for this PC
    }

    private static Extras? LoadExtras()
    {
        using var file = typeof(App).Assembly.GetManifestResourceStream("extras.dat");
        if (file == null) return null;
        using var all = new MemoryStream();
        file.CopyTo(all);
        if (ExtrasPack.Read(all.ToArray()) is not { } pack) return null;
        var state = ExtrasState.Load(ExtrasState.DefaultPath);
        return new Extras(pack, state, () => state.Save(ExtrasState.DefaultPath), () => HouseClock.Now);
    }

    /// <summary>Startup trail in %LOCALAPPDATA%\Miri\startup.log (rewritten each launch): the last line shows where a crash happened.</summary>
    private static void Step(string what)
    {
        try
        {
            var path = Path.Combine(MiriSettings.DataDir, "startup.log");
            if (what == "settings") File.WriteAllText(path, "");
            File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {what}{Environment.NewLine}");
        }
        catch { }
    }

    private void DisposeTray()
    {
        try { _tray?.Dispose(); } catch { }
    }

    private void Quit()
    {
        if (_bubble != null) _bubble.AllowClose = true;
        Shutdown();
    }

    /// <summary>
    /// What acts on its own stops first, then what it uses. The windows are already closed here. Every wait is
    /// bounded: the updater quits Miri right after starting the installer.
    /// </summary>
    protected override void OnExit(ExitEventArgs e)
    {
        PetController.RestorePointer();
        try { _mischief?.Stop(); } catch { }   // puts a pulled-back song back
        try { _house?.Stop(closeHouse: false); } catch { }
        try { _visitor?.Leave(); } catch { }
        try { _seasons?.Stop(); } catch { }
        try { _pet?.Stop(); } catch { }
        try { _shell?.Shutdown(); } catch { }  // cancels a running chat before the brain goes
        try { _hotkeys?.Dispose(); } catch { }
        DisposeTray();
        if (_parts != null)
            foreach (var d in _parts.Disposables)
                try { d.Dispose(); } catch { }
        try { _surfaces?.Dispose(); } catch { }
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
