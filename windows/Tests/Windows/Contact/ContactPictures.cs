using System.IO;
using System.Windows;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class ContactPictures
{
    [Fact]
    public void ContactWindowsAndCardsInLightAndDark()
    {
        if (Environment.GetEnvironmentVariable("KIT_PICTURES") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        Sta.Run(() =>
        {
            var application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            PDLook.Start(application, "Harbor", dark: false);
            var app = new KitApp
            {
                Name = "Harbor", Slug = "harbor-windows", Version = "1.4.2", DataFolder = folder,
                Repo = new Uri("https://github.com/example/harbor"), FeedbackEndpoint = new Uri("https://example.invalid")
            };
            var form = new ReportWindow(app, 42, () => ["Notifications: on"]);
            var date = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
            var receipt = new SupportReceipt("14 alerts sent since Dec 4.", [("Usage checks", "2,480"), ("Alerts sent", "14"), ("Price paid", "$0.00")],
                "Harbor is free and made by one person. Tip the human behind the alerts?",
                "I only ask after you handle an alert, at most 3× a year.");
            var report = new FeedbackResult(41, new Uri("https://github.com/example/harbor/issues/41"));
            foreach (var dark in new[] { false, true })
            {
                PDLook.Use(dark);
                var theme = dark ? "dark" : "light";
                void Save(string name, FrameworkElement view, double width, string? title = null) =>
                    PDPicture.Save(view, Path.Combine(folder, $"contact-{name}-{theme}.png"), width, title: title, rounded: true);
                Save("report", form.Form(), ReportWindow.Width, "Harbor Feedback");
                Save("sent", form.Sent(report), ReportWindow.Width, "Harbor Feedback");
                Save("feedback-card", ContactCards.Feedback(app, ContactCards.FeedbackEntries(_ => { }), 2), ContactCards.Width);
                Save("support-card", ContactCards.Support(app, receipt, ContactCards.SupportEntries(_ => { }), date), ContactCards.Width);
                Save("last-usage-report", UsageSettings.Body("""{"app":"harbor-windows","counts":{"launches":2}}""", () => { }),
                    UsageSettings.ReportWidth, "Last Usage Report");
            }
        });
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
