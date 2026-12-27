using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using static PadinaDesign.PD;

namespace PadinaDesign;

/// <summary>A folder and its status. The warning explains what needs attention.</summary>
public sealed record PDSidebarItem(string Id, string Title, string Glyph, int Count = 0, bool IsNew = false,
    bool Enabled = true, string Warning = "", Func<IReadOnlyList<PDMenuEntry?>>? Menu = null);

/// <summary>A named group of folders; without a title they stand by themselves and do not fold. Group ids and folder ids stay stable across updates.</summary>
public sealed record PDSidebarGroup(string Id, string Title, IReadOnlyList<PDSidebarItem> Items, bool InitiallyOpen = true);

/// <summary>Foldable groups of folders with one selection, on the Settings sidebar colours.</summary>
public sealed class PDSidebar : ScrollViewer
{
    private readonly StackPanel _stack = new();
    private readonly Dictionary<string, Row> _groups = [];
    private readonly Dictionary<string, Row> _items = [];
    private readonly Action<string?> _changed;
    private Row? _chosen;
    private ContextMenu? _menu;

    /// <summary>Creates a sidebar and reports the id when the user changes the selection.</summary>
    public PDSidebar(string name, Action<string?> changed)
    {
        _changed = changed;
        (Focusable, Padding, Content) = (false, new Thickness(9, 8, 9, 8), _stack);
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        SetResourceReference(BackgroundProperty, PDColor.Hero);
        KeyboardNavigation.SetTabNavigation(_stack, KeyboardNavigationMode.Once);
        this.Named(name);
        Unloaded += (_, _) => CloseMenu();
    }

    /// <summary>The chosen folder's id. Setting it does not call the app.</summary>
    public string? Selected
    {
        get => _chosen?.Id;
        set => Select(value is null ? null : _items.GetValueOrDefault(value), false);
    }

    /// <summary>Updates the folders and keeps the selection, folds and scroll position.</summary>
    public void Set(IEnumerable<PDSidebarGroup> groups)
    {
        var offset = VerticalOffset;
        var selected = Selected;
        var focused = Keyboard.FocusedElement as Row;
        if (focused?.Owner != this) focused = null;
        var folds = _groups.ToDictionary(pair => pair.Key, pair => pair.Value.Open);
        CloseMenu();
        _stack.Children.Clear();
        _groups.Clear();
        _items.Clear();
        _chosen = null;
        foreach (var group in groups)
        {
            var heading = new Row(this, group.Id, group.Title) { Body = new StackPanel(), HasNews = group.Items.Any(item => item.IsNew) };
            heading.Heading(2);
            _groups.Add(group.Id, heading);
            _stack.Children.Add(heading);
            _stack.Children.Add(heading.Body);
            if (group.Title.Length == 0) heading.Visibility = Visibility.Collapsed;
            heading.Fold(group.Title.Length == 0 || folds.GetValueOrDefault(group.Id, group.InitiallyOpen));
            foreach (var item in group.Items)
            {
                var row = new Row(this, item.Id, item.Title) { Item = item, Group = heading, IsEnabled = item.Enabled };
                row.Paint();
                _items.Add(item.Id, row);
                heading.Body.Children.Add(row);
            }
        }
        Selected = selected;
        if (focused is not null)
        {
            var next = (focused.Item is null ? _groups : _items).GetValueOrDefault(focused.Id);
            if (next?.Group is { Open: false } parent) next = parent;
            UpdateLayout();
            (next is { IsEnabled: true } ? next : VisibleRows().FirstOrDefault())?.Focus();
        }
        ScrollToVerticalOffset(offset);
    }

    /// <summary>Opens or closes a group by id.</summary>
    public void SetOpen(string id, bool open)
    {
        if (_groups.GetValueOrDefault(id) is { Visibility: Visibility.Visible } group) group.Fold(open);
    }

    private Row[] VisibleRows() => _stack.Children.OfType<Row>()
        .SelectMany(row => row.Open ? new[] { row }.Concat(row.Body!.Children.OfType<Row>()) : [row])
        .Where(row => row.IsEnabled && row.Visibility == Visibility.Visible).ToArray();

    private void Select(Row? row, bool user)
    {
        if (_chosen == row) return;
        var old = _chosen;
        _chosen = row;
        old?.ShowSelected(false);
        row?.ShowSelected(true);
        if (user) _changed(Selected);
    }

    private void Visit(Row row)
    {
        row.Focus();
        row.BringIntoView();
        if (row.Item is not null) Select(row, true);
    }

    private void CloseMenu()
    {
        if (_menu is { } menu) menu.IsOpen = false;
        _menu = null;
    }

    private bool ShowMenu(Row row, PlacementMode placement)
    {
        if (row.Item?.Menu is null) return false;
        Visit(row);
        if (!_items.TryGetValue(row.Id, out var target) || !target.IsEnabled || target.Group?.Open != true || target.Item?.Menu is not { } entries)
            return true;
        CloseMenu();
        var menu = PDMenu.Make(entries());
        if (menu.Items.Count == 0) return true;
        (menu.PlacementTarget, menu.Placement, menu.FlowDirection) = (target, placement, FlowDirection);
        menu.Closed += (_, _) =>
        {
            if (_menu == menu) _menu = null;
            menu.PlacementTarget = null;
        };
        _menu = menu;
        menu.IsOpen = true;
        return true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!e.Handled && e.OriginalSource is Row row && row.Owner == this)
            e.Handled = Press(row, e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
    }

    private bool Press(Row row, Key key, ModifierKeys modifiers)
    {
        if (key == Key.F10 && modifiers == ModifierKeys.Shift) return ShowMenu(row, PlacementMode.Bottom);
        if (modifiers != ModifierKeys.None) return false;
        switch (key)
        {
            case Key.Up or Key.Down or Key.Home or Key.End:
                var rows = VisibleRows();
                var index = key switch { Key.Home => 0, Key.End => rows.Length - 1, _ => Array.IndexOf(rows, row) + (key == Key.Up ? -1 : 1) };
                if (index >= 0 && index < rows.Length) Visit(rows[index]);
                return true;
            case Key.Left or Key.Right:
                var open = key == (FlowDirection == FlowDirection.RightToLeft ? Key.Left : Key.Right);
                if (row.Body is not null)
                {
                    if (open && row.Open && row.Body.Children.OfType<Row>().FirstOrDefault(child => child.IsEnabled) is { } first) Visit(first);
                    else row.Fold(open);
                }
                else if (!open && row.Group is { Visibility: Visibility.Visible } group) group.Fold(false);
                return true;
            case Key.Enter or Key.Space:
                row.Act();
                return true;
            case Key.Apps:
                return ShowMenu(row, PlacementMode.Bottom);
            default:
                return false;
        }
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (e.Handled || e.OriginalSource is not Row row || row.Owner != this || !e.Text.Any(char.IsLetter)) return;
        var rows = VisibleRows();
        var at = Array.IndexOf(rows, row) + 1;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        var next = rows.Skip(at).Concat(rows.Take(at))
            .FirstOrDefault(r => r.Item is not null && compare.IsPrefix(r.Title, e.Text, CompareOptions.IgnoreCase));
        if (next is null) return;
        Visit(next);
        e.Handled = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SidebarPeer(this);

    private sealed class Row(PDSidebar owner, string id, string title) : ListBoxItem
    {
        public PDSidebar Owner => owner;
        public string Id => id;
        public string Title => title;
        public Row? Group { get; init; }
        public StackPanel? Body { get; init; }
        public PDSidebarItem? Item { get; init; }
        public bool HasNews { get; init; }
        public bool Open => Body?.Visibility == Visibility.Visible;

        public void Act()
        {
            if (Item is null) Fold(!Open);
            else owner.Select(this, true);
        }

        public void Fold(bool open)
        {
            var was = Open;
            if (!open && Body!.IsKeyboardFocusWithin) Focus();
            Body!.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Paint();
            if (was != open && UIElementAutomationPeer.FromElement(this) is RowPeer peer)
                peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, State(was), State(open));
        }

        public void ShowSelected(bool selected)
        {
            IsSelected = selected;
            Paint();
            if (UIElementAutomationPeer.FromElement(this) is RowPeer peer)
            {
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !selected, selected);
                if (selected) peer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
            }
        }

        public void Paint()
        {
            SetResourceReference(StyleProperty, "PD.SidebarItem");
            var ink = IsEnabled ? PDColor.Ink : PDColor.SecondaryInk;
            var words = Said(Title, PDFont.BodyStrong with { Weight = IsSelected ? FontWeights.Bold : FontWeights.SemiBold }, ink);
            var glyph = Icon(Item?.Glyph ?? (Open ? PDGlyph.Down : PDGlyph.Right), Item is null ? 10 : 14,
                IsSelected ? PDColor.OnAccent : Item is null ? PDColor.SecondaryInk : PDColor.Accent);
            FrameworkElement leading = glyph.Margin(0, 0, 8);
            if (Item is null && !Open)
            {
                glyph.RenderTransformOrigin = new Point(0.5, 0.5);
                glyph.Style = new Style(typeof(TextBlock))
                {
                    Triggers = { new Trigger { Property = FlowDirectionProperty, Value = FlowDirection.RightToLeft,
                        Setters = { new Setter(RenderTransformProperty, new ScaleTransform(-1, 1)) } } },
                };
            }
            else if (Item is not null)
            {
                var tile = Box(glyph.Margin(0), IsSelected ? PDColor.Accent : PDColor.Track, 13);
                (tile.Width, tile.Height) = (26, 26);
                leading = tile.Margin(0, 0, 10);
            }
            var count = Item is { Count: > 0 } item ? Text($"{item.Count}", PDFont.SmallStrong, PDColor.Accent) : null;
            var news = Item?.IsNew == true || HasNews && !Open;
            var dot = news ? new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center }
                .Color(Shape.FillProperty, PDColor.Accent) : null;
            var warning = Item is { Warning.Length: > 0 } wrong ? Icon(PDGlyph.Warning, 13, PDColor.RoleInk(PDRole.Fix)).Tip(wrong.Warning) : null;
            var face = Fill(words, left: leading, right: H(6, warning, dot, count).Margin(4, 0, 4));
            face.Height = Item is null ? 27 : 32;
            Content = face.Margin(6, 0, 6);
            this.Named(string.Join(", ", new[] { Title, count?.Text, news ? "something new" : null, Item?.Warning }
                .Where(word => !string.IsNullOrEmpty(word)))).Tip(warning is null ? Title : $"{Title} · {Item!.Warning}");
            ToolTipService.SetShowOnDisabled(this, true);
            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        }

        // Not the Preview event: WPF then still takes the keyboard for the last device and shows the outline of the keys.
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            Act();
            e.Handled = true;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) =>
            e.Handled = owner.ShowMenu(this, PlacementMode.MousePoint);

        protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);
    }

    private static ExpandCollapseState State(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    private sealed class SidebarPeer(PDSidebar owner) : ScrollViewerAutomationPeer(owner), ISelectionProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);
        bool ISelectionProvider.CanSelectMultiple => false;
        bool ISelectionProvider.IsSelectionRequired => false;
        IRawElementProviderSimple[] ISelectionProvider.GetSelection() =>
            owner._chosen is { } row ? [ProviderFromPeer(CreatePeerForElement(row))] : [];
    }

    private sealed class RowPeer(Row row) : FrameworkElementAutomationPeer(row), ISelectionItemProvider, IExpandCollapseProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => row.Item is null ? AutomationControlType.Button : AutomationControlType.ListItem;
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        public override object? GetPattern(PatternInterface pattern) => pattern switch
        {
            PatternInterface.SelectionItem when row.Item is not null => this,
            PatternInterface.ExpandCollapse when row.Item is null => this,
            _ => base.GetPattern(pattern)
        };
        bool ISelectionItemProvider.IsSelected => row.IsSelected;
        IRawElementProviderSimple ISelectionItemProvider.SelectionContainer => ProviderFromPeer(CreatePeerForElement(row.Owner));
        void ISelectionItemProvider.Select() => Choose(row);
        void ISelectionItemProvider.AddToSelection() => Choose(row);
        void ISelectionItemProvider.RemoveFromSelection() { if (row.IsSelected) Choose(null); }
        ExpandCollapseState IExpandCollapseProvider.ExpandCollapseState => State(row.Open);
        void IExpandCollapseProvider.Expand() { CheckEnabled(); row.Fold(true); }
        void IExpandCollapseProvider.Collapse() { CheckEnabled(); row.Fold(false); }

        private void Choose(Row? next)
        {
            CheckEnabled();
            row.Owner.Select(next, true);
        }

        private void CheckEnabled() { if (!row.IsEnabled) throw new ElementNotEnabledException(); }
    }
}

/// <summary>A pane with its least and initial widths, and a name for its resize handle.</summary>
public sealed record PDColumn(UIElement Content, double Least, double Initial, string Name);

/// <summary>Two or three resizable columns. The final column fills the space left by the others.</summary>
public sealed class PDColumns : Panel
{
    private const double Line = 1, Grip = 7, Step = 8;  // the border is thin, its handle lies over both sides
    private readonly PDColumn[] _columns;
    private readonly Divider[] _dividers;
    private readonly Action<IReadOnlyList<double>>? _changed;
    private double[] _preferred, _widths;

    /// <summary>Creates the columns and reports widths when the user finishes a resize.</summary>
    public PDColumns(string name, IReadOnlyList<PDColumn> columns, Action<IReadOnlyList<double>>? changed = null)
    {
        if (columns.Count is < 2 or > 3 || columns.Any(c => !double.IsFinite(c.Initial) || !double.IsFinite(c.Least) || c.Least < 0 || c.Initial < c.Least))
            throw new ArgumentException("Use two or three columns with finite widths and the least width first.", nameof(columns));
        _columns = [.. columns];
        _changed = changed;
        _preferred = columns.Select(c => c.Initial).ToArray();
        _widths = [.. _preferred];
        _dividers = columns.Take(columns.Count - 1).Select((c, i) => new Divider(this, i, c.Name)).ToArray();
        foreach (var column in columns) Children.Add(column.Content);
        foreach (var divider in _dividers) Children.Add(divider);
        UseLayoutRounding = ClipToBounds = true;
        this.Named(name);
    }

    /// <summary>The widths laid out most recently, in logical order.</summary>
    public IReadOnlyList<double> Widths => Array.AsReadOnly(_widths);

    /// <summary>Restores the leading widths, with or without the final width. The app is not called.</summary>
    public void SetWidths(IReadOnlyList<double> widths)
    {
        if ((widths.Count != _dividers.Length && widths.Count != _columns.Length) || widths.Any(w => !double.IsFinite(w)))
            throw new ArgumentException("Supply finite widths for the leading columns.", nameof(widths));
        foreach (var divider in _dividers)
            if (divider.IsDragging) divider.CancelDrag();
        Use(_columns.Select((c, i) => i < _dividers.Length ? Math.Max(c.Least, widths[i]) : c.Initial).ToArray());
    }

    private double[] Fit(double width)
    {
        var widths = (double[])_preferred.Clone();
        var last = widths.Length - 1;
        var room = width - Line * last;
        widths[last] = Math.Max(_columns[last].Least, room - widths.Take(last).Sum());
        var shortfall = widths.Sum() - room;
        for (var i = last - 1; i >= 0 && shortfall > 0; i--)
        {
            var take = Math.Min(shortfall, widths[i] - _columns[i].Least);
            widths[i] -= take;
            shortfall -= take;
        }
        return widths;
    }

    protected override Size MeasureOverride(Size room)
    {
        var width = double.IsPositiveInfinity(room.Width) ? _preferred.Sum() + Line * _dividers.Length : room.Width;
        var widths = Fit(width);
        double height = 0;
        for (var i = 0; i < widths.Length; i++)
        {
            var child = _columns[i].Content;
            child.Measure(new Size(widths[i], room.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        foreach (var divider in _dividers) divider.Measure(new Size(Grip, room.Height));
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var old = _widths;
        _widths = Fit(size.Width);
        double x = 0;
        for (var i = 0; i < _widths.Length; i++)
        {
            _columns[i].Content.Arrange(new Rect(x, 0, _widths[i], size.Height));
            x += _widths[i];
            if (i == _dividers.Length) break;
            _dividers[i].Arrange(new Rect(x - (Grip - Line) / 2, 0, Grip, size.Height));
            if (old[i] != _widths[i] && UIElementAutomationPeer.FromElement(_dividers[i]) is { } peer)
                peer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, old[i], _widths[i]);
            x += Line;
        }
        return size;
    }

    private double Most(int i, double[] widths) => widths[i] + Math.Max(0, widths[i + 1] - _columns[i + 1].Least);

    private double[] Resize(int i, double[] from, double width)
    {
        var next = (double[])from.Clone();
        next[i] = Math.Clamp(width, _columns[i].Least, Most(i, from));
        next[i + 1] += from[i] - next[i];
        return next;
    }

    private void Use(double[] widths)
    {
        _preferred = widths;
        InvalidateMeasure();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ColumnsPeer(this);

    private sealed class ColumnsPeer(PDColumns owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
    }

    private sealed class Divider : Thumb
    {
        private readonly PDColumns _owner;
        private readonly int _index;
        private double[]? _start, _previous, _preview;
        private double _pointer;

        public Divider(PDColumns owner, int index, string name)
        {
            (_owner, _index) = (owner, index);
            Focusable = IsTabStop = true;
            Cursor = Cursors.SizeWE;
            SetResourceReference(FocusVisualStyleProperty, "PD.Focus");
            var surface = new FrameworkElementFactory(typeof(Grid));
            surface.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(WidthProperty, 1.0);
            line.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            line.SetResourceReference(Border.BackgroundProperty, PDColor.Stroke);
            surface.AppendChild(line);
            Template = new ControlTemplate(typeof(Thumb)) { VisualTree = surface };
            this.Named(name).Tip(name);
            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
            DragStarted += (_, _) =>
            {
                Focus();
                (_start, _previous, _pointer) = (owner._widths, owner._preferred, Mouse.GetPosition(owner).X);
            };
            DragDelta += (_, _) =>
            {
                if (_start is not { } start) return;
                _preview = owner.Resize(index, start, start[index] + Mouse.GetPosition(owner).X - _pointer);
                owner.Use(_preview);
            };
            DragCompleted += (_, e) =>
            {
                var (start, previous, preview) = (_start, _previous, _preview);
                (_start, _previous, _preview) = (null, null, null);
                if (start is null || previous is null) return;
                if (e.Canceled || preview is null || preview[index] == start[index]) owner.Use(previous);
                else owner._changed?.Invoke(Array.AsReadOnly(owner.Fit(owner.ActualWidth)));
            };
            Unloaded += (_, _) => { if (IsDragging) CancelDrag(); };
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            if (e.ClickCount != 2) return;
            e.Handled = true;
            Reset();
        }

        private void Reset()
        {
            var reset = (double[])_owner._preferred.Clone();
            reset[_index] = _owner._columns[_index].Initial;
            Apply(reset);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Escape && IsDragging) CancelDrag();
            else if (!IsDragging && e.Key == Key.Home) Reset();
            else if (!IsDragging && e.Key is Key.Left or Key.Right) Change(_owner._widths[_index] +
                (e.Key == (FlowDirection == FlowDirection.RightToLeft ? Key.Left : Key.Right) ? Step : -Step));
            else return;
            e.Handled = true;
        }

        private void Change(double width)
        {
            var next = _owner.Resize(_index, _owner._widths, width);
            if (next[_index] == _owner._widths[_index]) return;
            Apply(next);
        }

        private void Apply(double[] next)
        {
            var previous = _owner._widths;
            _owner.Use(next);
            _owner.UpdateLayout();
            var actual = _owner.Fit(_owner.ActualWidth);
            if (!actual.SequenceEqual(previous)) _owner._changed?.Invoke(Array.AsReadOnly(actual));
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new DividerPeer(this);

        private sealed class DividerPeer(Divider divider) : ThumbAutomationPeer(divider), IRangeValueProvider
        {
            private PDColumns Columns => divider._owner;
            private int Index => divider._index;
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Thumb;
            public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
            bool IRangeValueProvider.IsReadOnly => !divider.IsEnabled;
            double IRangeValueProvider.Value => Columns._widths[Index];
            double IRangeValueProvider.Minimum => Columns._columns[Index].Least;
            double IRangeValueProvider.Maximum => Columns.Most(Index, Columns._widths);
            double IRangeValueProvider.SmallChange => Step;
            double IRangeValueProvider.LargeChange => Step * 4;
            void IRangeValueProvider.SetValue(double value)
            {
                if (!divider.IsEnabled) throw new ElementNotEnabledException();
                if (!double.IsFinite(value) || value < Columns._columns[Index].Least || value > Columns.Most(Index, Columns._widths))
                    throw new ArgumentOutOfRangeException(nameof(value));
                divider.Change(value);
            }
        }
    }
}

/// <summary>A search field with an inside magnifier and a clear button. Escape clears the words before the window gets the key.</summary>
public sealed class PDSearch : Grid
{
    private readonly TextBox _box = new();
    private readonly PDButton _clear;
    private bool _setting;

    /// <summary>Creates a search field and reports changes made by the user.</summary>
    public PDSearch(string name, Action<string> changed, string hint = "", string clearName = "Clear search")
    {
        _box.Named(name, hint).Color(Control.BackgroundProperty, PDColor.Soft);
        PDHint.SetText(_box, hint);
        var glass = Icon(PDGlyph.Search, 14, PDColor.SecondaryInk).Margin(10);
        (glass.HorizontalAlignment, glass.IsHitTestVisible) = (HorizontalAlignment.Left, false);
        _clear = PDButton.OnlyIcon(PDGlyph.Close, clearName, Clear, size: 10).Margin(0, 0, 4);
        (_clear.HorizontalAlignment, _clear.Width, _clear.Height) = (HorizontalAlignment.Right, 24, 24);
        Children.Add(_box);
        Children.Add(glass);
        Children.Add(_clear);
        _box.TextChanged += (_, _) =>
        {
            ShowValue();
            if (!_setting) changed(Value);
        };
        ShowValue();
    }

    /// <summary>Search words. Setting them from code does not call the app.</summary>
    public string Value
    {
        get => _box.Text;
        set
        {
            _setting = true;
            try { _box.Text = value; }
            finally { _setting = false; }
        }
    }

    /// <summary>Down from the field gives the keys to this element, usually a <see cref="PDRows"/>.</summary>
    public UIElement? Next { get; set; }

    /// <summary>Gives the keys to the text field.</summary>
    public new bool Focus() => _box.Focus();

    private void Clear()
    {
        _box.Focus();
        _box.Clear();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == FlowDirectionProperty && _clear is not null) ShowValue();
    }

    private void ShowValue()
    {
        var filled = Value.Length > 0;
        var direction = filled ? Direction(Value) : FlowDirection;
        _box.FlowDirection = direction;
        // Padding follows the icons' direction even when the query uses the other one.
        var (start, end) = (30, filled ? 30 : 9);
        _box.Padding = direction == FlowDirection ? new Thickness(start, 5, end, 6) : new Thickness(end, 5, start, 6);
        _clear.Visibility = filled ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!e.Handled) e.Handled = Press(e.Key, Keyboard.Modifiers);
    }

    internal bool Press(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (modifiers != ModifierKeys.None) return false;
        if (key == Key.Down)
        {
            if (!_box.IsKeyboardFocused || Next?.Focus() != true) return false;
            if (Next is PDRows { Selected.Count: 0 } rows) rows.Press(Key.Home);
            return true;
        }
        if (key != Key.Escape || Value.Length == 0) return false;
        Clear();
        return true;
    }
}
