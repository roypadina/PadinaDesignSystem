using System.Globalization;
using System.Text;
using static PadinaKit.NoticeWhat;

namespace PadinaKit;

public static class NoticeWords
{
    public static string Sentence(NoticeStep step, Func<NoticeStep, string?>? words = null,
        CultureInfo? culture = null, TimeZoneInfo? zone = null)
    {
        var you = step.Who == NoticeWho.You;
        return Ask(step, words) ?? (step.What switch
        {
            Shown => "Shown",
            ShownAgain => "Shown again",
            Joined => "More news joined it",
            NotShown => step.Code switch
            {
                "paused" => "Not shown: alerts were paused",
                "muted" => "Not shown: muted",
                "off" => "Not shown: alerts were off",
                "expired" => "Not shown: expired",
                "snoozed" => "Not shown: snoozed",
                _ => "Not shown"
            },
            Snoozed => Snooze(step, you, culture, zone),
            Acted => step.Code switch
            {
                "opened" => you ? "You opened it" : "Opened",
                "done" => you ? "You marked it done" : "Marked done",
                "copied" => you ? "You copied it" : "Copied",
                "reopened" => you ? "You reopened it" : "Reopened",
                "undone" => you ? "You undid it" : "Undone",
                _ => you ? "You acted on it" : "Action taken"
            },
            Dismissed => you ? "You dismissed it" : "Dismissed",
            Closed when you => "You closed it",
            Closed or TimedOut => "Closed by itself",
            Replaced => step.Code switch
            {
                "newer" => "Replaced by newer news",
                "nextTime" => "Replaced by the next alert",
                _ => "Replaced"
            },
            Resolved => step.Code switch
            {
                "elsewhere" => "Resolved elsewhere",
                "merged" => "Merged",
                "rescheduled" => "Rescheduled",
                _ => "Resolved"
            },
            RunStarted => Started(step),
            RunFailed => step.Code switch
            {
                "folder" => "The folder could not be found",
                "session" => "Session did not start",
                "launcher" => "The launcher could not start",
                "exit" => "The command ended with an error",
                _ => "Run failed"
            },
            AgentMark => (step.Name ?? "An agent") + (step.Code switch
            {
                "seen" => " marked it seen",
                "done" => " marked it done",
                _ => " updated it"
            }),
            PhoneSent => "Sent to your phone",
            PhoneFailed => "Could not send to your phone",
            PhoneAnswered => "Answered on your phone",
            Interrupted => step.Code switch
            {
                "quit" => "Interrupted: the app was closed",
                "refused" => "Your click did nothing: it had changed",
                _ => "Interrupted"
            },
            _ => "Notification updated"
        });
    }

    public static string Pill(NoticeOutcome outcome, NoticeStep? step, Func<NoticeStep, string?>? words = null,
        CultureInfo? culture = null, TimeZoneInfo? zone = null) => outcome.Kind switch
    {
        NoticeOutcomeKind.Showing => "Showing",
        NoticeOutcomeKind.Snoozed when outcome.Until is { } until => Back(until, step?.At ?? until, culture, zone),
        NoticeOutcomeKind.Missed => "Missed: " + (Ask(step, words) ??
            (step?.What == NotShown ? "alerts were paused" : "closed by itself")),
        _ => step is null ? "Recorded" : Sentence(step, words, culture, zone)
    };

    public static bool IsRightToLeft(string text)
    {
        var balance = 0;
        var first = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (!Rune.IsLetter(rune) && Rune.GetUnicodeCategory(rune) != UnicodeCategory.LetterNumber) continue;
            var right = rune.Value is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF;
            balance += right ? 1 : -1;
            if (first == 0) first = balance;
        }
        return balance == 0 ? first > 0 : balance > 0;
    }

    public static string Time(DateTimeOffset at, CultureInfo? culture = null, TimeZoneInfo? zone = null) =>
        TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local).ToString("t", culture ?? CultureInfo.CurrentCulture);

    private static string? Ask(NoticeStep? step, Func<NoticeStep, string?>? words)
    {
        try { return step is null ? null : words?.Invoke(step); }
        catch (Exception) { return null; }
    }

    private static string Started(NoticeStep step)
    {
        var name = step.Name is null ? "" : $" “{step.Name}”";
        var (action, named, fallback) = step.Code switch
        {
            "resume" => ("resumed the session", "Resumed the session", "Resume was started"),
            "new" => ("started a session", "Started the session", "Session was started"),
            "command" => ("started the command", "Started the command", "Command was started"),
            _ => ("", "", "Run started")
        };
        if (action.Length == 0) return fallback;
        return step.Who switch
        {
            NoticeWho.Rule => "Your rule " + action + name,
            NoticeWho.You => "You " + action + name,
            _ => name.Length == 0 ? fallback : named + name
        };
    }

    private static string Snooze(NoticeStep step, bool you, CultureInfo? culture, TimeZoneInfo? zone)
    {
        var lead = you ? "You snoozed it" : "Snoozed";
        if (step.Until is not { } until) return lead;
        var span = until - step.At;
        if (span > TimeSpan.Zero && span < TimeSpan.FromDays(1) && span.Ticks % TimeSpan.TicksPerMinute == 0)
        {
            var minutes = (int)span.TotalMinutes;
            return minutes % 60 == 0
                ? $"{lead} for {minutes / 60} {(minutes == 60 ? "hour" : "hours")}"
                : $"{lead} for {minutes} {(minutes == 1 ? "minute" : "minutes")}";
        }
        return $"{lead} until {DayAndTime(until, step.At, culture, zone)}";
    }

    private static string Back(DateTimeOffset until, DateTimeOffset start, CultureInfo? culture, TimeZoneInfo? zone)
    {
        var when = DayAndTime(until, start, culture, zone);
        return (when == Time(until, culture, zone) ? "Back at " : "Back ") + when;
    }

    private static string DayAndTime(DateTimeOffset at, DateTimeOffset start, CultureInfo? culture, TimeZoneInfo? zone)
    {
        culture ??= CultureInfo.CurrentCulture;
        zone ??= TimeZoneInfo.Local;
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var time = local.ToString("t", culture);
        if (local.Date == TimeZoneInfo.ConvertTime(start, zone).Date) return time;
        if ((at - start).Duration() < TimeSpan.FromDays(6)) return local.ToString("ddd", culture) + " " + time;
        var pattern = culture.DateTimeFormat.MonthDayPattern;
        // Keep the culture's order and literals while using the short month.
        pattern = pattern.Replace("MMMM", "MMM", StringComparison.Ordinal);
        return local.ToString("ddd " + pattern, culture) + " " + time;
    }
}
