using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class HistoryViewTests
{
    [Fact]
    public void ThousandsOfEntriesStayVirtualAndTheItemPeerKeepsItsIdentity() => Sta.Run(() =>
    {
        Look();
        var now = new DateTimeOffset(DateTime.Today.AddHours(12));
        var entries = Enumerable.Range(0, 5000).Select(i => HistoryPictures.Entry($"Alert {i}", "", now.AddMinutes(-i))).ToArray();
        var live = 0;
        var lastLive = 0;
        Guid? opened = null;
        var list = new NoticeHistoryList(new()
        {
            Live = entry =>
            {
                live++;
                if (entry.Id == entries[^1].Id) lastLive++;
                return new();
            }
        }, id => opened = id, (_, _, _) => { });
        InWindow(list, window =>
        {
            list.Fill(entries, null);
            Layout();
            Assert.True(list.Items.Count > 5000);
            Assert.InRange(Children<PDRow>(list).Count(), 2, 50);
            Assert.InRange(live, 2, 100);
            Assert.Null(list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1));

            var peer = UIElementAutomationPeer.CreatePeerForElement(list);
            var children = peer.GetChildren();
            var heading = Assert.Single(children, child => child.GetHeadingLevel() == AutomationHeadingLevel.Level2);
            Assert.Null(heading.GetPattern(PatternInterface.SelectionItem));
            var first = children.First(child => child.GetName().Contains("Alert 0", StringComparison.Ordinal));
            Assert.IsAssignableFrom<ISelectionItemProvider>(first.GetPattern(PatternInterface.SelectionItem));
            var expand = Assert.IsAssignableFrom<IExpandCollapseProvider>(first.GetPattern(PatternInterface.ExpandCollapse));
            // The native UIA client connects the HWND and its peers before asking for a virtual provider.
            var handle = new WindowInteropHelper(window).Handle;
            var lookup = Task.Run(() =>
            {
                var element = AutomationElement.FromHandle(handle).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, "Notification history"));
                Assert.NotNull(element);
                var container = Assert.IsType<ItemContainerPattern>(element.GetCurrentPattern(ItemContainerPattern.Pattern));
                var item = container.FindItemByProperty(null, AutomationElement.NameProperty, entries[^1].Spoken(false));
                Assert.NotNull(item);
                return Assert.IsType<VirtualizedItemPattern>(item.GetCurrentPattern(VirtualizedItemPattern.Pattern));
            }, TestContext.Current.CancellationToken);
            Wait(lookup);
            Assert.Equal(0, lastLive);
            Wait(Task.Run(lookup.Result.Realize, TestContext.Current.CancellationToken));
            Layout();
            Assert.NotNull(list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1));
            expand.Expand();
            Assert.Equal(entries[0].Id, opened);
            Assert.Equal(ExpandCollapseState.Expanded, expand.ExpandCollapseState);
            list.Fill(entries[1..], null);
            Assert.Throws<ElementNotAvailableException>(expand.Expand);

            void Layout() { window.UpdateLayout(); Pump(); }
        });
    });

    [Fact]
    public void AnOpenCardExposesEachStepAsOneTextAndUsesTheMajorityDirection() => Sta.Run(() =>
    {
        Look();
        PDLook.Use(dark: false, highContrast: true);
        var text = "Pier 4 — שעות הפעילות השתנו להיום.\nOffice — נא להגיע לפני ההפלגה.";
        var entry = HistoryPictures.Entry("Dock update", "הרציף", DateTimeOffset.Now, NoticeWhat.Acted) with { Text = text };
        var list = new NoticeHistoryList(new(), _ => { }, (_, _, _) => { });
        InWindow(list, window =>
        {
            window.Width = 400;
            list.Fill([entry], entry.Id);
            window.UpdateLayout();
            var message = Assert.Single(Children<TextBlock>(list), control => AutomationProperties.GetName(control) == text);
            Assert.Equal(FlowDirection.RightToLeft, message.FlowDirection);
            var peer = UIElementAutomationPeer.CreatePeerForElement(list);
            var card = Assert.Single(peer.GetChildren(), item => item.GetAutomationControlType() == AutomationControlType.ListItem);
            Assert.Equal(entry.Spoken(false), card.GetName());
            var steps = Assert.Single(Children<NoticeTimeline>(list)).StepPeers().ToArray();
            Assert.Equal(2, steps.Length);
            Assert.EndsWith(". You acted on it", steps[^1].GetName());
            Assert.All(steps, step => Assert.Null(step.GetChildren()));
        });
        PDLook.Use(dark: false);
    });

    [Fact]
    public void ARefillKeepsTheScrollAnchorAndFocusWhileTheCardChanges() => Sta.Run(() =>
    {
        Look();
        var now = new DateTimeOffset(DateTime.Today.AddHours(12));
        var entries = Enumerable.Range(0, 80).Select(i => HistoryPictures.Entry($"Dock alert {i}", "", now.AddMinutes(-i))).ToArray();
        var list = new NoticeHistoryList(new() { Live = _ => new(HistoryPictures.Buttons) }, _ => { }, (_, _, _) => { });
        InWindow(list, window =>
        {
            list.Fill(entries, entries[28].Id);
            window.UpdateLayout();
            var scroll = Children<ScrollViewer>(list).First();
            var card = Card(28);
            var top = card.TransformToAncestor(scroll).Transform(new Point()).Y;
            Assert.True(top < scroll.ViewportHeight && top + card.ActualHeight > 0);
            Assert.True(Button(list, "Copy Reference").Focus());
            window.UpdateLayout();
            list.Fill([HistoryPictures.Entry("Newer notice", "", now.AddMinutes(1)), .. entries], null);
            window.UpdateLayout();
            Assert.Equal(entries[28].Id, list.OpenId);
            Assert.True(Button(list, "Copy Reference").IsKeyboardFocused);
            Assert.InRange(Math.Abs(top - Card(28).TransformToAncestor(scroll).Transform(new Point()).Y), 0, 2);
            list.Fill([.. entries.Where(entry => entry.Id != entries[28].Id)], null);
            Assert.Null(list.OpenId);
            Assert.True(list.IsKeyboardFocused);
            Assert.True(Card(29).Selected);

            PDRow Card(int i) => Children<PDRow>(list).Single(row =>
                AutomationProperties.GetName(row).Contains($"Dock alert {i},", StringComparison.Ordinal) ||
                AutomationProperties.GetName(row).StartsWith($"Dock alert {i}.", StringComparison.Ordinal));
        });
    });

    [Fact]
    public void TheKeyboardMenuBelongsToTheFocusedCard()
    {
        Sta.Run(() =>
        {
            Look();
            var now = DateTimeOffset.Now;
            var first = HistoryPictures.Entry("First", "", now);
            var second = HistoryPictures.Entry("Second", "", now.AddMinutes(-1));
            var list = new NoticeHistoryList(new() { Live = entry => new([new("open", "Open " + entry.Title, () => { })]) },
                _ => { }, (_, _, _) => { });
            InWindow(list, window =>
            {
                list.Fill([first, second], first.Id);
                window.UpdateLayout();
                Assert.True(Button(list, "Open First").Focus());
                list.SelectedIndex = list.Items.Count - 1;
                Assert.True(list.OpenKeyboardMenu());
                var menu = Assert.IsType<ContextMenu>(list.ActiveMenu);
                Assert.Equal("Open First", AutomationProperties.GetName(Assert.Single(menu.Items.OfType<MenuItem>())));
                menu.IsOpen = false;
            });
        });
    }

    [Fact]
    public void OnlyTheNewestRefillRunsAfterAListPress()
    {
        Sta.Run(() =>
        {
            Look();
            var held = false;
            var now = DateTimeOffset.Now;
            var first = HistoryPictures.Entry("First", "", now);
            var middle = HistoryPictures.Entry("Second", "", now);
            var newest = HistoryPictures.Entry("Newest", "", now);
            var list = new NoticeHistoryList(new(), _ => { }, (_, _, _) => { }, () => held);
            var drawn = new List<Guid>();
            InWindow(list, window =>
            {
                list.Fill([first], null);
                window.UpdateLayout();
                var row = Assert.Single(Children<PDRow>(list));
                held = true;
                Refill(middle);
                Refill(newest);
                Pause(TimeSpan.FromMilliseconds(60));
                Assert.Empty(drawn);
                Assert.Same(row, Assert.Single(Children<PDRow>(list)));
                held = false;
                Until(() => drawn.Count != 0);
                Assert.Equal([newest.Id], drawn);
            });

            void Refill(NoticeEntry entry)
            {
                if (list.WaitForInteraction(() => Refill(entry))) return;
                drawn.Add(entry.Id);
                list.Fill([entry], null);
            }
        });
    }

    [Fact]
    public void CardsEndAtTheSearchEdgeWithOrWithoutAScrollBar() => Sta.Run(() =>
    {
        Look();
        var history = new NoticeHistory(null);
        var now = DateTimeOffset.Now;
        history.BeginNow(HistoryPictures.Entry("First", "", now));
        var feed = new NoticeFeed(history);
        var page = new NoticeHistoryPage(feed);
        InWindow(page, window =>
        {
            Until(() => !feed.Loading);
            Edge(Visibility.Collapsed);
            for (var i = 1; i <= 20; i++) history.Begin(HistoryPictures.Entry("Alert " + i, "", now.AddMinutes(-i)));
            Until(() => feed.Loaded.Entries.Count == 21);
            Edge(Visibility.Visible);

            void Edge(Visibility visibility)
            {
                window.UpdateLayout();
                var list = Children<NoticeHistoryList>(page).Single();
                var scroll = Children<ScrollViewer>(list).First();
                var bar = Assert.IsType<ScrollBar>(scroll.Template.FindName("PART_VerticalScrollBar", scroll));
                Assert.Equal(visibility, bar.Visibility);
                var row = Children<PDRow>(list).First();
                var search = Children<PDSearch>(page).Single();
                var right = row.TranslatePoint(new(row.ActualWidth, 0), page).X;
                Assert.InRange(Math.Abs(search.TranslatePoint(new(search.ActualWidth, 0), page).X - right), 0, 1);
                if (visibility == Visibility.Visible) Assert.True(bar.TranslatePoint(new(), page).X >= right - 1);
            }
        });
    });

    [Fact]
    public void LongActionsGrowAndTheFullRetentionQuestionStandsAboveItsButtons() => Sta.Run(() =>
    {
        Look();
        var entry = HistoryPictures.Entry("Tide table", "", DateTimeOffset.Now);
        const string label = "Read the new timetable and check the opening hours for the eastern harbor office";
        var list = new NoticeHistoryList(new() { Live = _ => new([new("long", label, () => { }, Prominent: true)]) },
            _ => { }, (_, _, _) => { });
        InWindow(list, window =>
        {
            window.Width = 400;
            list.Fill([entry], entry.Id);
            window.UpdateLayout();
            Assert.True(Button(list, label).ActualHeight > 32);
            var setting = new NoticeDaysSetting(365, (_, _) => Task.FromResult<int?>(50000), (_, _) => Task.FromResult<string?>(null));
            window.Content = setting;
            Wait(setting.Request(3));
            window.UpdateLayout();
            var words = Children<TextBlock>(setting).Single(text => text.Text == NoticeDaysWords.Question(3, 50000));
            Assert.Equal(TextWrapping.Wrap, words.TextWrapping);
            var confirm = Button(setting, NoticeDaysWords.Confirm(50000));
            Assert.True(words.TranslatePoint(new(0, words.ActualHeight), setting).Y <= confirm.TranslatePoint(new(), setting).Y);
        });
    });

    [Fact]
    public void AnExternalOpenClearsTheSearchAndAMenuDefersTheNewestRefill() => Sta.Run(() =>
    {
        Look();
        var history = new NoticeHistory(null);
        var entry = HistoryPictures.Entry("Tide changed", "Harbor office", DateTimeOffset.Now);
        var other = HistoryPictures.Entry("New sails", "Workshop", DateTimeOffset.Now.AddMinutes(-1), NoticeWhat.TimedOut);
        history.BeginNow(entry);
        history.BeginNow(other);
        var feed = new NoticeFeed(history);
        var page = new NoticeHistoryPage(feed, new() { Live = _ => new(HistoryPictures.Buttons) });
        InWindow(page, window =>
        {
            Until(() => !feed.Loading);
            var list = Children<NoticeHistoryList>(page).Single();
            var search = Children<PDSearch>(page).Single();
            var box = Children<TextBox>(search).Single();
            box.Text = "Sails";
            feed.OpenId = entry.Id;
            window.UpdateLayout();
            Assert.Equal("", search.Value);
            Assert.Equal(entry.Id, list.OpenId);
            Assert.True(list.IsKeyboardFocused);

            var original = Button(list, "More actions");
            Click(original);
            var menu = Assert.IsType<ContextMenu>(list.ActiveMenu);
            history.StepNow(entry.Id, new(DateTimeOffset.Now, NoticeWhat.Acted, NoticeWho.You, "opened"));
            history.StepNow(entry.Id, new(DateTimeOffset.Now, NoticeWhat.Resolved, NoticeWho.Elsewhere));
            Until(() => feed.Loaded.Entries.Any(saved => saved.Id == entry.Id && saved.Steps.Count == 3));
            Assert.Same(original, Button(list, "More actions"));
            menu.IsOpen = false;
            Until(() => !ReferenceEquals(original, Button(list, "More actions")));
        });
    });

    [Fact]
    public void TheSearchAndListKeysReachTheOpenCardsButtonsAndEscapeClosesInOrder() => Sta.Run(() =>
    {
        Look();
        var history = new NoticeHistory(null);
        var first = HistoryPictures.Entry("Dock report", "", DateTimeOffset.Now);
        var last = HistoryPictures.Entry("Tide table", "", DateTimeOffset.Now.AddDays(-1));
        history.BeginNow(first);
        history.BeginNow(last);
        var feed = new NoticeFeed(history);
        var page = new NoticeHistoryPage(feed, new() { Live = _ => new(HistoryPictures.Buttons) });
        var window = new NoticeHistoryWindow(page);
        window.Show();
        window.Activate();
        try
        {
            Until(() => !feed.Loading);
            var list = Children<NoticeHistoryList>(page).Single();
            var search = Children<PDSearch>(page).Single();
            Assert.True(search.Focus());
            Press(Children<TextBox>(search).Single(), Key.Down);
            Assert.True(list.IsKeyboardFocused);
            Press(list, Key.End);
            Press(list, Key.Enter);
            Assert.Equal(last.Id, feed.OpenId);
            window.UpdateLayout();
            Assert.True(list.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
            Assert.True(Button(list, "Read the dock report").IsKeyboardFocused);
            Press(Button(list, "Read the dock report"), Key.Escape);
            Assert.Null(feed.OpenId);
            Assert.True(window.IsVisible);
            Press(list, Key.Escape);
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) window.Close(); }

        static void Press(UIElement element, Key key) => element.RaiseEvent(
            new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(element), Environment.TickCount, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            });
    });

    [Fact]
    public void ASecondWriterIsPickedUpAndUnloadingLetsGoOfTheFeed() => Sta.Run(() =>
    {
        Look();
        var folder = Directory.CreateTempSubdirectory("padina-page-");
        try
        {
            var path = Path.Combine(folder.FullName, "notices.jsonl");
            var history = new NoticeHistory(path);
            var feed = new NoticeFeed(history);
            var page = new NoticeHistoryPage(feed);
            InWindow(page, window =>
            {
                Until(() => !feed.Loading);
                new NoticeHistory(path).PresentNow(new NoticeEntry { Kind = "dock", Title = "A second process wrote this" });
                Until(() => feed.Loaded.Entries.Count == 1);
                window.Content = null;
                Pump();
                history.PresentNow(new NoticeEntry { Kind = "dock", Title = "Arrived offscreen" });
                Pause(TimeSpan.FromMilliseconds(150));
                Assert.Single(feed.Loaded.Entries);
                window.Content = page;
                Until(() => feed.Loaded.Entries.Count == 2);
            });
        }
        finally { folder.Delete(recursive: true); }
    });

    [Fact]
    public void RetentionUsesOneTimeAndDropsAnAnswerAfterAnExternalValue() => Sta.Run(() =>
    {
        Look();
        var counted = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new TaskCompletionSource<(int, DateTimeOffset)>();
        var save = new TaskCompletionSource<(int, DateTimeOffset)>();
        var setting = new NoticeDaysSetting(7, (days, now) =>
        {
            check.SetResult((days, now));
            return counted.Task;
        }, (days, now) =>
        {
            save.SetResult((days, now));
            return Task.FromResult<string?>(null);
        });
        InWindow(setting, _ =>
        {
            var number = Children<PDNumber>(setting).Single();
            number.Box.Text = "3";
            Pause(TimeSpan.FromMilliseconds(800));
            Assert.False(check.Task.IsCompleted);
            number.Settle();
            Wait(check.Task);
            Assert.False(number.IsEnabled);
            counted.SetResult(12);
            Until(() => Children<PDButton>(setting).Any(button => AutomationProperties.GetName(button) == "Delete 12 Entries"));
            Click(Button(setting, "Delete 12 Entries"));
            Until(() => setting.Value == 3);
            Assert.Equal(check.Task.Result, save.Task.Result);

            var other = new NoticeDaysSetting(7, (_, _) => Task.FromResult<int?>(2), (_, _) => throw new InvalidOperationException());
            Wait(other.Request(2));
            var stale = Button(other, "Delete 2 Entries");
            other.Value = 9;
            Click(stale);
            Assert.Equal(9, other.Value);
            Assert.Equal("", Assert.IsType<PDNumber>(other.Children[0]).Problem);
        });
    });

    [Fact]
    public void AValueAssignedDuringSaveAppearsOnceTheFieldCanBeEnabled() => Sta.Run(() =>
    {
        Look();
        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var setting = new NoticeDaysSetting(7, (_, _) => Task.FromResult<int?>(0), (_, _) =>
        {
            saving.SetResult();
            return finish.Task;
        });
        var number = Assert.IsType<PDNumber>(setting.Children[0]);
        var pending = setting.Request(3);
        Wait(saving.Task);
        setting.Value = 30;
        Assert.False(number.IsEnabled);
        Assert.Equal(3, number.Value);
        finish.SetResult(null);
        Wait(pending);
        Assert.True(number.IsEnabled);
        Assert.Equal(30, number.Value);
        Assert.Equal(30, setting.Value);
    });

    [Fact]
    public void AnUnknownCountLeavesTheValueInPlace()
    {
        Sta.Run(() =>
        {
            Look();
            var setting = new NoticeDaysSetting(7, (_, _) => Task.FromResult<int?>(null),
                (_, _) => throw new InvalidOperationException());
            Wait(setting.Request(3));
            Assert.Equal(7, setting.Value);
            var number = Assert.IsType<PDNumber>(setting.Children[0]);
            Assert.True(number.IsEnabled);
            Assert.Equal(NoticeDaysWords.Unreadable, number.Problem);
        });
    }

    [Fact]
    public void TheWindowsOwnSearchFieldFiltersThePageAndIsEmptiedForAnOpenedEntry() => Sta.Run(() =>
    {
        Look();
        var history = new NoticeHistory(null);
        var entry = HistoryPictures.Entry("Tide changed", "Harbor office", DateTimeOffset.Now);
        history.BeginNow(entry);
        history.BeginNow(HistoryPictures.Entry("New sails", "Workshop", DateTimeOffset.Now));
        var feed = new NoticeFeed(history);
        NoticeHistoryPage? page = null;
        var cleared = 0;
        var field = new PDSearch("Search", _ => page?.SearchChanged());
        page = new NoticeHistoryPage(feed, search: field, clearSearch: () => cleared++);
        InWindow(PD.V(0, field, new Border { Child = page, Height = 480 }), _ =>
        {
            Assert.Empty(Children<PDSearch>(page));
            Until(() => Children<PDRow>(page).Count() == 2);
            field.Value = "sails";
            page.SearchChanged();
            Until(() => Children<PDRow>(page).Count() == 1);
            feed.OpenId = entry.Id;
            Until(() => Children<PDRow>(page).Count() == 2);
            Assert.Equal("", field.Value);
            Assert.Equal(1, cleared);
        });
    });

    internal static void Look() => PDLook.Start(Application.Current ??
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);

    private static void InWindow(UIElement content, Action<Window> use)
    {
        var window = new Window { Width = 510, Height = 590, Content = content, ShowInTaskbar = false };
        window.Show();
        window.Activate();
        try { Pump(); use(window); }
        finally { if (window.IsVisible) window.Close(); }
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Pause(TimeSpan delay)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(delay, DispatcherPriority.Background, (_, _) => frame.Continue = false, dispatcher);
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
    }

    internal static void Until(Func<bool> condition)
    {
        var time = Stopwatch.StartNew();
        while (!condition() && time.Elapsed < TimeSpan.FromSeconds(8)) Pause(TimeSpan.FromMilliseconds(15));
        Assert.True(condition());
        Pump();
    }

    internal static void Wait(Task task)
    {
        Until(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static PDButton Button(DependencyObject root, string name) =>
        Children<PDButton>(root).Single(button => AutomationProperties.GetName(button) == name);

    private static void Click(PDButton button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    internal static IEnumerable<T> Children<T>(DependencyObject node) where T : DependencyObject
    {
        if (node is T match) yield return match;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var child in Children<T>(VisualTreeHelper.GetChild(node, i)))
                yield return child;
    }
}
