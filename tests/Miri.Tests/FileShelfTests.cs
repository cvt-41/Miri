using Miri.Core;

namespace Miri.Tests;

// Contract (Design.md, Cycle 4 "Data: FileShelf"):
//   public sealed record HeldFile(string Path, DateTime AddedUtc);
//   public readonly record struct AddResult(int Added, int Duplicates, int OverLimit);
//   public sealed class FileShelf
//     public const int Max = 10;
//     public static FileShelf Load(string storePath);   // never throws; corrupt/missing -> storePath + ".bak" -> empty
//     public IReadOnlyList<HeldFile> Items { get; }     // drop order
//     public event Action? Changed;                     // after every Add (when something was added) and successful Remove
//     public AddResult Add(IEnumerable<string> paths);  // full paths (Path.GetFullPath), case-insensitive dedupe, at most Max; saves
//     public bool Remove(string path);                  // case-insensitive; saves
//     public static bool Exists(HeldFile f);            // File.Exists || Directory.Exists
//   Save = temp file + File.Replace (old kept as storePath + ".bak"), like MiriSettings.Save.
public sealed class FileShelfTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "miri-shelf-" + Guid.NewGuid().ToString("N"));
    public FileShelfTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private string Store => Path.Combine(_dir, "held-files.json");

    private string MakeFile(string name)
    {
        var p = Path.Combine(_dir, name);
        File.WriteAllText(p, "x");
        return p;
    }

    [Fact]
    public void EmptyWhenNoStore()
    {
        var s = FileShelf.Load(Store);
        Assert.Empty(s.Items);
    }

    [Fact]
    public void AddKeepsOrderAndFullPaths()
    {
        var a = MakeFile("a.txt"); var b = MakeFile("b.txt");
        var s = FileShelf.Load(Store);
        var r = s.Add(new[] { b, a });
        Assert.Equal(new AddResult(2, 0, 0), r);
        Assert.Equal(new[] { b, a }, s.Items.Select(i => i.Path));
    }

    [Fact]
    public void DuplicatesIgnoringCaseAreSkipped()
    {
        var a = MakeFile("a.txt");
        var s = FileShelf.Load(Store);
        s.Add(new[] { a });
        var r = s.Add(new[] { a.ToUpperInvariant(), a });
        Assert.Equal(new AddResult(0, 2, 0), r);
        Assert.Single(s.Items);
    }

    [Fact]
    public void FoldersAreAllowed()
    {
        var d = Path.Combine(_dir, "folder"); Directory.CreateDirectory(d);
        var s = FileShelf.Load(Store);
        Assert.Equal(1, s.Add(new[] { d }).Added);
        Assert.True(FileShelf.Exists(s.Items[0]));
    }

    [Fact]
    public void LimitIsTen()
    {
        var files = Enumerable.Range(0, 12).Select(i => MakeFile($"f{i:00}.txt")).ToList();
        var s = FileShelf.Load(Store);
        var r = s.Add(files);
        Assert.Equal(10, FileShelf.Max);
        Assert.Equal(new AddResult(10, 0, 2), r);
        Assert.Equal(files.Take(10), s.Items.Select(i => i.Path));
        Assert.Equal(new AddResult(0, 0, 1), s.Add(new[] { MakeFile("extra.txt") }));
    }

    [Fact]
    public void RemoveIgnoresCaseAndReportsMissing()
    {
        var a = MakeFile("a.txt");
        var s = FileShelf.Load(Store);
        s.Add(new[] { a });
        Assert.False(s.Remove(Path.Combine(_dir, "nope.txt")));
        Assert.True(s.Remove(a.ToUpperInvariant()));
        Assert.Empty(s.Items);
    }

    [Fact]
    public void ChangedFiresOnlyOnRealChanges()
    {
        var a = MakeFile("a.txt");
        var s = FileShelf.Load(Store);
        int n = 0; s.Changed += () => n++;
        s.Add(new[] { a });          // 1
        s.Add(new[] { a });          // duplicate: no change
        s.Remove("C:\\not\\held");   // nothing removed
        s.Remove(a);                 // 2
        Assert.Equal(2, n);
    }

    [Fact]
    public void SavedAndReloaded()
    {
        var a = MakeFile("a.txt"); var b = MakeFile("b.txt");
        var s = FileShelf.Load(Store);
        s.Add(new[] { a, b });
        s.Remove(a);
        var again = FileShelf.Load(Store);
        Assert.Equal(new[] { b }, again.Items.Select(i => i.Path));
        Assert.True(again.Items[0].AddedUtc <= DateTime.UtcNow && again.Items[0].AddedUtc.Kind == DateTimeKind.Utc);
    }

    [Fact]
    public void MissingOriginalStaysListedButNotExisting()
    {
        var a = MakeFile("a.txt");
        var s = FileShelf.Load(Store);
        s.Add(new[] { a });
        File.Delete(a);
        var again = FileShelf.Load(Store);
        Assert.Single(again.Items);
        Assert.False(FileShelf.Exists(again.Items[0]));
    }

    [Fact]
    public void CorruptStoreFallsBackToBak()
    {
        var a = MakeFile("a.txt"); var b = MakeFile("b.txt");
        var s = FileShelf.Load(Store);
        s.Add(new[] { a });   // store = [a]
        s.Add(new[] { b });   // store = [a, b], .bak = [a]
        File.WriteAllText(Store, "{ not json");
        var again = FileShelf.Load(Store);
        Assert.Equal(new[] { a }, again.Items.Select(i => i.Path));
    }

    [Fact]
    public void CorruptStoreWithoutBakIsEmpty()
    {
        File.WriteAllText(Store, "garbage");
        Assert.Empty(FileShelf.Load(Store).Items);
    }
}
