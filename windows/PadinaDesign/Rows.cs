using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PadinaDesign;

/// <summary>
/// A list of <see cref="PDRow"/>s, with headings and folds between them, that the keys and the mouse select in. A click selects a row and opens or closes it, with Ctrl
/// it adds or removes the row, with Shift it selects up to it. The arrows, Home and End move (Shift selects on the way), Space, Left and Right open and close, Enter opens the item
/// itself, Ctrl+A selects all. Give it the keys with <c>Focus()</c> when its panel opens. Which rows are selected and open stays through <see cref="Set"/>, by their <see cref="PDRow.Key"/>.
/// </summary>
public sealed class PDRows : Decorator
{
    private readonly PDStack _list;
    private readonly HashSet<object> _selected = [], _open = [];
    private object? _at, _anchor;
    private int _index;  // where the row with the keys was, for when it is gone
    private bool _busy, _setting;

    public PDRows(double gap = 7)
    {
        Child = _list = new PDStack(gap);
        Focusable = true;
        FocusVisualStyle = null;
        KeyboardNavigation.SetIsTabStop(this, false);
    }

    /// <summary>Other rows are selected.</summary>
    public event Action? Changed;

    /// <summary>The keys of the selected rows, from the top. Never one the list does not show: a closed fold's rows, one that is gone.</summary>
    public IReadOnlyList<object> Selected => [.. Rows.Where(r => r.Selected).Select(r => r.Key!)];

    /// <summary>What the list shows now. Each row needs its <see cref="PDRow.Key"/>.</summary>
    public void Set(params IEnumerable<UIElement?> items)
    {
        if (_setting) return;  // from Opened of a row that opens again right here
        _setting = true;
        try { Fill(items); }
        finally { _setting = false; }
        if (_changed) Changed?.Invoke();
    }

    private bool _changed;

    private void Fill(IEnumerable<UIElement?> items)
    {
        var had = IsKeyboardFocusWithin;
        var before = Selected;
        _busy = true;
        _list.Children.Clear();
        foreach (var item in items)
            if (item is not null) _list.Children.Add(item);
        var all = Find(_list, true).ToList();
        foreach (var row in all)
        {
            if (row.Key is null) throw new InvalidOperationException("A row in PDRows needs a Key.");
            if (_open.Contains(row.Key)) row.IsOpen = true;
            if (row.List == this) continue;
            row.List = this;
            row.Focusable = true;
            row.GotKeyboardFocus += (_, e) => { if (e.OriginalSource == row && !_busy && !row.Selected && !Equals(row.Key, _at)) Select(row.Key!); };
        }
        _selected.IntersectWith(all.Select(r => r.Key!));
        Show();
        if (had) (Row(_at) as UIElement ?? this).Focus();
        _busy = false;
        _changed = !before.SequenceEqual(Selected);
    }

    /// <summary>Selects this row alone and brings it into view.</summary>
    public void Select(object key, bool open = false)
    {
        if (Row(key) is not { } row) return;
        (_at, _anchor) = (key, key);
        Pick([key]);
        // The app may have filled the list again meanwhile: the row is another one, or gone.
        if (Row(key) is not { } now) return;
        Reach(now);
        if (open) now.IsOpen = true;
    }

    /// <summary>A key goes to the list; false: not one of its keys. For a search field above it, that passes Down on.</summary>
    public bool Press(Key key, ModifierKeys keys = ModifierKeys.None)
    {
        var rows = Rows;
        if (rows.Count == 0) return false;
        var shift = keys == ModifierKeys.Shift;
        var here = rows.FindIndex(r => Equals(r.Key, _at));
        var row = here >= 0 && rows[here].Selected ? rows[here] : null;
        switch (key)
        {
            case Key.Up or Key.Down or Key.Home or Key.End when shift || keys == ModifierKeys.None:
                var to = Math.Clamp(key switch
                {
                    Key.Home => 0,
                    Key.End => rows.Count - 1,
                    // The row the keys were on is gone: the next one is in its place.
                    Key.Down => here >= 0 ? here + 1 : _at is null ? 0 : _index,
                    _ => here >= 0 ? here - 1 : _index - 1,
                }, 0, rows.Count - 1);
                _at = rows[to].Key;
                if (!shift) _anchor = _at;
                Pick(shift ? Range(rows, to) : [_at!]);
                if (Row(_at) is { } there) Reach(there);
                return true;
            case Key.A when keys == ModifierKeys.Control:
                Pick(rows.Select(r => r.Key!));
                return true;
            case Key.Space when keys == ModifierKeys.None && row is not null:
                row.Click();
                Follow(row);
                return true;
            case Key.Left or Key.Right when keys == ModifierKeys.None && row?.Details is not null:
                row.IsOpen = key == Key.Right;
                Follow(row);
                return true;
            case Key.Enter when keys == ModifierKeys.None && _selected.Count > 0:
                foreach (var r in rows.Where(r => r.Selected).ToList())
                    if (r.Launch is not null) r.Launch();
                    else if (r == row) r.Click();
                return true;
            case Key.Apps when row?.Menu is not null:
            case Key.F10 when shift && row?.Menu is not null:
                row.ShowMenu(byKey: true);
                return true;
            default: return false;
        }
    }

    /// <summary>A click on a row.</summary>
    internal void Choose(PDRow row, ModifierKeys keys)
    {
        bool ctrl = keys.HasFlag(ModifierKeys.Control), shift = keys.HasFlag(ModifierKeys.Shift);
        var key = row.Key!;
        _busy = true;
        row.Focus();
        _busy = false;
        _at = key;
        if (!shift) _anchor = key;
        if (ctrl) Pick(_selected.Contains(key) ? _selected.Where(k => !k.Equals(key)) : _selected.Append(key));
        else if (shift) { var rows = Rows; Pick(Range(rows, rows.IndexOf(row))); }
        else
        {
            Pick([key]);
            if (Row(key) is not { } now) return;
            now.Click();
            Follow(now);
        }
    }

    /// <summary>The menu of a row is about all that are selected, when it is one of them.</summary>
    internal void Point(PDRow row)
    {
        if (!row.Selected) Select(row.Key!);
    }

    internal void Remember(PDRow row)
    {
        if (row.IsOpen) _open.Add(row.Key!);
        else _open.Remove(row.Key!);
    }

    private List<PDRow> Rows => [.. Find(_list, false)];
    private PDRow? Row(object? key) => key is null ? null : Rows.Find(r => Equals(r.Key, key));

    /// <summary>In the order they are shown; the ones in a closed fold only with <paramref name="hidden"/>.</summary>
    private static IEnumerable<PDRow> Find(UIElement? from, bool hidden)
    {
        if (from is null || !hidden && from.Visibility != Visibility.Visible) return [];
        return from switch
        {
            PDRow row => [row],
            Panel panel => panel.Children.Cast<UIElement>().SelectMany(c => Find(c, hidden)),
            Decorator box => Find(box.Child, hidden),
            _ => [],
        };
    }

    private IEnumerable<object> Range(List<PDRow> rows, int to)
    {
        var from = rows.FindIndex(r => Equals(r.Key, _anchor));
        if (from < 0) from = to;
        return rows.GetRange(Math.Min(from, to), Math.Abs(from - to) + 1).Select(r => r.Key!);
    }

    private void Pick(IEnumerable<object> keys)
    {
        var now = keys.ToHashSet();
        if (now.SetEquals(_selected)) { Show(); return; }
        _selected.Clear();
        _selected.UnionWith(now);
        Show();
        Changed?.Invoke();
    }

    private void Show()
    {
        var rows = Find(_list, true).ToList();
        foreach (var r in rows) r.Selected = _selected.Contains(r.Key!);
        var shown = Rows;
        var here = shown.FindIndex(r => Equals(r.Key, _at));
        if (here >= 0) _index = here;
        // Tab goes to the row with the keys, not through all of them.
        var stop = here >= 0 ? shown[here] : shown.FirstOrDefault();
        foreach (var r in rows) KeyboardNavigation.SetIsTabStop(r, r == stop);
    }

    private void Reach(PDRow row)
    {
        _busy = true;
        row.Focus();
        _busy = false;
        View(row);
        // Over the first row there may be a heading, and the full header.
        if (row == Rows.FirstOrDefault()) Scroll()?.ScrollToTop();
    }

    /// <summary>What was opened at the end of the view comes into it.</summary>
    private void Follow(PDRow row)
    {
        if (row.IsOpen) Dispatcher.BeginInvoke(() => View(row), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Not flush with the edge: a little of what is next to it, too.</summary>
    private static void View(PDRow row) => row.BringIntoView(new Rect(0, -8, row.ActualWidth, row.ActualHeight + 16));

    private ScrollViewer? Scroll()
    {
        for (DependencyObject? up = this; up is not null; up = VisualTreeHelper.GetParent(up))
            if (up is ScrollViewer s) return s;
        return null;
    }

    /// <summary>The list has the keys: its row has them, for the outline and for screen readers.</summary>
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (e.NewFocus == this && Row(_at) is { Selected: true } row) row.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.OriginalSource is TextBoxBase or MenuItem) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // On a button in a row, Enter and Space are the button's.
        if (e.OriginalSource is ButtonBase && key is Key.Enter or Key.Space or Key.Left or Key.Right) return;
        // From a button in another row the keys start at that row.
        if (key is Key.Up or Key.Down or Key.Apps or Key.F10 && Rows.Find(r => r.IsKeyboardFocusWithin) is { } at && !Equals(at.Key, _at))
        {
            (_at, _anchor) = (at.Key, at.Key);
            Pick([at.Key!]);
        }
        e.Handled = Press(key, Keyboard.Modifiers);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(PDRows list) : FrameworkElementAutomationPeer(list), ISelectionProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
        protected override string GetClassNameCore() => nameof(PDRows);
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);
        public bool CanSelectMultiple => true;
        public bool IsSelectionRequired => false;
        public IRawElementProviderSimple[] GetSelection() => [.. list.Rows.Where(r => r.Selected).Select(r => ProviderFromPeer(CreatePeerForElement(r)))];
    }
}

/// <summary>A label and what is said about it, a full sentence a line.</summary>
public sealed record PDFact(string Heading, params string[] Lines);

/// <summary>An opened row (<see cref="PDRow.Details"/>): a pale box with the next step and the usual clicks first, then the facts. Everything else belongs in the row's right-click menu.</summary>
public sealed class PDDetails : Border
{
    /// <param name="step">The next step in a sentence.</param>
    /// <param name="status">What goes on already: a pill.</param>
    /// <param name="buttons">The step's own first, <c>Filled</c>.</param>
    public PDDetails(string step = "", UIElement? status = null, IEnumerable<UIElement>? buttons = null, IEnumerable<PDFact>? facts = null)
    {
        var all = PD.V(10, step.Length > 0 ? PD.Text(step, PDFont.BodyStrong, wrap: true) : null, status, buttons is null ? null : new PDFlow(6, [.. buttons]));
        var told = facts?.ToList() ?? [];
        if (told.Count > 0)
        {
            if (all.Children.Count > 0) all.Children.Add(PD.Hairline());
            var grid = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() } };
            foreach (var fact in told)
            {
                var top = grid.RowDefinitions.Count > 0 ? 6 : 0;
                var name = PD.Text(fact.Heading, PDFont.Meta, PDColor.SecondaryInk).Margin(0, top, 12);
                name.VerticalAlignment = VerticalAlignment.Top;
                var lines = PD.V(1, [.. fact.Lines.Select(l => new PDSelectable(l, PDFont.Meta).Named(fact.Heading + ": " + l))]).Margin(0, top);
                Grid.SetRow(name, grid.RowDefinitions.Count);
                Grid.SetRow(lines, grid.RowDefinitions.Count);
                Grid.SetColumn(lines, 1);
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.Children.Add(name);
                grid.Children.Add(lines);
            }
            all.Children.Add(grid);
        }
        Child = all;
        Padding = new Thickness(12, 10, 12, 12);
        Margin = new Thickness(0, 3, 0, 3);
        CornerRadius = new CornerRadius(PDRadius.Quote);
        SetResourceReference(BackgroundProperty, PDColor.Soft);
    }
}
