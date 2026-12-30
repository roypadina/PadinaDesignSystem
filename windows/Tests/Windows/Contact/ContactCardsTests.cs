using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class ContactCardsTests
{
    [Theory]
    [InlineData("en-US", "Dec 29, 2026")]
    [InlineData("en-GB", "29 Dec 2026")]
    [InlineData("sv-SE", "2026 dec. 29")]
    public void TheReceiptWritesDatesInThePcsOrder(string culture, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try { Assert.Equal(expected, SupportReceipt.Date(new DateTimeOffset(new DateTime(2026, 12, 29, 12, 0, 0)))); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void ALastEmojiAndACodeWordAreNotLeftAlone() => Sta.Run(() =>
    {
        PDLook.Start(Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
        const string words = "1,038 docks since Dec 5. Conversations kept going. 🎯";
        Assert.Contains(Widths(words), lines => !lines[^1].Any(char.IsLetter));  // some width shows the fault
        Assert.DoesNotContain(Widths(ContactCards.KeepLastTogether(words)), lines => !lines[^1].Any(char.IsLetter));

        Assert.Contains(Widths("Run claude -p now"), lines => lines.Any(line => line.StartsWith('p')));
        Assert.DoesNotContain(Widths("Run `claude -p` now"), lines => lines.Any(line => line.StartsWith('p')));

        static List<List<string>> Widths(string text) => [.. Enumerable.Range(0, 80).Select(i => Lines(text, 70 + 5 * i))];

        static List<string> Lines(string text, double width)
        {
            var block = PD.Marked(text, PDFont.BodyStrong, wrap: true);
            block.Measure(new Size(width, double.PositiveInfinity));
            block.Arrange(new Rect(0, 0, width, block.DesiredSize.Height));
            var lines = new List<string>();
            var start = block.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            while (start.GetLineStartPosition(1) is { } next)
            {
                lines.Add(new TextRange(start, next).Text);
                start = next;
            }
            lines.Add(new TextRange(start, block.ContentEnd).Text);
            return lines;
        }
    });

    [Fact]
    public void VisibleCardsOfferTheTrayHeadingAndActionsInOrder()
    {
        var feedback = new List<FeedbackAnswer>();
        var support = new List<SupportAnswer>();
        var feedbackMenu = ContactCards.FeedbackEntries("Harbor", feedback.Add);
        var supportMenu = ContactCards.SupportEntries("Harbor", support.Add);

        Assert.Equal(["Feedback for Harbor", "Report a Bug…", "Request a Feature…", "Not Now", "Don't Ask Again"],
            feedbackMenu.Select(entry => entry.Title));
        Assert.Equal(["Support Harbor", "Tip a Coffee on Ko-fi ☕", "Ask Me in 2 Weeks", "Don't Ask Again"],
            supportMenu.Select(entry => entry.Title));
        Assert.False(feedbackMenu[0].Enabled);
        Assert.Null(feedbackMenu[0].Run);
        Assert.False(supportMenu[0].Enabled);
        Assert.Null(supportMenu[0].Run);
        foreach (var entry in feedbackMenu.Skip(1)) entry.Run!();
        foreach (var entry in supportMenu.Skip(1)) entry.Run!();
        Assert.Equal([FeedbackAnswer.ReportBug, FeedbackAnswer.RequestFeature, FeedbackAnswer.NotNow, FeedbackAnswer.Never], feedback);
        Assert.Equal([SupportAnswer.Tip, SupportAnswer.Snooze, SupportAnswer.Never], support);
    }

    [Fact]
    public void TheWelcomeSwitchIsTheSettingsSwitch() => Sta.Run(() =>
    {
        PDLook.Start(Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
        var app = new KitApp
        {
            Name = "Harbor", Slug = "harbor-windows", Version = "1.4.2", DataFolder = "",
            Repo = new("https://github.com/example/harbor"), FeedbackEndpoint = new("https://relay.invalid/")
        };
        var store = new KitStore(null);
        UsageData Usage() => new(app, store, 1, () => new(false, false, false));
        var usage = Usage();
        var box = Boxes(UsageSettings.WelcomeGroup(usage, "Settings › General")!).Single();
        Assert.True(box.IsChecked);
        box.IsChecked = false;
        Assert.False(usage.Enabled);
        Assert.False(Usage().Enabled);
        Assert.False(Boxes(UsageSettings.WelcomeGroup(Usage(), "Settings › General")!).Single().IsChecked);

        static IEnumerable<CheckBox> Boxes(DependencyObject from) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(from))
            .Select(i => VisualTreeHelper.GetChild(from, i))
            .SelectMany(child => child is CheckBox box ? [box] : Boxes(child));
    });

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
