using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Miri.Core;

namespace Miri.Home;

internal interface IDesktop
{
    string Picture { get; }
    int Position { get; set; }
    bool Slideshow { get; }
    void SetPicture(string path);
}

/// <summary>Backs up the user's wallpaper before showing the room and restores it on exit or recovery.</summary>
internal sealed class Wallpaper(IDesktop desktop, string dir, string windowsCopy)
{
    private const int PositionFill = 4;
    private const int PositionSpan = 5;
    private const string RoomPrefix = "miri-room-";
    private const string BackupPrefix = "backup-";
    private const string RecordFileName = "backup.json";

    private sealed record BackupRecord(string Original, string Copy, int Position);

    private readonly IDesktop _desktop = desktop;
    private readonly string _dir = Path.GetFullPath(dir);
    private readonly string _windowsCopy = windowsCopy;

    private string RecordPath => Path.Combine(_dir, RecordFileName);

    public static string DefaultDir => Path.Combine(MiriSettings.DataDir, "house-wallpaper");

    public static string DefaultWindowsCopy => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Windows", "Themes", "TranscodedWallpaper");

    public bool Show(Action<string> savePng, Func<bool> replaceSlideshow)
    {
        try
        {
            if (_desktop.Slideshow && !replaceSlideshow()) return false;

            Directory.CreateDirectory(_dir);
            string current = _desktop.Picture ?? "";
            int currentPos = _desktop.Position;
            var existing = LoadRecord();

            if (IsRoomFile(current))
            {
                // Keep any existing backup (crash recovery); never back up a room file itself.
                if (existing == null) SaveRecord(new BackupRecord("", "", currentPos));
            }
            else
            {
                string copyPath = "";
                if (current != "")
                {
                    string? source = File.Exists(current)
                        ? current
                        : (!string.IsNullOrEmpty(_windowsCopy) && File.Exists(_windowsCopy) ? _windowsCopy : null);
                    if (source == null)
                    {
                        Logs.Error($"Wallpaper.Show: missing wallpaper '{current}' and no Windows copy");
                        return false;
                    }
                    // Unique name so restoring our own copy and backing it up later never copies onto itself.
                    copyPath = Path.Combine(_dir, $"{BackupPrefix}{Guid.NewGuid():N}.img");
                    File.Copy(source, copyPath, overwrite: false);
                }

                SaveRecord(new BackupRecord(current, copyPath, currentPos));
                DeleteOtherFiles($"{BackupPrefix}*.img", keep1: copyPath, keep2: current);
            }

            string roomPath = NewRoomPath();
            bool changedPos = false;
            try
            {
                savePng(roomPath);
                if (_desktop.Position == PositionSpan)
                {
                    _desktop.Position = PositionFill;
                    changedPos = true;
                }
                _desktop.SetPicture(roomPath);
            }
            catch
            {
                if (changedPos)
                {
                    try { _desktop.Position = currentPos; } catch { }
                }
                TryDelete(roomPath);
                throw;
            }

            DeleteOtherFiles($"{RoomPrefix}*.png", keep1: roomPath, keep2: null);
            return true;
        }
        catch (Exception ex)
        {
            Logs.Error($"Wallpaper.Show: {ex}");
            return false;
        }
    }

    public void Repaint(Action<string> savePng)
    {
        try
        {
            if (!IsRoomFile(_desktop.Picture)) return;

            Directory.CreateDirectory(_dir);
            string roomPath = NewRoomPath();
            try
            {
                savePng(roomPath);
                _desktop.SetPicture(roomPath);
            }
            catch
            {
                TryDelete(roomPath);
                throw;
            }

            DeleteOtherFiles($"{RoomPrefix}*.png", keep1: roomPath, keep2: null);
        }
        catch (Exception ex)
        {
            Logs.Error($"Wallpaper.Repaint: {ex}");
        }
    }

    public bool Restore()
    {
        try
        {
            var record = LoadRecord();
            if (record == null) return true;

            string current = _desktop.Picture ?? "";
            if (!IsRoomFile(current))
            {
                DeleteRecord();
                DeleteOtherFiles($"{RoomPrefix}*.png", keep1: current, keep2: null);
                DeleteOtherFiles($"{BackupPrefix}*.img", keep1: current, keep2: null);
                return true;
            }

            string target;
            if (string.IsNullOrEmpty(record.Original))
            {
                target = "";
            }
            else if (File.Exists(record.Original) && !string.IsNullOrEmpty(record.Copy) && File.Exists(record.Copy)
                     && FilesEqual(record.Original, record.Copy))
            {
                target = record.Original;
            }
            else if (!string.IsNullOrEmpty(record.Copy) && File.Exists(record.Copy))
            {
                target = record.Copy;
            }
            else
            {
                Logs.Error($"Wallpaper.Restore: neither original '{record.Original}' nor copy '{record.Copy}' exists");
                return false;
            }

            _desktop.SetPicture(target);
            if (_desktop.Position != record.Position) _desktop.Position = record.Position;

            // Delete the record only after restoring succeeded; never delete the file the desktop now uses.
            DeleteRecord();
            DeleteOtherFiles($"{RoomPrefix}*.png", keep1: target, keep2: null);
            DeleteOtherFiles($"{BackupPrefix}*.img", keep1: target, keep2: null);
            return true;
        }
        catch (Exception ex)
        {
            Logs.Error($"Wallpaper.Restore: {ex}");
            return false;
        }
    }

    private string NewRoomPath() => Path.Combine(_dir, $"{RoomPrefix}{Guid.NewGuid():N}.png");

    /// <summary>By name alone, so a Debug house with its own data folder also knows the installed one's room.</summary>
    internal static bool IsRoomFile(string? path) =>
        Path.GetFileName(path ?? "").StartsWith(RoomPrefix, StringComparison.OrdinalIgnoreCase);

    private void SaveRecord(BackupRecord record) =>
        SafeFile.WriteAllText(RecordPath, JsonSerializer.Serialize(record));

    private BackupRecord? LoadRecord()
    {
        SafeFile.DeleteOrphanTempFiles(RecordPath);
        return TryReadRecord(RecordPath) ?? TryReadRecord(RecordPath + ".bak");
    }

    private static BackupRecord? TryReadRecord(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<BackupRecord>(File.ReadAllText(path));
        }
        catch { return null; }
    }

    private void DeleteRecord()
    {
        TryDelete(RecordPath);
        TryDelete(RecordPath + ".bak");
    }

    private void DeleteOtherFiles(string pattern, string? keep1, string? keep2)
    {
        try
        {
            if (!Directory.Exists(_dir)) return;
            foreach (var file in Directory.EnumerateFiles(_dir, pattern))
            {
                if (SamePath(file, keep1) || SamePath(file, keep2)) continue;
                TryDelete(file);
            }
        }
        catch { }
    }

    private static bool SamePath(string a, string? b)
    {
        if (string.IsNullOrEmpty(b)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static bool FilesEqual(string a, string b)
    {
        if (SamePath(a, b)) return true;
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;

        const int bufSize = 64 * 1024;
        var ba = new byte[bufSize];
        var bb = new byte[bufSize];
        using var sa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        while (true)
        {
            int ra = sa.Read(ba, 0, bufSize);
            int rb = sb.Read(bb, 0, bufSize);
            if (ra != rb) return false;
            if (ra == 0) return true;
            if (!ba.AsSpan(0, ra).SequenceEqual(bb.AsSpan(0, rb))) return false;
        }
    }
}

/// <summary>Primary-monitor wrapper over Windows' IDesktopWallpaper COM interface.</summary>
internal sealed class WindowsDesktop : IDesktop
{
    private const uint DssSlideshow = 2;
    private const uint SpiSetDeskWallpaper = 0x0014;
    private const uint SpifUpdateIniFile = 0x01;
    private const uint SpifSendChange = 0x02;

    private readonly IDesktopWallpaper _com = (IDesktopWallpaper)new DesktopWallpaperCom();

    public string Picture
    {
        get
        {
            _com.GetWallpaper(PrimaryMonitorId(), out var path);
            return path ?? "";
        }
    }

    public int Position
    {
        get { _com.GetPosition(out int pos); return pos; }
        set => _com.SetPosition(value);
    }

    public bool Slideshow
    {
        get { _com.GetStatus(out uint state); return (state & DssSlideshow) != 0; }
    }

    public void SetPicture(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            var others = OtherPictures();   // the call below clears every monitor
            if (!SystemParametersInfo(SpiSetDeskWallpaper, 0, "", SpifUpdateIniFile | SpifSendChange))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            foreach (var (id, picture) in others)
            {
                try { _com.SetWallpaper(id, picture); }
                catch (Exception ex) { Logs.Error($"Wallpaper: could not put back '{picture}': {ex.Message}"); }
            }
            return;
        }
        _com.SetWallpaper(PrimaryMonitorId(), path);
    }

    private List<(string Id, string Picture)> OtherPictures()
    {
        var found = new List<(string Id, string Picture)>();
        string primary = PrimaryMonitorId();
        _com.GetMonitorDevicePathCount(out uint count);
        for (uint i = 0; i < count; i++)
        {
            _com.GetMonitorDevicePathAt(i, out var id);
            if (string.IsNullOrEmpty(id) || id == primary) continue;
            try
            {
                _com.GetWallpaper(id, out var picture);
                if (!string.IsNullOrEmpty(picture) && !Wallpaper.IsRoomFile(picture)) found.Add((id, picture));
            }
            catch (Exception ex) { Logs.Error("Wallpaper: could not read a monitor's picture: " + ex.Message); }
        }
        return found;
    }

    private string PrimaryMonitorId()
    {
        _com.GetMonitorDevicePathCount(out uint count);
        for (uint i = 0; i < count; i++)
        {
            _com.GetMonitorDevicePathAt(i, out var id);
            if (string.IsNullOrEmpty(id)) continue;
            if (_com.GetMonitorRECT(id, out var r) != 0) continue;
            if (r.Left <= 0 && r.Right > 0 && r.Top <= 0 && r.Bottom > 0) return id;
        }
        throw new InvalidOperationException("No primary monitor found.");
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperCom { }

    // Full shobjidl_core.h vtable order.
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        void GetMonitorDevicePathAt(uint monitorIndex, [MarshalAs(UnmanagedType.LPWStr)] out string monitorID);
        void GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID, out RECT displayRect);
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition(int position);
        void GetPosition(out int position);
        void SetSlideshow(IntPtr items);
        void GetSlideshow(out IntPtr items);
        void SetSlideshowOptions(int options, uint slideshowTick);
        void GetSlideshowOptions(out int options, out uint slideshowTick);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string monitorID, int direction);
        void GetStatus(out uint state);
        void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
    }
}
