using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Miri.Core;

namespace Miri.Home;

internal sealed class HouseSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly object SaveLock = new();

    public static readonly string[] Themes = ["auto", "everyday", "tet"];
    public static readonly string[] LastThemes = ["normal", "tet"];

    public string Wall { get; set; } = "cream";
    public string Floor { get; set; } = "oak";
    public string Theme { get; set; } = "auto";
    public string LastTheme { get; set; } = "normal";
    /// <summary>The theme was "auto" before a look: it will be again when the season changes.</summary>
    public bool AutoAgain { get; set; }
    public bool TetPlaced { get; set; }
    public bool RoomWallpaper { get; set; } = true;
    public bool Locked { get; set; }
    public List<PropState>? Props { get; set; }
    public bool LampAtDusk { get; set; } = true;
    public bool Reminders { get; set; } = true;
    /// <summary>Normal colour → other colour in the everyday room; null = the normal ones.</summary>
    public Dictionary<string, string>? Colors { get; set; }
    /// <summary>The rooms before the last changes, newest last.</summary>
    public List<HouseMemory> Undo { get; set; } = [];

    [JsonIgnore]
    public bool IsTet =>
        string.Equals(Theme, "tet", StringComparison.OrdinalIgnoreCase) ||
        (string.Equals(Theme, "auto", StringComparison.OrdinalIgnoreCase) &&
         string.Equals(LastTheme, "tet", StringComparison.OrdinalIgnoreCase));

    public static string DefaultPath => Path.Combine(MiriSettings.DataDir, "house.json");

    public static HouseSettings Load() => Load(DefaultPath, Logs.Error);

    public static HouseSettings Load(string path) => Load(path, null);

    private static HouseSettings Load(string path, Action<string>? log)
    {
        try
        {
            SafeFile.DeleteOrphanTempFiles(path);
            var loaded = TryRead(path, log) ?? TryRead(path + ".bak", log) ?? new HouseSettings();
            loaded.Wall = Match(RoomArt.Walls, loaded.Wall, "cream");
            loaded.Floor = Match(RoomArt.Floors, loaded.Floor, "oak");
            loaded.Theme = Match(Themes, loaded.Theme, "auto");
            loaded.LastTheme = Match(LastThemes, loaded.LastTheme, "normal");
            loaded.Props?.RemoveAll(p => p is null);
            loaded.Undo = [.. (loaded.Undo ?? []).Where(m => m?.Places != null)];
            return loaded;
        }
        catch (Exception ex)
        {
            log?.Invoke($"HouseSettings: could not load {path}: {ex.Message}");
            return new HouseSettings();
        }
    }

    private static string Match(string[] allowed, string? value, string fallback) =>
        allowed.FirstOrDefault(a => string.Equals(a, value, StringComparison.OrdinalIgnoreCase)) ?? fallback;

    private static HouseSettings? TryRead(string path, Action<string>? log)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<HouseSettings>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex)
        {
            log?.Invoke($"HouseSettings: could not read {path}: {ex.Message}");
            return null;
        }
    }

    public void Save() => Save(DefaultPath);

    public void Save(string path)
    {
        lock (SaveLock)
            SafeFile.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
