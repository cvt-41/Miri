using Miri.Core;
using Miri.Hands;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 task 7), internal in Miri.Hands.ActionLog:
//   string FormatAction(DateTime time, UiSnapshot? snapshot, UiAction action, ActionResult result);
//   string FormatNote(DateTime time, string what, bool ok);
//   Lines name the process only, never the window title or typed text. "OK" only when it worked, else "FAIL".
public class ActionLogTests
{
    private static readonly DateTime T = new(2026, 12, 5, 10, 0, 0);
    private const string SecretTitle = "Bank statement - Private browsing";
    private static UiSnapshot Snap() => new(SecretTitle, "chrome", IntPtr.Zero, default, Array.Empty<UiElementInfo>());

    [Fact]
    public void NoteSaysFailWhenNotOk() => Assert.Contains("FAIL", ActionLog.FormatNote(T, "Mischief: Ctrl+Tab (chrome)", ok: false));

    [Fact]
    public void NoteSaysOkWhenOk()
    {
        var line = ActionLog.FormatNote(T, "Mischief: Ctrl+Tab (chrome)", ok: true);
        Assert.Contains("OK", line);
        Assert.DoesNotContain("FAIL", line);
    }

    [Fact]
    public void ActionLineHasProcessNotTitle()
    {
        var line = ActionLog.FormatAction(T, Snap(), new UiAction(ActionKind.PressKeys, Keys: "ctrl+t"), new ActionResult(true, "done"));
        Assert.Contains("chrome", line);
        Assert.DoesNotContain("Bank statement", line);
        Assert.DoesNotContain("Private browsing", line);
    }

    [Fact]
    public void TypedTextIsOnlyCounted()
    {
        var line = ActionLog.FormatAction(T, Snap(), new UiAction(ActionKind.TypeText, Text: "secret123"), new ActionResult(true, "typed"));
        Assert.Contains("text=<9 chars>", line);
        Assert.DoesNotContain("secret123", line);
    }

    [Fact]
    public void FocusWindowTargetIsNotLogged()
    {
        var line = ActionLog.FormatAction(T, Snap(), new UiAction(ActionKind.FocusWindow, Target: SecretTitle), new ActionResult(true, "ok"));
        Assert.Contains("FocusWindow", line);
        Assert.DoesNotContain("Bank statement", line);
    }

    [Fact]
    public void FailedActionSaysFail() =>
        Assert.Contains("FAIL", ActionLog.FormatAction(T, Snap(), new UiAction(ActionKind.Click, ElementId: 3), new ActionResult(false, "not found")));
}
