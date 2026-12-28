using System.IO;
using System.Windows;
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
            var host = new UpdaterHost(() => null, () => Task.CompletedTask, () => { }, run => run(), () => TimeSpan.Zero);
            using var updater = new Updater(brand, new KitStore(null), host);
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
                PDPicture.Save(new PDPane(UpdateSettings.Group(updater)), Path.Combine(folder, $"update-settings-{look}.png"), width: 560);
            }
        });
    }

    private static IEnumerable<DependencyObject> Children(DependencyObject parent)
    {
        yield return parent;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Children(VisualTreeHelper.GetChild(parent, i))) yield return child;
        if (parent is PDScroll { Content: DependencyObject content })
            foreach (var child in Children(content)) yield return child;
    }
}
