using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PadinaKit;

/// <summary>The choices shared by the feedback card and its tray menu.</summary>
public enum FeedbackAnswer { ReportBug, RequestFeature, NotNow, Never }

/// <summary>The choices shared by the support card and its tray menu.</summary>
public enum SupportAnswer { Tip, Snooze, Never }

/// <summary>Feedback ask history and its lifetime pacing rules.</summary>
public sealed class FeedbackPromptState
{
    /// <summary>When this card appeared.</summary>
    [JsonInclude]
    public DateTimeOffset[] ShownAt { get => field; private set => field = value ?? []; } = [];
    /// <summary>When the current feedback quiet period ends.</summary>
    [JsonInclude]
    public DateTimeOffset? QuietUntil { get; private set; }
    /// <summary>Whether the user opted out of feedback asks.</summary>
    [JsonInclude]
    public bool Never { get; private set; }
    /// <summary>When a bug report last reached the relay.</summary>
    [JsonInclude]
    public DateTimeOffset? BugSentAt { get; private set; }
    /// <summary>The app version that sent the last bug report.</summary>
    [JsonInclude]
    public string? BugSentVersion { get; private set; }

    /// <summary>Whether another feedback ask is due.</summary>
    public bool MayAsk(DateTimeOffset now, DateTimeOffset installDate, int uses, DateTimeOffset? otherCardShownAt, int minUses = 10) =>
        !Never && now >= installDate.AddDays(7) && uses >= minUses && ShownAt.Length < 3 &&
        !(now < QuietUntil) && !(now < LastShown?.AddDays(60)) && !(now < otherCardShownAt?.AddDays(14));

    /// <summary>Counts an ask even when the app quits before an answer.</summary>
    public void RecordShown(DateTimeOffset now) => ShownAt = [.. ShownAt, now];

    /// <summary>Remembers a bug report that reached GitHub through the relay.</summary>
    public void RecordBugSent(DateTimeOffset now, string appVersion) => (BugSentAt, BugSentVersion) = (now, appVersion);

    /// <summary>Holds the support card on this version for 30 days after a bug report.</summary>
    public bool HoldsSupportAsk(DateTimeOffset now, string appVersion) => appVersion == BugSentVersion && now < BugSentAt?.AddDays(30);

    /// <summary>Applies the answer's quiet period or permanent opt-out.</summary>
    public void Record(FeedbackAnswer answer, DateTimeOffset now)
    {
        if (answer == FeedbackAnswer.Never) Never = true;
        else QuietUntil = now.AddDays(answer == FeedbackAnswer.NotNow ? 60 : 120);
    }

    /// <summary>Loads ask history from the kit store.</summary>
    public static FeedbackPromptState Load(KitStore store) => PromptStore.Load<FeedbackPromptState>(store, "feedback.prompt");

    /// <summary>Saves ask history to the kit store.</summary>
    public void Save(KitStore store) => store.Set("feedback.prompt", JsonSerializer.SerializeToNode(this));

    internal DateTimeOffset? LastShown => ShownAt.Select(d => (DateTimeOffset?)d).Max();
}

/// <summary>Support ask history with a rolling yearly limit.</summary>
public sealed class SupportPromptState
{
    /// <summary>When this card appeared.</summary>
    [JsonInclude]
    public DateTimeOffset[] ShownAt { get => field; private set => field = value ?? []; } = [];
    /// <summary>When the current support snooze ends.</summary>
    [JsonInclude]
    public DateTimeOffset? SnoozedUntil { get; private set; }
    /// <summary>The version where the user declined future support asks.</summary>
    [JsonInclude]
    public string? NeverVersion { get; private set; }
    /// <summary>When the user declined future support asks.</summary>
    [JsonInclude]
    public DateTimeOffset? NeverAt { get; private set; }
    /// <summary>When the user last chose to tip.</summary>
    [JsonInclude]
    public DateTimeOffset? SupportedAt { get; private set; }

    /// <summary>Whether another support ask is due. The first ask requires more than the app's usage threshold.</summary>
    public bool MayAsk(DateTimeOffset now, DateTimeOffset installDate, int usageChecks, string appVersion, int usageChecksNeeded = 2000) =>
        now >= installDate.AddDays(7) && usageChecks > usageChecksNeeded &&
        !(now < SnoozedUntil) && !(now < SupportedAt?.AddDays(180)) &&
        (NeverAt is null || NeverVersion is null || (Major(appVersion) > Major(NeverVersion) && now >= NeverAt.Value.AddDays(90))) &&
        ShownAt.Count(d => d > now.AddDays(-365)) < 3;

    /// <summary>Counts an ask and starts the default two-week snooze.</summary>
    public void RecordShown(DateTimeOffset now)
    {
        ShownAt = [.. ShownAt.Where(d => d > now.AddDays(-365)), now];
        SnoozedUntil = now.AddDays(14);
    }

    /// <summary>A card that the app closed within 10 seconds was barely seen: it does not count as an ask. The snooze stays.</summary>
    public void ClosedByApp(DateTimeOffset now)
    {
        if (now - LastShown < TimeSpan.FromSeconds(10)) ShownAt = [.. ShownAt.Where(d => d != LastShown)];
    }

    /// <summary>Records a tip, a snooze, or the version where the user opted out.</summary>
    public void Record(SupportAnswer answer, DateTimeOffset now, string appVersion)
    {
        switch (answer)
        {
            case SupportAnswer.Tip: SupportedAt = now; break;
            case SupportAnswer.Snooze: SnoozedUntil = now.AddDays(14); break;
            case SupportAnswer.Never: (NeverAt, NeverVersion) = (now, appVersion); break;
        }
    }

    /// <summary>Loads ask history from the kit store.</summary>
    public static SupportPromptState Load(KitStore store) => PromptStore.Load<SupportPromptState>(store, "support.prompt");

    /// <summary>Saves ask history to the kit store.</summary>
    public void Save(KitStore store) => store.Set("support.prompt", JsonSerializer.SerializeToNode(this));

    internal DateTimeOffset? LastShown => ShownAt.Select(d => (DateTimeOffset?)d).Max();

    private static int Major(string version) => int.TryParse(version.Split('.', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
        NumberStyles.Integer, CultureInfo.InvariantCulture, out var major) ? major : 0;
}

internal static class PromptStore
{
    internal static T Load<T>(KitStore store, string key) where T : new()
    {
        try { return store.Node(key).Deserialize<T>() is { } value ? value : new T(); }
        catch (JsonException) { return new T(); }
    }
}
