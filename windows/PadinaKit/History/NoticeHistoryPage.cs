using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>Search, filter and read the notifications this app kept.</summary>
public sealed class NoticeHistoryPage : Border
{
    private readonly NoticeFeed feed;
    private readonly NoticeHistoryApp app;
    private readonly Func<int> days;
    private readonly Func<NoticeEntry, bool>? shows;
    private readonly NoticeHistoryList list;
    private readonly PDSearch search;
    private readonly Action? clearSearch;
    private readonly PDChips chips;
    private readonly UIElement filters, footer;
    private readonly PDButton clear;
    private readonly TextBlock retention = Text("", PDFont.Meta, PDColor.SecondaryInk, wrap: true);
    private readonly Border problem = new(), limited = new();
    private readonly ScrollViewer state = new()
    {
        Focusable = false, VerticalAlignment = VerticalAlignment.Center, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private readonly DispatcherTimer disk = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer live = new() { Interval = TimeSpan.FromSeconds(30) };
    private Window? window;
    private UIElement? searchNext;
    private bool listening, missed;
    private string? banner;
    private (string Title, string Text)? empty;

    /// <param name="search">The search field of the window this page stands in, instead of its own. The app then calls <see cref="SearchChanged"/>.</param>
    /// <param name="clearSearch">With <paramref name="search"/>: empties it where the app keeps it, for an entry it would hide.</param>
    public NoticeHistoryPage(NoticeFeed feed, NoticeHistoryApp? app = null, Func<int>? days = null, Func<NoticeEntry, bool>? shows = null,
        PDSearch? search = null, Action? clearSearch = null)
    {
        this.feed = feed;
        this.app = app ?? new();
        this.days = days ?? (() => 7);
        this.shows = shows;
        list = new(this.app, feed.SetOpen, Invoke) { Margin = new Thickness(13, 0, 0, 0) };
        this.clearSearch = clearSearch;
        this.search = search ?? new("Search history", _ => Draw(), "Search history") { Next = list };
        chips = new("Filter history", selected => { missed = selected == "missed"; Draw(); });
        filters = V(7, search is null ? this.search : null, chips).Margin(13, 10, 13, 4);
        clear = new("Clear…", Clear, "Clear notification history");
        footer = V(0, Hairline(), Fill(retention, right: clear.Margin(8)).Margin(13, 8, 13, 8));
        Child = Fill(new Grid { Children = { list, state } }, top: V(0, problem, filters, limited), bottom: footer);
        this.Color(BackgroundProperty, PDColor.Window);
        disk.Tick += (_, _) => feed.CheckDisk();
        live.Tick += (_, _) => Draw();
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => Stop();
        IsVisibleChanged += (_, _) =>
        {
            Timers();
            if (listening && IsVisible && feed.OpenRequested) Draw();
        };
        Draw();
    }

    private void Start()
    {
        if (listening) return;
        listening = true;
        window = Window.GetWindow(this);
        if (window is not null) window.Activated += Activated;
        (searchNext, search.Next) = (search.Next, list);
        feed.Changed += Draw;
        feed.Attach();
        feed.Reload();
        Draw();
        Timers();
    }

    private void Stop()
    {
        if (!listening) return;
        listening = false;
        Timers();
        feed.Changed -= Draw;
        feed.Detach();
        search.Next = searchNext;
        if (window is not null) window.Activated -= Activated;
        window = null;
    }

    private void Timers()
    {
        if (listening && IsVisible)
        {
            if (!disk.IsEnabled) feed.CheckDisk();
            disk.Start();
            live.Start();
        }
        else
        {
            disk.Stop();
            live.Stop();
        }
    }

    private void Activated(object? sender, EventArgs args)
    {
        if (IsVisible) feed.CheckDisk();
    }

    private void Draw()
    {
        if (list.WaitForInteraction(Draw)) return;
        if (banner != feed.ClearProblem)
        {
            banner = feed.ClearProblem;
            problem.Child = banner is null ? null : new PDBanner(banner, action:
                PDButton.OnlyIcon(PDGlyph.Close, "Dismiss", feed.DismissClearProblem)).Margin(13, 8, 13, 0);
        }
        clear.IsEnabled = !feed.Clearing;
        if (feed.Loading) { State("Loading notification history", "", PDGlyph.History, loading: true); return; }
        if (feed.Loaded.Problem is { } error)
        {
            State("Could not show notification history", error, PDGlyph.Warning, PDRole.Fix,
                () => new PDButton("Try Again", Reload, "Reload notification history"));
            return;
        }
        if (feed.Loaded.Entries.Count == 0)
        {
            State("No notifications yet", "From now on, every notification is listed here with what happened to it. Earlier ones were not kept.", PDGlyph.History);
            return;
        }
        var scope = shows is null ? feed.Loaded.Entries : feed.Loaded.Entries.Where(shows).ToArray();
        if (scope.Count == 0)
        {
            State("No notifications here", "The history has other notifications that this list does not show.", PDGlyph.History);
            return;
        }

        var query = search.Value.Trim();
        var requested = listening && IsVisible && feed.OpenRequested ? feed.OpenId : null;
        if (requested is { } id && scope.FirstOrDefault(entry => entry.Id == id) is { } opening)
        {
            if (missed && !NoticeViewRules.Missed(opening)) missed = false;
            if (!NoticeViewRules.Matches(opening, query))
            {
                search.Value = query = "";
                clearSearch?.Invoke();
            }
        }

        var found = query.Length == 0 ? scope : scope.Where(entry => NoticeViewRules.Matches(entry, query)).ToArray();
        var missedEntries = found.Where(NoticeViewRules.Missed).ToArray();
        var matching = missed ? missedEntries : found;
        filters.Visibility = Visibility.Visible;
        chips.Set([new("all", "All", found.Count, Tip: "Show all notifications"),
            new("missed", "Missed", missedEntries.Length, Tip: "Show missed notifications")]);
        chips.Selected = missed ? "missed" : "all";
        if (feed.Loaded.Limited && limited.Child is null)
            limited.Child = new PDBanner("Only the 50,000 most recent notifications are kept.", PDGlyph.History, PDRole.Quiet).Margin(13, 6, 13, 5);
        else if (!feed.Loaded.Limited) limited.Child = null;

        if (matching.Count == 0)
        {
            State(query.Length == 0 ? "Nothing missed" : "No results",
                query.Length == 0 ? "" : "No notifications match your search.",
                query.Length == 0 ? PDGlyph.Check : PDGlyph.Search, query.Length == 0 ? PDRole.Ready : PDRole.Quiet, hasFilters: true);
            return;
        }
        empty = null;
        state.Content = null;
        state.Visibility = Visibility.Collapsed;
        list.Visibility = footer.Visibility = Visibility.Visible;
        DaysChanged();
        UpdateList(matching, requested);
    }

    private void State(string title, string text, string glyph, PDRole role = PDRole.Quiet,
        Func<UIElement>? action = null, bool hasFilters = false, bool loading = false)
    {
        filters.Visibility = hasFilters ? Visibility.Visible : Visibility.Collapsed;
        if (!hasFilters) limited.Child = null;
        UpdateList([], null);
        list.Visibility = footer.Visibility = Visibility.Collapsed;
        if (empty != (title, text))
        {
            empty = (title, text);
            state.Content = loading
                ? V(10, new ProgressBar { Width = 80, Height = 4, IsIndeterminate = PDLook.Motion, Value = 40 },
                    Text(title, PDFont.Headline, wrap: true)).Margin(12)
                : new PDEmpty(title, text, glyph, role, action?.Invoke());
            if (loading && state.Content is FrameworkElement indicator)
                indicator.HorizontalAlignment = HorizontalAlignment.Center;
        }
        state.Visibility = Visibility.Visible;
    }

    private void UpdateList(IReadOnlyList<NoticeEntry> entries, Guid? requested)
    {
        list.Fill(entries, requested, close: feed.OpenRequested && feed.OpenId is null);
        if (!feed.OpenRequested || feed.OpenId is null || requested is not null && list.OpenId == requested)
            feed.SetOpen(list.OpenId);
    }

    /// <summary>The words in the window's own search field are others now.</summary>
    public void SearchChanged() => Draw();

    public void DaysChanged()
    {
        var count = days();
        try { retention.Text = app.Retention(count); }
        catch (Exception) { retention.Text = NoticeDaysWords.Retention(count); }
    }

    private void Invoke(Guid id, NoticeButton button, NoticeMenuItem? choice)
    {
        if (feed.Loaded.Entries.FirstOrDefault(entry => entry.Id == id) is { } entry)
            NoticeViewRules.Invoke(app.Live, entry, button, choice);
        Draw();
        feed.Reload();
    }

    private void Reload()
    {
        try { app.Reload(); }
        catch (Exception) { }
        feed.Reload();
    }

    private async void Clear()
    {
        var scope = shows is null ? "." : ", also what this list does not show.";
        if (PDWindow.Ask(Window.GetWindow(this), "Clear notification history?",
            "This deletes the notification history kept on this PC" + scope, "Clear History", danger: true))
            await feed.Clear();
    }

    internal bool CloseCard() => list.CloseCard();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            e.Handled = search.Focus();
        else if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Escape && !e.IsRepeat && CloseCard())
            e.Handled = true;
    }
}

public sealed class NoticeHistoryWindow : PDWindow
{
    public NoticeHistoryWindow(NoticeHistoryPage page, string title = "Notification History") : base(title, page, 510, 680)
    {
        MinWidth = 400;
        MinHeight = 320;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                if (!e.IsRepeat && !page.CloseCard()) Close();
            }
            else if (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                Close();
            }
        };
    }
}
