using static PadinaKit.Updater.NoticeAction;

namespace PadinaKit.Tests;

public sealed class NoticeObserverTests
{
    [Fact]
    public async Task ObservesPresentationDismissalLaterAndOpeningButNotAnOfferOrItsWithdrawal()
    {
        await using var server = new LocalFeed();
        server.Publish();
        var folder = Directory.CreateTempSubdirectory("padina-notice-observer-");
        try
        {
            var clock = new Clock();
            var store = new KitStore(null);
            var app = new KitApp
            {
                Name = "Harbor", Slug = "harbor", Version = "1.0", DataFolder = folder.FullName, Repo = server.At("/owner/harbor"),
                UpdateFeed = server.At("/appcast.xml"), UpdateKey = server.Key
            };
            var host = new UpdaterHost(() => null, _ => Task.CompletedTask, () => { }, run => run(), () => TimeSpan.Zero);
            using var updater = new Updater(app, store, host, clock, Guid.NewGuid, _ => throw new InvalidOperationException());
            var observations = new List<Updater.NoticeObservation>();
            updater.NoticeChanged += () => { };
            updater.NoticeObserved += _ => throw new InvalidOperationException();
            updater.NoticeObserved += observations.Add;
            var start = clock.Now.AddMinutes(-5);
            await updater.Poll(start);
            Assert.Empty(observations);
            Assert.False(updater.IsNoticeShowing("2.0"));
            updater.NoticePresented("2.0");
            updater.NoticePresented("2.0");
            Assert.True(updater.IsNoticeShowing("2.0"));
            Assert.Equal(new("2.0", Shown, clock.Now), Assert.Single(observations));

            updater.NoticeHidden("2.0");
            Assert.False(updater.IsNoticeShowing("2.0"));
            updater.NoticePresented("2.0");
            Assert.True(updater.IsNoticeShowing("2.0"));
            Assert.Single(observations);
            updater.SnoozeNotice("2.0.0", TimeSpan.FromDays(1));
            Assert.False(updater.IsNoticeShowing("2.0"));
            Assert.Equal(new Updater.NoticeObservation("2.0", Later, clock.Now, clock.Now.AddDays(1)), observations[^1]);
            clock.Now = clock.Now.AddDays(1);
            await updater.Poll(start);
            updater.NoticePresented("2.0");
            updater.DismissNotice("2.0");
            Assert.Equal(new Updater.NoticeObservation("2.0", Closed, clock.Now), observations[^1]);

            await updater.ShowUpdate("3.0");
            Assert.Equal(Closed, observations[^1].Action);
            await updater.ShowUpdate();
            Assert.Equal(Closed, observations[^1].Action);
            void ConfirmWindow(bool _)
            {
                updater.NoticeWindowShown("3.0");
                Assert.Equal(Closed, observations[^1].Action);
                updater.NoticeWindowShown("2.0");
                updater.NoticeWindowShown("2.0");
            }
            updater.ShowRequested += ConfirmWindow;
            await updater.ShowUpdate();
            updater.ShowRequested -= ConfirmWindow;
            Assert.Equal(Opened, observations[^1].Action);
            await updater.RemindLater();
            Assert.Equal(new Updater.NoticeObservation("2.0", Later, clock.Now, clock.Now.AddDays(1)), observations[^1]);

            updater.PopUp = UpdatePopUp.Never;
            server.Publish(server.Cast(server.Item("3.0")));
            await updater.CheckNow();
            Assert.Equal("3.0", updater.OfferedVersion);
            Assert.Equal([Shown, Later, Shown, Closed, Opened, Later], observations.Select(notice => notice.Action));

            using var restarted = new Updater(app, store, host, clock, Guid.NewGuid, _ => throw new InvalidOperationException());
            var openedAfterRestart = new List<Updater.NoticeObservation>();
            var requestedAfterRestart = false;
            restarted.NoticeObserved += openedAfterRestart.Add;
            restarted.ShowRequested += _ => requestedAfterRestart = true;
            server.Publish(server.Cast(server.Item("4.0")));
            await restarted.ShowUpdate("3.0");
            Assert.Equal("4.0", restarted.OfferedVersion);
            Assert.False(requestedAfterRestart);
            Assert.Empty(openedAfterRestart);
        }
        finally { folder.Delete(recursive: true); }
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
