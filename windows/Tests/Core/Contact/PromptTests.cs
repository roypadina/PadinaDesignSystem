using System.Text.Json.Nodes;

namespace PadinaKit.Tests;

public sealed class PromptTests
{
    private static readonly DateTimeOffset Install = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    private const string Version = "1.10.0";

    private static bool Feedback(FeedbackPromptState state, double days, int uses = 20, DateTimeOffset? other = null) =>
        state.MayAsk(Install.AddDays(days), Install, uses, other);

    private static bool Support(SupportPromptState state, double days, int checks = 2500, string version = Version) =>
        state.MayAsk(Install.AddDays(days), Install, checks, version);

    [Fact]
    public void FeedbackFirstAskNeedsSevenDaysAndTenUses()
    {
        var state = new FeedbackPromptState();
        Assert.False(Feedback(state, 6.9));
        Assert.False(Feedback(state, 8, uses: 9));
        Assert.True(Feedback(state, 7, uses: 10));
    }

    [Fact]
    public void SentBugHoldsSupportUntilNewVersionOrThirtyDays()
    {
        var store = new KitStore(null);
        var state = FeedbackPromptState.Load(store);
        Assert.False(state.HoldsSupportAsk(Install, Version));
        state.RecordBugSent(Install, Version);
        state.Save(store);
        state = FeedbackPromptState.Load(store);
        Assert.Equal(Install, state.BugSentAt);
        Assert.Equal(Version, state.BugSentVersion);
        Assert.True(state.HoldsSupportAsk(Install.AddDays(29), Version));
        Assert.False(state.HoldsSupportAsk(Install.AddDays(30), Version));
        Assert.False(state.HoldsSupportAsk(Install.AddDays(1), "1.10.1"));
    }

    [Fact]
    public void FeedbackWaitsSixtyDaysWithNoAnswerAndOneHundredTwentyAfterReport()
    {
        var state = new FeedbackPromptState();
        var shown = Install.AddDays(8);
        state.RecordShown(shown);
        Assert.False(Feedback(state, 67));
        Assert.True(Feedback(state, 68));
        state.Record(FeedbackAnswer.NotNow, shown);
        Assert.False(Feedback(state, 67));
        Assert.True(Feedback(state, 68));
        state.Record(FeedbackAnswer.ReportBug, shown);
        Assert.False(Feedback(state, 127));
        Assert.True(Feedback(state, 128));
    }

    [Fact]
    public void FeedbackNeverIsForeverAndThereAreAtMostThreeAsks()
    {
        var state = new FeedbackPromptState();
        state.Record(FeedbackAnswer.Never, Install);
        Assert.False(Feedback(state, 5000));
        state = new FeedbackPromptState();
        for (var i = 0; i < 3; i++) state.RecordShown(Install.AddDays(10 + i * 100));
        Assert.False(Feedback(state, 1000));
    }

    [Fact]
    public void FeedbackWaitsFourteenDaysAfterTheOtherCard()
    {
        var other = Install.AddDays(10);
        Assert.False(Feedback(new(), 23.9, other: other));
        Assert.True(Feedback(new(), 24, other: other));
    }

    [Fact]
    public void OldAndPartialStatesKeepTheirKnownValues()
    {
        var store = new KitStore(null);
        store.Set("unrelated", 40);
        store.Set("feedback.prompt", new JsonObject());
        Assert.Null(FeedbackPromptState.Load(store).BugSentAt);
        Assert.Empty(FeedbackPromptState.Load(store).ShownAt);
        Assert.Equal(40, store.Number("unrelated"));
        store.Set("feedback.prompt", new JsonObject { ["Never"] = true });
        Assert.True(FeedbackPromptState.Load(store).Never);

        Assert.Empty(SupportPromptState.Load(store).ShownAt);
        store.Set("support.prompt", new JsonObject { ["SnoozedUntil"] = Install.ToString("O") });
        Assert.Equal(Install, SupportPromptState.Load(store).SnoozedUntil);
        Assert.Empty(SupportPromptState.Load(store).ShownAt);
    }

    [Fact]
    public void SupportFirstAskNeedsSevenDaysAndMoreThanTwoThousandChecks()
    {
        var state = new SupportPromptState();
        Assert.False(Support(state, 6.9));
        Assert.False(Support(state, 60, checks: 2000));
        Assert.True(Support(state, 7, checks: 2001));
    }

    [Fact]
    public void SupportSnoozesTwoWeeksWithOrWithoutAnAnswer()
    {
        var state = new SupportPromptState();
        state.RecordShown(Install.AddDays(10));
        Assert.False(Support(state, 10.1));
        Assert.False(Support(state, 23.9));
        Assert.True(Support(state, 24));
        state.Record(SupportAnswer.Snooze, Install.AddDays(11), Version);
        Assert.False(Support(state, 24.9));
        Assert.True(Support(state, 25));
    }

    [Fact]
    public void ASupportCardTheAppClosedAtOnceIsNoAskButStillSnoozes()
    {
        var state = new SupportPromptState();
        var (first, second) = (Install.AddDays(10), Install.AddDays(40));
        state.RecordShown(first);
        state.ClosedByApp(first.AddSeconds(10));
        Assert.Equal([first], state.ShownAt);
        state.RecordShown(second);
        state.ClosedByApp(second.AddSeconds(9));
        Assert.Equal([first], state.ShownAt);
        Assert.False(Support(state, 53.9));
        Assert.True(Support(state, 54));
    }

    [Fact]
    public void SupportStaysQuietForOneHundredEightyDaysAfterTip()
    {
        var state = new SupportPromptState();
        state.Record(SupportAnswer.Tip, Install.AddDays(10), Version);
        Assert.False(Support(state, 189));
        Assert.True(Support(state, 190));
    }

    [Fact]
    public void SupportNeverRequiresBothANewMajorAndNinetyDays()
    {
        var state = new SupportPromptState();
        state.Record(SupportAnswer.Never, Install.AddDays(10), Version);
        Assert.False(Support(state, 300, version: "1.11.0"));
        Assert.False(Support(state, 50, version: "2.0.0"));
        Assert.True(Support(state, 100, version: "2.0.0"));
    }

    [Fact]
    public void SupportAtMostThreeAsksPerRollingYear()
    {
        var state = new SupportPromptState();
        foreach (var day in new[] { 10, 40, 70 }) state.RecordShown(Install.AddDays(day));
        Assert.False(Support(state, 300));
        Assert.True(Support(state, 375));
        state.RecordShown(Install.AddDays(375));
        Assert.Equal(new[] { 40, 70, 375 }.Select(day => Install.AddDays(day)), state.ShownAt);
    }

    [Fact]
    public void SupportYearOnePacing()
    {
        var state = new SupportPromptState();
        var version = new[] { 1, 10, 0 };
        int releases = 0, checks = 0;
        var asks = new List<int>();
        for (var day = 0; day < 365; day++)
        {
            if (day > 0 && day % 4 == 0)
            {
                releases++;
                if (day >= 240 && version[0] == 1) version = [2, 0, 0];
                else if (releases % 3 == 0) version = [version[0], version[1] + 1, 0];
                else version[2]++;
            }
            checks += 96;
            var name = string.Join('.', version);
            if (!Support(state, day, checks, name)) continue;
            state.RecordShown(Install.AddDays(day));
            state.Record(asks.Count < 2 ? SupportAnswer.Snooze : SupportAnswer.Never, Install.AddDays(day), name);
            asks.Add(day);
        }
        Assert.Equal([20, 34, 48], asks);
    }

    [Fact]
    public void CalmMomentPicksFeedbackFirstAndKeepsTheCardsApart()
    {
        var feedback = new FeedbackPromptState();
        var support = new SupportPromptState();
        var moment = new CardMoment(Install.AddDays(20), Install, Version, 5000, 2500, true);
        Assert.Equal(ContactCard.Feedback, moment.Choose(feedback, support));
        feedback.RecordShown(moment.Now.AddDays(-14).AddSeconds(1));
        Assert.Equal(ContactCard.None, moment.Choose(feedback, support));
        moment = moment with { Now = moment.Now.AddSeconds(1) };
        Assert.Equal(ContactCard.Support, moment.Choose(feedback, support));

        feedback.RecordBugSent(moment.Now, Version);
        Assert.Equal(ContactCard.None, moment.Choose(feedback, support));
        Assert.Equal(ContactCard.Support, (moment with { AppVersion = "1.11.0" }).Choose(feedback, support));
    }

    [Fact]
    public void QuietMomentObservesAlertGuideAndDesktopBoundaries()
    {
        var moment = new CardMoment(Install.AddDays(20), Install, Version, 5000, 2500, true);
        Assert.Equal(ContactCard.None, (moment with { Calm = false }).Choose(new(), new()));
        Assert.Equal(ContactCard.None, (moment with { CardShowing = true }).Choose(new(), new()));
        Assert.Equal(ContactCard.None, (moment with { InstallDate = null }).Choose(new(), new()));
        Assert.Equal(ContactCard.None, (moment with { LastAlert = moment.Now.AddHours(-1) }).Choose(new(), new()));
        Assert.Equal(ContactCard.Feedback, (moment with { LastAlert = moment.Now.AddHours(-1).AddSeconds(-1) }).Choose(new(), new()));
        Assert.Equal(ContactCard.None, (moment with { GuideAutoOpened = moment.Now.AddDays(-1).AddSeconds(1) }).Choose(new(), new()));
        Assert.Equal(ContactCard.Feedback, (moment with { GuideAutoOpened = moment.Now.AddDays(-1) }).Choose(new(), new()));
        Assert.Equal(ContactCard.None, (moment with { TipOpened = moment.Now.AddMinutes(-10) }).Choose(new(), new()));
        Assert.Equal(ContactCard.None, (moment with { FeedbackMinUses = 5001, SupportUsesNeeded = 2500 }).Choose(new(), new()));
    }
}
