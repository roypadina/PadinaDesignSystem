using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class GuideTests
{
    private static GuidePage Page(string id, string title = "Find the tray menu") => new()
    {
        Id = id, Introduced = "1.0", Title = title,
        Text = "Click the icon in the corner of the taskbar to see which docks are open.",
        Picture = "Two docks in the list, one open and one closed.",
        Art = () => PD.V(10, PD.Text("Docks", PDFont.Headline),
            PD.H(12, new PDPill("East dock is open", PDGlyph.Check, PDRole.Ready),
                new PDPill("West dock is closed", PDGlyph.Clock, PDRole.Waiting))),
    };

    [Fact]
    public void TestKeys() => Sta.Run(() =>
    {
        Look();
        GuidePage[] pages = [Page("first"), Page("second"), Page("third")];
        GuideWindow Make() => new("Harbor Guide", "Harbor", pages, [new(null), new(null), new(null)],
            0, false, () => { }, _ => { });

        var window = Make();
        Assert.True(window.HandleKey(Key.Left, ModifierKeys.None));
        Assert.Equal(0, window.View.Index);
        var next = Elements(window.View).OfType<PDButton>().Single(button => button.IsDefault);
        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, window.View.Index);
        for (var i = 0; i < pages.Length + 2; i++) Assert.True(window.HandleKey(Key.Right, ModifierKeys.None));
        Assert.True(window.View.IsLast);
        Assert.Equal("Done", AutomationProperties.GetName(next));
        Assert.True(window.HandleKey(Key.Left, ModifierKeys.None));
        Assert.Equal(1, window.View.Index);
        Assert.True(window.HandleKey(Key.Escape, ModifierKeys.None));
        Assert.True(window.ClosedByUser);

        var quit = Make();
        quit.Close();
        Assert.False(quit.ClosedByUser);

        var shortcut = Make();
        Assert.True(shortcut.HandleKey(Key.W, ModifierKeys.Control));
        Assert.True(shortcut.ClosedByUser);
    });

    [Fact]
    public void QuietLaunchAddsTheMenuBadge() => Sta.Run(() =>
    {
        var app = new KitApp { Name = "Harbor", Slug = "harbor", Version = "1.0", Repo = new("https://example.com/harbor"), DataFolder = "" };
        var raw = new KitStore(null);
        var tour = Page("menu");
        var news = Page("news") with { ShowInGuide = "menu" };
        using var guide = new Guide(app, raw, new([tour], [news], () => false));
        guide.Start(existingInstall: true, quietLaunch: true);

        Assert.False(guide.IsShowing);
        var entries = guide.MenuEntries();
        Assert.Equal("Harbor Guide", entries[0].Title);
        Assert.Equal("What's New in Harbor", entries[1].Title);
        Assert.Equal("New", entries[1].Key);
        GuideSchedule.ClosedNews(new GuideStore(raw), "0", app.Version);
        Assert.Empty(guide.MenuEntries()[1].Key);

        using var preview = new Guide(app, raw, new([tour], [news with { Introduced = "NEXT" }], () => false));
        Assert.Single(preview.MenuEntries());
    });

    [Fact]
    public void DotsAndPictureHaveNamesAndTheHeadingIsLive() => Sta.Run(() =>
    {
        Look();
        var first = Page("first", "סירות בנמל");
        var view = new GuideView("Harbor", [first, Page("second", "قائمة المرفأ")], [new("New"), new(null)],
            0, false, () => { }, _ => { });
        var buttons = Elements(view).OfType<PDButton>().ToArray();
        var dot = buttons.Single(button => AutomationProperties.GetName(button) == "Page 1 of 2");
        Assert.Equal("Current page", AutomationProperties.GetItemStatus(dot));

        var picture = Elements(view).OfType<FrameworkElement>().Single(el => AutomationProperties.GetName(el) == first.Picture);
        var peer = UIElementAutomationPeer.CreatePeerForElement(picture)!;
        Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
        Assert.Equal(first.Picture, peer.GetName());
        Assert.Null(peer.GetChildren());
        Assert.False(picture.IsHitTestVisible);

        CheckHeading("Page 1 of 2: סירות בנמל. New.");
        view.GoTo(1);
        CheckHeading("Page 2 of 2: قائمة المرفأ.");
        Assert.Equal("New", AutomationProperties.GetItemStatus(dot));

        void CheckHeading(string name)
        {
            var heading = Elements(view).OfType<TextBlock>().Single(word => AutomationProperties.GetName(word) == name);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(heading));
            Assert.Equal(FlowDirection.RightToLeft, heading.FlowDirection);
        }
    });

    [Fact]
    public void TestTextFits() => Sta.Run(() =>
    {
        Look();
        var page = Page("news", "See more of the harbor at a glance") with
        {
            Text = "Open the tray menu to see your docks and the boats at each one. Look for a blue dot next to a dock when a boat has just come in. Click the dock to find its next departure and see when the boat will be back.",
            Changed = "See which dock a boat came in at and check when it leaves again.",
            ShowInGuide = "menu",
        };
        Assert.False(CopyOverflows(page));
        Assert.True(CopyOverflows(page with { Text = string.Concat(Enumerable.Repeat("Far too many words here. ", 30)) }));

        static bool CopyOverflows(GuidePage page)
        {
            var view = new GuideView("Harbor", [page], [new("Updated in 1.0", page.Changed)], 0, true, () => { }, _ => { });
            var size = new Size(GuideView.PageWidth, GuideView.PageHeight);
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            var scroll = Elements(view).OfType<PDScroll>().Single();
            return scroll.ExtentHeight > scroll.ViewportHeight;
        }
    });

    private static readonly GuideSummary HarborSummary = new("1.25.8",
    [
        new("1.26.0", "2027-01-06", "• Keep the dock list in view as boats arrive."),
        new("1.25.10", "2027-01-04", "• See each boat's next departure in the tray."),
        new("1.25.9", "2027-01-02", "• Open the harbor timetable from the dock list.")
    ]);

    [Fact]
    public void ATextOnlySummaryHasNewsAndNavigation() => Sta.Run(() =>
    {
        Look();
        var app = new KitApp { Name = "Harbor", Slug = "harbor", Version = "1.26.0", Repo = new("https://example.com/harbor"), DataFolder = "" };
        var raw = new KitStore(null);
        var saved = new GuideStore(raw) { NewsSeenVersion = "1.25.8" };
        var markdown = string.Join("\n\n", HarborSummary.Releases.Select(release => $"## [{release.Version}]\n{release.Text}"));
        using var guide = new Guide(app, raw, new([Page("menu")], [], () => false, Changelog: markdown));
        guide.Start(existingInstall: true, quietLaunch: true);
        Assert.False(guide.IsShowing);
        Assert.Equal("New", guide.MenuEntries()[1].Key);
        GuideSchedule.ClosedNews(saved, "1.25.8", app.Version);
        Assert.Empty(guide.MenuEntries()[1].Key);

        var longSummary = HarborSummary with
        {
            Releases = HarborSummary.Releases.Select(note => note with { Text = string.Join('\n', Enumerable.Repeat(note.Text, 45)) }).ToArray()
        };
        var only = new GuideView("Harbor", [], [], 0, true, () => { }, _ => { }, longSummary);
        var size = new Size(GuideView.PageWidth, GuideView.PageHeight);
        only.Measure(size);
        only.Arrange(new Rect(size));
        only.UpdateLayout();
        var scroll = Assert.Single(Elements(only).OfType<PDScroll>());
        Assert.True(scroll.ExtentHeight > scroll.ViewportHeight);
        Assert.Contains(Elements(only).OfType<TextBlock>(), word =>
            AutomationProperties.GetName(word) == "Page 1 of 1: 3 updates since 1.25.8.");
        Assert.True(only.IsLast);

        var withPicture = new GuideView("Harbor", [Page("menu")], [new("New in 1.26.0")], 0, true, () => { }, _ => { }, HarborSummary);
        Assert.False(withPicture.IsLast);
        withPicture.GoTo(1);
        Assert.True(withPicture.IsLast);
        Assert.Contains(Elements(withPicture).OfType<TextBlock>(), word =>
            AutomationProperties.GetName(word) == "Page 2 of 2: Find the tray menu. New in 1.26.0.");
    });

    public static bool PicturesRequested => Environment.GetEnvironmentVariable("KIT_PICTURES") is { Length: > 0 };

    [Fact(Skip = "Set KIT_PICTURES to draw the guide.", SkipUnless = nameof(PicturesRequested))]
    public void DrawsTourAndNewsInLightAndDark() => Sta.Run(() =>
    {
        var folder = Environment.GetEnvironmentVariable("KIT_PICTURES")!;
        Look();
        Directory.CreateDirectory(folder);
        var wasStill = PDLook.Still;
        var wasDark = PDLook.Dark;
        var wasHighContrast = PDLook.HighContrast;
        var tour = Page("menu");
        var news = Page("news", "See which docks are open") with { Updated = "1.1", Changed = "See arrivals beside the dock name.", ShowInGuide = "menu" };
        try
        {
            foreach (var dark in new[] { false, true })
            {
                PDLook.Use(dark);
                var theme = dark ? "dark" : "light";
                Save("guide", new GuideView("Harbor", [tour, Page("next")], [new(null), new("New")], 0, false, () => { }, _ => { }));
                Save("whats-new", new GuideView("Harbor", [news], [new("Updated in 1.1", news.Changed)], 0, true, () => { }, _ => { }));
                Save("whats-new-summary", new GuideView("Harbor", [news], [new("Updated in 1.26.0", news.Changed)],
                    0, true, () => { }, _ => { }, HarborSummary));

                void Save(string name, GuideView view) => PDPicture.Save(view, Path.Combine(folder, $"{name}-{theme}.png"),
                    GuideView.PageWidth, GuideView.PageHeight);
            }
        }
        finally
        {
            PDLook.Still = wasStill;
            PDLook.Use(wasDark, wasHighContrast);
        }
    });

    private static void Look()
    {
        if (Application.Current is null)
            PDLook.Start(new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
    }

    private static IEnumerable<DependencyObject> Elements(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var element in Elements(child)) yield return element;
    }
}
