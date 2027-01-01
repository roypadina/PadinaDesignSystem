using System.Windows;
using System.Windows.Controls;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>The age limit, with an inline confirmation before deleting entries.</summary>
public sealed class NoticeDaysSetting : StackPanel
{
    private readonly PDNumber number;
    private readonly Border question = new();
    private readonly Func<int, DateTimeOffset, Task<int?>> countOlder;
    private readonly Func<int, DateTimeOffset, Task<string?>> apply;
    private int value, revision;
    private bool saving;

    public NoticeDaysSetting(int days, Func<int, DateTimeOffset, Task<int?>> countOlder, Func<int, DateTimeOffset, Task<string?>> apply)
    {
        (this.countOlder, this.apply) = (countOlder, apply);
        number = new(NoticeDaysWords.Title, days, 1, 365, "", proposed => _ = Request(proposed!.Value),
            words: new(Unit: NoticeDaysWords.Unit), commitWhileTyping: false);
        Children.Add(number);
        Children.Add(question);
        Value = days;
    }

    /// <summary>The saved age limit. Assigning it is silent and cancels an outstanding question.</summary>
    public int Value
    {
        get => value;
        set
        {
            revision++;
            this.value = Math.Clamp(value, 1, 365);
            if (!saving) Reset();
        }
    }

    internal async Task Request(int days)
    {
        if (!number.IsEnabled || days == Value) return;
        var request = ++revision;
        var now = DateTimeOffset.UtcNow;
        number.Value = days;
        number.IsEnabled = false;
        int? count;
        try { count = days < Value ? await Task.Run(() => countOlder(days, now)) : 0; }
        catch (Exception) { count = null; }
        if (request != revision) return;
        if (count is null) Reset(NoticeDaysWords.Unreadable);
        else if (count > 0)
        {
            var text = NoticeDaysWords.Question(days, count.Value);
            question.Child = V(6, Text(text, PDFont.BodyStrong, wrap: true), new PDFlow(6,
                new PDButton("Cancel", () => Value = value, "Keep the current number of days"),
                new PDButton(NoticeDaysWords.Confirm(count.Value), () => _ = Save(days, now, request), text, PDButtonKind.Filled))
                { HorizontalAlignment = HorizontalAlignment.Right })
                .Margin(16, 2, 16, 12);  // the inset of the other lines
        }
        else await Save(days, now, request);
    }

    private async Task Save(int days, DateTimeOffset now, int request)
    {
        if (request != revision) return;
        request = ++revision;
        saving = true;
        question.Child = null;
        string? problem;
        try { problem = await Task.Run(() => apply(days, now)); }
        catch (Exception) { problem = "Could not change how long notification history is kept."; }
        saving = false;
        if (request == revision && string.IsNullOrEmpty(problem)) value = days;
        Reset(request == revision ? problem : null);
    }

    private void Reset(string? problem = null)
    {
        question.Child = null;
        number.Value = value;
        number.IsEnabled = true;
        number.Problem = problem ?? "";
    }
}
