using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class HistoryPictures
{
    [Fact]
    public void HistoryAndRetentionInLightAndDark()
    {
        var folder = Environment.GetEnvironmentVariable("KIT_PICTURES");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("KIT_PICTURES is not set.");
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            HistoryViewTests.Look();
            var now = new DateTimeOffset(DateTime.Today.AddHours(12));
            var scene = new NoticeHistory(null);
            var first = Entry("Pier lights need attention", "West dock", now);
            var snoozed = Entry("The collection truck is on its way", "Harbor office", now.AddMinutes(-8)) with
            {
                Steps = [new(now.AddMinutes(-8), NoticeWhat.Shown, NoticeWho.App),
                    new(now.AddMinutes(-7), NoticeWhat.Snoozed, NoticeWho.You, Until: now.AddHours(1))]
            };
            var missed = Entry("A new tide table", "Weather desk", now.AddMinutes(-15), NoticeWhat.TimedOut);
            var failed = Entry("Printing the dock timetable", "Office printer", now.AddMinutes(-21), NoticeWhat.RunFailed);
            var handled = Entry("New sails are ready", "Workshop", now.AddDays(-1), NoticeWhat.Acted);
            var quiet = Entry("עודכן לוח היציאות", "הרציף המזרחי", now.AddDays(-1).AddMinutes(-15), NoticeWhat.Closed) with
            {
                Text = "Pier 4 — שעות הפעילות השתנו להיום.\nOffice — נא להגיע לדלפק המידע לפני ההפלגה."
            };
            foreach (var entry in new[] { first, snoozed, missed, failed, handled, quiet }) scene.BeginNow(entry);
            var app = new NoticeHistoryApp
            {
                Live = entry => entry.Id == failed.Id ? new([new("retry", "Try Again", () => { }, Prominent: true)], CurrentFailure: true) :
                    entry.Id == first.Id ? new(Buttons, Showing: true) :
                    entry.Id == missed.Id ? new([new("read", "Read the tide table", () => { }, Prominent: true)]) : new(),
                Icon = _ => (PDGlyph.Bell, PDMark.Circle)
            };

            var path = Path.Combine(folder, "history-fixture.jsonl");
            File.WriteAllText(path, "{\"notices\":99}\n");
            try
            {
                foreach (var dark in new[] { false, true })
                {
                    PDLook.Use(dark);
                    var mode = dark ? "dark" : "light";
                    Draw("outcomes", Page(scene, app));
                    Draw("actions", Page(scene, app, first.Id));
                    Draw("failed", Page(scene, app, failed.Id));
                    Draw("mixed", Page(scene, app, quiet.Id), 400, 1.5);
                    var onlyMissed = Page(scene, app);
                    var chip = HistoryViewTests.Children<PDChip>(onlyMissed).Single(button => AutomationProperties.GetName(button).EndsWith(" Missed"));
                    chip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Draw("missed", onlyMissed);
                    Draw("empty", Page(new NoticeHistory(null)));
                    Draw("problem", Page(new NoticeHistory(path)));
                    var setting = new NoticeDaysSetting(7, (_, _) => Task.FromResult<int?>(4), (_, _) => Task.FromResult<string?>(null));
                    HistoryViewTests.Wait(setting.Request(2));
                    var settings = new PDPane(new PDGroup("Notification History", setting));
                    PDPicture.Save(settings, Picture("days"), 460, 225, title: "Settings");

                    void Draw(string name, NoticeHistoryPage page, double width = 510, double scale = 2) =>
                        PDPicture.Save(page, Picture(name), width, 680, scale, "Notification History");
                    string Picture(string name) => Path.Combine(folder, $"history-{name}-{mode}.png");
                }
            }
            finally { File.Delete(path); }
        });
    }

    private static NoticeHistoryPage Page(NoticeHistory history, NoticeHistoryApp? app = null, Guid? open = null,
        Func<NoticeEntry, bool>? shows = null)
    {
        var feed = new NoticeFeed(history);
        feed.Reload();
        HistoryViewTests.Until(() => !feed.Loading);
        feed.OpenId = open;
        return new(feed, app, shows: shows);
    }

    internal static NoticeEntry Entry(string title, string place, DateTimeOffset at, string? outcome = null) => new()
    {
        Kind = "dock",
        Title = title,
        Place = place,
        Steps = outcome is null ? [new(at, NoticeWhat.Shown, NoticeWho.App)] :
            [new(at, NoticeWhat.Shown, NoticeWho.App), new(at.AddMinutes(1), outcome,
                outcome is NoticeWhat.Closed or NoticeWhat.Acted ? NoticeWho.You : NoticeWho.App)]
    };

    internal static NoticeButton[] Buttons =>
    [
        new("open", "Read the dock report", () => { }, PDGlyph.Open, Prominent: true),
        new("later", "Remind Me Later", Menu: [new("tomorrow", "Tomorrow", () => { })]),
        new("copy", "Copy Reference", () => { }, PDGlyph.Copy),
        new("details", "See Details", () => { }, PDGlyph.Info)
    ];
}
