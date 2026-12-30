using System.Text.RegularExpressions;
using Miri.Core;
using static Miri.Brain.TextUtil;

namespace Miri.Brain;

/// <summary>Matches "how long until Tết?" questions and answers offline from <see cref="SeasonCalendar"/>.</summary>
internal static class TetCountdown
{
    private static readonly Regex LeadingCommand = new(@"^\s*(play|open|bat|mo|phat)\b", RegexOptions.Compiled);
    private static readonly Regex OtherHoliday = new(
        @"\b(trung\s+thu|duong\s+lich|tet\s+duong|tet\s+tay|giang\s+sinh|noel|christmas)\b",
        RegexOptions.Compiled);
    // The whole sentence must be the question: "mấy ngày nữa là Tết rồi, nên mua gì?" belongs to the AI.
    private const string ViAsk = @"(?:bao\s+lau(?:\s+nua)?|(?:may|bao\s+nhieu)\s+(?:cai\s+)?(?:ngay|hom|tuan|chu\s+nhat)(?:\s+nua)?)";
    private const string ViTet = @"tet(?:\s+(?:nguyen\s+dan|am(?:\s+lich)?|ta))?";
    private const string ViTail = @"(?:[\s,]+(?:vay|the|a|nhi|ha|nhe|nha|roi|ta|ban|em|miri|meo|oi))*[\s?!.]*$";
    private static readonly Regex ViQuestion = new(
        $@"\b{ViAsk}(?:\s+(?:la|thi|moi|den|toi))+\s+{ViTet}{ViTail}|\b{ViAsk}(?<=nua)\s+{ViTet}{ViTail}|\b{ViTet}\s+con\s+{ViAsk}{ViTail}",
        RegexOptions.Compiled);
    private static readonly Regex EnAsk = new(
        @"\bhow\s+(?:long|many\s+(?:days|weeks|sundays))\s+(?:(?:is\s+it|are\s+left|left)\s+)?(?:until|till|til|to|before)\s+(?:the\s+)?(?:tet(?:\s+(?:nguyen\s+dan|am(?:\s+lich)?))?|lunar\s+new\s+year)(?:[\s,]+(?:holiday|\d{4}|now|from|please|miri|meow))*[\s?!.]*$",
        RegexOptions.Compiled);

    public static bool IsQuestion(string text)
    {
        var s = StripDiacritics(text);
        if (string.IsNullOrWhiteSpace(s)) return false;
        if (LeadingCommand.IsMatch(s) || OtherHoliday.IsMatch(s)) return false;
        return ViQuestion.IsMatch(s) || EnAsk.IsMatch(s);
    }

    public static string Answer(DateTime local, Lang lang)
    {
        var today = DateOnly.FromDateTime(local);
        // Check mùng 1..3 before NextTet: on mùng 2 and mùng 3, NextTet already points to next year.
        if (SeasonCalendar.Tet(local) is { CalmDays: true } tet)
        {
            int mung = today.DayNumber - tet.Mung1.DayNumber + 1;
            return L(lang,
                $"Today is day {mung} of Tết (mùng {mung})! Happy Lunar New Year, meow!",
                $"Hôm nay là mùng {mung} Tết rồi nè! Chúc bạn năm mới bình an và nhiều niềm vui nha, meo.");
        }

        if (SeasonCalendar.NextTet(local) is not { } next)
            return L(lang,
                "I don't have the Tết calendar that far ahead, meow.",
                "Miri chưa có lịch Tết xa tới năm đó đâu, meo.");

        int days = next.DayNumber - today.DayNumber;
        int sundays = SeasonCalendar.SundaysBetween(today, next);
        string dayWord = days == 1 ? "day" : "days";
        if (sundays == 0)
            return L(lang,
                $"{days} {dayWord} until Tết, meow!",
                $"Còn {days} ngày nữa là tới Tết rồi nè, meo!");

        string sunWord = sundays == 1 ? "Sunday" : "Sundays";
        return L(lang,
            $"{days} {dayWord} until Tết, with {sundays} {sunWord} left, meow.",
            $"Còn {days} ngày nữa là tới Tết, {sundays} Chủ nhật nữa nè, meo!");
    }
}
