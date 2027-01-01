using System.IO;
using System.Windows;
using System.Windows.Threading;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class UpdatePresentationTests
{
    [Fact]
    public async Task AVisibleUpdateWindowAnswersANewOfferBeforeItCanPopUp()
    {
        await using var feed = new LocalFeed();
        WithUpdater(feed, (app, updater, store) =>
        {
            using var window = new UpdateWindow(updater);
            feed.Publish();
            Wait(updater.CheckNow());
            Assert.Contains(app.Windows.Cast<Window>(), w => w is PDWindow && w.IsVisible);

            feed.Publish(feed.Cast(feed.Item("3.0")));
            store.Set("updates.lastGoodCheck", DateTimeOffset.UtcNow.AddDays(-2));
            Wait(updater.Poll(DateTimeOffset.UtcNow.AddMinutes(-5)));
            Assert.Equal("3.0", updater.OfferedVersion);
            Assert.Equal("3.0.0.0", store.Text("updates.shownVersion"));
            Assert.Null(updater.Notice);
        });
    }

    [Fact]
    public async Task AnAppClosedNoticeLetsGoOfItsPopupWithoutAnsweringTheOffer()
    {
        await using var feed = new LocalFeed();
        WithUpdater(feed, (_, updater, store) =>
        {
            PDPopup? shown = null;
            PDPopup.Offscreen = (new Rect(0, 0, 1024, 768), (popup, _, _) => shown = popup);
            try
            {
                using var notice = new UpdateNotice(updater);
                feed.Publish();
                Wait(updater.Poll(DateTimeOffset.UtcNow.AddMinutes(-5)));
                var first = Assert.IsType<PDPopup>(shown);
                first.Close();
                Assert.Null(store.Text("updates.shownVersion"));
                shown = null;

                // The same offer can be shown again while the app is still running.
                updater.PopUp = UpdatePopUp.WhenOut;
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.IsType<PDPopup>(shown);
                Assert.NotSame(first, shown);
            }
            finally { PDPopup.Offscreen = null; }
        });
    }

    private static void WithUpdater(LocalFeed feed, Action<Application, Updater, KitStore> test) => Sta.Run(() =>
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        PDLook.Start(app, "Harbor", dark: false);
        var folder = Directory.CreateTempSubdirectory("kit-notice-");
        var brand = new KitApp
        {
            Name = "Harbor", Slug = "harbor", Version = "1.0", DataFolder = folder.FullName, Repo = feed.At("/owner/harbor"),
            UpdateFeed = feed.At("/appcast.xml"), UpdateKey = feed.Key
        };
        try
        {
            var store = new KitStore(null);
            using var updater = new Updater(brand, store, UpdateWindow.Host(app, () => null, _ => Task.CompletedTask));
            test(app, updater, store);
        }
        finally { folder.Delete(recursive: true); }
    });

    private static void Wait(Task task)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var frame = new DispatcherFrame();
        var timeout = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background,
            (_, _) => frame.Continue = false, dispatcher);
        _ = task.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default);
        try { Dispatcher.PushFrame(frame); }
        finally { timeout.Stop(); }
        Assert.True(task.IsCompleted);
        task.GetAwaiter().GetResult();
        dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
