using Miri.Brain;
using Miri.Core;
using Miri.Hands;

namespace Miri.Tests;

/// <summary>Cycle 3 (cleanup): pins today's behaviour before the refactor. These must pass before and after.</summary>
public class Cycle3BaselineTests
{
    // ---- AgentLoop.Fold: lower-case, no diacritics, punctuation to spaces, single spaces ----
    [Theory]
    [InlineData("Xin chào, Miri! Mở YouTube 2 lần", "xin chao miri mo youtube 2 lan")]
    [InlineData("Đi đâu?", "di dau")]
    [InlineData("  a--b   c  ", "a b c")]
    [InlineData("Phở bò ƯỚT", "pho bo uot")]
    [InlineData("", "")]
    public void FoldIsUnchanged(string input, string want) => Assert.Equal(want, AgentLoop.Fold(input));

    [Fact]
    public void FoldOfNullIsEmpty() => Assert.Equal("", AgentLoop.Fold(null!));

    // ---- SafetyPolicy.Assess ----
    private static UiSnapshot Snap(string title, string process) =>
        new(title, process, IntPtr.Zero, System.Drawing.Rectangle.Empty, Array.Empty<UiElementInfo>());

    private static RiskLevel Risk(UiAction a, string title, string process) =>
        SafetyPolicy.Assess(a, Snap(title, process), new MiriSettings()).Level;

    [Theory]
    [InlineData("Chat - Telegram", "Telegram", RiskLevel.Dangerous)]
    [InlineData("WhatsApp", "WhatsApp.Root", RiskLevel.Dangerous)]
    [InlineData("Zalo", "zalo", RiskLevel.Dangerous)]
    [InlineData("Untitled - Notepad", "notepad", RiskLevel.Normal)]
    [InlineData("Online shop - Google Chrome", "chrome", RiskLevel.Normal)]   // "line" inside "online" is not LINE
    public void EnterInMessagingAppsOnly(string title, string process, RiskLevel want) =>
        Assert.Equal(want, Risk(new UiAction(ActionKind.PressKeys, Keys: "enter"), title, process));

    [Theory]
    [InlineData("hello\nthere", "Zalo", "zalo", RiskLevel.Dangerous)]
    [InlineData("hello\nthere", "Untitled - Notepad", "notepad", RiskLevel.Normal)]
    [InlineData("hello there", "Zalo", "zalo", RiskLevel.Normal)]
    public void LineBreakSendsOnlyInChat(string text, string title, string process, RiskLevel want) =>
        Assert.Equal(want, Risk(new UiAction(ActionKind.TypeText, Text: text), title, process));

    [Theory]
    [InlineData("Vietcombank - Google Chrome")]
    [InlineData("Ngân Hàng ABC")]
    [InlineData("ngan hang abc")]
    [InlineData("PayPal: Wallet")]
    public void BankingWindowsAreBlocked(string title) =>
        Assert.Equal(RiskLevel.Blocked, Risk(new UiAction(ActionKind.Click), title, "chrome"));

    [Theory]
    [InlineData("MoMo", RiskLevel.Blocked)]
    [InlineData("KeePass", RiskLevel.Blocked)]
    [InlineData("notepad", RiskLevel.Normal)]
    public void OpenAppTargets(string target, RiskLevel want) =>
        Assert.Equal(want, Risk(new UiAction(ActionKind.OpenApp, Target: target), "Desktop", "explorer"));

    // ---- TypoFixer.Fix (cases that don't depend on the Windows spell checker) ----
    [Theory]
    [InlineData("paly lofi", "play lofi")]
    [InlineData("ply lofi", "play lofi")]
    [InlineData("play lofi on youtub", "play lofi on youtube")]
    [InlineData("play lofi on spotfy.", "play lofi on spotify.")]
    [InlineData("mở nhạc trên zaloo", "mở nhạc trên zalo")]   // "trên" (on) opens the app slot like "on"
    public void TypoFixes(string input, string want) => Assert.Equal(want, TypoFixer.Fix(input));

    [Fact]
    public void TypoFixReturnsSameInstanceWhenNothingChanges()
    {
        var s = "play lofi on youtube";
        Assert.Same(s, TypoFixer.Fix(s));
    }

    // ---- ModelAdvisor.Recommend: the asserts from ModelAdvisor.SelfCheck ----
    [Theory]
    [InlineData(3.8, 0, "Light")]
    [InlineData(6.5, 0.5, "Light")]
    [InlineData(7.4, 0.5, "Balanced")]
    [InlineData(15.4, 0.5, "Balanced")]
    [InlineData(64, 0, "Balanced")]
    [InlineData(14.5, 0.5, "Balanced")]
    [InlineData(16, 8, "Strong")]
    [InlineData(16, 12, "Strong")]
    [InlineData(16, 16, "Power")]
    [InlineData(32, 6, "Power")]
    public void ModelRecommendation(double ram, double vram, string want) =>
        Assert.Equal(want, ModelAdvisor.Pairs[ModelAdvisor.Recommend(new PcSpecs(ram, vram, ""))].Label);
}
