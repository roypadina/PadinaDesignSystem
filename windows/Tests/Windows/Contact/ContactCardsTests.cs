namespace PadinaKit.Tests;

public sealed class ContactCardsTests
{
    [Fact]
    public void TheAppsOwnSupportButtonKeepsTheCardAway() => Sta.Run(() =>
    {
        var (store, now) = (new KitStore(null), new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        var app = new KitApp
        {
            Name = "Harbor", Slug = "harbor-windows", Version = "1.4.2", DataFolder = "",
            Repo = new Uri("https://github.com/example/harbor")
        };
        bool MayAsk() => SupportPromptState.Load(store).MayAsk(now.AddDays(30), now.AddDays(-60), 2500, app.Version);
        // Not https: nothing opens a browser here.
        var cards = new ContactCards(app, store, new UsageData(app, store, 1, () => new(null, false, false)), new Uri("http://example.invalid"), 1, clock: () => now);

        Assert.True(MayAsk());
        cards.OpenTip();
        Assert.False(MayAsk());
    });
}
