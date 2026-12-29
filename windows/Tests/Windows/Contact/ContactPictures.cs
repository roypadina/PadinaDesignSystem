using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class ContactPictures
{
    private const string SupporterNote = "Tipped on Ko-fi? Add your Ko-fi name to your feature request.";
    private static readonly KitApp Harbor = new()
    {
        Name = "Harbor", Slug = "harbor-windows", Version = "1.4.2", DataFolder = "",
        Repo = new Uri("https://github.com/example/harbor"), FeedbackEndpoint = new Uri("https://example.invalid")
    };
    private static readonly DateTimeOffset ReceiptDate = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly SupportReceipt Receipt = new("14 alerts sent since Dec 4.\nEvery dock watched for you.",
        [("Usage checks", "2,480"), ("Alerts sent", "14"), ("Docks watched", "5"), ("Price paid", "$0.00")],
        "Harbor is free and made by one person. Tip the human behind the alerts?",
        "I only ask after a calm look at your usage, at most 3× a year.");
    private static readonly SupportReceipt LongReceipt = Receipt with
    {
        Headline = "1,038 docks since Dec 5. Conversations kept going. 🎯",
        Lines = [("Early windows since Dec 5", "7"), ("Usage checks that found a free dock at once", "2,480"), ("Price paid", "$0.00")]
    };
    private static readonly FeedbackResult Sent = new(41, new Uri("https://github.com/example/harbor/issues/41"));

    [Fact]
    public void ContactWindowsAndCardsInLightAndDark()
    {
        if (Environment.GetEnvironmentVariable("KIT_PICTURES") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        Sta.Run(() =>
        {
            var application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            PDLook.Start(application, "Harbor", dark: false);
            var longName = Harbor with { Name = "Harbor Watch for the North Atlantic and the Great Lakes" };
            foreach (var dark in new[] { false, true })
            {
                PDLook.Use(dark);
                var theme = dark ? "dark" : "light";
                void Save(string name, FrameworkElement view, double width, string? title = null) =>
                    PDPicture.Save(view, Path.Combine(folder, $"contact-{name}-{theme}.png"), width, title: title, rounded: true);
                var report = new ReportWindow(Harbor, 42, () => ["Notifications: on"], supporterNote: SupporterNote);
                var bug = report.Form();
                FillDraft(bug);
                Save("report", bug, ReportWindow.Width, "Harbor Feedback");

                var feature = new ReportWindow(Harbor, 42, () => ["Notifications: on"], supporterNote: SupporterNote).Form();
                Choice(feature, "Feature Request").IsChecked = true;
                Save("report-feature", feature, ReportWindow.Width, "Harbor Feedback");
                Save("sent", report.Sent(Sent), ReportWindow.Width, "Harbor Feedback");
                Save("failed", report.Form(FeedbackFailure.Offline), ReportWindow.Width, "Harbor Feedback");
                Save("feedback-card", ContactCards.Feedback(Harbor, _ => { }, 2), ContactCards.Width);
                Save("support-card", ContactCards.Support(Harbor, Receipt, _ => { }, ReceiptDate), ContactCards.Width);
                Save("feedback-card-long-name", ContactCards.Feedback(longName, _ => { }, 2), ContactCards.Width);
                Save("support-card-long-name", ContactCards.Support(longName, LongReceipt, _ => { }, ReceiptDate), ContactCards.Width);
                Save("code-words", PD.Marked("Start it with `claude -p --output-format json`, or `npx some-tool`.", PDFont.Body, wrap: true), 220);
                Save("support-thanks", ContactCards.SupportThanks(), ContactCards.Width);
                Save("last-usage-report", UsageSettings.Body("""{"app":"harbor-windows","counts":{"launches":2}}""", () => { }),
                    UsageSettings.ReportWidth, "Last Usage Report");
            }
        });
    }

    [Fact]
    public void SupporterNoteFollowsTheSelectedKindAndSentIsALiveRegion() => Sta.Run(() =>
    {
        var report = new ReportWindow(Harbor, 42, supporterNote: SupporterNote);
        var form = report.Form();
        var note = Assert.Single(Elements(form).OfType<TextBlock>(), text => text.Text == SupporterNote);
        Assert.Equal(Visibility.Collapsed, note.Visibility);
        Choice(form, "Feature Request").IsChecked = true;
        Assert.Equal(Visibility.Visible, note.Visibility);
        Choice(form, "Bug Report").IsChecked = true;
        Assert.Equal(Visibility.Collapsed, note.Visibility);

        var sent = Elements(report.Sent(Sent)).OfType<TextBlock>().Single(text => text.Text == "Thanks! Issue #41 is open.");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(sent));
    });

    [Fact]
    public void AnAppCanKeepTheDraftAndPutItBack() => Sta.Run(() =>
    {
        var report = new ReportWindow(Harbor, 42);
        Assert.Null(report.Draft);
        var form = report.Form();
        Choice(form, "Feature Request").IsChecked = true;
        Assert.Null(report.Draft);
        Field(form, "Details").Text = " \n";
        Assert.Null(report.Draft);
        Field(form, "Title").Text = "Sort the docks";
        Assert.Equal((FeedbackKind.Feature, "Sort the docks", " \n", true), report.Draft);
        Details(form).IsChecked = false;

        var next = new ReportWindow(Harbor, 42) { Draft = report.Draft };
        next.Draft = null;
        Assert.Equal(report.Draft, next.Draft);
        Assert.Null(next.BusyWith);  // the window is still closed
        var again = next.Form();
        Assert.Equal("Sort the docks", Field(again, "Title").Text);
        Assert.Equal(" \n", Field(again, "Details").Text);
        Assert.True(Choice(again, "Feature Request").IsChecked);
        Assert.False(Details(again).IsChecked);  // never more than the user chose
    });

    [Fact]
    public async Task AKeptDraftIsBackAfterACrashUntilItIsCleared()
    {
        var app = Harbor with { DataFolder = Path.Combine(Path.GetTempPath(), $"kit-draft-{Guid.NewGuid():N}") };
        var file = Path.Combine(app.DataFolder, "report-draft.json");
        try
        {
            FrameworkElement form = null!;
            Sta.Run(() =>
            {
                form = Started(app).Form();
                FillDraft(form);
                Details(form).IsChecked = false;
                Assert.Contains("\"IncludeDetails\":false", File.ReadAllText(file));  // the choice does not wait
                Field(form, "Title").Text = "Newer title";
            });
            await Until(() => File.ReadAllText(file).Contains("Newer title"));

            Sta.Run(() =>  // the first one never ended: a crash
            {
                var next = Started(app).Form();
                Assert.Equal("Newer title", Field(next, "Title").Text);
                Assert.False(Details(next).IsChecked);
                Field(form, "Title").Text = Field(form, "Details").Text = "";
            });
            await Until(() => !File.Exists(file));

            foreach (var damaged in new[] { "{", "null", """{"Kind":"Bug","Title":"No choice","Details":"about the details"}""",
                """{"Kind":"Bug","Title":null,"Details":"No title","IncludeDetails":true}""" })
            {
                File.WriteAllText(file, damaged);
                Sta.Run(() => Assert.Null(Started(app).Draft));
            }
        }
        finally { Directory.Delete(app.DataFolder, recursive: true); }

        static ReportWindow Started(KitApp app)
        {
            var report = new ReportWindow(app, 42);
            report.KeepDraft();
            return report;
        }
    }

    [Fact]
    public async Task TheDraftStaysUntilTheReportIsSent()
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>();
        var asked = new TaskCompletionSource();
        ReportWindow report = null!;
        var app = Harbor with { DataFolder = Path.Combine(Path.GetTempPath(), $"kit-draft-{Guid.NewGuid():N}") };
        var file = Path.Combine(app.DataFolder, "report-draft.json");
        Sta.Run(() =>
        {
            report = new ReportWindow(app, 42) { Http = new HttpClient(new Relay(() => { asked.TrySetResult(); return reply.Task; })) };
            report.KeepDraft();
            var form = report.Form();
            FillDraft(form);
            Elements(form).OfType<PDButton>().Single(button => button.IsDefault).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        });
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Sta.Run(() =>
        {
            Assert.NotNull(report.BusyWith);
            Assert.Equal("Alert count stays at zero", report.Draft?.Title);
        });
        await Until(() => File.Exists(file));

        reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("""{"number":41,"url":"https://github.com/example/harbor/issues/41"}""", null, "application/json") });
        await Until(() => !File.Exists(file));
        Sta.Run(() => Assert.Null(report.Draft));
        Directory.Delete(app.DataFolder);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; !done(); i++)
        {
            Assert.True(i < 200);
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private sealed class Relay(Func<Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => reply();
    }

    [Fact]
    public void ReceiptInkAndTipMeetTextContrastInBothThemes() => Sta.Run(() =>
    {
        if (Application.Current is null)
            PDLook.Start(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, Harbor.Name, dark: false);
        var (wasDark, wasContrast) = (PDLook.Dark, PDLook.HighContrast);
        try
        {
            foreach (var dark in new[] { false, true })
            {
                PDLook.Use(dark);
                var card = ContactCards.Support(Harbor, Receipt, _ => { }, ReceiptDate);
                card.Measure(new Size(ContactCards.Width, double.PositiveInfinity));
                var headline = Elements(card).OfType<TextBlock>().Single(text => text.Text == Receipt.Headline);
                var pitch = Elements(card).OfType<TextBlock>().Single(text => text.Text == Receipt.Pitch);
                var paper = (Border)LogicalTreeHelper.GetParent(LogicalTreeHelper.GetParent(headline));
                var tip = Elements(card).OfType<PDButton>().Single(button => AutomationProperties.GetName(button) == "Tip a coffee ☕");
                Assert.True(PDContrast.Ratio(Rgb(headline.Foreground), Rgb(paper.Background)) >= 4.5);
                Assert.True(PDContrast.Ratio(Rgb(pitch.Foreground), Rgb(paper.Background)) >= 4.5);
                Assert.True(PDContrast.Ratio(Rgb(tip.Foreground), Rgb(tip.Background)) >= 4.5);
            }
        }
        finally { PDLook.Use(wasDark, wasContrast); }

        static uint Rgb(Brush brush)
        {
            var color = Assert.IsType<SolidColorBrush>(brush).Color;
            return ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        }
    });

    private static RadioButton Choice(FrameworkElement form, string name) =>
        Elements(form).OfType<RadioButton>().Single(button => AutomationProperties.GetName(button) == name);

    private static CheckBox Details(FrameworkElement form) => Elements(form).OfType<CheckBox>().Single();

    private static TextBox Field(FrameworkElement form, string name) =>
        Elements(form).OfType<TextBox>().Single(box => AutomationProperties.GetName(box) == name);

    private static void FillDraft(FrameworkElement form)
    {
        Field(form, "Title").Text = "Alert count stays at zero";
        Field(form, "Details").Text = "After Windows wakes up, the count stays at zero until I click Refresh.";
    }

    private static IEnumerable<DependencyObject> Elements(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var element in Elements(child)) yield return element;
    }

    [Fact]
    public void DesktopRequiresRecentInputAndNoInterruptions()
    {
        var state = new DesktopQuietState(4, false, false, false, false);
        Assert.True(state.Settled);
        Assert.False((state with { IdleSeconds = 10 }).Settled);
        Assert.False((state with { IdleSeconds = 2 }).Settled);
        Assert.False((state with { Locked = true }).Settled);
        Assert.False((state with { FullScreenOrPresenting = true }).Settled);
        Assert.False((state with { MicInUse = true }).Settled);
        Assert.False((state with { MouseDown = true }).Settled);
    }
}
