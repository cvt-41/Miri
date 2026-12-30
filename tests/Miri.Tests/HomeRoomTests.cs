using System.Windows.Media;
using System.Windows.Media.Imaging;
using Miri.Home;

namespace Miri.Tests;

/// <summary>The painted room against docs/house/draw_house.py room(640, 360, 344), day and night.</summary>
public class RoomArtTests
{
    private static uint[] Load(string path, out int w, out int h)
    {
        using var s = File.OpenRead(path);
        var f = new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
        (w, h) = (f.PixelWidth, f.PixelHeight);
        var px = new uint[w * h];
        f.CopyPixels(px, w * 4, 0);
        return px;
    }

    private static uint[] Golden(string name) => Load(Path.Combine(AppContext.BaseDirectory, "golden", name), out _, out _);

    [Theory]
    [InlineData("cream", "room-cream-oak.png")]
    [InlineData("night", "room-night.png")]
    public void MatchesTheDrawing(string wall, string golden)
    {
        var want = Golden(golden);
        var got = RoomArt.Paint(640, 360, 344, wall, "oak");
        Assert.Equal(want.Length, got.Length);
        for (int i = 0; i < want.Length; i++)
            Assert.True(want[i] == got[i], $"({i % 640},{i / 640}): want {want[i]:X8}, got {got[i]:X8}");
    }

    [Fact]
    public void SavedAtScreenSizeInWholeBlocks()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
        try
        {
            RoomArt.Save(path, 1366, 768, 728, 3, "cream", "oak");   // 1366 isn't a multiple of 3
            var px = Load(path, out int w, out int h);
            Assert.Equal((1366, 768), (w, h));
            var art = RoomArt.Paint(456, 256, 243, "cream", "oak");
            for (int y = 0; y < h; y += 7)
                for (int x = 0; x < w; x += 5)
                    Assert.Equal(art[y / 3 * 456 + x / 3], px[y * w + x]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void EveryThemeIsDifferentAndOpaque()
    {
        var rooms = (from w in RoomArt.Walls from f in RoomArt.Floors select RoomArt.Paint(200, 120, 110, w, f)).ToList();
        Assert.Equal(["cream", "pink", "mint", "lavender", "night"], RoomArt.Walls);
        Assert.Equal(["oak", "birch", "tile", "rose"], RoomArt.Floors);
        Assert.Equal(20, rooms.Select(r => string.Join(',', r)).Distinct().Count());
        Assert.All(rooms, r => Assert.All(r, p => Assert.Equal(0xFFu, p >> 24)));
    }

    [Theory]
    [InlineData(10, 10, 5)]     // smaller than the baseboard
    [InlineData(300, 200, 200)] // hidden taskbar: the floor is the screen's bottom
    public void OddSizesDontThrow(int w, int h, int floor) => Assert.Equal(w * h, RoomArt.Paint(w, h, floor, "nonsense", "nonsense").Length);
}

/// <summary>Backup and restore, on a pretend desktop: these tests never touch the real wallpaper.</summary>
public sealed class HomeWallpaperTests : IDisposable
{
    private sealed class FakeDesktop : IDesktop
    {
        public string Picture { get; private set; } = "";
        public int Position { get; set; } = 4;   // Fill
        public bool Slideshow { get; set; }
        public bool Fails;
        public string? WindowsCopy;
        public List<string> Set = [];

        public void SetPicture(string path)
        {
            if (Fails) throw new IOException("no");
            if (path != "") Assert.True(File.Exists(path), path + " doesn't exist");
            Set.Add(path);
            Picture = path;
            Slideshow = false;
            if (path != "" && WindowsCopy != null) File.Copy(path, WindowsCopy, true);   // Windows overwrites its own copy
        }
        public void UserPicks(string path) => Picture = path;
    }

    private readonly string _root = Directory.CreateTempSubdirectory("miri-home").FullName;
    private string Dir => Path.Combine(_root, "data", "house-wallpaper");
    private string WindowsCopy => Path.Combine(_root, "TranscodedWallpaper");
    private readonly FakeDesktop _desk = new();
    private int _painted;

    public void Dispose() => Directory.Delete(_root, true);

    private string Pic(string name, string content = "old picture")
    {
        var p = Path.Combine(_root, name);
        File.WriteAllText(p, content);
        return p;
    }
    /// <summary>A new object each time = the program was started again.</summary>
    private Wallpaper Start() => new(_desk, Dir, WindowsCopy);
    private void Paint(string path) => File.WriteAllText(path, "room " + ++_painted);
    private bool Show(Wallpaper w) => w.Show(Paint, () => throw new Exception("asked about a slideshow"));
    private void AssertRoom() => Assert.StartsWith("room", File.ReadAllText(_desk.Picture));

    [Fact]
    public void QuitBringsTheOldPictureBack()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        var w = Start();
        Assert.True(Show(w));
        AssertRoom();
        Assert.True(w.Restore());
        Assert.Equal(old, _desk.Picture);
    }

    [Fact]
    public void KilledAndStartedAgainTwiceStillKnowsTheOldPicture()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        Show(Start());
        Show(Start());
        Show(Start());
        AssertRoom();
        Assert.True(Start().Restore());
        Assert.Equal(old, _desk.Picture);
    }

    [Fact]
    public void KilledThenRestoreSwitch()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        Show(Start());
        Assert.True(Start().Restore());
        Assert.Equal(old, _desk.Picture);
        Assert.True(Start().Restore());   // nothing left to do
        Assert.Equal(old, _desk.Picture);
    }

    [Fact]
    public void RestoreWithoutABackupChangesNothing()
    {
        _desk.UserPicks(Pic("mine.jpg"));
        Assert.True(Start().Restore());
        Assert.Empty(_desk.Set);
    }

    [Fact]
    public void WindowsOwnCopyIsSavedBeforeItIsOverwritten()
    {
        _desk.WindowsCopy = WindowsCopy;
        File.WriteAllText(WindowsCopy, "old picture");
        _desk.UserPicks(WindowsCopy);
        var w = Start();
        Show(w);
        Assert.StartsWith("room", File.ReadAllText(WindowsCopy));
        Assert.True(w.Restore());
        Assert.Equal("old picture", File.ReadAllText(_desk.Picture));
        // the restored picture is our saved copy: a second round must not lose it or copy it onto itself
        Show(Start());
        Assert.True(Start().Restore());
        Assert.Equal("old picture", File.ReadAllText(_desk.Picture));
    }

    [Fact]
    public void PictureFileDeletedByTheUserComesFromWindowsCopy()
    {
        File.WriteAllText(WindowsCopy, "old picture");
        _desk.WindowsCopy = WindowsCopy;
        _desk.UserPicks(Path.Combine(_root, "deleted.jpg"));
        var w = Start();
        Assert.True(Show(w));
        Assert.True(w.Restore());
        Assert.Equal("old picture", File.ReadAllText(_desk.Picture));
    }

    [Fact]
    public void PictureThatCannotBeSavedIsNeverReplaced()
    {
        var gone = Path.Combine(_root, "deleted.jpg");
        _desk.UserPicks(gone);
        Assert.False(Show(Start()));
        Assert.Empty(_desk.Set);
        Assert.Equal(gone, _desk.Picture);
    }

    [Fact]
    public void PictureDeletedOrChangedWhileTheHouseIsOpen()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        Show(Start());
        File.WriteAllText(old, "something else");
        Assert.True(Start().Restore());
        Assert.Equal("old picture", File.ReadAllText(_desk.Picture));

        _desk.UserPicks(old);
        Show(Start());
        File.Delete(old);
        Assert.True(Start().Restore());
        Assert.Equal("something else", File.ReadAllText(_desk.Picture));
    }

    [Fact]
    public void PlainColourComesBack()
    {
        var w = Start();
        Show(w);
        AssertRoom();
        Assert.True(w.Restore());
        Assert.Equal("", _desk.Picture);
    }

    [Fact]
    public void SpanBecomesFillAndComesBack()
    {
        _desk.Position = 5;
        _desk.UserPicks(Pic("old.jpg"));
        Show(Start());
        Assert.Equal(4, _desk.Position);
        Show(Start());   // after a crash: Fill must not be remembered as the old position
        Assert.True(Start().Restore());
        Assert.Equal(5, _desk.Position);
    }

    [Fact]
    public void SlideshowIsAskedAboutFirst()
    {
        var old = Pic("slide.jpg");
        _desk.UserPicks(old);
        _desk.Slideshow = true;
        Assert.False(Start().Show(Paint, () => false));
        Assert.Empty(_desk.Set);
        Assert.True(_desk.Slideshow);
        Assert.True(Start().Show(Paint, () => true));
        AssertRoom();
    }

    [Fact]
    public void PictureTheUserPickedMeanwhileIsKept()
    {
        _desk.UserPicks(Pic("old.jpg"));
        var w = Start();
        Show(w);
        var mine = Pic("new.jpg", "new picture");
        _desk.UserPicks(mine);
        w.Repaint(Paint);                    // e.g. the resolution changed
        Assert.Equal(mine, _desk.Picture);
        Assert.True(w.Restore());
        Assert.Equal(mine, _desk.Picture);

        Show(Start());                       // and the next round remembers the new one
        Assert.True(Start().Restore());
        Assert.Equal(mine, _desk.Picture);
    }

    [Fact]
    public void PickedAfterACrashIsTheNewOldPicture()
    {
        _desk.UserPicks(Pic("old.jpg"));
        Show(Start());
        var mine = Pic("new.jpg", "new picture");
        _desk.UserPicks(mine);
        Show(Start());
        Assert.True(Start().Restore());
        Assert.Equal(mine, _desk.Picture);
    }

    [Fact]
    public void RepaintUsesANewFileNameSoWindowsReloadsIt()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        var w = Start();
        Show(w);
        var first = _desk.Picture;
        w.Repaint(Paint);
        Assert.NotEqual(first, _desk.Picture);
        AssertRoom();
        for (int i = 0; i < 5; i++) w.Repaint(Paint);
        Assert.InRange(Directory.GetFiles(Dir, "*.png").Length, 1, 2);   // no pile of old rooms
        Assert.True(w.Restore());
        Assert.Equal(old, _desk.Picture);
    }

    [Fact]
    public void ARoomPictureIsNeverBackedUp()
    {
        _desk.UserPicks(Pic("old.jpg"));
        Show(Start());
        foreach (var f in Directory.GetFiles(Dir).Where(f => f != _desk.Picture)) File.Delete(f);   // the backup got lost
        var w = Start();
        Show(w);
        Assert.True(w.Restore());
        Assert.Equal("", _desk.Picture);
    }

    [Fact]
    public void AnotherHousesRoomIsNeverBackedUp()
    {
        _desk.UserPicks(Pic("old.jpg"));
        var dev = new Wallpaper(_desk, Path.Combine(_root, "dev"), WindowsCopy);
        Show(dev);
        var w = Start();
        Show(w);
        Assert.True(w.Restore());
        Assert.Equal("", _desk.Picture);
    }

    [Fact]
    public void FailedRestoreKeepsTheBackup()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        var w = Start();
        Show(w);
        _desk.Fails = true;
        Assert.False(w.Restore());
        _desk.Fails = false;
        Assert.True(Start().Restore());
        Assert.Equal(old, _desk.Picture);
    }

    [Fact]
    public void FailedShowLeavesTheOldPicture()
    {
        var old = Pic("old.jpg");
        _desk.UserPicks(old);
        Assert.False(Start().Show(_ => throw new IOException("disk full"), () => true));
        Assert.Equal(old, _desk.Picture);
        _desk.Fails = true;
        Assert.False(Show(Start()));
        Assert.Equal(old, _desk.Picture);
    }
}

public sealed class HouseSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "house.json");
    public void Dispose() { if (Directory.Exists(Path.GetDirectoryName(_path)!)) Directory.Delete(Path.GetDirectoryName(_path)!, true); }

    [Fact]
    public void SavedAndLoaded()
    {
        Assert.Equal(("cream", "oak"), (HouseSettings.Load(_path).Wall, HouseSettings.Load(_path).Floor));
        new HouseSettings { Wall = "mint", Floor = "tile" }.Save(_path);
        var s = HouseSettings.Load(_path);
        Assert.Equal(("mint", "tile"), (s.Wall, s.Floor));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(_path)!, "*.tmp"));
    }

    [Fact]
    public void BrokenFileFallsBackToTheBackupThenDefaults()
    {
        new HouseSettings { Wall = "pink" }.Save(_path);
        new HouseSettings { Wall = "mint" }.Save(_path);
        File.WriteAllText(_path, "{ broken");
        Assert.Equal("pink", HouseSettings.Load(_path).Wall);
        File.Delete(_path + ".bak");
        File.WriteAllText(_path, "{ broken");
        Assert.Equal("cream", HouseSettings.Load(_path).Wall);
    }
}
