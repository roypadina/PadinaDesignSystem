namespace PadinaKit;

/// <summary>Which contact card is due at this moment.</summary>
public enum ContactCard { None, Feedback, Support }

/// <summary>App and desktop facts to consider before a contact card can appear.</summary>
public sealed record CardMoment(DateTimeOffset Now, DateTimeOffset? InstallDate, string AppVersion,
    int FeedbackUses, int SupportUses, bool Calm)
{
    public bool CardShowing { get; init; }
    public DateTimeOffset? LastAlert { get; init; }
    public DateTimeOffset? GuideAutoOpened { get; init; }
    public DateTimeOffset? TipOpened { get; init; }
    public int FeedbackMinUses { get; init; } = 10;
    public int SupportUsesNeeded { get; init; } = 2000;

    /// <summary>Chooses the first due card when the app and desktop are settled.</summary>
    public ContactCard Choose(FeedbackPromptState feedback, SupportPromptState support)
    {
        if (!Calm || CardShowing || InstallDate is not { } install ||
            Now - LastAlert <= TimeSpan.FromHours(1) || Now - TipOpened <= TimeSpan.FromMinutes(10) ||
            (GuideAutoOpened is { } guide && (Now - guide).Duration() < TimeSpan.FromDays(1)))
            return ContactCard.None;

        if (feedback.MayAsk(Now, install, FeedbackUses, support.LastShown, FeedbackMinUses))
            return ContactCard.Feedback;
        if (Now < feedback.LastShown?.AddDays(14) || feedback.HoldsSupportAsk(Now, AppVersion))
            return ContactCard.None;
        return support.MayAsk(Now, install, SupportUses, AppVersion, SupportUsesNeeded) ? ContactCard.Support : ContactCard.None;
    }
}
