using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class UpdatePictures
{
    [Fact]
    public void WindowAndSettingsInLightAndDark()
    {
        var folder = Environment.GetEnvironmentVariable("KIT_PICTURES");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("KIT_PICTURES is not set.");
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var brand = new KitApp
            {
                Name = "Harbor", Slug = "harbor", Version = "1.1", Repo = new("https://github.com/example/harbor"), DataFolder = folder,
                UpdateFeed = new("https://github.com/example/harbor/releases/latest/download/appcast.xml"), UpdateKey = "pictures only"
            };
            var host = new UpdaterHost(() => null, _ => Task.CompletedTask, () => { }, run => run(), () => TimeSpan.Zero);
            var store = new KitStore(null);
            using var updater = new Updater(brand, store, host);
            PDLook.Start(app, brand.Name, dark: false);

            const string notes = "The list keeps its place when a boat changes.\n\n" +
                "<b>Release notes use plain text.</b>\n\n" +
                "עדכונים לנמל";
            UpdateState[] states =
            [
                new(UpdateStatus.Available, "1.2", notes),
                new(UpdateStatus.Downloading, "1.2", notes, Progress: 67),
                new(UpdateStatus.WaitingFor, "1.2", notes, "Waiting to install while a report is being saved.", BusyWith: "a report is being saved"),
                new(UpdateStatus.Ready, "1.2", notes),
                new(UpdateStatus.Failed, "1.2", notes, "The update setup did not start. Please try again.")
            ];
            foreach (var dark in new[] { false, true })
            {
                PDLook.Use(dark);
                var look = dark ? "dark" : "light";
                foreach (var state in states)
                {
                    var content = UpdateWindow.Content(updater, state, () => { });
                    var words = Assert.Single(Children(content).OfType<PDSelectable>());
                    Assert.Equal(notes, words.Text);
                    PDPicture.Save(content, Path.Combine(folder, $"update-{state.Status.ToString().ToLowerInvariant()}-{look}.png"),
                        width: UpdateWindow.Width, title: brand.Name);
                }
                DrawNotice("one", 1, automatic: false);
                DrawNotice("three", 3, automatic: false);
                DrawNotice("automatic", 3, automatic: true);
                DrawSettings("settings", offer: false, checks: true);
                DrawSettings("settings-offer", offer: true, checks: true);
                DrawSettings("settings-checks-off", offer: true, checks: false);

                var missed = states[0] with { Version = "1.4", Releases = Releases };
                var window = UpdateWindow.Content(updater, missed, () => { });
                Assert.Equal(Releases.Select(release => release.Text), Children(window).OfType<PDSelectable>().Select(words => words.Text));
                PDPicture.Save(window, Path.Combine(folder, $"update-three-versions-{look}.png"), width: UpdateWindow.Width, title: brand.Name);

                void DrawNotice(string name, int count, bool automatic)
                {
                    var notice = UpdateNotice.Content(brand.Name, "1.4", count, automatic, () => { }, () => { }, _ => { });
                    PDPicture.Save(PDPopup.MakeContent(notice), Path.Combine(folder, $"update-notice-{name}-{look}.png"), width: 420);
                }

                void DrawSettings(string name, bool offer, bool checks)
                {
                    store.Set("updates.offeredVersion", offer ? "1.4.0.0" : null);
                    store.Set("updates.offeredVersionText", offer ? "1.4.0" : null);
                    updater.CheckAutomatically = checks;
                    PDPicture.Save(new PDPane(UpdateSettings.Group(updater)), Path.Combine(folder, $"update-{name}-{look}.png"), width: 560);
                }
            }
        });
    }

    private static readonly UpdateNotes[] Releases =
    [
        new("1.4", "2027-01-06", "• See the next departure beside the boat name."),
        new("1.3", "2027-01-04", "• Keep the selected dock in view as the list updates."),
        new("1.2", "2027-01-02", "• Open the dock timetable from the tray menu.")
    ];

    [Fact]
    public void NoticeActionsAndSettingsFollowTheOffer() => Sta.Run(() =>
    {
        if (Application.Current is null)
            PDLook.Start(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
        var brand = new KitApp
        {
            Name = "Harbor", Slug = "harbor", Version = "1.1", Repo = new("https://example.com/harbor"), DataFolder = "",
            UpdateFeed = new("https://example.com/harbor/appcast.xml"), UpdateKey = "test only"
        };
        var store = new KitStore(null);
        var host = new UpdaterHost(() => null, _ => Task.CompletedTask, () => { }, run => run(), () => TimeSpan.Zero);
        using var updater = new Updater(brand, store, host);
        var group = UpdateSettings.Group(updater);
        group.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Assert.Equal(Visibility.Collapsed, Children(group).OfType<PDBlock>().First().Visibility);
        var picker = Assert.Single(Children(group).OfType<PDPicker<UpdatePopUp>>());

        store.Set("updates.offeredVersion", "1.4.0.0");
        store.Set("updates.offeredVersionText", "1.4.0");
        Assert.Equal("Install Update 1.4.0…", UpdateMenu.Entry(updater).Title);
        var ready = Children(UpdateSettings.Group(updater)).OfType<PDBlock>().First();
        Assert.Equal(Visibility.Visible, ready.Visibility);
        Assert.Contains(Children(ready).OfType<TextBlock>(), words => words.Text == "Version 1.4.0 is ready");
        updater.InstallAutomatically = true;
        Assert.Equal("Never", Assert.IsType<ComboBoxItem>(picker.Box.SelectedItem).Content);
        Assert.Null(store.Text("updates.popUp"));
        updater.CheckAutomatically = false;
        Assert.False(picker.IsEnabled);
        Assert.Equal("Install Update 1.4.0…", UpdateMenu.Entry(updater).Title);

        var days = new List<double>();
        var notice = UpdateNotice.Content("Harbor", "1.4", 3, true, () => { }, () => { }, delay => days.Add(delay.TotalDays));
        Assert.Equal(PDPopupLook.Island, notice.Look);
        Assert.Equal(PDPopupPlace.Corner, notice.Place);
        Assert.Equal("Harbor 1.4 is ready", notice.Title);
        Assert.Equal("3 versions newer than yours · installs by itself when the PC is idle", notice.Text);
        Assert.Equal(PDButtonKind.Filled, notice.Buttons[0].Kind);
        Assert.True(notice.Buttons[1].Keeps);
        foreach (var item in notice.Buttons[2].Items!) item!.Run!();
        Assert.Equal([1d, 7d], days);
        group.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    private static IEnumerable<DependencyObject> Children(DependencyObject parent)
    {
        yield return parent;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Children(VisualTreeHelper.GetChild(parent, i))) yield return child;
        if (parent is PDScroll { Content: DependencyObject content })
            foreach (var child in Children(content)) yield return child;
    }
}
