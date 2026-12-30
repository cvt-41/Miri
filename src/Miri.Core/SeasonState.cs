using System.Text.Json;

namespace Miri.Core;

/// <summary>
/// Per-year persisted state for the Tết season (opened envelopes and one-time flags).
/// Thread-safe; load/save errors are logged without file contents or paths.
/// </summary>
public sealed class SeasonState
{
    public static string DefaultPath => Path.Combine(MiriSettings.DataDir, "season.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly string _path;
    private int _year;
    private readonly SortedSet<int> _opened;
    private readonly HashSet<string> _done;

    private sealed class StateData
    {
        public int Year { get; set; }
        public int[]? Opened { get; set; }
        public string[]? Done { get; set; }
    }

    private SeasonState(string path, int year, IEnumerable<int> opened, IEnumerable<string> done)
    {
        _path = path;
        _year = year;
        _opened = new SortedSet<int>(opened);
        _done = new HashSet<string>(done, StringComparer.Ordinal);
    }

    /// <summary>Loads <paramref name="path"/>; falls back to path + ".bak", then empty. Never throws.</summary>
    public static SeasonState Load(string path)
    {
        try
        {
            SafeFile.DeleteOrphanTempFiles(path);
            bool mainUnreadable = false;
            var data = File.Exists(path) ? TryRead(path, out mainUnreadable) : null;
            if (data == null)
            {
                var bak = path + ".bak";
                if (File.Exists(bak))
                {
                    data = TryRead(bak, out _);
                    if (data != null && !mainUnreadable)
                    {
                        try { File.Copy(bak, path, overwrite: true); }
                        catch (Exception ex) { Logs.Error($"season: could not restore backup ({ex.GetType().Name})"); }
                    }
                }
            }
            return new SeasonState(
                path,
                data?.Year ?? 0,
                data?.Opened ?? Array.Empty<int>(),
                (data?.Done ?? Array.Empty<string>()).Where(k => !string.IsNullOrWhiteSpace(k)));
        }
        catch (Exception ex)
        {
            Logs.Error($"season: could not load ({ex.GetType().Name})");
            return new SeasonState(path, 0, Array.Empty<int>(), Array.Empty<string>());
        }
    }

    /// <summary>Marks envelope <paramref name="number"/> (1..ready) opened for <paramref name="tetYear"/>; returns true only on first open.</summary>
    public bool Open(int tetYear, int number, int ready)
    {
        if (tetYear <= 0 || number < 1 || number > ready) return false;
        lock (_lock)
        {
            if (!PrepareYearLocked(tetYear)) return false;
            if (!_opened.Add(number)) return false;
            SaveLocked();
            return true;
        }
    }

    /// <summary>Returns opened envelope numbers for <paramref name="tetYear"/> in ascending order.</summary>
    public IReadOnlyList<int> Opened(int tetYear)
    {
        lock (_lock)
            return tetYear == _year ? _opened.ToArray() : Array.Empty<int>();
    }

    /// <summary>Records <paramref name="key"/> once per <paramref name="tetYear"/>; returns true only the first time.</summary>
    public bool Once(int tetYear, string key)
    {
        if (tetYear <= 0 || string.IsNullOrWhiteSpace(key)) return false;
        lock (_lock)
        {
            if (!PrepareYearLocked(tetYear)) return false;
            if (!_done.Add(key)) return false;
            SaveLocked();
            return true;
        }
    }

    private bool PrepareYearLocked(int tetYear)
    {
        if (tetYear < _year) return false;
        if (tetYear > _year)
        {
            _year = tetYear;
            _opened.Clear();
            _done.Clear();
        }
        return true;
    }

    private void SaveLocked()
    {
        try
        {
            var data = new StateData
            {
                Year = _year,
                Opened = _opened.ToArray(),
                Done = _done.ToArray(),
            };
            SafeFile.WriteAllText(_path, JsonSerializer.Serialize(data, JsonOptions));
        }
        catch (Exception ex)
        {
            Logs.Error($"season: could not save ({ex.GetType().Name})");
        }
    }

    private static StateData? TryRead(string file, out bool unreadable)
    {
        unreadable = false;
        string json;
        try { json = File.ReadAllText(file); }
        catch (Exception ex)
        {
            unreadable = true;
            Logs.Error($"season: could not read ({ex.GetType().Name})");
            return null;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<StateData>(json, JsonOptions);
            if (loaded == null) throw new JsonException("the file holds no state object");
            return loaded;
        }
        catch (Exception ex)
        {
            Logs.Error($"season: corrupt store ({ex.GetType().Name})");
            return null;
        }
    }
}
