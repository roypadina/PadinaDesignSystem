using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

internal sealed class NoticeHistoryList : ListBox
{
    private readonly NoticeHistoryApp app;
    private readonly Action<Guid?> opened;
    private readonly Action<Guid, NoticeButton, NoticeMenuItem?> invoke;
    private readonly Dictionary<Item, Container> realized = [];
    private Item[] items = [];
    private Dictionary<Guid, Item> entries = [];
    private Item[] cards = [];
    private Guid? open;
    internal ContextMenu? ActiveMenu { get; private set; }
    private Action? pendingRefill;
    private readonly Func<bool> mouseHeld;
    private readonly DispatcherTimer release = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(25) };
    private ScrollViewer? Scroll => GetTemplateChild("PART_ScrollViewer") as ScrollViewer;

    internal NoticeHistoryList(NoticeHistoryApp app, Action<Guid?> opened, Action<Guid, NoticeButton, NoticeMenuItem?> invoke, Func<bool>? mouseHeld = null)
    {
        (this.app, this.opened, this.invoke) = (app, opened, invoke);
        this.mouseHeld = mouseHeld ?? (() => (IsMouseOver || IsMouseCaptureWithin) &&
            (Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed ||
             Mouse.MiddleButton == MouseButtonState.Pressed || Mouse.XButton1 == MouseButtonState.Pressed ||
             Mouse.XButton2 == MouseButtonState.Pressed));
        this.Named("Notification history");
        IsTabStop = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Continue);
        this.Color(FocusVisualStyleProperty, "PD.Focus");
        var viewer = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ScrollViewer");
        viewer.SetValue(ScrollViewer.CanContentScrollProperty, true);
        viewer.SetValue(PaddingProperty, new Thickness(0, 0, 13, 0));
        viewer.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        viewer.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        viewer.SetValue(IsTabStopProperty, false);
        viewer.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        Template = new ControlTemplate(typeof(ListBox)) { VisualTree = viewer };
        ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        ScrollViewer.SetCanContentScroll(this, true);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0.25));
        release.Tick += (_, _) => ResumeRefill();
        Unloaded += (_, _) =>
        {
            pendingRefill = null;
            release.Stop();
            if (ActiveMenu is not null) ActiveMenu.IsOpen = false;
        };
    }

    internal bool WaitForInteraction(Action refresh)
    {
        if (ActiveMenu is null && !mouseHeld())
        {
            pendingRefill = null;
            release.Stop();
            return false;
        }
        pendingRefill = refresh;
        if (ActiveMenu is null) release.Start();
        return true;
    }

    private void ResumeRefill()
    {
        if (pendingRefill is not null && mouseHeld())
        {
            release.Start();
            return;
        }
        var refresh = pendingRefill;
        pendingRefill = null;
        release.Stop();
        refresh?.Invoke();
    }

    internal Guid? OpenId => open;

    internal void Fill(IReadOnlyList<NoticeEntry> source, Guid? requestedOpen, bool close = false)
    {
        var selected = (SelectedItem as Item)?.Id;
        var focus = realized.Values.FirstOrDefault(item => item.IsKeyboardFocusWithin);
        var focusId = focus?.Item?.Id;
        var button = focus?.Card?.FocusedButton();
        var hadFocus = IsKeyboardFocusWithin;
        var visible = Visible();
        var before = cards.Select(item => item.Id!.Value).ToArray();
        var after = source.Select(entry => entry.Id).ToArray();
        var selection = NoticeViewRules.Refill(before, after, selected, open);
        var external = requestedOpen is { } id && after.Contains(id);
        var refreshOpen = external ? requestedOpen : close ? null : selection.Open;
        SetOpen(refreshOpen, redraw: false);

        var headings = items.Where(item => item.Id is null).ToDictionary(item => item.Day);
        var next = new List<Item>(source.Count);
        var nextCards = new List<Item>(source.Count);
        var nextEntries = new Dictionary<Guid, Item>(source.Count);
        DateTime? previous = null;
        var today = DateTime.Today;
        foreach (var entry in source)
        {
            var day = NoticeViewRules.Day(entry.LastShown ?? entry.Steps.FirstOrDefault()?.At ?? DateTimeOffset.MinValue);
            if (day != previous)
            {
                if (!headings.TryGetValue(day, out var heading)) heading = new Item(day);
                heading.Heading = NoticeViewRules.DayName(day, today);
                next.Add(heading);
                previous = day;
            }
            if (!entries.TryGetValue(entry.Id, out var item)) item = new Item(day, entry);
            item.Entry = entry;
            next.Add(item);
            nextCards.Add(item);
            nextEntries.Add(entry.Id, item);
        }

        entries = nextEntries;
        cards = [.. nextCards];
        if (!next.SequenceEqual(items)) ItemsSource = items = [.. next];
        var target = external ? requestedOpen : selection.Selected;
        SelectedItem = target is { } wanted ? entries.GetValueOrDefault(wanted) : null;
        foreach (var container in realized.Values.ToArray()) container.Paint();
        if (external && SelectedItem is Item opening)
        {
            MoveTo(opening);
            return;
        }
        var anchor = visible.FirstOrDefault(position => position.Item?.Id is { } visibleId && entries.ContainsKey(visibleId));
        if (anchor.Item is { } keep) Restore(keep, anchor.Top);
        if (hadFocus)
        {
            var focused = focusId is { } from ? entries.GetValueOrDefault(from) : null;
            if (focused is not null && realized.TryGetValue(focused, out var container))
            {
                if (button is null || container.Card?.FocusButton(button.Value) != true) FocusList();
            }
            else
            {
                if (anchor.Item is null && SelectedItem is Item nextFocus) ScrollIntoView(nextFocus);
                FocusList();
            }
            if (anchor.Item is { } restore) Restore(restore, anchor.Top);
        }
    }

    internal bool CloseCard()
    {
        if (open is null) return false;
        if (IsKeyboardFocusWithin && Keyboard.FocusedElement != this) FocusList();
        SetOpen(null);
        return true;
    }

    internal void Toggle(Guid id)
    {
        if (!entries.TryGetValue(id, out var item)) return;
        SelectedItem = item;
        FocusList();
        SetOpen(id == open ? null : id);
    }

    private void SetOpen(Guid? value, bool redraw = true)
    {
        var old = open;
        open = value;
        if (old == value) return;
        if (redraw) opened(value);
        Change(old, ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
        Change(value, ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);

        void Change(Guid? id, ExpandCollapseState before, ExpandCollapseState after)
        {
            if (id is not { } key || !entries.TryGetValue(key, out var item) || !realized.TryGetValue(item, out var container)) return;
            if (redraw) container.Paint();
            if (UIElementAutomationPeer.FromElement(container)?.EventsSource is ItemPeer peer && peer.IsFor(item))
                peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, after);
        }
    }

    internal void Invoke(Guid id, NoticeButton button, NoticeMenuItem? choice = null) => invoke(id, button, choice);

    internal bool OpenMenu(FrameworkElement from, IEnumerable<PDMenuEntry> actions, PlacementMode placement)
    {
        var options = actions.ToArray();
        if (options.Length == 0) return false;
        var popup = PDMenu.Make(options);
        var window = Window.GetWindow(from);
        void Away(object? sender, EventArgs args) => popup.IsOpen = false;
        if (window is not null) window.Deactivated += Away;
        popup.Closed += (_, _) =>
        {
            if (window is not null) window.Deactivated -= Away;
            // The menu command runs before a retained refill can replace its card.
            Dispatcher.InvokeAsync(() =>
            {
                if (ActiveMenu != popup) return;
                ActiveMenu = null;
                ResumeRefill();
            }, DispatcherPriority.Background);
        };
        popup.PlacementTarget = from;
        popup.Placement = placement;
        release.Stop();
        ActiveMenu = popup;
        popup.IsOpen = true;
        return true;
    }

    protected override DependencyObject GetContainerForItemOverride() => new Container(this);

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        var container = (Container)element;
        container.Item = (Item)item;
        realized[(Item)item] = container;
        container.Paint();
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        var container = (Container)element;
        realized.Remove((Item)item);
        container.Item = null;
        container.Paint();
        base.ClearContainerForItemOverride(element, item);
    }

    private void FocusList() => Focus();

    private void MoveTo(Item item)
    {
        SelectedItem = item;
        // A refill resets the generator. Lay it out before asking it to realize an item.
        UpdateLayout();
        ScrollIntoView(item);
        UpdateLayout();
        FocusList();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (e.NewFocus == this && SelectedItem is null && cards.Length > 0)
            SelectedItem = Visible().FirstOrDefault().Item ?? cards[0];
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (cards.Length == 0 || e.Handled) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var selected = SelectedItem as Item;
        if (key == Key.Apps && Keyboard.Modifiers == ModifierKeys.None || key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)
        {
            e.Handled = OpenKeyboardMenu();
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.None) return;
        var index = Array.IndexOf(cards, selected);
        if (key is Key.Space or Key.Enter)
        {
            if (Keyboard.FocusedElement is ButtonBase) return;
            if (!e.IsRepeat) Toggle(cards[Math.Max(0, index)].Id!.Value);
        }
        else if (key is Key.PageUp or Key.PageDown)
        {
            var down = key == Key.PageDown;
            var edge = AtEdge(down);
            if (edge == selected && Scroll is { } scroll)
            {
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + (down ? scroll.ViewportHeight : -scroll.ViewportHeight));
                UpdateLayout();
                edge = AtEdge(down);
            }
            if (edge is not null) MoveTo(edge);
        }
        else
        {
            var next = key switch
            {
                Key.Up => index < 0 ? cards.Length - 1 : Math.Max(0, index - 1),
                Key.Down => Math.Min(cards.Length - 1, index + 1),
                Key.Home => 0,
                Key.End => cards.Length - 1,
                _ => -1
            };
            if (next < 0) return;
            MoveTo(cards[next]);
        }
        e.Handled = true;
    }

    internal bool OpenKeyboardMenu()
    {
        var focused = realized.Values.FirstOrDefault(container => container.IsKeyboardFocusWithin)?.Item;
        if ((focused ?? SelectedItem as Item) is not { } item) return false;
        ScrollIntoView(item);
        UpdateLayout();
        return realized.GetValueOrDefault(item)?.Card?.Context(PlacementMode.Bottom) == true;
    }

    private Item? AtEdge(bool bottom)
    {
        var visible = Visible();
        return (bottom ? visible.LastOrDefault() : visible.FirstOrDefault()).Item;
    }

    private List<(Item? Item, double Top)> Visible()
    {
        var pictures = new List<(Item? Item, double Top)>();
        if (Scroll is not { } scroll) return pictures;
        foreach (var (item, container) in realized)
        {
            if (item.Id is null || Top(container, scroll) is not { } top) continue;
            if (InView(container, scroll, top)) pictures.Add((item, top));
        }
        pictures.Sort((left, right) => left.Top.CompareTo(right.Top));
        return pictures;
    }

    private static bool InView(Container container, ScrollViewer scroll, double top) =>
        top + container.ActualHeight > 0 && top < scroll.ViewportHeight;

    private static double? Top(Container container, ScrollViewer scroll) => container.IsArrangeValid && scroll.IsAncestorOf(container)
        ? container.TransformToAncestor(scroll).Transform(new Point()).Y : null;

    private void Restore(Item anchor, double top)
    {
        if (Scroll is not { } scroll || !IsVisible) return;
        UpdateLayout();
        if (!realized.ContainsKey(anchor))
        {
            ScrollIntoView(anchor);
            UpdateLayout();
        }
        if (realized.TryGetValue(anchor, out var container) && Top(container, scroll) is { } now && Math.Abs(now - top) > 0.1)
        {
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + now - top);
            UpdateLayout();
        }
    }

    private sealed class Item(DateTime day, NoticeEntry? entry = null)
    {
        internal DateTime Day { get; } = day;
        internal Guid? Id { get; } = entry?.Id;
        internal NoticeEntry? Entry { get; set; } = entry;
        internal string Heading { get; set; } = "";
    }

    private sealed class Container : ListBoxItem
    {
        private readonly NoticeHistoryList list;
        internal Item? Item { get; set; }
        internal NoticeCard? Card { get; private set; }

        internal Container(NoticeHistoryList list)
        {
            this.list = list;
            Template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
            FocusVisualStyle = null;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Continue);
            IsTabStop = false;
            AddHandler(MouseRightButtonUpEvent, new MouseButtonEventHandler((_, e) =>
            {
                if (Card?.Context(PlacementMode.MousePoint) == true) e.Handled = true;
            }));
        }

        internal void Paint()
        {
            Card = Item?.Entry is { } entry ? new NoticeCard(entry, list.app, list, list.open == entry.Id, IsSelected) : null;
            Content = Card?.Row ?? (UIElement?)(Item is { } group ? new PDHeading(group.Heading) : null);
            Margin = new Thickness(0, 0, 0, 6);
            (Focusable, IsHitTestVisible) = (Card is not null, Card is not null);
            if (UIElementAutomationPeer.FromElement(this)?.EventsSource is ItemPeer peer && peer.IsFor(Item))
                peer.InvalidatePeer();
        }

        protected override void OnSelected(RoutedEventArgs e)
        {
            base.OnSelected(e);
            if (Card is not null) Card.Row.Selected = true;
        }

        protected override void OnUnselected(RoutedEventArgs e)
        {
            base.OnUnselected(e);
            if (Card is not null) Card.Row.Selected = false;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this);

    private sealed class ListPeer(NoticeHistoryList list) : ListBoxAutomationPeer(list)
    {
        protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => new ItemPeer((Item)item, this, list);
    }

    private sealed class ItemPeer(Item item, ListPeer parent, NoticeHistoryList list)
        : ListBoxItemAutomationPeer(item, parent), IExpandCollapseProvider
    {
        protected override string GetNameCore()
        {
            if (item.Entry is not { } entry) return item.Heading;
            if (list.realized.TryGetValue(item, out var container) && container.Card is { } card &&
                list.Scroll is { } scroll && Top(container, scroll) is { } top && InView(container, scroll, top))
                return card.Spoken;
            return entry.Spoken(false);
        }
        protected override List<AutomationPeer>? GetChildrenCore() => list.realized.GetValueOrDefault(item)?.Card?.Children();
        protected override AutomationControlType GetAutomationControlTypeCore() =>
            item.Id is null ? AutomationControlType.Text : AutomationControlType.ListItem;
        protected override AutomationHeadingLevel GetHeadingLevelCore() =>
            item.Id is null ? AutomationHeadingLevel.Level2 : AutomationHeadingLevel.None;
        public override object? GetPattern(PatternInterface pattern) => pattern switch
        {
            PatternInterface.ExpandCollapse => item.Id is null ? null : this,
            PatternInterface.SelectionItem when item.Id is null => null,
            _ => base.GetPattern(pattern)
        };

        internal bool IsFor(Item? other) => ReferenceEquals(item, other);

        public ExpandCollapseState ExpandCollapseState => list.open == item.Id ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        public void Expand() => Change(true);
        public void Collapse() => Change(false);

        private void Change(bool expand)
        {
            if (item.Id is not { } id || !ReferenceEquals(list.entries.GetValueOrDefault(id), item))
                throw new ElementNotAvailableException();
            list.SetOpen(expand ? id : list.open == id ? null : list.open);
        }
    }
}
