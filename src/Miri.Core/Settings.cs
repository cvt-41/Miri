using System.Text.Json;
using System.Text.Json.Serialization;

namespace Miri.Core;

public sealed class MiriSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string OllamaUrl { get; set; } = "http://127.0.0.1:11434";
    public string ChatModel { get; set; } = "qwen3.5:4b";
    public string AlternateModel { get; set; } = "gemma4:e4b";
    public string FallbackModel { get; set; } = "qwen3:4b";
    /// <summary>Model used whenever a request includes an image (screenshots). Empty = use the normal chain.</summary>
    public string VisionModel { get; set; } = "gemma4:e4b";
    /// <summary>
    /// How long Ollama keeps a model in RAM after Miri's last request (Ollama duration, e.g. "15s", "5m").
    /// Short = models load only when you ask something and free their RAM right after. Vision models always unload at once.
    /// </summary>
    public string ModelKeepAlive { get; set; } = "15s";
    public int MaxAgentSteps { get; set; } = 8;
    public List<string> BlockedApps { get; set; } = new() { "KeePass", "Bitwarden", "1Password" };
    public const string DefaultChatHotkey = "Ctrl+Alt+K";
    /// <summary>Old default; clashed with other apps' quick-entry hotkeys (e.g. the Claude desktop app).</summary>
    private const string LegacyChatHotkey = "Ctrl+Alt+Space";

    public string ChatHotkey { get; set; } = DefaultChatHotkey;
    public string StopHotkey { get; set; } = "Ctrl+Alt+M";
    /// <summary>Music app used for "play &lt;song&gt;" when the user doesn't name one.</summary>
    public string MusicApp { get; set; } = "Sonora";
    public int Scale { get; set; } = 3;           // sprite pixel scale
    /// <summary>Now and then she teases you: switches the browser tab or the app in front (never types or clicks content).</summary>
    public bool Mischief { get; set; } = true;
    /// <summary>While Miri runs, the PC and its screen don't go to sleep on their own (tray: "Keep laptop awake").</summary>
    public bool KeepAwake { get; set; }
    /// <summary>"What's the weather?" uses Windows location (rounded to ~10 km, sent to Open-Meteo). Off = only cities you name or WeatherCity.</summary>
    public bool WeatherUseLocation { get; set; } = true;
    /// <summary>False until the first-start model picker was answered.</summary>
    public bool ModelSetupDone { get; set; }
    /// <summary>Look for a newer Miri on GitHub once a day at start (reads the public release list only).</summary>
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }
    /// <summary>City used for weather when location is off or unavailable (e.g. "Hanoi").</summary>
    public string WeatherCity { get; set; } = "";
    /// <summary>Miri lives in her house on the desktop (Miri.Home.exe; tray: "Miri's house").</summary>
    public bool House { get; set; }
    /// <summary>Enable Tết seasonal features; null follows SeasonCalendar.DefaultOn for this PC.</summary>
    public bool? Tet { get; set; }
    /// <summary>Tết flower variant: "mai" (yellow) or "dao" (pink).</summary>
    public string TetFlower { get; set; } = "mai";
    /// <summary>What she wears: "auto" (the Tết outfit in season), "none", "mai" or "dao".</summary>
    public string Outfit { get; set; } = "auto";
    /// <summary>The same for the other one: "auto", "everyday" or "tet".</summary>
    public string OtherOutfit { get; set; } = "auto";
    /// <summary>Spoken language: "auto" (follows the last chat message), "vi", or "en".</summary>
    public string Language { get; set; } = "auto";
    /// <summary>True when the last chat message was in English (used when <see cref="Language"/> is "auto"); before the first one, the language of Windows.</summary>
    public bool TetEnglish { get; set; } = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "vi";
    /// <summary>Whether Miri currently speaks English (from <see cref="Language"/> and <see cref="TetEnglish"/>).</summary>
    [JsonIgnore] public bool English => Language == "en" || Language != "vi" && TetEnglish;
    /// <summary>How often scenes play: "lively", "calm", or "off" (anything else counts as lively).</summary>
    public string Pace { get; set; } = "lively";
    /// <summary>One small task in the house is done quietly each day.</summary>
    public bool SmallHelp { get; set; } = true;

    private static string? _dataDir;

#if DEBUG
    private static string? DevDataDir => Environment.GetEnvironmentVariable("MIRI_DATA_DIR") is { Length: > 0 } d ? Path.GetFullPath(d) : null;
#else
    private static string? DevDataDir => null;
#endif

    /// <summary>".Dev" for a Debug build with its own data folder, so it can run beside the installed Miri; else empty.</summary>
    public static string DevSuffix => DevDataDir != null ? ".Dev" : "";

    /// <summary>%LOCALAPPDATA%\Miri (Debug builds: MIRI_DATA_DIR if set), created on first access.</summary>
    public static string DataDir
    {
        get
        {
            if (_dataDir != null) return _dataDir;
            var dir = DevDataDir ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Miri");
            Directory.CreateDirectory(dir);
            return _dataDir = dir;
        }
    }

    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>One lock for every Save in the process (UI thread, weather, model setup).</summary>
    private static readonly object SaveLock = new();

    /// <summary>Loads DataDir\settings.json; returns defaults if missing or corrupt. Problems go to miri-errors.log.</summary>
    public static MiriSettings Load()
    {
        try { return Load(SettingsPath, Logs.Error); }
        catch (Exception) { return new MiriSettings(); }
    }

    /// <summary>
    /// Loads <paramref name="path"/>. A file that doesn't parse is copied to settings.corrupt-yyyyMMdd-HHmmss.json
    /// in the same folder, then path + ".bak" is tried, then defaults. Never throws.
    /// </summary>
    public static MiriSettings Load(string path) => Load(path, null);

    private static MiriSettings Load(string path, Action<string>? log)
    {
        try
        {
            SafeFile.DeleteOrphanTempFiles(path);
            bool mainUnreadable = false;
            var loaded = File.Exists(path) ? TryRead(path, log, keepCorruptCopy: true, out mainUnreadable) : null;
            if (loaded == null)
            {
                // main file corrupt, unreadable, or missing (e.g. a failed File.Replace): use the backup
                var bak = path + ".bak";
                if (File.Exists(bak))
                {
                    loaded = TryRead(bak, log, keepCorruptCopy: false, out _);
                    if (loaded != null)
                    {
                        log?.Invoke($"Settings: loaded the backup {bak}");
                        // Missing or corrupt main: put the good backup back, so the next start doesn't keep another
                        // corrupt copy. Merely unreadable (e.g. a short sharing lock): it may be newer and valid,
                        // so use the backup for this session only and leave the main file alone.
                        if (!mainUnreadable)
                        {
                            try { lock (SaveLock) File.Copy(bak, path, overwrite: true); }
                            catch (Exception ex) { log?.Invoke($"Settings: could not restore {path} from the backup: {ex.Message}"); }
                        }
                    }
                }
            }
            if (loaded == null) return new MiriSettings();

            loaded.BlockedApps ??= new();
            if (string.IsNullOrWhiteSpace(loaded.ChatHotkey) ||
                string.Equals(loaded.ChatHotkey.Replace(" ", ""), LegacyChatHotkey, StringComparison.OrdinalIgnoreCase))
            {
                loaded.ChatHotkey = DefaultChatHotkey;   // migrate the old, clashing default
                // not over an unreadable main file, which may hold newer settings than the backup we loaded
                if (!mainUnreadable)
                    try { loaded.Save(path); } catch (Exception) { /* read-only file: the in-memory value still applies */ }
            }
            return loaded;
        }
        catch (Exception ex)
        {
            log?.Invoke($"Settings: could not load {path}: {ex.GetType().Name}: {ex.Message}");
            return new MiriSettings();
        }
    }

    /// <summary>
    /// Reads one settings file; null if it is unreadable (<paramref name="unreadable"/> = true) or doesn't parse
    /// (then a corrupt copy is kept, if asked).
    /// </summary>
    private static MiriSettings? TryRead(string file, Action<string>? log, bool keepCorruptCopy, out bool unreadable)
    {
        unreadable = false;
        string json;
        try { json = File.ReadAllText(file); }
        catch (Exception ex)
        {
            unreadable = true;
            log?.Invoke($"Settings: could not read {file}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<MiriSettings>(json, JsonOptions);
            if (loaded != null) return loaded;
            throw new JsonException("the file holds no settings object");
        }
        catch (Exception ex)
        {
            var note = "";
            if (keepCorruptCopy)
            {
                try
                {
                    var copy = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!,
                        $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                    File.Copy(file, copy, overwrite: true);
                    note = $"; copy kept as {copy}";
                }
                catch (Exception copyEx) { note = $"; could not keep a copy ({copyEx.Message})"; }
            }
            log?.Invoke($"Settings: {file} is corrupt ({ex.GetType().Name}: {ex.Message}){note}");
            return null;
        }
    }

    public void Save() => Save(SettingsPath);

    /// <summary>
    /// Writes a temp file next to <paramref name="path"/>, then swaps it in (the old file stays as path + ".bak"),
    /// so a crash mid-write never leaves a torn settings file. Thread-safe. Throws on I/O errors; callers catch.
    /// </summary>
    public void Save(string path)
    {
        lock (SaveLock)
        {
            // serialize inside the lock: the UI thread may change this object during a background save
            var json = JsonSerializer.Serialize(this, JsonOptions);
            SafeFile.WriteAllText(path, json);
        }
    }
}
