using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using static PadinaDesign.PD;

namespace PadinaDesign;

/// <summary>A chip's title, count and state. The warning explains what needs attention.</summary>
public sealed record PDChipItem(string Id, string Title, int? Count = null, bool IsNew = false, bool Enabled = true, string Warning = "", string Tip = "");

/// <summary>One line of filter chips with overflow, or a segmented picker that becomes a drop-down when narrow.</summary>
public sealed class PDChips : Panel
{
    private const double Inset = 4;
    private readonly Action<string?> _changed;
    private readonly Func<IEnumerable<PDMenuEntry?>>? _extra;
    private readonly bool _capsule;
    private readonly Slot _more;
    private readonly Slot? _picker;
    private Slot[] _options = [], _hidden = [], _visible = [];
    private Slot? _chosen, _anchor;
    private ContextMenu? _menu;
    private Rect _track = Rect.Empty;

    /// <summary>Creates a single choice, with optional entries at the bottom of its menu.</summary>
    public PDChips(string name, Action<string?> changed, bool capsule = false, Func<IEnumerable<PDMenuEntry?>>? extra = null, string more = "More")
    {
        (_changed, _extra, _capsule) = (changed, extra, capsule);
        _more = new Slot(this, null, more);
        Children.Add(_more);
        if (capsule)
        {
            _picker = new Slot(this, null, name);
            Children.Add(_picker);
            SetResourceReference(BackgroundProperty, PDColor.Soft);
        }
        ClipToBounds = true;
        this.Named(name);
        Unloaded += (_, _) => CloseMenu();
    }

    /// <summary>The chosen chip's id. Setting it does not call the app.</summary>
    public string? Selected
    {
        get => _chosen?.Item?.Id;
        set => Select(Find(value), false);
    }

    /// <summary>Updates the choices and keeps the selection by id.</summary>
    public void Set(IEnumerable<PDChipItem> items)
    {
        var next = items.ToArray();
        if (_options.Select(slot => slot.Item).SequenceEqual(next)) return;
        var id = Selected;
        var focused = _options.FirstOrDefault(slot => slot.IsKeyboardFocusWithin);
        CloseMenu();
        foreach (var slot in _options) Children.Remove(slot);
        _options = next.Select(item => new Slot(this, item, item.Title)).ToArray();
        _chosen = Find(id);
        for (var i = 0; i < _options.Length; i++) Children.Insert(i, _options[i]);
        _chosen?.Paint();
        _picker?.Paint();
        if (focused is not null) RestoreFocus(Find(focused.Item!.Id));
        InvalidateMeasure();
    }

    private Slot? Find(string? id) => _options.FirstOrDefault(slot => slot.Item!.Id == id);

    private void Select(Slot? slot, bool user)
    {
        if (_chosen == slot) return;
        var old = _chosen;
        _chosen = slot;
        old?.Paint();
        slot?.Paint();
        _picker?.Paint();
        old?.SelectionChanged(false);
        slot?.SelectionChanged(true);
        InvalidateMeasure();
        if (user && _picker is { IsVisible: true } && UIElementAutomationPeer.FromElement(_picker) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (user) _changed(Selected);
    }

    internal IReadOnlyList<PDMenuEntry?> MenuEntries()
    {
        List<PDMenuEntry?> entries = [.. _hidden.Select(slot =>
        {
            var item = slot.Item!;
            return new PDMenuEntry(Slot.Spoken(item), () => { if (Find(item.Id) is { IsEnabled: true } choice) Select(choice, true); },
                Glyph: item.Warning.Length > 0 ? PDGlyph.Warning : null,
                On: slot == _chosen, Enabled: item.Enabled);
        })];
        if (_extra is not null)
        {
            var extra = _extra().ToArray();
            if (entries.Count > 0 && extra.Length > 0) entries.Add(null);
            entries.AddRange(extra);
        }
        return entries;
    }

    private void Open(Slot slot)
    {
        if (_menu?.IsOpen == true || !_visible.Contains(slot)) return;
        var menu = PDMenu.Make(MenuEntries());
        if (menu.Items.Count == 0) return;
        (menu.Placement, menu.PlacementTarget, menu.FlowDirection) = (PlacementMode.Bottom, slot, FlowDirection);
        menu.Closed += (_, _) =>
        {
            if (_menu == menu) (_menu, _anchor) = (null, null);
            menu.PlacementTarget = null;
            slot.MenuChanged(false);
        };
        (_menu, _anchor) = (menu, slot);
        menu.IsOpen = true;
        slot.MenuChanged(true);
    }

    private void CloseMenu()
    {
        if (_menu is { } menu) menu.IsOpen = false;
    }

    private double Gap => _picker is null ? 6 : 2;
    private double Length(Slot slot) => slot.DesiredSize.Width + Gap;

    private Slot[] Fit(double room)
    {
        // Half a unit more: at 125% the room that comes is rounded, often down.
        var full = _options.Sum(Length) + (_extra is null ? 0 : Length(_more));
        if (full - Gap <= room + 0.5) return _extra is null ? _options : [.. _options, _more];
        if (_picker is not null) return [_picker];
        var used = Length(_more) + (_chosen is null ? 0 : Length(_chosen));
        var visible = new List<Slot>();
        var fits = true;  // the first one that does not fit ends the row: a shorter one further on would jump the order
        foreach (var slot in _options)
        {
            if (slot == _chosen) visible.Add(slot);
            else if (fits &= used + slot.DesiredSize.Width <= room + 0.5)
            {
                visible.Add(slot);
                used += Length(slot);
            }
        }
        return [.. visible, _more];
    }

    protected override Size MeasureOverride(Size room)
    {
        foreach (Slot slot in Children) slot.Measure(new Size(double.PositiveInfinity, room.Height));
        var slots = Fit(Math.Max(0, room.Width - 2 * Inset));
        if (slots.Length == 0) return new Size();
        // Longer than the row alone: its words end in "…".
        if (_chosen is not null && slots.Contains(_chosen) && slots.Sum(Length) - Gap + 2 * Inset - room.Width is > 0 and var over)
            _chosen.Measure(new Size(Math.Max(32, _chosen.DesiredSize.Width - over), room.Height));
        return new Size(Math.Min(room.Width, slots.Sum(Length) - Gap + 2 * Inset), slots.Max(slot => slot.DesiredSize.Height) + 2 * Inset);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var inset = Math.Min(Inset, size.Width / 4);
        var room = size.Width - 2 * inset;
        _visible = Fit(room);
        var hidden = _options.Except(_visible).ToArray();
        if (!_hidden.SequenceEqual(hidden) || (_anchor is not null && !_visible.Contains(_anchor))) CloseMenu();
        _hidden = hidden;
        var focused = Children.OfType<Slot>().FirstOrDefault(slot => slot.IsKeyboardFocusWithin);
        var tab = _visible.Contains(focused) ? focused : _visible.Contains(_chosen) && _chosen!.IsEnabled ? _chosen : _visible.FirstOrDefault(slot => slot.IsEnabled);
        foreach (Slot slot in Children)
        {
            slot.Visibility = _visible.Contains(slot) ? Visibility.Visible : Visibility.Hidden;
            slot.Button.IsTabStop = slot == tab;
        }
        var news = hidden.Any(slot => slot.Item!.IsNew);
        _more.ShowNews(news);
        _picker?.ShowNews(news);
        if (focused is not null && !_visible.Contains(focused)) RestoreFocus(tab);
        var gap = Math.Min(Gap, room / 8);
        var height = Math.Max(0, size.Height - 2 * Inset);
        double x = inset;
        foreach (var slot in _visible)
        {
            // Keep the menu reachable and give the chosen chip the rest when both need to shrink.
            var reserve = slot == _chosen && _visible.Contains(_more)
                ? Math.Min(_more.DesiredSize.Width + gap, Math.Max(room / 2, room - 32)) : 0;
            var width = Math.Min(slot.DesiredSize.Width, Math.Max(0, size.Width - inset - x - reserve));
            slot.Arrange(new Rect(x, Inset, width, height));
            x += width + gap;
        }
        var track = _picker is not null && _visible.Length > 0 && !_visible.Contains(_picker)
            ? new Rect(0, 1, Math.Min(size.Width, Math.Max(0, x - gap + inset)), Math.Max(0, size.Height - 2)) : Rect.Empty;
        if (track != _track) { _track = track; InvalidateVisual(); }
        return size;
    }

    protected override void OnRender(DrawingContext context)
    {
        if (!_track.IsEmpty) context.DrawRoundedRectangle(Background, null, _track, _track.Height / 2, _track.Height / 2);
    }

    private void RestoreFocus(Slot? slot)
    {
        var focus = Keyboard.FocusedElement;
        // Before Input: there WPF itself gives the keys to the window when the button that had them is gone.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!IsLoaded || !IsEnabled || (Keyboard.FocusedElement != focus && !IsKeyboardFocusWithin)) return;
            (slot is { IsVisible: true, IsEnabled: true } ? slot : _visible.FirstOrDefault(s => s.Button.IsTabStop))?.Button.Focus();
        });
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        var slots = _visible.Where(slot => slot.IsEnabled).ToArray();
        var at = Array.FindIndex(slots, slot => slot.IsKeyboardFocusWithin);
        if (at < 0) return;
        if (e.Key == Key.Down && slots[at].Item is null) Open(slots[at]);
        else if (e.Key is Key.Left or Key.Right)
        {
            var forward = e.Key == (FlowDirection == FlowDirection.RightToLeft ? Key.Left : Key.Right);
            var next = at + (forward ? 1 : -1);
            if (next >= 0 && next < slots.Length) slots[next].Button.Focus();
        }
        else return;
        e.Handled = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChipsPeer(this);

    private sealed class Slot : Decorator
    {
        public PDChips Owner { get; }
        public PDChipItem? Item { get; }
        public Button Button => (Button)Child;
        private readonly string _label;
        private Ellipse? _dot;

        public Slot(PDChips owner, PDChipItem? item, string label)
        {
            (Owner, Item, _label) = (owner, item, label);
            IsEnabled = item?.Enabled ?? true;
            Paint();
            IsEnabledChanged += (_, _) => { if (Button is PDChip) Button.Opacity = IsEnabled ? 1 : 0.5; };
        }

        public static string Spoken(PDChipItem item) => string.Join(", ", new[]
            { item.Title, item.Count?.ToString(), item.IsNew ? "something new" : null, item.Warning }.Where(word => !string.IsNullOrEmpty(word)));

        public void Paint()
        {
            var focused = IsKeyboardFocusWithin;
            var picker = this == Owner._picker;
            var item = Item ?? (picker ? Owner._chosen?.Item : null);
            var title = item?.Title ?? _label;
            var tip = item?.Warning is { Length: > 0 } warning ? $"{title} · {warning}" : title;
            if (item?.Tip is { Length: > 0 } help) tip = help;
            var chosen = this == Owner._chosen;
            var capsule = Owner._capsule;
            if (Item is not null && !capsule && Item.Warning.Length == 0)
            {
                Child = new PDChip(title, Act, tip, Item.Count, chosen, isNew: Item.IsNew) { FlowDirection = Direction(title) };
                if (!IsEnabled) Button.Opacity = 0.5;
            }
            else
            {
                var ink = chosen && capsule ? PDColor.OnAccent : PDColor.Ink;
                var count = item?.Count is { } n && (!picker || n > 0) ? Text($"{n}", PDFont.SmallStrong, ink) : null;
                var mark = item?.Warning is { Length: > 0 } ? Icon(PDGlyph.Warning, 12, chosen && capsule ? ink : PDColor.RoleInk(PDRole.Fix)) : null;
                _dot = Item is null || item?.IsNew == true && !chosen && mark is null
                    ? new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center }.Color(Shape.FillProperty, PDColor.Accent) : null;
                if (Item is null && _dot is not null) _dot.Visibility = Visibility.Hidden;
                var button = new PDButton(title, Act, tip, chosen && capsule ? PDButtonKind.Filled : PDButtonKind.Quiet, small: capsule)
                {
                    Content = Fill(Said(title, PDFont.SmallStrong with { Weight = chosen ? FontWeights.Bold : FontWeights.SemiBold }, ink),
                        right: H(4, count, mark, _dot, Item is null ? Icon(PDGlyph.Down, 10, PDColor.SecondaryInk) : null).Margin(4)),
                };
                if (Item is null) button.Padding = new Thickness(8, 0, 8, 1);
                if (capsule && Item is not null) button.BorderThickness = new Thickness(0);
                if (!capsule && Item is not null)
                {
                    button.Height = 30;
                    if (chosen) button.Color(Control.BorderBrushProperty, PDColor.Accent).BorderThickness = new Thickness(2);
                }
                Child = button;
            }
            Button.IsTabStop = false;
            Button.GotKeyboardFocus += (_, _) =>
            {
                foreach (var slot in Owner._visible) slot.Button.IsTabStop = slot == this;
            };
            this.Named(item is null ? title : Spoken(item), tip);
            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
            if (UIElementAutomationPeer.FromElement(this) is SlotPeer peer) peer.Connect();
            if (focused) Owner.RestoreFocus(this);
        }

        private void Act()
        {
            if (Item is null) Owner.Open(this);
            else Owner.Select(this, true);
        }

        public void ShowNews(bool news)
        {
            if (_dot is not null) _dot.Visibility = news ? Visibility.Visible : Visibility.Hidden;
            var item = this == Owner._picker ? Owner._chosen?.Item : null;
            var name = item is null ? _label : Spoken(item);
            AutomationProperties.SetName(this, news && item?.IsNew != true ? $"{name}, something new" : name);
        }

        public void SelectionChanged(bool selected)
        {
            if (UIElementAutomationPeer.FromElement(this) is SlotPeer peer)
            {
                peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !selected, selected);
                if (selected && IsVisible) peer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
            }
        }

        public void MenuChanged(bool open)
        {
            if (UIElementAutomationPeer.FromElement(this) is SlotPeer peer)
                peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, State(!open), State(open));
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            var peer = new SlotPeer(this);
            peer.Connect();
            return peer;
        }
    }

    private static ExpandCollapseState State(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    private sealed class ChipsPeer(PDChips owner) : FrameworkElementAutomationPeer(owner), ISelectionProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
        protected override List<AutomationPeer> GetChildrenCore() => owner._visible.Select(CreatePeerForElement).ToList();
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);
        bool ISelectionProvider.CanSelectMultiple => false;
        bool ISelectionProvider.IsSelectionRequired => false;
        IRawElementProviderSimple[] ISelectionProvider.GetSelection() =>
            owner._chosen is { } slot ? [ProviderFromPeer(CreatePeerForElement(slot))] : [];
    }

    private sealed class SlotPeer(Slot slot) : FrameworkElementAutomationPeer(slot), ISelectionItemProvider, IExpandCollapseProvider
    {
        public void Connect() => CreatePeerForElement(slot.Button).EventsSource = this;
        protected override AutomationControlType GetAutomationControlTypeCore() => slot.Item is null ? AutomationControlType.Button : AutomationControlType.ListItem;
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        protected override bool IsKeyboardFocusableCore() => slot.IsVisible && slot.Button.Focusable && slot.Button.IsEnabled;
        protected override bool HasKeyboardFocusCore() => slot.Button.IsKeyboardFocused;
        protected override void SetFocusCore() => slot.Button.Focus();
        public override object? GetPattern(PatternInterface pattern) => pattern switch
        {
            PatternInterface.SelectionItem when slot.Item is not null => this,
            PatternInterface.ExpandCollapse when slot.Item is null => this,
            _ => base.GetPattern(pattern)
        };
        bool ISelectionItemProvider.IsSelected => slot == slot.Owner._chosen;
        IRawElementProviderSimple ISelectionItemProvider.SelectionContainer => ProviderFromPeer(CreatePeerForElement(slot.Owner));
        void ISelectionItemProvider.Select() => Select(slot);
        void ISelectionItemProvider.AddToSelection() => Select(slot);
        void ISelectionItemProvider.RemoveFromSelection() { if (slot == slot.Owner._chosen) Select(null); }
        ExpandCollapseState IExpandCollapseProvider.ExpandCollapseState => State(slot == slot.Owner._anchor && slot.Owner._menu?.IsOpen == true);
        void IExpandCollapseProvider.Expand() { CheckEnabled(); slot.Owner.Open(slot); }
        void IExpandCollapseProvider.Collapse() { CheckEnabled(); if (slot == slot.Owner._anchor) slot.Owner.CloseMenu(); }
        private void Select(Slot? choice) { CheckEnabled(); slot.Owner.Select(choice, true); }
        private void CheckEnabled() { if (!slot.IsEnabled) throw new ElementNotEnabledException(); }
    }
}
