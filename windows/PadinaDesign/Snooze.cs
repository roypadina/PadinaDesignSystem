using System.Windows.Threading;

namespace PadinaDesign;

/// <summary>The usual ways to ask for the same notification again.</summary>
public static class PDSnooze
{
    public static PDPopupButton Button(Action<TimeSpan> snooze, string text = "Snooze", string tip = "Show this pop-up again later",
        params IReadOnlyList<PDMenuEntry?> more) =>
        new(text, Glyph: PDGlyph.Clock, Items: [.. Menu(snooze), .. more]) { Tip = tip };

    public static IReadOnlyList<PDMenuEntry> Menu(Action<TimeSpan> snooze) =>
    [
        new("15 minutes", () => snooze(TimeSpan.FromMinutes(15))),
        new("1 hour", () => snooze(TimeSpan.FromHours(1))),
        new("4 hours", () => snooze(TimeSpan.FromHours(4))),
    ];
}

/// <summary>Brings a snoozed notification back by its id. Use on the app's UI thread.</summary>
public sealed class PDSnoozes
{
    // shortcut: snoozes end with the app.
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly TimeProvider _clock;
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(15);
    private sealed record Entry(DateTimeOffset At, Action Wake);

    public PDSnoozes(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _timer.Tick += (_, _) => Check();
    }

    public bool Contains(string id)
    {
        _timer.Dispatcher.VerifyAccess();
        return _entries.ContainsKey(id);
    }

    public void Later(string id, TimeSpan time, Action wake)
    {
        _timer.Dispatcher.VerifyAccess();
        _entries[id] = new(_clock.GetUtcNow() + time, wake);
        Schedule();
    }

    public void Cancel(string id)
    {
        _timer.Dispatcher.VerifyAccess();
        if (_entries.Remove(id)) Schedule();
    }

    public void CancelAll()
    {
        _timer.Dispatcher.VerifyAccess();
        _entries.Clear();
        _timer.Stop();
    }

    internal void Check()
    {
        _timer.Stop();
        var now = _clock.GetUtcNow();
        try
        {
            foreach (var (id, entry) in _entries.Where(pair => pair.Value.At <= now).ToArray())
            {
                if (!_entries.TryGetValue(id, out var current) || !ReferenceEquals(entry, current)) continue;
                _entries.Remove(id);
                entry.Wake();
            }
        }
        finally { Schedule(); }
    }

    private void Schedule()
    {
        _timer.Stop();
        if (_entries.Count == 0) return;
        var left = _entries.Values.Min(entry => entry.At) - _clock.GetUtcNow();
        _timer.Interval = TimeSpan.FromTicks(Math.Clamp(left.Ticks, 0, CheckEvery.Ticks));
        _timer.Start();
    }
}
