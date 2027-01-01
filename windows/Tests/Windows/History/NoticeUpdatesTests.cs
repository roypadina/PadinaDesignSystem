using System.IO;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class NoticeUpdatesTests
{
    [Fact]
    public async Task OneEntryPerVersionAndNoEntryFromAnUnseenOffer()
    {
        await using var server = new LocalFeed();
        var folder = Directory.CreateTempSubdirectory("padina-update-history-");
        try
        {
            var clock = new Clock();
            var kit = new KitApp
            {
                Name = "Harbor", Slug = "harbor", Version = "1.0", DataFolder = folder.FullName, Repo = server.At("/owner/harbor"),
                UpdateFeed = server.At("/appcast.xml"), UpdateKey = server.Key
            };
            var store = new KitStore(null);
            using var updater = new Updater(kit, store, new(() => null, _ => Task.CompletedTask, () => { }, run => run(), () => TimeSpan.Zero),
                clock, Guid.NewGuid, _ => throw new InvalidOperationException());
            var history = new NoticeHistory(null, clock);
            using var record = NoticeUpdates.Record(history, updater);
            updater.NoticeChanged += () => { };
            server.Publish();
            await updater.Poll(clock.Now.AddMinutes(-5));
            Assert.Empty(history.LoadNow().Entries);
            await updater.ShowUpdate();
            Assert.Empty(history.LoadNow().Entries);

            await updater.RemindLater();
            clock.Now = clock.Now.AddDays(1);
            await updater.Poll(clock.Now.AddMinutes(-5));
            updater.NoticePresented("2.0");
            var entry = Assert.Single(history.LoadNow().Entries);
            Assert.Equal(NoticeHistory.Id("update@2.0"), entry.Id);
            Assert.Equal("Version 2.0 is ready", entry.Title);
            Assert.Equal("2.0", entry.Refs["version"]);
            var live = NoticeUpdates.Live(entry, updater);
            Assert.True(live.Showing);
            var button = Assert.Single(live.Buttons!);
            Assert.Equal("What's New…", button.Title);
            updater.ShowRequested += _ => updater.NoticeWindowShown("2.0");
            Assert.True(NoticeViewRules.Invoke(current => NoticeUpdates.Live(current, updater), entry, button));
            Assert.False(NoticeUpdates.Live(entry, updater).Showing);

            await updater.RemindLater();
            clock.Now = clock.Now.AddDays(1);
            await updater.Poll(clock.Now.AddMinutes(-5));
            updater.NoticePresented("2.0");
            updater.DismissNotice("2.0");
            entry = Assert.Single(history.LoadNow().Entries);
            Assert.Equal(["updateShown", "updateOpened", "updateLater", "updateShown", "updateClosed"], entry.Steps.Select(step => step.Code));
            Assert.Equal(["shown", "acted", "snoozed", "shownAgain", "closed"], entry.Steps.Select(step => step.What));
            Assert.Equal(clock.Now, entry.Steps[2].Until);
            record.Dispose();
            await updater.ShowUpdate();
            Assert.Equal(5, Assert.Single(history.LoadNow().Entries).Steps.Count);

            server.Publish(server.Cast(server.Item("3.0")));
            await updater.CheckNow();
            Assert.False(NoticeViewRules.Invoke(current => NoticeUpdates.Live(current, updater), entry, button));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task APreviewHidesThePopupAndOnlyAReallyShownUpdateWindowRecordsOpening()
    {
        await using var server = new LocalFeed();
        var folder = Directory.CreateTempSubdirectory("padina-history-visible-");
        try
        {
            Sta.Run(() =>
            {
                HistoryViewTests.Look();
                var kit = new KitApp
                {
                    Name = "Harbor", Slug = "harbor", Version = "1.0", DataFolder = folder.FullName, Repo = server.At("/owner/harbor"),
                    UpdateFeed = server.At("/appcast.xml"), UpdateKey = server.Key
                };
                using var updater = new Updater(kit, new KitStore(null),
                    UpdateWindow.Host(System.Windows.Application.Current, () => null, _ => Task.CompletedTask));
                var history = new NoticeHistory(null);
                using var record = NoticeUpdates.Record(history, updater);
                using var window = new UpdateWindow(updater);
                server.Publish();
                HistoryViewTests.Wait(updater.Poll(DateTimeOffset.UtcNow.AddMinutes(-5)));
                HistoryViewTests.Until(() => updater.IsNoticeShowing("2.0"));
                var entry = Assert.Single(history.LoadNow().Entries);
                Assert.Single(entry.Steps);

                var preview = PDPopup.Preview(new(new PDSign(PDRole.News, PDGlyph.Bell), "Preview"), 0);
                try
                {
                    HistoryViewTests.Until(() => !NoticeUpdates.Live(entry, updater).Showing);
                    Assert.Single(Assert.Single(history.LoadNow().Entries).Steps);
                }
                finally { preview.Close(); }
                HistoryViewTests.Until(() => NoticeUpdates.Live(entry, updater).Showing);
                Assert.Single(Assert.Single(history.LoadNow().Entries).Steps);

                HistoryViewTests.Wait(updater.ShowUpdate("2.0"));
                var steps = Assert.Single(history.LoadNow().Entries).Steps;
                Assert.Equal(["updateShown", "updateOpened"], steps.Select(step => step.Code));
            });
        }
        finally { folder.Delete(recursive: true); }
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
