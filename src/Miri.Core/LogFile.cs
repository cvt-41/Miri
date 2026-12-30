using System.Text;

namespace Miri.Core;

/// <summary>
/// A size-capped, rate-limited text log. One line per key per window (the next allowed line says how many
/// were dropped), at most <c>maxLinesPerMinute</c> lines per clock minute, and the file moves to path + ".1"
/// when it grows past <c>maxBytes</c>. Synchronous under a lock; never throws.
/// </summary>
public sealed class LogFile
{
    private readonly string _path;
    private readonly long _maxBytes;
    private readonly TimeSpan _perKeyWindow;
    private readonly int _maxLinesPerMinute;
    private readonly Func<DateTime> _clock;
    private readonly object _lock = new();
    private readonly Dictionary<string, KeyState> _keys = new(StringComparer.Ordinal);
    private DateTime _minute;
    private int _linesThisMinute;
    /// <summary>Lines dropped that no tracked key can report (untracked keys hit by the cap, pruned keys).</summary>
    private int _otherDropped;
    private DateTime _lastPrune = DateTime.MinValue;

    private sealed class KeyState
    {
        public DateTime LastWritten;
        public int Dropped;
    }

    private const int MaxTrackedKeys = 1000;

    public LogFile(string path, long maxBytes, TimeSpan perKeyWindow, int maxLinesPerMinute, Func<DateTime> clock)
    {
        _path = path;
        _maxBytes = maxBytes;
        _perKeyWindow = perKeyWindow;
        _maxLinesPerMinute = maxLinesPerMinute;
        _clock = clock;
    }

    /// <summary>Keys currently remembered for the per-key limit; never above 1000.</summary>
    internal int TrackedKeys { get { lock (_lock) return _keys.Count; } }

    /// <summary>First line of <paramref name="text"/>, capped at 120 characters: the rate-limit key for an error.</summary>
    public static string KeyOf(string text)
    {
        text ??= "";
        int nl = text.AsSpan().IndexOfAny('\r', '\n');
        var first = nl >= 0 ? text[..nl] : text;
        return first.Length > 120 ? first[..120] : first;
    }

    public void Write(string key, string text)
    {
        try
        {
            lock (_lock)
            {
                var now = _clock();
                key ??= "";
                _keys.TryGetValue(key, out var state);

                // earlier than the last line: the clock was set back
                if (state != null && now >= state.LastWritten && now - state.LastWritten < _perKeyWindow)
                {
                    state.Dropped++;
                    return;
                }

                var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);
                if (minute != _minute) { _minute = minute; _linesThisMinute = 0; }
                if (_linesThisMinute >= _maxLinesPerMinute)
                {
                    if (state != null) state.Dropped++;
                    else _otherDropped++;   // don't start tracking a key just to count it
                    return;
                }

                var repeated = state is { Dropped: > 0 } ? $"(repeated {state.Dropped}×) " : "";
                var other = _otherDropped > 0 ? $"(+{_otherDropped} other lines dropped) " : "";
                var line = $"[{now:yyyy-MM-dd HH:mm:ss}] {repeated}{other}{text}{Environment.NewLine}";

                Append(line);
                _linesThisMinute++;
                _otherDropped = 0;

                if (state == null)
                {
                    if (_keys.Count >= MaxTrackedKeys) Prune(now);
                    if (_keys.Count >= MaxTrackedKeys) return;   // still full: this key goes untracked
                    state = new KeyState();
                    _keys[key] = state;
                }
                state.LastWritten = now;
                state.Dropped = 0;
            }
        }
        catch
        {
            // logging must never take the app down
        }
    }

    private void Append(string line)
    {
        try
        {
            RotateIfNeeded(Encoding.UTF8.GetByteCount(line));
            File.AppendAllText(_path, line);
        }
        catch (DirectoryNotFoundException)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            File.AppendAllText(_path, line);
        }
    }

    private void RotateIfNeeded(int incomingBytes)
    {
        try
        {
            var info = new FileInfo(_path);
            if (!info.Exists || info.Length == 0 || info.Length + incomingBytes <= _maxBytes) return;
            File.Move(_path, _path + ".1", overwrite: true);
        }
        catch (IOException) { /* rename failed (e.g. .1 open in an editor): append anyway */ }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Forgets keys whose window has passed (their unreported drops move to the shared count).
    /// Runs at most once per window, so a full table of fresh keys doesn't cost a scan on every write.
    /// </summary>
    private void Prune(DateTime now)
    {
        if (_lastPrune != DateTime.MinValue && now - _lastPrune < _perKeyWindow) return;
        _lastPrune = now;
        foreach (var k in _keys.Where(p => now - p.Value.LastWritten >= _perKeyWindow).Select(p => p.Key).ToList())
        {
            _otherDropped += _keys[k].Dropped;
            _keys.Remove(k);
        }
    }
}

/// <summary>Miri's shared log files under <see cref="MiriSettings.DataDir"/>.</summary>
public static class Logs
{
    // PublicationOnly: a one-off DataDir failure isn't cached, so the next write tries again.
    private static readonly Lazy<LogFile> ErrorsLog = new(() => new LogFile(
        Path.Combine(MiriSettings.DataDir, "miri-errors.log"), 1_000_000, TimeSpan.FromSeconds(60), 20, () => DateTime.Now),
        LazyThreadSafetyMode.PublicationOnly);

    private static readonly Lazy<LogFile> CrashHistoryLog = new(() => new LogFile(
        Path.Combine(MiriSettings.DataDir, "crash-history.log"), 256 * 1024, TimeSpan.Zero, int.MaxValue, () => DateTime.Now),
        LazyThreadSafetyMode.PublicationOnly);

    /// <summary>miri-errors.log: 1 MB, one line per key per minute, 20 lines/min.</summary>
    public static LogFile Errors => ErrorsLog.Value;

    /// <summary>crash-history.log: 256 KB, no rate limit.</summary>
    public static LogFile CrashHistory => CrashHistoryLog.Value;

    /// <summary>Writes <paramref name="text"/> to the errors log, keyed by its first line.</summary>
    public static void Error(string text)
    {
        try { Errors.Write(LogFile.KeyOf(text), text); } catch { }
    }
}
