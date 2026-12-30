using Miri.Brain;
using Miri.Core;
using Xunit;

namespace Miri.Tests;

public class LanguageTests
{
    [Theory]
    [InlineData("auto", true, true)]
    [InlineData("auto", false, false)]
    [InlineData("en", false, true)]
    [InlineData("vi", true, false)]
    [InlineData("nonsense", true, true)]
    public void TheChoiceWinsOverTheLastMessage(string language, bool lastWasEnglish, bool english) =>
        Assert.Equal(english, new MiriSettings { Language = language, TetEnglish = lastWasEnglish }.English);

    [Theory]
    [InlineData("auto", "what time is it", true)]
    [InlineData("auto", "mấy giờ rồi", false)]
    [InlineData("en", "mấy giờ rồi", true)]
    [InlineData("vi", "what time is it", false)]
    public void AnswersComeInTheChosenLanguage(string language, string text, bool english) =>
        Assert.Equal(english ? Lang.English : Lang.Vietnamese, TextUtil.LanguageOf(text, new MiriSettings { Language = language }));

    [Theory]
    [InlineData("ok")]
    [InlineData("Hi Miri!")]
    [InlineData("2 + 2 = ?")]
    public void AMessageInNoLanguageKeepsTheLastOne(string text)
    {
        Assert.Equal(Lang.Vietnamese, TextUtil.LanguageOf(text, new MiriSettings { TetEnglish = false }));
        Assert.Equal(Lang.English, TextUtil.LanguageOf(text, new MiriSettings { TetEnglish = true }));
    }

    [Fact]
    public void OnlyTheChoiceIsSaved()
    {
        string json = System.Text.Json.JsonSerializer.Serialize(new MiriSettings { Language = "vi" });
        Assert.Contains("\"Language\":\"vi\"", json);
        Assert.DoesNotContain("\"English\"", json);
    }

    [Theory]
    [InlineData("That's a password field. I never touch passwords.", null)]
    [InlineData("Steam is on my blocked list.", "Steam")]
    [InlineData("This looks like a banking or payment window, so I won't touch it.", null)]
    [InlineData("That looks like a banking or payment app, so I won't touch it.", null)]
    [InlineData("That text looks like a password or secret key. I won't type it.", null)]
    [InlineData("This could be hard to undo (\"send\").", "send")]
    [InlineData("Ctrl+Enter usually sends or submits.", "Ctrl+Enter")]
    [InlineData("Alt+F4 closes the window and may lose work.", "Alt+F4")]
    [InlineData("Enter sends the message in this chat app.", "Enter")]
    [InlineData("The text contains a line break, which sends the message in this chat app.", null)]
    [InlineData("Looks harmless.", null)]
    [InlineData("That window runs as admin, I can't touch it", null)]
    [InlineData("That element is gone. The screen probably changed, let me look again.", null)]
    [InlineData("That control doesn't support this action.", null)]
    [InlineData("The app didn't respond in time.", null)]
    [InlineData("That window is closed now.", null)]
    [InlineData("I can't find \"Save\" anymore. The screen probably changed.", "Save")]
    [InlineData("I couldn't bring that window to the front.", null)]
    [InlineData("I couldn't bring that window to the front, so I didn't type.", null)]
    [InlineData("Something else is covering that spot, so I didn't click.", null)]
    [InlineData("I can't find a window called \"Zalo\".", "Zalo")]
    [InlineData("Windows didn't let me bring \"Zalo\" to the front.", "Zalo")]
    [InlineData("I couldn't open \"notepad\".", "notepad")]
    [InlineData("I found \"Zalo\" but couldn't start it.", "Zalo")]
    [InlineData("I only open apps by plain name, not paths or links.", null)]
    [InlineData("I couldn't find an app called \"Foo\" on this PC.", "Foo")]
    [InlineData("I won't do that: Steam is on my blocked list.", "Steam")]
    [InlineData("Switched to \"Zalo\".", "Zalo")]
    [InlineData("Opened Zalo.", "Zalo")]
    [InlineData("Clicked \"Save\".", "Save")]
    public void WhatTheHandsSayHasVietnamese(string english, string? keeps)
    {
        Assert.Equal(english, HandsText.In(Lang.English, english));
        string vi = HandsText.In(Lang.Vietnamese, english);
        Assert.NotEqual(english, vi);
        Assert.Matches("[ăâđêôơưàáảãạèéẻẽẹìíỉĩịòóỏõọùúủũụằắẳẵặầấẩẫậềếểễệồốổỗộờớởỡợừứửữựỳýỷỹỵ]", vi.ToLowerInvariant());
        if (keeps != null) Assert.Contains(keeps, vi);
    }

    [Fact]
    public void AnUnknownMessageStaysAsItIs() => Assert.Equal("Some new message 42", HandsText.In(Lang.Vietnamese, "Some new message 42"));
}
