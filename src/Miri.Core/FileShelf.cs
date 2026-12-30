using System.Text.Json;

namespace Miri.Core;

public sealed record HeldFile(string Path, DateTime AddedUtc);

public readonly record struct AddResult(int Added, int Duplicates, int OverLimit);

/// <summary>
/// Persisted list of links to files or folders dropped onto Miri (never moves, copies, or reads them).
/// Thread-safe; load/save errors are logged without file paths or names.
/// </summary>
public sealed class FileShelf
{
    public const int Max = 10;

    public static string DefaultPath => Path.Combine(MiriSettings.DataDir, "held-files.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly string _storePath;
    private readonly List<HeldFile> _items;

    private FileShelf(string storePath, List<HeldFile> items)
    {
        _storePath = storePath;
        _items = items;
    }

    public IReadOnlyList<HeldFile> Items
    {
        get
        {
            lock (_lock) return _items.ToArray();
        }
    }

    public event Action? Changed;

    public static bool Exists(HeldFile f) => File.Exists(f.Path) || Directory.Exists(f.Path);

    /// <summary>Loads <paramref name="storePath"/>; falls back to storePath + ".bak", then empty. Never throws.</summary>
    public static FileShelf Load(string storePath)
    {
        try
        {
            SafeFile.DeleteOrphanTempFiles(storePath);
            bool mainUnreadable = false;
            var items = File.Exists(storePath) ? TryRead(storePath, out mainUnreadable) : null;
            if (items == null)
            {
                var bak = storePath + ".bak";
                if (File.Exists(bak))
                {
                    items = TryRead(bak, out _);
                    if (items != null && !mainUnreadable)
                    {
                        try { File.Copy(bak, storePath, overwrite: true); }
                        catch (Exception ex) { Logs.Error($"held-files: could not restore backup ({ex.GetType().Name})"); }
                    }
                }
            }
            return new FileShelf(storePath, items ?? new List<HeldFile>());
        }
        catch (Exception ex)
        {
            Logs.Error($"held-files: could not load ({ex.GetType().Name})");
            return new FileShelf(storePath, new List<HeldFile>());
        }
    }

    public AddResult Add(IEnumerable<string> paths)
    {
        if (paths == null) return default;
        int added = 0, dup = 0, over = 0;
        lock (_lock)
        {
            var seen = new HashSet<string>(_items.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
            var now = DateTime.UtcNow;
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string full;
                try { full = Path.GetFullPath(raw); }
                catch (Exception) { continue; }

                if (!seen.Add(full)) dup++;
                else if (_items.Count >= Max) over++;
                else
                {
                    _items.Add(new HeldFile(full, now));
                    added++;
                }
            }
            if (added > 0) SaveLocked();
        }
        if (added > 0) Changed?.Invoke();
        return new AddResult(added, dup, over);
    }

    public bool Remove(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception) { full = path; }

        lock (_lock)
        {
            int i = _items.FindIndex(f => string.Equals(f.Path, full, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return false;
            _items.RemoveAt(i);
            SaveLocked();
        }
        Changed?.Invoke();
        return true;
    }

    private void SaveLocked()
    {
        try
        {
            SafeFile.WriteAllText(_storePath, JsonSerializer.Serialize(_items, JsonOptions));
        }
        catch (Exception ex)
        {
            Logs.Error($"held-files: could not save ({ex.GetType().Name})");
        }
    }

    private static List<HeldFile>? TryRead(string file, out bool unreadable)
    {
        unreadable = false;
        string json;
        try { json = File.ReadAllText(file); }
        catch (Exception ex)
        {
            unreadable = true;
            Logs.Error($"held-files: could not read ({ex.GetType().Name})");
            return null;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<List<HeldFile>>(json, JsonOptions);
            if (loaded == null) throw new JsonException("the file holds no list");
            var items = new List<HeldFile>(loaded.Count);
            foreach (var f in loaded)
            {
                if (f == null || string.IsNullOrWhiteSpace(f.Path)) continue;
                var utc = f.AddedUtc.Kind == DateTimeKind.Utc
                    ? f.AddedUtc
                    : f.AddedUtc.Kind == DateTimeKind.Unspecified
                        ? DateTime.SpecifyKind(f.AddedUtc, DateTimeKind.Utc)
                        : f.AddedUtc.ToUniversalTime();
                items.Add(new HeldFile(f.Path, utc));
            }
            return items;
        }
        catch (Exception ex)
        {
            Logs.Error($"held-files: corrupt store ({ex.GetType().Name})");
            return null;
        }
    }
}
