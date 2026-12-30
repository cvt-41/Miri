namespace Miri.Core;

/// <summary>Atomic-ish file writes with a .bak copy and orphan temp cleanup.</summary>
internal static class SafeFile
{
    public static void WriteAllText(string path, string content)
    {
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(tmp, content);
            if (!File.Exists(path)) File.Move(tmp, path);
            else
            {
                try { File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true); }
                catch (IOException) when (!File.Exists(path) && File.Exists(tmp))
                {
                    // ERROR_UNABLE_TO_MOVE_REPLACEMENT(_2): old file is already moved to .bak, so move the replacement in.
                    File.Move(tmp, path);
                }
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
        }
    }

    /// <summary>Deletes path.*.tmp left by a crash mid-save, if older than a minute (a live save is newer).</summary>
    public static void DeleteOrphanTempFiles(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            foreach (var tmp in Directory.EnumerateFiles(dir, Path.GetFileName(path) + ".*.tmp"))
            {
                try
                {
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(tmp) > TimeSpan.FromMinutes(1)) File.Delete(tmp);
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
    }
}
