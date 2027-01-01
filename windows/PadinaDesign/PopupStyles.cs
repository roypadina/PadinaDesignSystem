using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

[assembly: InternalsVisibleTo("Gallery")]
[assembly: InternalsVisibleTo("PadinaKit.Windows.Tests")]

namespace PadinaDesign;

/// <summary>The shape of a notification.</summary>
public enum PDPopupLook { Card, Capsule, Hairline, Island, Own }

public sealed partial class PDPopup
{
    /// <summary>A closed title or text is cut after this many lines; an open one is whole, up to <see cref="Whole"/> (a ceiling for a runaway text).</summary>
    internal const int ClosedLines = 2, Whole = 12;

    private static (FrameworkElement Content, TextBlock Announcement, Action<bool, bool>? Expand) MakeView(
        PDPopupContent content, bool expanded, Action close, Action<Action> answer, Action<FrameworkElement, IReadOnlyList<PDMenuEntry?>> openMenu, Action pin)
    {
        if (content.Look == PDPopupLook.Card)
        {
            var (card, heading) = Card(content, close, answer, openMenu);
            return (card, heading, null);
        }
        if (content.Look == PDPopupLook.Own)
        {
            // The words are there for a screen reader only.
            var heading = Heading(content.Title, content.Text, content.Role, 1);
            (heading.Height, heading.Opacity, heading.HorizontalAlignment, heading.MaxWidth) = (0, 0, HorizontalAlignment.Left, 1);
            var was = expanded;
            if (expanded) content.Opened?.Invoke(true);
            return (new Grid { Children = { heading, new Border { Child = content.Body } } }, heading, (open, _) =>
            {
                if (was == open) return;
                was = open;
                content.Opened?.Invoke(open);
            });
        }
        return Notice(content, expanded, close, answer, openMenu, pin);
    }

    private static void ReleaseElements(PDPopupContent content)
    {
        // The settings preview and the next popup, or a notification and what it says next, can use the same supplied elements.
        Detach(content.Sign);
        Detach(content.Pill);
        Detach(content.Line);
        if (content.Look is PDPopupLook.Card or PDPopupLook.Island or PDPopupLook.Own) Detach(content.Body);

        static void Detach(UIElement? element)
        {
            if (element is null) return;
            switch (LogicalTreeHelper.GetParent(element))
            {
                case Border border: border.Child = null; break;
                case PDStack stack: stack.Children.Remove(element); break;
            }
        }
    }

    private static (Border Card, TextBlock Heading) Card(PDPopupContent c, Action close, Action<Action> answer, Action<FrameworkElement, IReadOnlyList<PDMenuEntry?>> openMenu)
    {
        var heading = Heading(c.Title, c.Text, c.Role, Whole);
        var words = PD.V(2, heading, c.Body, c.Text.Length > 0 ? PD.Said(c.Text, PDFont.Body, lines: Whole) : null, c.Line, Code(c));
        AddNote(words, c.Note);

        var source = PD.Fill(PD.H(8, AppIcon(), PD.Text(PDLook.AppName, PDFont.Meta, PDColor.SecondaryInk), StatePill(c)),
            right: PD.H(6, More(c), CloseButton(close)));
        var body = PD.Fill(words, left: new Border { Child = c.Sign, Margin = new Thickness(0, 3, 13, 0) });
        var card = PD.Box(PD.V(0, source, body.Margin(0, 4), Actions(c, answer, openMenu)?.Margin(0, 12)), PDColor.Hero, 0);
        card.Padding = new Thickness(15, 9, 11, 14);
        card.UseLayoutRounding = true;
        if (c.Role is { } role)
        {
            card.BorderThickness = new Thickness(3, 0, 0, 0);
            card.Color(Border.BorderBrushProperty, PDColor.RoleCircle(role));
            card.Padding = new Thickness(12, 9, 11, 14);
        }
        return (card, heading);
    }

    private static (FrameworkElement, TextBlock, Action<bool, bool>?) Notice(
        PDPopupContent c, bool expanded, Action close, Action<Action> answer, Action<FrameworkElement, IReadOnlyList<PDMenuEntry?>> openMenu, Action pin)
    {
        const string Pin = "\uE718", Unpin = "\uE77A";
        var capsule = c.Look == PDPopupLook.Capsule;
        var plain = c.Look == PDPopupLook.Hairline;
        var heading = Heading(c.Title, c.Text, c.Role, Whole);
        // On a Capsule work that runs or failed is said at once, in the text's place.
        var doing = capsule && c.Progress is { Phase: not PDPopupPhase.Waiting } progress ? ProgressLine(progress, answer, openMenu) : null;
        if (doing is not null) doing.MinHeight = 0;
        var primary = capsule && doing is null ? c.Buttons.FirstOrDefault() : null;
        var actionRow = doing is null ? Actions(c, answer, openMenu, plain, skip: primary is null ? 0 : 1) : null;
        var pinButton = capsule ? NoticeIcon(Pin, "Keep open", pin) : null;
        if (c is { Look: PDPopupLook.Island, Body: { } own })
        {
            var top = PD.Fill(SourceTag(), right: PD.H(6, More(c), StatePill(c), NoticeIcon(PDGlyph.Close, "Close", close)));
            // Not drawn, but there: what a screen reader hears when the notification comes.
            heading.Height = 0;
            var island = Surface(PD.V(0, top, heading, new Border { Child = own }.Margin(0, 3, 5), actionRow?.Margin(0, 11)), island: true, radius: IslandRadius);
            island.Padding = new Thickness(16, 10, 11, 14);
            return (island, heading, null);
        }
        var source = PD.Fill(PD.H(6, SourceTag(), StatePill(c)),
            right: PD.H(4, More(c), pinButton, NoticeIcon(PDGlyph.Close, "Close", close)));
        var summary = c.Text.Length > 0 && doing is null ? PD.Said(c.Text, capsule ? PDFont.Meta : PDFont.Body,
            capsule ? PDColor.SecondaryInk : PDColor.Ink, lines: Whole) : null;
        var details = PD.V(2, c.Line, Code(c));
        AddNote(details, c.Note);

        if (!capsule)
        {
            var body = PD.Fill(PD.V(2, heading, summary, details), left: new Border { Child = c.Sign }.Margin(0, 0, 12));
            var card = Surface(PD.V(0, source, body.Margin(0, 9), actionRow?.Margin(0, 11)),
                island: !plain, radius: plain ? 2 * PDRadius.Window : IslandRadius);
            card.Padding = new Thickness(13, 9, 11, actionRow is null ? 26 : 12);
            return (card, heading, null);
        }

        var primaryButton = primary is null ? null : ActionButton(primary, answer, openMenu, plain: false).Margin(8);
        if (primaryButton is not null) primaryButton.VerticalAlignment = VerticalAlignment.Top;
        var titleLine = PD.Fill(PD.V(0, heading, summary, doing), right: primaryButton);
        var extra = PD.V(0, details, actionRow?.Margin(0, 10));
        var words = PD.V(2, source, titleLine, extra);
        var sign = new Border { Child = c.Sign, VerticalAlignment = VerticalAlignment.Top }.Margin(0, 18, 12);
        var bodyWithSign = PD.Fill(words, left: sign);
        var surface = Surface(bodyWithSign, island: false, radius: 2 * PDRadius.Card);
        surface.Padding = new Thickness(15, 0, 13, 0);
        // What a closed Capsule draws of the title and the text; it grows for a second line.
        double headingWhole = heading.MaxHeight, summaryWhole = summary?.MaxHeight ?? 0;
        void Expand(bool open, bool pinned)
        {
            surface.MinHeight = open ? 112 : 82;
            words.Margin(0, open ? 12 : 10, 0, open ? 14 : 4);
            heading.MaxHeight = open ? headingWhole : Lines(17, ClosedLines);
            if (summary is not null) summary.MaxHeight = open ? summaryWhole : Lines(PDFont.Meta.Size, ClosedLines);
            extra.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            var name = pinned ? "Unpin" : "Keep open";
            pinButton!.Content = PD.Icon(pinned ? Unpin : Pin, PDFont.Small.Size, PDColor.SecondaryInk);
            pinButton.Named(name, pinned ? "Collapse when the pointer leaves" : "Keep the notification open").Tip(name);
        }
        Expand(expanded, false);
        return (surface, heading, Expand);
    }

    private static FrameworkElement? Actions(PDPopupContent c, Action<Action> answer, Action<FrameworkElement, IReadOnlyList<PDMenuEntry?>> openMenu, bool plain = false, int skip = 0)
    {
        var line = c.Progress is { } progress ? ProgressLine(progress, answer, openMenu) : null;
        if (c.Progress is { Phase: not PDPopupPhase.Waiting } || c.Buttons.Count == skip) return line;
        var buttons = new ActionRow(c.Buttons.Skip(skip), b => ActionButton(b, answer, openMenu, plain));
        return line is null ? buttons : PD.V(8, line, buttons);
    }

    private static DockPanel ProgressLine(PDPopupProgress p, Action<Action> answer, Action<FrameworkElement, IReadOnlyList<PDMenuEntry?>> openMenu)
    {
        var (glyph, sign, ink) = p.Phase switch
        {
            PDPopupPhase.Waiting => (PDGlyph.Clock, PDColor.SecondaryInk, PDColor.Ink),
            PDPopupPhase.Running => (PDGlyph.Refresh, PDColor.RoleInk(PDRole.Ready), PDColor.SecondaryInk),
            _ => (PDGlyph.Warning, PDColor.RoleInk(PDRole.Fix), PDColor.RoleInk(PDRole.Fix)),
        };
        var words = PD.Said(p.Text, PDFont.BodyStrong with { Size = 13 }, ink, lines: 2).Tip(p.Text);
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        var line = PD.Fill(words, left: PD.Icon(p.Glyph ?? glyph, 13, sign).Margin(1, 0, 8),
            right: p.Buttons.Count == 0 ? null : PD.H(7, [.. p.Buttons.Select(b => ActionButton(b, answer, openMenu, plain: false))]).Margin(10));
        line.MinHeight = 26;
        return line;
    }

    /// <summary>The buttons on one line. Without room for all words the last ones that have an icon show only that, the filled one never; then they go on a second line.</summary>
    private sealed class ActionRow : Decorator
    {
        private readonly List<(PDButton Words, PDButton? Icon)> _all;

        public ActionRow(IEnumerable<PDPopupButton> buttons, Func<PDPopupButton, PDButton> make)
        {
            _all = [.. buttons.Select(b => (make(b), b is { Glyph: not null, Kind: not PDButtonKind.Filled } ? Small(b) : null))];
            Child = new PDFlow(7, [.. _all.SelectMany(b => new[] { b.Words, b.Icon })]);

            PDButton Small(PDPopupButton b)
            {
                var button = make(b);
                button.Label("", b.Glyph);
                return button.Named(b.Text);
            }
        }

        protected override Size MeasureOverride(Size room)
        {
            static double Wide(PDButton b)
            {
                b.Visibility = Visibility.Visible;
                b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return b.DesiredSize.Width;
            }
            var over = _all.Sum(b => Wide(b.Words)) + 7 * (_all.Count - 1) - room.Width;
            // A second line comes anyway: then in words.
            if (over > _all.Sum(b => b.Icon is null ? 0 : b.Words.DesiredSize.Width - Wide(b.Icon))) over = 0;
            foreach (var (words, icon) in Enumerable.Reverse(_all))
            {
                if (icon is null) continue;
                var small = over > 0;
                if (small) over -= words.DesiredSize.Width - icon.DesiredSize.Width;
                (words.Visibility, icon.Visibility) = small ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
            }
            return base.MeasureOverride(room);
        }
    }

    private static PDButton ActionButton(PDPopupButton b, Action<Action> answer, Action<FrameworkElement, IReadOnlyList<PDMenuEntry?>> openMenu, bool plain)
    {
        PDButton? button = null;
        var kind = plain && b.Kind == PDButtonKind.Quiet ? PDButtonKind.Plain : b.Kind;
        button = new PDButton(b.Text, () =>
        {
            if (b.Items is { } items)
                openMenu(button!, [.. items.Select(i => i is { Run: { } run } ? i with { Run = () => answer(run) } : i)]);
            else if (b.Keeps) b.Run?.Invoke();
            else answer(b.Run ?? (() => { }));
        }, b.Tip ?? b.Text, kind, small: true, glyph: b.Glyph, menu: b.Items is not null) { Focusable = false };
        return button;
    }

    internal static TextBlock Heading(string title, string text = "", PDRole? role = null, int lines = 1, PDFont? font = null)
    {
        var spoken = string.Join(". ", new[] { role is { } tone ? RoleWord(tone) : "", title, text }.Where(s => s.Length > 0));
        var heading = PD.Said(title, font ?? (PDFont.Headline with { Size = 17 }), lines: lines).Heading(2).Named(spoken);
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        return heading;
    }

    private static void AddNote(PDStack words, string note)
    {
        if (note.Length > 0) words.Children.Add(PD.Box(PD.Text(note, PDFont.Meta, wrap: true), PDColor.Soft, PDRadius.Quote, 11, 7).Margin(0, 6));
    }

    private static TextBlock? Code(PDPopupContent c) => c.Code.Length > 0 ? PD.Text(c.Code, PDFont.Code, PDColor.SecondaryInk, wrap: true).Tip(c.Code) : null;
    /// <summary>The height <see cref="PD.Text"/> gives that many lines.</summary>
    internal static double Lines(double size, int lines) => Math.Ceiling(size * 1.36) * (lines + 0.4);
    private static TextBlock? More(PDPopupContent c) => c.More.Length > 0 ? PD.Text(c.More, PDFont.Meta, PDColor.SecondaryInk) : null;
    private static PDPill? StatePill(PDPopupContent c) =>
        c.Pill ?? (c.Role is { } role ? new PDPill(RoleWord(role), RoleGlyph(role), role, filled: true) : null);
    private static Image? AppIcon(double size = 16) => PDLook.AppIcon is { } icon ? new Image { Source = icon, Width = size, Height = size }.Smooth() : null;
    internal static PDStack SourceTag() => PD.H(6, AppIcon(PDFont.Small.Size)?.Margin(0, PD.Lower), PD.Text(PDLook.AppName, PDFont.SmallStrong, PDColor.SecondaryInk));

    private static PDButton CloseButton(Action close)
    {
        var button = PDButton.OnlyIcon(PDGlyph.Close, "Close", close, PDButtonKind.OnHero, 12);
        (button.Width, button.Height, button.Focusable) = (28, 26, false);
        button.SetResourceReference(Control.ForegroundProperty, PDColor.SecondaryInk);
        return button;
    }

    internal static PDButton NoticeIcon(string glyph, string name, Action run)
    {
        var button = PDButton.OnlyIcon(glyph, name, run, PDButtonKind.OnHero, PDFont.Small.Size);
        (button.Width, button.Height, button.Focusable) = (22, 22, false);
        button.SetResourceReference(Control.ForegroundProperty, PDColor.SecondaryInk);
        return button;
    }

    private static string RoleWord(PDRole role) => role switch
    {
        PDRole.Fix => "Critical",
        PDRole.Turn => "Warning",
        PDRole.Ready => "Ready",
        PDRole.Waiting => "Waiting",
        PDRole.Quiet => "Idle",
        PDRole.Done => "Done",
        _ => "News",
    };

    private static string RoleGlyph(PDRole role) => role switch
    {
        PDRole.Fix => PDGlyph.Important,
        PDRole.Turn => PDGlyph.Warning,
        PDRole.Ready or PDRole.Done => PDGlyph.Check,
        PDRole.Waiting => PDGlyph.Clock,
        _ => PDGlyph.Info,
    };

    internal const double IslandRadius = PDRadius.Group + PDRadius.Window;

    internal static Border Surface(UIElement child, bool island, double radius) =>
        PD.Box(child, island ? PDColor.Hero : PDColor.Surface, radius, stroke: PDColor.Stroke);
}

/// <summary>A row in a notification group. <paramref name="Sign"/> is a <see cref="PDSign"/>, or a <see cref="PDPill"/> with the state in words. A row that starts open can be toggled independently.</summary>
public sealed record PDPopupGroupRow(FrameworkElement Sign, string Title, string Text, bool StartsOpen = false)
{
    /// <summary>At the right of a closed row in place of the text: a number, a small bar.</summary>
    public FrameworkElement? Side { get; init; }
    /// <summary>The same place in an open row: the number, when the small bar has become a large one below.</summary>
    public FrameworkElement? OpenSide { get; init; }
    /// <summary>In an open row above the text.</summary>
    public FrameworkElement? Body { get; init; }
    /// <summary>Runs when the user closes this row; not when the whole group closes.</summary>
    public Action? Closed { get; init; }
}

/// <summary>Several notifications in one popup. Add rows on the app's UI thread.</summary>
public sealed class PDPopupGroup
{
    private readonly GroupView _view;
    private readonly PDPopup _popup;

    /// <summary>What closes the group and a row; {0} is the row's title.</summary>
    public sealed record Words(string CloseAll = "Close All", string CloseAllTip = "Close every notification; nothing else changes", string Close = "Close {0}");

    private PDPopupGroup(string title, IEnumerable<PDPopupGroupRow> rows, int seconds, Action<PDPopupCloseReason>? closed, Func<int, PDPill>? count, Words? words, PDPopupPlace place, PDPopupSpot? spot)
    {
        _view = new GroupView(title, rows, count, words);
        _popup = PDPopup.ShowGroup(_view, seconds, closed, place, spot);
        _view.Changed = PDPopup.ScheduleReflow;
        _view.Dismiss = _popup.Dismiss;
    }

    /// <param name="title">May be empty: the app's name stands before it.</param>
    /// <param name="count">A pill for the number of rows, made again when it changes: "5 alerts".</param>
    public static PDPopupGroup Show(string title, IEnumerable<PDPopupGroupRow> rows, int seconds = 0, Action<PDPopupCloseReason>? closed = null, Func<int, PDPill>? count = null, Words? words = null, PDPopupPlace place = default, PDPopupSpot? spot = null) =>
        new(title, rows, seconds, closed, count, words, place, spot);

    /// <summary>The group without its window, for pictures.</summary>
    public static FrameworkElement MakeContent(string title, IEnumerable<PDPopupGroupRow> rows, Func<int, PDPill>? count = null, Words? words = null) => new GroupView(title, rows, count, words);

    /// <summary>The pointer is on it: a bad moment to replace it.</summary>
    public bool PointerOver => _popup.PointerOver;

    /// <summary>Whether a menu is open in a row.</summary>
    public bool MenuIsOpen => _popup.MenuIsOpen;

    /// <summary>Opens a menu below a control inside an open row. The chosen action runs after it closes.</summary>
    public void OpenMenu(FrameworkElement from, IReadOnlyList<PDMenuEntry?> items, Action? closed = null) =>
        _popup.OpenMenu(from, items, closed);

    /// <summary>Runs a change when the group is free of the pointer, a menu or a drag.</summary>
    public void WhenFree(Action change) => _popup.WhenFree(change);

    /// <summary>Adds a row to the end of the group, or to its count when five are shown.</summary>
    /// <param name="seconds">The group stays at least this long from now, when it has a time at all.</param>
    public void Add(PDPopupGroupRow row, int seconds = 0)
    {
        _view.Dispatcher.VerifyAccess();
        if (_popup.Finished) return;
        _popup.Extend(seconds);
        _view.Add(row);
    }

    public void Close() => _popup.Close();

    internal sealed class GroupView : Decorator
    {
        private const int MaxRows = 5;
        private readonly List<Row> _rows = [];
        private readonly Border _footer;
        private readonly PDStack _list = PD.V(6);
        private readonly Border _count = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly Func<int, PDPill>? _makeCount;
        private readonly Words _words;
        private int _counted = -1;
        private Row? _expanded;
        public TextBlock Heading { get; }
        public Action? Changed { get; set; }
        public Action? Dismiss { get; set; }

        public GroupView(string title, IEnumerable<PDPopupGroupRow> rows, Func<int, PDPill>? count, Words? words)
        {
            (_makeCount, _words) = (count, words ?? new());
            Heading = PDPopup.Heading(title, lines: PDPopup.ClosedLines, font: PDFont.Title);
            var close = new PDButton(_words.CloseAll, () => Dismiss?.Invoke(), _words.CloseAllTip, small: true) { Focusable = false };
            var header = PD.Fill(Heading.Margin(8, 0, 6), left: PDPopup.SourceTag(), right: PD.H(8, _count, close));
            header.MinHeight = 43;
            _footer = new Border { Height = 26 };
            var card = PDPopup.Surface(PD.V(0, header, _list, _footer), island: true, radius: PDPopup.IslandRadius);
            card.Padding = new Thickness(11, 0, 11, 11);
            Child = card;
            _rows.AddRange(rows.Select(row => new Row(row, Toggle, Remove, _words.Close)));
            ShowRows(Math.Min(_rows.Count, MaxRows));
        }

        public void Add(PDPopupGroupRow row)
        {
            _rows.Add(new Row(row, Toggle, Remove, _words.Close));
            InvalidateMeasure();
            Changed?.Invoke();
        }

        internal void Fit(double width, double height)
        {
            var shown = Math.Min(_rows.Count, MaxRows);
            var room = new Size(width, double.PositiveInfinity);
            ShowRows(shown);
            Measure(room);
            while (shown > 1 && Math.Ceiling(DesiredSize.Height) > height)
            {
                ShowRows(--shown);
                Measure(room);
            }
        }

        private void ShowRows(int shown)
        {
            MeasureFrom(_list);
            while (_list.Children.Count > shown) _list.Children.RemoveAt(_list.Children.Count - 1);
            while (_list.Children.Count < shown) _list.Children.Add(_rows[_list.Children.Count].Face);
            if (_makeCount is not null && _counted != _rows.Count)
            {
                _count.Child = _makeCount(_counted = _rows.Count);
                // Without a title the count is what a screen reader hears first.
                if (Heading.Text.Length == 0) Heading.Named(((_count.Child as PDPill)?.Child as PDStack)?.Children.OfType<TextBlock>().LastOrDefault()?.Text ?? "");
            }
            var hidden = _rows.Count - shown;
            _footer.Visibility = hidden == 0 ? Visibility.Collapsed : Visibility.Visible;
            var text = $"+{hidden} more";
            if (hidden > 0 && (_footer.Child as TextBlock)?.Text != text)
                _footer.Child = PD.Text(text, PDFont.Meta, PDColor.SecondaryInk).Margin(4);
        }

        // What holds the rows is measured again now, not after the next layout pass: the window takes its height from it.
        private void MeasureFrom(FrameworkElement part)
        {
            for (FrameworkElement? e = part; e is not null; e = e == this ? null : e.Parent as FrameworkElement) e.InvalidateMeasure();
        }

        private void Toggle(Row row)
        {
            if (!row.HasMore) return;
            if (!row.Independent)
            {
                if (_expanded != row) _expanded?.SetOpen(false);
                _expanded = row.Open ? null : row;
            }
            row.SetOpen(!row.Open);
            foreach (var shown in _rows) MeasureFrom((FrameworkElement)shown.Face.Child);
            Changed?.Invoke();
        }

        private void Remove(Row row)
        {
            if (_expanded == row) _expanded = null;
            _list.Children.Remove(row.Face);
            _rows.Remove(row);
            InvalidateMeasure();
            row.Closed?.Invoke();
            if (_rows.Count == 0 && Dismiss is { } dismiss) dismiss();
            else Changed?.Invoke();
        }

        private sealed class Row
        {
            private readonly PDPopupGroupRow _content;
            private readonly FrameworkElement _title, _details, _summary;
            private readonly TextBlock _arrow;
            private readonly PDButton _toggle;
            private readonly TextBlock _name;
            public Border Face { get; }
            /// <summary>Opening shows something the closed row doesn't. False: no arrow, and it stays closed.</summary>
            public bool HasMore { get; }
            public Action? Closed => _content.Closed;
            public bool Independent => _content.StartsOpen;
            public bool Open => _details.Visibility == Visibility.Visible;

            public Row(PDPopupGroupRow content, Action<Row> toggle, Action<Row> remove, string closeWords)
            {
                _content = content;
                var text = PD.Said(content.Text, PDFont.Meta, PDColor.SecondaryInk, lines: PDPopup.Whole);
                _details = (content.Body is null ? (FrameworkElement)text : PD.V(6, content.Body, content.Text.Length > 0 ? text : null)).Margin(10, 0, 10, 11);
                _summary = content.Side is { } beside ? AtTop(Centred(beside)) : PD.Said(content.Text, PDFont.Meta, PDColor.SecondaryInk, lines: PDPopup.ClosedLines);
                _arrow = PD.Icon(PDGlyph.Down, PDFont.Small.Size, PDColor.SecondaryInk).Margin(7, 0, 6);
                content.Sign.VerticalAlignment = VerticalAlignment.Center;
                _title = _name = PD.Said(content.Title, PDFont.Title, lines: PDPopup.ClosedLines).Tip(content.Title).Margin(8, 4, 8, 4);
                if (content.Side is null) _summary.VerticalAlignment = VerticalAlignment.Center;
                HasMore = content.Body is not null || content.OpenSide is not null || content.Side is not null && content.Text.Length > 0 || Cut(content);
                var words = new Grid { MinHeight = 38 };
                words.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                words.ColumnDefinitions.Add(new ColumnDefinition { Width = content.Side is null && content.OpenSide is null ? new GridLength(2, GridUnitType.Star) : GridLength.Auto });
                Grid.SetColumn(_summary, 1);
                words.Children.Add(_title);
                words.Children.Add(_summary);
                if (content.OpenSide is { } openSide)
                {
                    var slot = AtTop(Centred(openSide));
                    Grid.SetColumn(slot, 1);
                    words.Children.Add(slot);
                }
                _toggle = new PDButton("", () => toggle(this), "Show details", PDButtonKind.Plain)
                {
                    // The sign, the arrow and the ✕ keep their place at the top: a longer title grows the row downward.
                    Content = PD.Fill(words, left: AtTop(content.Sign), right: AtTop(_arrow)), Padding = new Thickness(0), Height = double.NaN, MinHeight = 38,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false, Cursor = HasMore ? Cursors.Hand : Cursors.Arrow,
                };
                _arrow.Visibility = HasMore ? Visibility.Visible : Visibility.Hidden;
                var close = PDPopup.NoticeIcon(PDGlyph.Close, string.Format(closeWords, content.Title), () => remove(this));
                var top = PD.Fill(_toggle, right: AtTop(close)).Margin(9, 0, 7);
                Face = PDPopup.Surface(PD.V(0, top, _details), island: false, radius: PDRadius.Card);
                SetOpen(content.StartsOpen && HasMore);
            }

            private static Border AtTop(UIElement child) => new() { Child = child, Height = 38, VerticalAlignment = VerticalAlignment.Top };

            private static FrameworkElement Centred(FrameworkElement e)
            {
                e.VerticalAlignment = VerticalAlignment.Center;
                return e;
            }

            /// <summary>Whether the closed row cuts the title or the text, measured at about the widths they get: a little
            /// narrower, so that an arrow too many is possible and a missing one is not.</summary>
            private static bool Cut(PDPopupGroupRow content)
            {
                content.Sign.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                // The card, less its padding (22), the row's margins (16), the ✕ (22), the arrow (25) and the sign.
                var words = PDPopup.NoticeWidth - 85 - content.Sign.DesiredSize.Width;
                bool Over(string text, PDFont font, double width)
                {
                    var probe = PD.Said(text, font, lines: PDPopup.Whole);
                    probe.Measure(new Size(Math.Max(1, width - 6), double.PositiveInfinity));
                    return probe.DesiredSize.Height > Math.Ceiling(font.Size * 1.36) * (PDPopup.ClosedLines + 0.5);
                }
                if (content.Side is { } side)
                {
                    side.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    return Over(content.Title, PDFont.Title, words - side.DesiredSize.Width - 16);
                }
                var title = content.OpenSide is null ? words * 3 / 5 : words;
                return Over(content.Title, PDFont.Title, title - 16) || Over(content.Text, PDFont.Meta, words * 2 / 5);
            }

            public void SetOpen(bool open)
            {
                _name.MaxHeight = open ? PDPopup.Lines(PDFont.Title.Size, PDPopup.Whole) : PDPopup.Lines(PDFont.Title.Size, PDPopup.ClosedLines);
                _details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                _summary.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                if (_content.OpenSide is { } side) side.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                else Grid.SetColumnSpan(_title, open ? 2 : 1);
                _arrow.Text = open ? PDGlyph.Up : PDGlyph.Down;
                var action = open ? "Hide details" : "Show details";
                _toggle.Named($"{action} for {_content.Title}. {_content.Text}", action).Tip(HasMore ? action : "");
            }
        }
    }
}
