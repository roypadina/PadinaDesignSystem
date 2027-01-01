using System.Collections.ObjectModel;
using System.Globalization;
using static PadinaKit.NoticeWhat;

namespace PadinaKit;

public static class NoticeWhat
{
    public const string Shown = "shown", Joined = "joined", ShownAgain = "shownAgain", NotShown = "notShown",
        Snoozed = "snoozed", Acted = "acted", Dismissed = "dismissed", Closed = "closed",
        TimedOut = "timedOut", Replaced = "replaced", Resolved = "resolved", RunStarted = "runStarted",
        RunFailed = "runFailed", AgentMark = "agentMark", PhoneSent = "phoneSent", PhoneFailed = "phoneFailed",
        PhoneAnswered = "phoneAnswered", Interrupted = "interrupted";

    internal static bool SetsOrder(string what) => what is Shown or ShownAgain or NotShown;
    internal static bool AffectsOutcome(string what) => what is not (PhoneSent or PhoneFailed or Joined or Interrupted);
    internal static bool CountsAsHandled(string what) => what is Acted or Dismissed or Closed or RunStarted or AgentMark or PhoneAnswered or Resolved;
}

public static class NoticeWho
{
    public const string You = "you", App = "app", Rule = "rule", Agent = "agent", Phone = "phone", Elsewhere = "elsewhere";
}

public sealed record NoticeStep(DateTimeOffset At, string What, string Who, string? Code = null, string? Name = null, DateTimeOffset? Until = null)
{
    public string? Name { get; init => field = value is null ? null : NoticeEntry.Cut(value, 80); } =
        Name is null ? null : NoticeEntry.Cut(Name, 80);

    internal NoticeFields Extra { get; init; } = NoticeFields.Empty;
    internal NoticeFields RecordExtra { get; init; } = NoticeFields.Empty;
}

public sealed record NoticeEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Kind { get; init; }
    public required string Title { get; init => field = Cut(value, 200); }
    public string Place { get; init => field = Cut(value, 200); } = "";
    public string? Text { get; init; }
    public IReadOnlyDictionary<string, string> Refs { get; init => field = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(value, StringComparer.Ordinal)); } =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
    public IReadOnlyList<NoticeStep> Steps { get; init => field = Array.AsReadOnly(value.ToArray()); } = [];
    internal NoticeFields Extra { get; init; } = NoticeFields.Empty;
    internal NoticeFields RecordExtra { get; init; } = NoticeFields.Empty;

    public DateTimeOffset? LastShown => Steps.LastOrDefault(step => SetsOrder(step.What))?.At;
    internal DateTimeOffset OrderDate => LastShown ?? Steps.FirstOrDefault()?.At ?? DateTimeOffset.MinValue;

    public NoticeStep? OutcomeStep
    {
        get
        {
            using var relevant = Steps.Reverse().Where(step => AffectsOutcome(step.What)).GetEnumerator();
            if (!relevant.MoveNext()) return null;
            var last = relevant.Current;
            if (last.What == Snoozed && Steps[^1] is { What: Interrupted, Code: "quit" } end) return end;
            if (last.What == Shown && relevant.MoveNext() && relevant.Current.What == RunFailed) return relevant.Current;
            return last;
        }
    }

    public NoticeOutcome Outcome(bool showing)
    {
        var step = OutcomeStep;
        return step switch
        {
            { What: Shown or ShownAgain } when showing => new(NoticeOutcomeKind.Showing),
            { What: Snoozed, Until: { } until } => new(NoticeOutcomeKind.Snoozed, until),
            { What: TimedOut } or { What: NotShown, Code: "paused" }
                when !Steps.Any(s => CountsAsHandled(s.What)) => new(NoticeOutcomeKind.Missed),
            { What: RunFailed } => new(NoticeOutcomeKind.Failed),
            { What: Acted or RunStarted or AgentMark or PhoneAnswered or Resolved } => new(NoticeOutcomeKind.Handled),
            _ => new(NoticeOutcomeKind.Quiet)
        };
    }

    public string Spoken(bool showing, Func<NoticeStep, string?>? words = null) =>
        string.Join(", ", new[] { Title, Place, NoticeWords.Pill(Outcome(showing), OutcomeStep, words) }
            .Where(text => text.Length != 0));

    public bool Equals(NoticeEntry? other) => ReferenceEquals(this, other) ||
        other is not null && Id == other.Id && Kind == other.Kind && Title == other.Title &&
        Place == other.Place && Text == other.Text && Extra.Equals(other.Extra) && RecordExtra.Equals(other.RecordExtra) &&
        Steps.SequenceEqual(other.Steps) && Refs.Count == other.Refs.Count &&
        Refs.All(pair => other.Refs.TryGetValue(pair.Key, out var value) && value == pair.Value);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id);
        hash.Add(Kind);
        hash.Add(Title);
        hash.Add(Place);
        hash.Add(Text);
        hash.Add(Extra);
        hash.Add(RecordExtra);
        foreach (var step in Steps) hash.Add(step);
        foreach (var pair in Refs.OrderBy(pair => pair.Key, StringComparer.Ordinal)) hash.Add(pair);
        return hash.ToHashCode();
    }

    internal static string Cut(string text, int limit)
    {
        if (text.Length <= limit) return text;
        var elements = StringInfo.GetTextElementEnumerator(text);
        for (var i = 0; i < limit; i++)
            if (!elements.MoveNext()) return text;
        return elements.MoveNext() ? text[..elements.ElementIndex] : text;
    }
}

public enum NoticeOutcomeKind { Showing, Snoozed, Missed, Failed, Handled, Quiet }

public readonly record struct NoticeOutcome(NoticeOutcomeKind Kind, DateTimeOffset? Until = null);
