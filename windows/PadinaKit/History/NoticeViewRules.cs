using System.Globalization;

namespace PadinaKit;

public sealed record NoticeButton(string Id, string Title, Action? Run = null, string? Glyph = null, string Tip = "",
    bool Prominent = false, bool Enabled = true, IReadOnlyList<NoticeMenuItem>? Menu = null, string Stamp = "");

public sealed record NoticeMenuItem(string Id, string Title, Action Run, string? Glyph = null, bool Enabled = true, string Stamp = "");

public sealed record NoticeLive(IReadOnlyList<NoticeButton>? Buttons = null, string? Why = null, bool Showing = false, bool CurrentFailure = false)
{
    internal bool HasAction => Buttons?.Any(button => button.Enabled &&
        (button.Menu?.Any(item => item.Enabled) ?? (button.Run is not null))) == true;
}

internal static class NoticeViewRules
{
    internal static NoticeLive ReadLive(Func<NoticeEntry, NoticeLive> live, NoticeEntry entry)
    {
        try { return live(entry) ?? new(); }
        catch (Exception) { return new(); }
    }

    internal static bool Invoke(Func<NoticeEntry, NoticeLive> live, NoticeEntry entry, NoticeButton shown, NoticeMenuItem? item = null)
    {
        var current = ReadLive(live, entry).Buttons?.FirstOrDefault(button => button.Id == shown.Id);
        if (current is null || !current.Enabled || current.Title != shown.Title || current.Stamp != shown.Stamp) return false;
        var run = current.Menu is null && shown.Menu is null && item is null ? current.Run :
            item is null ? null : current.Menu?.FirstOrDefault(choice =>
                choice.Enabled && choice.Id == item.Id && choice.Title == item.Title && choice.Stamp == item.Stamp)?.Run;
        if (run is null) return false;
        try { run(); return true; }
        catch (Exception) { return false; }
    }

    internal static (Guid? Selected, Guid? Open) Refill(IReadOnlyList<Guid> before, IReadOnlyList<Guid> after, Guid? selected, Guid? open)
    {
        var kept = after.ToHashSet();
        if (open is { } expanded && !kept.Contains(expanded)) open = null;
        if (selected is not { } id || kept.Contains(id)) return (selected, open);
        for (var i = 0; i < before.Count; i++)
        {
            if (before[i] != id) continue;
            for (var next = i + 1; next < before.Count; next++)
                if (kept.Contains(before[next])) return (before[next], open);
            for (var previous = i - 1; previous >= 0; previous--)
                if (kept.Contains(before[previous])) return (before[previous], open);
            break;
        }
        return (after.Count > 0 ? after[0] : null, open);
    }

    internal static bool Missed(NoticeEntry entry) => entry.Outcome(showing: false).Kind == NoticeOutcomeKind.Missed;

    internal static bool Matches(NoticeEntry entry, string query) => query.Length == 0 ||
        Contains(entry.Title, query) || Contains(entry.Place, query) || entry.Text is { } text && Contains(text, query);

    private static bool Contains(string text, string query) =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, query,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth) >= 0;

    internal static DateTime Day(DateTimeOffset at, TimeZoneInfo? zone = null) =>
        TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local).Date;

    internal static string DayName(DateTime day, DateTime today, CultureInfo? culture = null)
    {
        if (day == today) return "Today";
        if (day.AddDays(1) == today) return "Yesterday";
        culture ??= CultureInfo.CurrentCulture;
        var monthDay = culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal);
        return day.ToString("dddd, " + monthDay, culture);
    }
}

internal static class NoticeDaysWords
{
    internal const string Title = "Keep notification history";
    internal const string Unreadable = "The notification history could not be read, so nothing was changed.";
    internal static string Unit(int days) => days == 1 ? "day" : "days";
    internal static string Retention(int days) => $"Kept on this PC for {days} {Unit(days)}";
    internal static string Question(int days, int count) =>
        $"Keeping history for {days} {Unit(days)} will delete {count} {(count == 1 ? "entry" : "entries")}.";
    internal static string Confirm(int count) => $"Delete {count} {(count == 1 ? "Entry" : "Entries")}";
}

internal sealed class NoticeReadState
{
    private NoticeHistory.Loaded? good;
    private TimeSpan? failedAt;

    internal NoticeHistory.Loaded Display(NoticeHistory.Loaded result, TimeSpan now)
    {
        if (result.Problem is null || result.NewerFile)
        {
            good = result.Problem is null ? result : null;
            failedAt = null;
            return result;
        }

        failedAt ??= now;
        return good is not null && now - failedAt.Value < TimeSpan.FromSeconds(10) ? good : result;
    }
}
