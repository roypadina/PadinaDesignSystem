using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PadinaDesign;

/// <summary>The header's sentence, worded the same in every app.</summary>
public static class PDSentence
{
    /// <summary>"3 of 8 need you", "Nothing needs you", "Nothing open".</summary>
    public static string NeedsYou(int needs, int open) =>
        open == 0 ? "Nothing open" : needs == 0 ? "Nothing needs you" : $"{needs} of {open} {(needs == 1 ? "needs" : "need")} you";
}

/// <summary>
/// The top of a panel: the ring around the app's icon, one sentence, what the ring's colours mean, how fresh it is. In a <see cref="PDPanelList"/> it
/// shrinks to one line as the list scrolls: its height follows the scroll, so nothing jumps and there is no animation to reduce.
/// </summary>
public sealed class PDHeader : Border
{
    internal const double Small = 48;
    private readonly FrameworkElement _all, _line;
    private double _scrolled;

    /// <summary>Its height with everything in it, once measured.</summary>
    internal double Full { get; private set; } = Small;

    /// <summary>How far the list under it is scrolled.</summary>
    internal double Scrolled
    {
        set
        {
            if (Math.Min(value, Full - Small) == Math.Min(_scrolled, Full - Small)) { _scrolled = value; return; }
            _scrolled = value;
            InvalidateMeasure();
        }
    }

    /// <param name="status">"Connected · 3 topics".</param>
    /// <param name="problem">The status is about something that does not work.</param>
    /// <param name="refresh">What a click on the status does; <paramref name="refreshTip"/> says it.</param>
    /// <param name="more">The menu of the "…" button at the right.</param>
    /// <param name="tip">More about the sentence, when it is pointed at.</param>
    public PDHeader(string sentence, IReadOnlyList<PDCount>? counts = null, string status = "", bool problem = false, Action? refresh = null, string refreshTip = "", Func<IEnumerable<PDMenuEntry?>>? more = null, string tip = "")
    {
        counts ??= [];
        SetResourceReference(BackgroundProperty, PDColor.Hero);
        ClipToBounds = true;
        var words = PD.V(2, PD.Text(PDLook.AppName, PDFont.BodyStrong, PDColor.Accent), PD.Text(sentence, PDFont.Sentence, lines: 2).Heading(1).Tip(tip));
        words.VerticalAlignment = VerticalAlignment.Center;
        var legend = PDRing.Colored(counts);
        if (legend.Count > 0)
            words.Children.Add(new PDFlow(12, [.. legend.Select(c => PD.H(6,
                new Ellipse { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center }.Color(Shape.FillProperty, PDColor.RoleCircle(c.Role)),
                PD.Text($"{c.Count} {c.Words}", PDFont.Meta)))]));
        if (status.Length > 0)
        {
            var ink = problem ? PDColor.RoleInk(PDRole.Fix) : PDColor.SecondaryInk;
            var line = PD.H(7, refresh is null && !problem ? null : PD.Icon(problem ? PDGlyph.Warning : PDGlyph.Refresh, 12, problem ? ink : PDColor.Accent), PD.Text(status, problem ? PDFont.BodyStrong with { Size = 13 } : PDFont.Meta, ink));
            if (refresh is null) words.Children.Add(line);
            else
            {
                var b = new Button { Content = line, Padding = new Thickness(5, 1, 7, 2), Margin = new Thickness(-5, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                b.SetResourceReference(StyleProperty, "PD.OnHero");
                b.Click += (_, _) => refresh();
                words.Children.Add(b.Tip(refreshTip).Named(status, refreshTip));
            }
        }
        var menu = more is null ? null : PDMenu.Button(more, "More", PDButtonKind.OnHero);
        if (menu is not null)
        {
            (menu.VerticalAlignment, menu.HorizontalAlignment) = (VerticalAlignment.Top, HorizontalAlignment.Right);
            menu.Margin = new Thickness(0, 9, 12, 0);  // where it is in both sizes
            var dots = PD.Icon(PDGlyph.More, 9.5, PDColor.Accent);
            dots.FontWeight = FontWeights.Bold;
            menu.Content = new Grid { Children = { new Ellipse { Width = 17, Height = 17, StrokeThickness = 1.5 }.Color(Shape.StrokeProperty, PDColor.Accent), dots } };
        }
        _all = PD.Fill(words, left: new PDRing(counts, 86) { VerticalAlignment = VerticalAlignment.Center }.Margin(0, 0, 16)).Margin(18, 11, menu is null ? 12 : 12 + menu.Width, 12);
        FrameworkElement? fresh = status.Length == 0 || refresh is null && !problem ? null : refresh is null ? PD.Icon(PDGlyph.Warning, 13, PDColor.RoleInk(PDRole.Fix)).Tip(status)
            : PDButton.OnlyIcon(problem ? PDGlyph.Warning : PDGlyph.Refresh, refreshTip.Length > 0 ? $"{status}. {refreshTip}" : status, refresh, PDButtonKind.OnHero, 13).Named(status, refreshTip);
        _line = PD.Fill(PD.Text(sentence, PDFont.Headline with { Size = 16 }).Heading(1).Margin(11, 0, 8, 1), left: new PDRing(counts, 32) { VerticalAlignment = VerticalAlignment.Center }, right: fresh)
            .Margin(14, 0, menu is null ? 12 : 14 + menu.Width);
        (_line.Height, _line.VerticalAlignment, _line.Visibility) = (Small, VerticalAlignment.Top, Visibility.Collapsed);
        var both = new Grid { Children = { _all, _line } };
        if (menu is not null) both.Children.Add(menu);
        Child = both;
    }

    protected override Size MeasureOverride(Size room)
    {
        var size = base.MeasureOverride(new Size(room.Width, double.PositiveInfinity));
        Full = Math.Max(size.Height, Small);
        double range = Full - Small, gone = Math.Clamp(_scrolled, 0, range);
        var small = range > 0 && gone > range * 0.6;
        // Hidden, not collapsed: its height is still what the list scrolls by.
        (_all.Visibility, _line.Visibility) = small ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        _all.Opacity = range > 0 ? 1 - gone / range * 1.4 : 1;
        return new Size(size.Width, Full - gone);
    }

    protected override Size ArrangeOverride(Size size)
    {
        base.ArrangeOverride(new Size(size.Width, Math.Max(size.Height, Full)));
        return size;
    }
}

/// <summary>
/// A panel's list under its header, and what sits between them (chips, banners): the header shrinks as the list scrolls. The list keeps its room, so it never
/// moves by itself, and a row the arrow keys reach is never under the header.
/// </summary>
public sealed class PDPanelList : Panel
{
    private readonly Border _bar = new(), _room;
    private readonly PDScroll _scroll;
    private PDHeader? _header;

    public PDPanelList(FrameworkElement list)
    {
        _room = new Border { Margin = list.Margin };
        list.Margin = default;
        _room.Child = list;
        _scroll = new PDScroll(_room);
        _scroll.ScrollChanged += (_, _) => { if (_header is not null) _header.Scrolled = _scroll.VerticalOffset; };
        ClipToBounds = true;
        Children.Add(_bar);
        Children.Add(_scroll);
    }

    /// <summary>A new one for new words: it keeps the size it has.</summary>
    public PDHeader Header
    {
        set
        {
            if (_header is not null) Children.Remove(_header);
            _header = value;
            _header.Scrolled = _scroll.VerticalOffset;
            SetZIndex(_header, 1);
            Children.Insert(0, _header);
        }
    }

    /// <summary>Chips and banners: they stay while the list scrolls.</summary>
    public UIElement? Bar { set => _bar.Child = value; }

    /// <summary>How far the list is scrolled. 0 after another filter was chosen: its list starts at the top.</summary>
    public double Offset { get => _scroll.VerticalOffset; set => _scroll.ScrollToVerticalOffset(value); }

    private double Top => (_header is null ? 0 : PDHeader.Small) + _bar.DesiredSize.Height;

    protected override Size MeasureOverride(Size room)
    {
        var free = new Size(room.Width, double.PositiveInfinity);
        _header?.Measure(free);
        _bar.Measure(free);
        // The scrolled part starts under the small header; what the full one is higher is empty room at its top.
        var over = (_header?.Full ?? 0) - (_header is null ? 0 : PDHeader.Small);
        if (_room.Padding.Top != over) _room.Padding = new Thickness(0, over, 0, 0);
        _scroll.Measure(new Size(room.Width, Math.Max(0, room.Height - Top)));
        return new Size(Math.Max(_header?.DesiredSize.Width ?? 0, _scroll.DesiredSize.Width), Top + _scroll.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var header = _header?.DesiredSize.Height ?? 0;
        _header?.Arrange(new Rect(0, 0, size.Width, header));
        _bar.Arrange(new Rect(0, header, size.Width, _bar.DesiredSize.Height));
        _scroll.Arrange(new Rect(0, Top, size.Width, Math.Max(0, size.Height - Top)));
        // The scroll bar starts under the header too, whatever its height.
        if (_scroll.Template?.FindName("PART_VerticalScrollBar", _scroll) is FrameworkElement strip)
        {
            var top = _header is null ? 0 : header - PDHeader.Small;
            if (strip.Margin.Top != top) strip.Margin = new Thickness(strip.Margin.Left, top, strip.Margin.Right, strip.Margin.Bottom);
        }
        return size;
    }
}

/// <summary>The header of a main window, in its title bar's row (<see cref="PDWindow.Bar"/>): a small ring, one sentence, and the window's sections as chips at the right.</summary>
public sealed class PDWindowBar : Border
{
    /// <summary>For a window without a state of its own, like Settings: its title alone, no ring.</summary>
    public static PDWindowBar Plain(string title, params UIElement[] trailing)
    {
        var bar = new PDWindowBar(title, null, "", trailing);
        ((DockPanel)bar.Child).Children.OfType<PDRing>().First().Visibility = Visibility.Collapsed;
        return bar;
    }

    public PDWindowBar(string sentence, IReadOnlyList<PDCount>? counts = null, string tip = "", params UIElement[] trailing)
    {
        Padding = new Thickness(12, 0, 12, 0);
        Height = 50;
        // Only what can be clicked takes the mouse: the rest drags the window.
        var chips = PD.H(7, trailing);
        chips.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(chips, true);
        Child = PD.Fill(PD.Text(sentence, PDFont.Headline with { Size = 17 }).Heading(1).Margin(12, 0, 12), left: new PDRing(counts ?? [], 34) { VerticalAlignment = VerticalAlignment.Center }.Tip(tip), right: chips);
    }
}

/// <summary>A filter chip, count first: an accent outline when chosen, a dot when it is not and something in it is new.</summary>
public sealed class PDChip : Button
{
    public PDChip(string title, Action click, string tip, int? count = null, bool chosen = false, bool chevron = false, bool isNew = false)
    {
        SetResourceReference(StyleProperty, "PD.Bare");
        var text = count is { } n ? $"{n} {title}" : title;
        var box = PD.Box(PD.Fill(PD.Text(text, chosen ? PDFont.SmallStrong with { Size = 13 } : PDFont.Meta, count == 0 && !chosen ? PDColor.SecondaryInk : PDColor.Ink),
            right: chevron ? PD.Icon(PDGlyph.Down, 10, PDColor.SecondaryInk).Margin(7) : null), PDColor.Soft, PDRadius.Chip, 10, 0);
        box.Height = 30;
        box.BorderThickness = new Thickness(2);
        if (chosen) box.SetResourceReference(Border.BorderBrushProperty, PDColor.Accent);
        else box.BorderBrush = Brushes.Transparent;
        MouseEnter += (_, _) => box.SetResourceReference(Border.BackgroundProperty, PDColor.SoftHover);
        MouseLeave += (_, _) => box.SetResourceReference(Border.BackgroundProperty, PDColor.Soft);
        var dot = new Ellipse { Width = 11, Height = 11, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -3, -3, 0) };
        Content = isNew && !chosen ? new Grid { Children = { box, dot.Color(Shape.FillProperty, PDColor.Accent).Color(Shape.StrokeProperty, PDColor.Window) } } : box;
        Click += (_, _) => click();
        this.Tip(tip).Named(text + (isNew ? ", something new" : "") + (chosen ? ", chosen" : ""), tip);
    }
}

/// <summary>A problem in words with its way out: a pale strip over the list.</summary>
public sealed class PDBanner : Border
{
    public PDBanner(string text, string glyph = PDGlyph.Warning, PDRole role = PDRole.Fix, UIElement? action = null)
    {
        var words = PD.Text(text, PDFont.BodyStrong with { Size = 13 }, PDColor.RoleInk(role), wrap: true);
        Child = PD.Fill(words, left: PD.Icon(glyph, 14, PDColor.RoleInk(role)).Margin(0, 0, 10), right: action is null ? null : new Border { Child = action, Margin = new Thickness(10, 0, 0, 0) });
        Padding = new Thickness(12, 6, 7, 7);
        MinHeight = 40;
        CornerRadius = new CornerRadius(PDRadius.Group);
        SetResourceReference(BackgroundProperty, PDColor.RolePill(role));
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
    }
}

/// <summary>A list section's heading, and a quiet action at its right ("Mark Read").</summary>
public sealed class PDHeading : DockPanel
{
    public PDHeading(string title, UIElement? action = null)
    {
        Margin = new Thickness(5, 8, 2, 2);
        MinHeight = 24;
        if (action is not null)
        {
            SetDock(action, Dock.Right);
            Children.Add(action);
        }
        Children.Add(PD.Text(title, PDFont.BodyStrong).Heading(2));
    }
}

/// <summary>Nothing to list: a big sign, one friendly line, what comes next and, when there is one, the way there.</summary>
public sealed class PDEmpty : ContentControl
{
    public PDEmpty(string title, string text = "", string glyph = PDGlyph.Check, PDRole role = PDRole.Ready, UIElement? action = null)
    {
        Focusable = false;
        TextBlock Middle(TextBlock t)
        {
            t.TextAlignment = TextAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }
        var stack = PD.V(6, new PDSign(role, glyph, 56) { HorizontalAlignment = HorizontalAlignment.Center }.Margin(0, 0, 0, 6),
            Middle(PD.Text(title, PDFont.Headline, wrap: true)).Heading(2), text.Length > 0 ? Middle(PD.Text(text, PDFont.Body, PDColor.SecondaryInk, wrap: true)) : null,
            action is null ? null : new Border { Child = action, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) });
        stack.MaxWidth = 330;
        stack.HorizontalAlignment = HorizontalAlignment.Center;
        Content = stack;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        Padding = new Thickness(0);
        Margin = new Thickness(16, 32, 16, 32);
    }
}

/// <summary>What was just done, with the way back, for ten seconds: in the place of a panel's footer.</summary>
public sealed class PDUndo : DockPanel
{
    public PDUndo(string text, string tip, Action undo)
    {
        var b = new PDButton("Undo", undo, tip + " (Ctrl+Z)", PDButtonKind.Tinted, small: true, glyph: PDGlyph.Undo);
        SetDock(b, Dock.Right);
        Children.Add(b);
        var words = PD.Text(text, PDFont.Body);
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        Children.Add(words.Margin(4, 0, 12));
    }
}

/// <summary>One quiet line that opens a list of slim rows: "3 allowed", with its role's circle at the left and the arrow at the right.</summary>
public sealed class PDFold : StackPanel
{
    public PDFold(string title, IEnumerable<UIElement> rows, bool open = false, PDRole role = PDRole.Waiting, string? glyph = null, bool isNew = false, Action<bool>? toggled = null)
    {
        var list = PD.V(6, [.. rows]);
        list.Margin = new Thickness(0, 6, 0, 0);
        var chevron = PD.Icon(PDGlyph.Down, 11, PDColor.SecondaryInk);
        var circle = new Border { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var b = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 12, 7), Content = PD.Fill(PD.Text(title, PDFont.BodyStrong, PDColor.RoleInk(role)), left: glyph is null ? null : circle, right: chevron) };
        b.SetResourceReference(StyleProperty, "PD.Plain");
        void Show()
        {
            list.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = open ? PDGlyph.Up : PDGlyph.Down;
            if (glyph is not null) circle.Child = new PDSign(role, glyph, 24, isNew && !open);
            b.Named(title + (isNew && !open ? ", something new" : ""), open ? "Expanded" : "Collapsed");
        }
        b.Click += (_, _) => { open = !open; Show(); toggled?.Invoke(open); };
        Show();
        Children.Add(b);
        Children.Add(list);
    }
}

/// <summary>A long list that scrolls: while there is a scroll bar, its strip at the right stays free of content.</summary>
public sealed class PDScroll : ScrollViewer
{
    public PDScroll(FrameworkElement content)
    {
        (Content, VerticalScrollBarVisibility, Focusable) = (content, ScrollBarVisibility.Auto, false);
        var margin = content.Margin;
        // The bar lies over the content. Narrower content is never lower, so a bar that came does not go again because of this.
        LayoutUpdated += (_, _) =>
        {
            var right = Math.Max(margin.Right, ComputedVerticalScrollBarVisibility == Visibility.Visible ? 14 : 0);
            if (content.Margin.Right != right) content.Margin = new Thickness(margin.Left, margin.Top, right, margin.Bottom);
        };
    }
}

/// <summary>
/// An item on its card: its sign, the title, "kind · where · when", then pills and buttons. A click opens it in place: <see cref="Details"/> is what shows then.
/// Everything but the title is optional. In a <see cref="PDRows"/> it can be reached with the arrow keys and selected.
/// </summary>
public sealed class PDRow : Border
{
    /// <summary>What a click does, when the app opens the item itself (<see cref="Details"/> is simpler).</summary>
    public Action? Toggle { get; init; }
    public Func<IEnumerable<PDMenuEntry?>>? Menu { get; init; }
    /// <summary>Which item it is, for a <see cref="PDRows"/>: the same in the next list with the same item.</summary>
    public object? Key { get; init; }
    /// <summary>What a click opens under the row, made when it opens: a <see cref="PDDetails"/>.</summary>
    public Func<UIElement>? Details { get; init; }
    /// <summary>The details opened or closed: for a button that is in them too, and so goes from the closed row.</summary>
    public Action<bool>? Opened { get; init; }
    /// <summary>Opens the item itself, in its window or a browser: a double click, and Enter in a <see cref="PDRows"/>.</summary>
    public Action? Launch { get; init; }

    internal PDRows? List;
    private readonly PDStack _words;
    private UIElement? _details;
    private bool _selected;
    private int _clicks;

    /// <param name="over">A line over the title (where it is from), with <paramref name="when"/> at its right.</param>
    /// <param name="line">Under the title: runs, the kind first in its mark's colour (<see cref="PD.Runs"/>), or the message itself.</param>
    /// <param name="status">Pills.</param>
    /// <param name="actions">Buttons; the last ones may sit at the right (<paramref name="trailing"/>).</param>
    /// <param name="details">The open part, already open.</param>
    /// <param name="hover">In the place of <paramref name="when"/> while the pointer is on the row: a small button that is also in its menu or on a key.</param>
    public PDRow(PDSign? sign, string title, bool strong = true, string over = "", string when = "", bool isNew = false, UIElement? line = null, IEnumerable<UIElement>? status = null,
        IEnumerable<UIElement>? actions = null, UIElement? trailing = null, UIElement? details = null, int titleLines = 1, UIElement? hover = null)
    {
        CornerRadius = new CornerRadius(PDRadius.Card);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(12, 7, 10, 8);
        SetResourceReference(BackgroundProperty, PDColor.Surface);
        SetResourceReference(BorderBrushProperty, PDColor.Stroke);

        var top = PD.V(1);
        var name = PD.Said(title, strong ? PDFont.Title : PDFont.TitleCalm, lines: titleLines);
        if (title.Length == 0) name.Visibility = Visibility.Collapsed;  // the line below says it all
        var timed = when.Length > 0 || hover is not null;
        var age = PD.Text(when, PDFont.Meta, PDColor.SecondaryInk);
        FrameworkElement time = age;
        if (hover is not null)
        {
            // Hidden, it keeps its room: the title does not move under the pointer. Higher than the line, it must not push it either.
            var spot = new Border { Child = hover, Margin = new Thickness(0, -6, 0, -6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden };
            age.HorizontalAlignment = HorizontalAlignment.Right;
            time = new Grid { Children = { age, spot } };
            void Point(bool on) => (age.Visibility, spot.Visibility) = on ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Hidden);
            MouseEnter += (_, _) => Point(true);
            MouseLeave += (_, _) => Point(false);
        }
        if (over.Length == 0 && timed) top.Children.Add(PD.Fill(name, right: time.Margin(10)));
        else if (over.Length > 0)
        {
            var dot = isNew ? new Ellipse { Width = 8, Height = 8, Margin = new Thickness(8, 1, 2, 0), VerticalAlignment = VerticalAlignment.Center }.Color(Shape.FillProperty, PDColor.Accent) : null;
            top.Children.Add(PD.Fill(PD.Text(over, PDFont.Meta, PDColor.SecondaryInk), right: PD.H(0, time.Margin(10), dot)));
        }
        if (over.Length > 0 || !timed) top.Children.Add(name);
        if (line is not null) top.Children.Add(line);
        var words = _words = PD.V(5, top);
        var pills = status?.ToList() ?? [];
        if (pills.Count > 0) words.Children.Add(new PDFlow(6, [.. pills]));
        if (details is not null) words.Children.Add(details);
        var buttons = actions?.ToList() ?? [];
        if (buttons.Count > 0 || trailing is not null) words.Children.Add(PD.Fill(new PDFlow(6, [.. buttons]) { VerticalAlignment = VerticalAlignment.Center }, right: trailing));
        words.VerticalAlignment = VerticalAlignment.Center;  // one line alone: level with the sign
        Child = sign is null ? words : PD.Fill(words, left: new Border { Child = sign, Margin = new Thickness(0, 2, 11, 0) });

        FocusVisualStyle = null;  // the accent's outline shows where the keys are
        MouseLeftButtonDown += (_, e) => _clicks = e.ClickCount;
        MouseLeftButtonUp += (_, e) =>
        {
            if (List is null && Toggle is null && Details is null && Launch is null || e.OriginalSource is DependencyObject from && Inside(from)) return;
            e.Handled = true;
            // The first click of a double click opened the row already: it stays open.
            if (_clicks == 2 && Launch is not null) Launch();
            else if (List is not null) List.Choose(this, Keyboard.Modifiers);
            else Click();
        };
        MouseRightButtonUp += (_, e) =>
        {
            if (Menu is null) return;
            e.Handled = true;
            ShowMenu();
        };
        this.Named(string.Join(", ", new[] { isNew ? "New" : "", over, title, when }.Where(s => s.Length > 0)));
    }

    /// <summary>What a plain click does.</summary>
    internal void Click()
    {
        if (Details is not null) IsOpen = !IsOpen;
        else Toggle?.Invoke();
    }

    internal void ShowMenu(bool byKey = false)
    {
        if (Menu is null) return;
        List?.Point(this);
        var menu = PDMenu.Make(Menu());
        if (byKey) (menu.PlacementTarget, menu.Placement) = (this, System.Windows.Controls.Primitives.PlacementMode.Bottom);
        menu.IsOpen = true;
    }

    /// <summary>Its <see cref="Details"/> are shown.</summary>
    public bool IsOpen
    {
        get => _details is not null;
        set
        {
            if (value == IsOpen || Details is null) return;
            if (value) _words.Children.Add(_details = Details());
            else
            {
                _words.Children.Remove(_details);
                _details = null;
            }
            List?.Remember(this);
            Opened?.Invoke(value);
            if (UIElementAutomationPeer.FromElement(this) is { } peer)
                peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, value ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded, value ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
        }
    }

    /// <summary>The accent's outline: where the arrow keys are, or one of several that are selected.</summary>
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            BorderThickness = new Thickness(value ? 2 : 1);
            Padding = value ? new Thickness(11, 6, 9, 7) : new Thickness(12, 7, 10, 8);
            SetResourceReference(BorderBrushProperty, value ? PDColor.Accent : PDColor.Stroke);
        }
    }

    /// <summary>For the mouse a card is a plain box; screen readers get one item with its words, that opens.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(PDRow row) : FrameworkElementAutomationPeer(row), IInvokeProvider, IExpandCollapseProvider, ISelectionItemProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => nameof(PDRow);
        public override object? GetPattern(PatternInterface pattern) => pattern switch
        {
            PatternInterface.Invoke when (row.Launch ?? row.Toggle) is not null => this,
            PatternInterface.ExpandCollapse when row.Details is not null => this,
            PatternInterface.SelectionItem when row.List is not null => this,
            _ => base.GetPattern(pattern),
        };
        public void Invoke() => Later(() => (row.Launch ?? row.Toggle)?.Invoke());
        public ExpandCollapseState ExpandCollapseState => row.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        public void Expand() => Later(() => row.IsOpen = true);
        public void Collapse() => Later(() => row.IsOpen = false);
        public bool IsSelected => row.Selected;
        public IRawElementProviderSimple? SelectionContainer => row.List is { } list ? ProviderFromPeer(CreatePeerForElement(list)) : null;
        public void Select() => Later(() => row.List?.Select(row.Key!));
        public void AddToSelection() => Later(() => { if (!row.Selected) row.List?.Choose(row, ModifierKeys.Control); });
        public void RemoveFromSelection() => Later(() => { if (row.Selected) row.List?.Choose(row, ModifierKeys.Control); });
        private void Later(Action run) => row.Dispatcher.BeginInvoke(run);
    }

    // A click on a button or on words one can select is theirs.
    private bool Inside(DependencyObject? from)
    {
        for (; from is not null && from != this; from = from is Visual ? VisualTreeHelper.GetParent(from) : LogicalTreeHelper.GetParent(from))
            if (from is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase) return true;
        return false;
    }
}

/// <summary>A box in a card for its next step: one line and the button that does it.</summary>
public sealed class PDStepBox : Border
{
    public PDStepBox(string text, PDButton action) : this(PD.Text(text, PDFont.Body, wrap: true), action) { }

    /// <param name="words">"First: <b>check the code</b>" (<see cref="PD.Runs"/>).</param>
    public PDStepBox(UIElement words, PDButton action)
    {
        action.HorizontalAlignment = HorizontalAlignment.Left;
        Child = PD.V(8, words, action);
        Padding = new Thickness(12, 9, 12, 12);
        CornerRadius = new CornerRadius(PDRadius.Quote);
        SetResourceReference(BackgroundProperty, PDColor.Soft);
    }
}

/// <summary>A code to compare or type, big enough to read out loud.</summary>
public sealed class PDCode : Border
{
    public PDCode(string code, double size = 34)
    {
        var t = PD.Text(code, new PDFont(size, FontWeights.SemiBold, Mono: true));
        t.HorizontalAlignment = HorizontalAlignment.Center;
        Child = t;
        Padding = new Thickness(24, 12, 24, 14);
        CornerRadius = new CornerRadius(PDRadius.Group);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, PDColor.Soft);
        SetResourceReference(BorderBrushProperty, PDColor.Stroke);
    }
}

/// <summary>Words the user can select and copy; from outside, so in their own direction.</summary>
public sealed class PDSelectable : TextBox
{
    public PDSelectable(string text, PDFont font, string color = PDColor.Ink)
    {
        SetResourceReference(StyleProperty, "PD.Selectable");
        (Text, FontFamily, FontSize, FontWeight, FlowDirection) = (text, font.Family, font.Size, font.Weight, PD.Direction(text));
        SetResourceReference(ForegroundProperty, color);
    }
}

/// <summary>Runs something once after a while; a new call starts the time again.</summary>
public sealed class PDLater
{
    private readonly DispatcherTimer _timer;

    public PDLater(TimeSpan after, Action run)
    {
        _timer = new DispatcherTimer { Interval = after };
        _timer.Tick += (_, _) => { _timer.Stop(); run(); };
    }

    public void Start() { _timer.Stop(); _timer.Start(); }
    public void Stop() => _timer.Stop();
}
