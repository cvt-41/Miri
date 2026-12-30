using Miri.Core;

namespace Miri.Hands;

/// <summary>
/// Appends one line per executed action to DataDir\actions.log (512 KB, then rotated to .1). Never throws.
/// Private by design: process names only, never window titles, element names, typed text or result messages
/// (those echo titles and names).
/// </summary>
internal static class ActionLog
{
    // PublicationOnly: a one-off DataDir failure isn't cached, so the next write tries again.
    private static readonly Lazy<LogFile> Log = new(() => new LogFile(
        Path.Combine(MiriSettings.DataDir, "actions.log"), 512 * 1024, TimeSpan.Zero, int.MaxValue, () => DateTime.Now),
        LazyThreadSafetyMode.PublicationOnly);

    public static void Append(UiSnapshot? snapshot, UiAction action, ActionResult result)
    {
        try { Log.Value.Write("", ActionBody(snapshot, action, result)); }
        catch (Exception) { /* logging must never break an action */ }
    }

    /// <summary>A free-form line (e.g. the kitten's own mischief), same format. <paramref name="ok"/> false writes FAIL.</summary>
    public static void Note(string what, bool ok = true)
    {
        try { Log.Value.Write("", NoteBody(what, ok)); }
        catch (Exception) { /* logging must never break an action */ }
    }

    /// <summary>The line <see cref="Append"/> writes, as stamped by <see cref="LogFile"/>.</summary>
    internal static string FormatAction(DateTime time, UiSnapshot? snapshot, UiAction action, ActionResult result) =>
        Stamp(time, ActionBody(snapshot, action, result));

    /// <summary>The line <see cref="Note"/> writes, as stamped by <see cref="LogFile"/>.</summary>
    internal static string FormatNote(DateTime time, string what, bool ok) => Stamp(time, NoteBody(what, ok));

    private static string Stamp(DateTime time, string body) => $"[{time:yyyy-MM-dd HH:mm:ss}] {body}";

    private static string ActionBody(UiSnapshot? snapshot, UiAction action, ActionResult result) =>
        $"{(snapshot == null ? "-" : Clean(snapshot.ProcessName, 60))} | {Describe(action, snapshot)} | {(result.Success ? "OK" : "FAIL")}";

    private static string NoteBody(string what, bool ok) => $"- | {Clean(what, 200)} | {(ok ? "OK" : "FAIL")}";

    internal static string Describe(UiAction action, UiSnapshot? snapshot)
    {
        var target = "";
        if (action.ElementId is int id)
        {
            var el = snapshot?.Elements.FirstOrDefault(e => e.Id == id);
            target = el == null ? $" #{id}" : $" #{id} {el.ControlType}";   // no element name: it can be page content
        }
        return action.Kind switch
        {
            ActionKind.TypeText => $"TypeText{target} text=<{action.Text?.Length ?? 0} chars>",
            ActionKind.PressKeys => $"PressKeys{target} keys={Clean(action.Keys, 60)}",
            ActionKind.Scroll => $"Scroll{target} amount={action.ScrollAmount}",
            // an app name, not a window title; a path or link (refused by the executor) is never logged
            ActionKind.OpenApp => IsPlainAppName(action.Target) ? $"OpenApp \"{Clean(action.Target!.Trim().Trim('"', '\''), 60)}\"" : "OpenApp <refused>",
            ActionKind.FocusWindow => "FocusWindow",
            _ => $"{action.Kind}{target}",
        };
    }

    /// <summary>The same plain-name rule as UiaActionExecutor.OpenApp: no paths, links, "..", control chars, ≤ 60 chars.</summary>
    private static bool IsPlainAppName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var n = name.Trim().Trim('"', '\'');
        return n.Length > 0 && n.IndexOfAny(new[] { '\\', '/', ':' }) < 0 && !n.Contains("http", StringComparison.OrdinalIgnoreCase) &&
               !n.Contains("..") && n.Length <= 60 && !n.Any(char.IsControl);
    }

    private static string Clean(string? s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/');
        return s.Length > max ? s[..max] + "..." : s;
    }
}
