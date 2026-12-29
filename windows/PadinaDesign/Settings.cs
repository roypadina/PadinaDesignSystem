using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PadinaDesign;

// Settings and other windows with pages. The switches, drop-downs and fields are the system's own controls in this look.

/// <summary>A page: its name and glyph in the sidebar, what it shows (usually a <see cref="PDPane"/>), and a count beside its name.</summary>
public sealed record PDPage(string Title, string Glyph, Func<UIElement> Content, Func<int>? Count = null);

/// <summary>
/// A window's pages beside a sidebar; under the open page its groups when it has three or more with a title: a click or the arrow keys go there.
/// One page: no sidebar. A page is built each time it opens: keep unsaved words outside of it.
/// </summary>
public sealed class PDSettings : Grid
{
    private readonly IReadOnlyList<PDPage> _pages;
    private readonly Action<string>? _opened;
    private readonly bool _titles;
    private readonly ListBox _list = new() { Padding = new Thickness(9, 8, 9, 8) };
    private readonly Border _content = new() { BorderThickness = new Thickness(1, 1, 0, 0), CornerRadius = new CornerRadius(PDRadius.Group, 0, 0, 0) };
    private bool _filling;

    /// <param name="open">The page to show; an unknown name shows the first.</param>
    /// <param name="opened">Keep the name, so the window opens where it was left.</param>
    /// <param name="titles">The page's name in big letters over it. Off when pages bring their own top.</param>
    /// <param name="foot">Under the pages, at the bottom of the sidebar.</param>
    public PDSettings(IReadOnlyList<PDPage> pages, string open = "", Action<string>? opened = null, bool titles = true, UIElement? foot = null)
    {
        (_pages, _opened, _titles) = (pages, opened, titles);
        SetResourceReference(BackgroundProperty, PDColor.Hero);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pages.Count > 1 ? 208 : 0) });
        ColumnDefinitions.Add(new ColumnDefinition());
        if (pages.Count == 1) (_content.CornerRadius, _content.BorderThickness) = (new CornerRadius(0), new Thickness(0, 1, 0, 0));
        _content.SetResourceReference(Border.BackgroundProperty, PDColor.Window);
        _content.SetResourceReference(Border.BorderBrushProperty, PDColor.Stroke);
        SetColumn(_content, 1);
        Children.Add(_content);
        if (pages.Count > 1)
        {
            _list.SetResourceReference(StyleProperty, "PD.List");
            _list.Named("Pages");
            _list.SelectionChanged += (_, _) =>
            {
                if (_filling || _list.SelectedItem is not ListBoxItem { Tag: (string page, string group) }) return;
                if (page != Open)
                {
                    Go(page);
                    // WPF gave the list the mouse at the press and takes it back when the list hears the release. The pressed row is gone now,
                    // so the list may never hear it: the window would hold the mouse, and a screen reader could not close it.
                    _list.ReleaseMouseCapture();
                }
                else if (group.Length > 0) Jump(group);
            };
            // A click on the group that is already chosen goes there again.
            _list.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if ((e.OriginalSource as FrameworkElement)?.TemplatedParent is not null || e.OriginalSource is TextBlock)
                    if (_list.SelectedItem is ListBoxItem { Tag: (string page, string { Length: > 0 } group) } && page == Open) Jump(group);
            };
            Children.Add(PD.Fill(_list, bottom: foot is null ? null : new Border { Child = foot, Padding = new Thickness(12, 6, 12, 12) }));
        }
        Go(pages.Any(p => p.Title == open) ? open : pages[0].Title);
    }

    public string Open { get; private set; } = "";

    /// <summary>Opens a page, and one of its groups.</summary>
    public void Go(string title, string group = "")
    {
        var page = _pages.First(p => p.Title == title);
        var changed = Open != title;
        Open = title;
        Show(page);
        if (changed) _opened?.Invoke(title);
        if (group.Length > 0) Dispatcher.BeginInvoke(() => Jump(group), DispatcherPriority.Loaded);
    }

    /// <summary>The open page again, after what it shows changed. It stays scrolled where it was, and the keys stay in its list.</summary>
    /// <param name="fromTop">Something else is shown now: another item of the list.</param>
    public void Refresh(bool fromTop = false)
    {
        var at = fromTop ? 0 : Find<PDPane>(_content)?.VerticalOffset ?? 0;
        var inList = Find<PDList>(_content)?.IsKeyboardFocusWithin == true;
        Show(_pages.First(p => p.Title == Open));
        if (at > 0) Find<PDPane>(_content)?.ScrollToVerticalOffset(at);
        if (inList) Dispatcher.BeginInvoke(() => Find<PDList>(_content)?.FocusSelected(), DispatcherPriority.Loaded);
    }

    private static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        return null;
    }

    private void Show(PDPage page)
    {
        var body = page.Content();
        _content.Child = _titles ? PD.Fill(body, top: PD.Text(page.Title, PDFont.Page).Heading(1).Margin(28, 13, 28, 6)) : body;
        FillList(Groups(body).Select(g => g.Title).Where(t => t.Length > 0).ToList());
    }

    /// <summary>The sidebar's counts again.</summary>
    public void Recount() => FillList(_groups);

    private List<string> _groups = [];

    private void FillList(List<string> groups)
    {
        _groups = groups;
        if (_pages.Count < 2) return;
        var focused = _list.IsKeyboardFocusWithin;
        _filling = true;
        _list.Items.Clear();
        foreach (var p in _pages)
        {
            var open = p.Title == Open;
            var icon = PD.Icon(p.Glyph, 14, open ? PDColor.OnAccent : PDColor.Accent);
            icon.FontWeight = FontWeights.Bold;
            var glyph = PD.Box(icon, open ? PDColor.Accent : PDColor.Track, 13);
            (glyph.Width, glyph.Height) = (26, 26);
            var count = p.Count?.Invoke() ?? 0;
            var row = PD.Fill(PD.Text(p.Title, PDFont.BodyStrong with { Weight = open ? FontWeights.Bold : FontWeights.SemiBold }), left: glyph.Margin(0, 0, 10), right: count > 0 ? PD.Text($"{count}", PDFont.SmallStrong, PDColor.Accent).Margin(8, 0, 4) : null);
            row.Height = 32;
            Add(row.Margin(6, 0, 6), p.Title, p.Title, "", count > 0 ? $"{p.Title}, {count}" : p.Title);
            if (open) _list.SelectedIndex = _list.Items.Count - 1;
            if (!open || groups.Count < 3) continue;
            foreach (var g in groups)
            {
                var name = PD.Text(g, PDFont.Small, PDColor.SecondaryInk, wrap: true);
                Add(new Border { Child = name, MinHeight = 25, Padding = new Thickness(42, 3, 6, 4) }, p.Title, p.Title, g, g);
            }
        }
        _filling = false;
        if (focused)
        {
            // A new row takes the keys only once it is laid out.
            _list.UpdateLayout();
            (_list.SelectedItem as ListBoxItem)?.Focus();
        }

        void Add(UIElement content, string id, string page, string group, string said)
        {
            var item = new ListBoxItem { Content = content, Tag = (page, group) };
            item.SetResourceReference(StyleProperty, "PD.SidebarItem");
            _list.Items.Add(item.Named(said, group.Length > 0 ? $"Goes to this part of {id}" : ""));
        }
    }

    private void Jump(string title)
    {
        if (Groups(_content.Child).FirstOrDefault(g => g.Title == title) is not { } group) return;
        if (Pane(group) is { } pane)
        {
            var at = group.TransformToAncestor((Visual)pane.Content).Transform(new Point(0, 0)).Y;
            pane.ScrollToVerticalOffset(at - 4);
        }
        group.Point();
    }

    private static ScrollViewer? Pane(DependencyObject? from)
    {
        for (; from is not null; from = LogicalTreeHelper.GetParent(from))
            if (from is ScrollViewer s) return s;
        return null;
    }

    private static IEnumerable<PDGroup> Groups(DependencyObject? root)
    {
        if (root is null) yield break;
        if (root is PDGroup g) { yield return g; yield break; }
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var found in Groups(child)) yield return found;
    }
}

/// <summary>A page's groups, one under another; it scrolls when the window is lower.</summary>
public sealed class PDPane : ScrollViewer
{
    public PDPane(params UIElement?[] groups)
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        var stack = PD.V(20, groups);
        stack.Margin = new Thickness(24, 4, 24, 24);
        Content = stack;
    }
}

/// <summary>Settings that belong together: a title, a line about them, and the settings (<see cref="PDLine"/> and its kin) with hairlines between them.</summary>
public sealed class PDGroup : StackPanel
{
    private readonly Border _box;
    private readonly PDLines _lines;
    private readonly PDCaption? _caption;
    public string Title { get; }

    /// <param name="caption">Explains the settings; it stands above them (<see cref="PDCaption"/>).</param>
    /// <param name="trailing">One small button at the right of the title ("Add…").</param>
    public PDGroup(string title, string caption, UIElement? trailing, params UIElement?[] lines)
    {
        Title = title;
        if (title.Length > 0) Children.Add(PD.Fill(PD.Text(title, PDFont.Title with { Weight = FontWeights.Bold }).Heading(2), right: trailing).Margin(4, 0, 4, caption.Length > 0 ? 1 : 6));
        if (caption.Length > 0) Children.Add((_caption = new PDCaption(caption)).Margin(4, 0, 4, 7));
        _lines = new PDLines(lines);
        _box = PD.Box(_lines, PDColor.Soft, PDRadius.Group, 0, 3);
        _box.BorderThickness = new Thickness(PDLook.HighContrast ? 1 : 0);
        _box.SetResourceReference(Border.BorderBrushProperty, PDColor.Stroke);
        Children.Add(_box);
    }

    public PDGroup(string title, params UIElement?[] lines) : this(title, "", null, lines) { }

    /// <summary>Other words above the settings, once they matter.</summary>
    public string Caption { set { if (_caption is not null) _caption.Text = value; } }

    /// <summary>Other settings in it.</summary>
    public void Set(params UIElement?[] lines) => _box.Child = new PDLines(lines);

    /// <summary>Pointed at from the sidebar: an outline for a moment, seen also when nothing scrolled.</summary>
    internal void Point()
    {
        var ring = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(PDRadius.Group), IsHitTestVisible = false, Margin = new Thickness(0, -3, 0, -3) };
        ring.SetResourceReference(Border.BorderBrushProperty, PDColor.Accent);
        var lines = _box.Child;
        _box.Child = null;
        var both = new Grid();
        both.Children.Add(lines);
        both.Children.Add(ring);
        _box.Child = both;
        new PDLater(TimeSpan.FromSeconds(1.2), () =>
        {
            if (_box.Child != both) return;
            both.Children.Clear();
            _box.Child = lines;
        }).Start();
    }
}

/// <summary>
/// Small explaining words. More than two lines fold behind "More", so a long explanation never pushes the settings away. `code` between backticks is drawn as code.
/// A screen reader always hears all of it.
/// </summary>
public sealed class PDCaption : Panel
{
    /// <summary>What the folding button says, for the whole app: set it once for another language.</summary>
    public sealed record Words(string More = "More", string Less = "Less", string MoreTip = "Show all of it", string LessTip = "Fold these words");
    public static Words Said { get; set; } = new();

    private const double Apart = 6;
    private readonly TextBlock _words;
    private readonly Button _fold = new();
    private bool _open;

    public PDCaption(string text)
    {
        _words = PD.Marked(text, PDFont.Caption, PDColor.SecondaryInk, lines: 2);
        _words.MaxHeight = double.PositiveInfinity;  // set when folded
        _words.VerticalAlignment = VerticalAlignment.Top;
        _fold.SetResourceReference(StyleProperty, "PD.Bare");
        _fold.Click += (_, _) => { _open = !_open; Paint(); InvalidateMeasure(); };
        Children.Add(_words);
        Children.Add(_fold);
        Paint();
    }

    public string Text { set { PD.Mark(_words, value); InvalidateMeasure(); } }

    private void Paint()
    {
        var words = _open ? Said.Less : Said.More;
        _fold.Content = PD.Text(words, PDFont.Caption with { Weight = FontWeights.Bold }, PDColor.Accent);
        _fold.Named(words, _open ? Said.LessTip : Said.MoreTip).Tip(_open ? Said.LessTip : Said.MoreTip);
    }

    protected override Size MeasureOverride(Size room)
    {
        var two = _words.LineHeight * 2.4;
        _words.Measure(new Size(room.Width, double.PositiveInfinity));
        var folds = _words.DesiredSize.Height > two;
        _fold.Visibility = folds ? Visibility.Visible : Visibility.Collapsed;
        _fold.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (!folds) return _words.DesiredSize;
        _words.Measure(new Size(Math.Max(0, room.Width - _fold.DesiredSize.Width - Apart), _open ? double.PositiveInfinity : two));
        return new Size(room.Width, _words.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var fold = _fold.Visibility == Visibility.Visible ? _fold.DesiredSize : default;
        _words.Arrange(new Rect(0, 0, Math.Max(0, size.Width - (fold.Width > 0 ? fold.Width + Apart : 0)), size.Height));
        if (fold.Width > 0) _fold.Arrange(new Rect(size.Width - fold.Width, size.Height - fold.Height, fold.Width, fold.Height));
        return size;
    }
}

/// <summary>Lines with a hairline between the ones that show.</summary>
internal sealed class PDLines : Panel
{
    public PDLines(IEnumerable<UIElement?> lines)
    {
        foreach (var l in lines)
        {
            if (l is null) continue;
            Children.Add(l);
            l.IsVisibleChanged += (_, _) => InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size room)
    {
        double y = 0, w = 0;
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(room.Width, double.PositiveInfinity));
            y += c.DesiredSize.Height;
            w = Math.Max(w, c.DesiredSize.Width);
        }
        return new Size(double.IsInfinity(room.Width) ? w : room.Width, y);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double y = 0;
        foreach (UIElement c in InternalChildren)
        {
            c.Arrange(new Rect(0, y, size.Width, c.DesiredSize.Height));
            y += c.DesiredSize.Height;
        }
        InvalidateVisual();
        return size;
    }

    protected override void OnRender(DrawingContext d)
    {
        double y = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (c.DesiredSize.Height <= 0) continue;
            if (y > 0) d.DrawRectangle((Brush)FindResource(PDColor.Stroke), null, new Rect(16, Math.Round(y), Math.Max(0, ActualWidth - 32), 1));
            y += c.DesiredSize.Height;
        }
    }
}

/// <summary>
/// One setting: its name, a few words under it when the name is not enough, and its control at the right; the control goes under the name when both do not fit.
/// Ready ones: <see cref="PDToggle"/>, <see cref="PDPicker{T}"/>, <see cref="PDStepper"/>, <see cref="PDField"/>, <see cref="PDSecret"/>.
/// </summary>
public class PDLine : Panel
{
    private const double PadX = 16, Apart = 14, Least = 170;
    private readonly PDStack _words;
    private readonly FrameworkElement? _control;
    private readonly TextBlock _problem;
    private readonly DockPanel _problemRow;
    private readonly string _title;
    private bool _under;

    public PDLine(string title, string caption = "", FrameworkElement? control = null, string? glyph = null, bool said = false)
    {
        _title = title;
        _control = control;
        _problem = PD.Text("", PDFont.Caption with { Weight = FontWeights.SemiBold }, PDColor.RoleInk(PDRole.Fix), wrap: true);
        AutomationProperties.SetLiveSetting(_problem, AutomationLiveSetting.Assertive);
        _problemRow = PD.Fill(_problem, left: PD.Icon(PDGlyph.Warning, 12, PDColor.RoleInk(PDRole.Fix)).Margin(0, 0, 6));
        _problemRow.Visibility = Visibility.Collapsed;
        _words = PD.V(1, PD.Text(title, PDFont.BodyStrong), caption.Length > 0 ? PD.Marked(caption, PDFont.Caption, PDColor.SecondaryInk, wrap: true) : null);
        UIElement words = glyph is null ? _words : PD.Fill(_words, left: PD.Icon(glyph, 16, PDColor.SecondaryInk).Margin(0, 0, 12));
        Children.Add(words);
        Children.Add(_problemRow);
        if (control is not null)
        {
            Children.Add(control);
            if (!said && AutomationProperties.GetName(control).Length == 0) control.Named(title, PD.Unmarked(caption));
        }
        IsEnabledChanged += (_, _) =>
        {
            words.Opacity = IsEnabled ? 1 : 0.6;
            // A field or a drop-down pales by itself; twice, nobody can read it in dark.
            if (control is not null) control.Opacity = IsEnabled || control is Control ? 1 : 0.8;
        };
    }

    /// <summary>What is wrong with this setting, under it, over its whole width; "" when nothing is.</summary>
    public string Problem
    {
        get => _problem.Text;
        set
        {
            _problem.Text = value;
            _problemRow.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_control is not null) AutomationProperties.SetItemStatus(_control, value);
        }
    }

    protected override Size MeasureOverride(Size room)
    {
        var width = double.IsInfinity(room.Width) ? 520 : room.Width;
        var words = InternalChildren[0];
        double inside = Math.Max(0, width - 2 * PadX);
        _problemRow.Measure(new Size(inside, double.PositiveInfinity));
        if (_control is null)
        {
            words.Measure(new Size(inside, double.PositiveInfinity));
            _row = Math.Max(42, words.DesiredSize.Height + 16);
        }
        else
        {
            _control.Measure(new Size(inside, double.PositiveInfinity));
            var control = _control.DesiredSize;
            words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _under = inside - control.Width - Apart < Math.Min(Least, words.DesiredSize.Width);
            words.Measure(new Size(_under ? inside : inside - control.Width - Apart, double.PositiveInfinity));
            _row = _under ? words.DesiredSize.Height + control.Height + 24 : Math.Max(42, Math.Max(words.DesiredSize.Height + 16, control.Height + 10));
        }
        return new Size(width, _row + (_problemRow.DesiredSize.Height > 0 ? _problemRow.DesiredSize.Height + 7 : 0));
    }

    private double _row;

    protected override Size ArrangeOverride(Size size)
    {
        var words = InternalChildren[0];
        double inside = Math.Max(0, size.Width - 2 * PadX);
        // Taller than it asks for, beside a taller neighbour: its words and control stay in the middle.
        var problem = _problemRow.DesiredSize.Height;
        var row = Math.Max(_row, size.Height - (problem > 0 ? problem + 7 : 0));
        _problemRow.Arrange(new Rect(PadX, row - 2, inside, problem));
        if (_control is null)
        {
            Middle(words, row, inside);
            return size;
        }
        var c = _control.DesiredSize;
        if (_under)
        {
            words.Arrange(new Rect(PadX, 8, inside, words.DesiredSize.Height));
            _control.Arrange(new Rect(PadX + inside - Math.Min(c.Width, inside), 8 + words.DesiredSize.Height + 8, Math.Min(c.Width, inside), c.Height));
        }
        else
        {
            Middle(words, row, inside - c.Width - Apart);
            _control.Arrange(new Rect(PadX + inside - c.Width, (row - c.Height) / 2, c.Width, c.Height));
        }
        return size;
    }

    private static void Middle(UIElement e, double height, double width) => e.Arrange(new Rect(PadX, (height - e.DesiredSize.Height) / 2 - 0.5, width, e.DesiredSize.Height));

    protected string Title => _title;
}

/// <summary>Two settings side by side in one line of a group.</summary>
public sealed class PDPair : Grid
{
    public PDPair(PDLine left, PDLine right)
    {
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        ColumnDefinitions.Add(new ColumnDefinition());
        var line = new Border { Margin = new Thickness(0, 9, 0, 9) }.Color(Border.BackgroundProperty, PDColor.Stroke);
        SetColumn(line, 1);
        SetColumn(right, 2);
        Children.Add(left);
        Children.Add(line);
        Children.Add(right);
    }
}

/// <summary>A setting that is on or off. Name it by what is so when it is on: "Start with Windows". The whole line can be clicked.</summary>
public sealed class PDToggle : PDLine
{
    private readonly CheckBox _box;
    private bool _setting;

    public PDToggle(string title, bool on, Action<bool> changed, string caption = "") : this(title, on, changed, caption, new CheckBox()) { }

    private PDToggle(string title, bool on, Action<bool> changed, string caption, CheckBox box) : base(title, caption, box)
    {
        _box = box;
        box.SetResourceReference(StyleProperty, "PD.Switch");
        box.IsChecked = on;
        box.Checked += (_, _) => { if (!_setting) changed(true); };
        box.Unchecked += (_, _) => { if (!_setting) changed(false); };
        Background = Brushes.Transparent;
        MouseLeftButtonUp += (_, e) =>
        {
            if (!e.Handled && box.IsEnabled) box.IsChecked = box.IsChecked != true;
        };
    }

    /// <summary>Sets it without telling the app: what was asked for did not work.</summary>
    public bool On
    {
        get => _box.IsChecked == true;
        set { _setting = true; _box.IsChecked = value; _setting = false; }
    }
}

/// <summary>One of several values, in a drop-down.</summary>
public sealed class PDPicker<T> : PDLine
{
    public ComboBox Box { get; }

    public PDPicker(string title, IEnumerable<(T Value, string Words)> options, T value, Action<T> changed, string caption = "") : this(title, options, value, changed, caption, new ComboBox()) { }

    private PDPicker(string title, IEnumerable<(T Value, string Words)> options, T value, Action<T> changed, string caption, ComboBox box) : base(title, caption, box)
    {
        Box = box;
        foreach (var (v, words) in options)
        {
            box.Items.Add(new ComboBoxItem { Content = words, Tag = v });
            if (EqualityComparer<T>.Default.Equals(v, value)) box.SelectedIndex = box.Items.Count - 1;
        }
        box.MaxWidth = 300;
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is ComboBoxItem { Tag: T v }) changed(v); };
        box.PassWheelOn(() => !box.IsDropDownOpen);
    }
}

/// <summary>
/// The value in a closed drop-down: words that end in "…" when they are too long. WPF gives a picture of an entry made of a text block, which stands in the
/// middle and is cut through a letter.
/// </summary>
internal sealed class PDPicked : IValueConverter
{
    public object? Convert(object? value, Type type, object? parameter, CultureInfo culture)
    {
        var text = value as string ?? (value is Rectangle { Fill: VisualBrush { Visual: TextBlock t } } ? AutomationProperties.GetName(t) is { Length: > 0 } name ? name : t.Text : null);
        if (text is null) return value;
        var words = PD.Inside(text, PDFont.Body.Size);
        words.FlowDirection = PD.Direction(text);
        return words;
    }

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>A small choice between two to four views: "Day", "Week", "Month".</summary>
public sealed class PDSegments<T> : Border
{
    internal Action<int> Move { get; }

    public PDSegments(string name, IEnumerable<(T Value, string Words)> options, T value, Action<T> changed)
    {
        var row = PD.H(2);
        List<RadioButton> all = [];
        void Tabs() => all.ForEach(b => b.IsTabStop = b == (all.Find(one => one.IsChecked == true) ?? all[0]));
        foreach (var (v, words) in options)
        {
            var text = PD.Text(words, PDFont.SmallStrong);
            var face = new Border { Child = text, CornerRadius = new CornerRadius(7), Padding = new Thickness(11, 0, 11, 1), Height = 24, Background = Brushes.Transparent };
            var b = new RadioButton { Content = face, IsChecked = EqualityComparer<T>.Default.Equals(v, value) };
            b.SetResourceReference(StyleProperty, "PD.Bare");
            void Paint()
            {
                if (b.IsChecked == true) face.SetResourceReference(BackgroundProperty, PDColor.Accent);
                else face.Background = Brushes.Transparent;
                text.SetResourceReference(TextBlock.ForegroundProperty, b.IsChecked == true ? PDColor.OnAccent : PDColor.Ink);
            }
            b.Unchecked += (_, _) => Paint();
            b.Checked += (_, _) => { Paint(); Tabs(); changed(v); };
            Paint();
            all.Add(b);
            row.Children.Add(b.Named(words, name));
        }
        Tabs();
        // The choice goes with the arrows, as in Windows' own radio buttons.
        row.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
            e.Handled = true;
            Move!(e.Key == Key.Down || e.Key == (FlowDirection == FlowDirection.RightToLeft ? Key.Left : Key.Right) ? 1 : -1);
        };
        Move = by =>
        {
            var next = all[(Math.Max(0, all.FindIndex(b => b.IsChecked == true)) + by + all.Count) % all.Count];
            next.IsChecked = true;
            next.Focus();
        };
        Child = row;
        Padding = new Thickness(2);
        CornerRadius = new CornerRadius(9);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(BackgroundProperty, PDColor.Soft);
        this.Named(name);
    }
}

/// <summary>A number with small steps, with the value as people say it: "80%".</summary>
public sealed class PDStepper : PDLine
{
    public PDStepper(string title, int value, int least, int most, int step, Func<int, string> words, Action<int> changed, string caption = "")
        : base(title, caption, new Control(title, value, least, most, step, words, changed), said: true) { }

    private sealed class Control : Border
    {
        public Control(string title, int value, int least, int most, int step, Func<int, string> words, Action<int> changed)
        {
            var text = PD.Text(words(value), PDFont.Body);
            (text.MinWidth, text.TextAlignment, text.Margin) = (44, TextAlignment.Center, new Thickness(0, 0, 0, 2));  // level with − and +
            AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
            PDButton? less = null, more = null;
            void By(int d)
            {
                value = Math.Clamp(value + d, least, most);
                text.Text = words(value);
                (less!.IsEnabled, more!.IsEnabled) = (value > least, value < most);
                changed(value);
            }
            less = PDButton.OnlyIcon(PDGlyph.Remove, $"{title}: less", () => By(-step), PDButtonKind.Quiet, 12);
            more = PDButton.OnlyIcon(PDGlyph.Add, $"{title}: more", () => By(step), PDButtonKind.Quiet, 12);
            (less.IsEnabled, more.IsEnabled) = (value > least, value < most);
            Child = PD.H(6, less, text, more);
        }
    }
}

/// <summary>Words the user types. An error goes to <see cref="PDLine.Problem"/>, a button beside it in <c>button</c>.</summary>
public sealed class PDField : PDLine
{
    public TextBox Box { get; }

    /// <param name="hint">An example, or what an empty field means.</param>
    /// <param name="changed">At every key.</param>
    public PDField(string title, string text, Action<string> changed, string hint = "", string caption = "", double width = 270, bool mono = false, UIElement? button = null)
        : this(title, text, changed, hint, caption, width, mono, button, new TextBox()) { }

    private PDField(string title, string text, Action<string> changed, string hint, string caption, double width, bool mono, UIElement? button, TextBox box)
        : base(title, caption, button is null ? box : PD.H(8, box, button), said: true)
    {
        Box = box;
        (box.Width, box.Text) = (width, text);
        if (mono) (box.FontFamily, box.FontSize) = (PDFont.MonoFamily, 13);
        PDHint.SetText(box, hint);
        box.Named(title, caption.Length > 0 ? PD.Unmarked(caption) : hint);
        box.FlowDirection = mono ? FlowDirection.LeftToRight : PD.Direction(text);
        box.TextChanged += (_, _) =>
        {
            if (!mono) box.FlowDirection = PD.Direction(box.Text);
            changed(box.Text);
        };
    }
}

/// <summary>A password or a key. The saved one is never shown: <c>hint</c> says that there is one.</summary>
public sealed class PDSecret : PDLine
{
    public PasswordBox Box { get; }

    public PDSecret(string title, Action<string> changed, string hint = "", string caption = "", double width = 270, UIElement? button = null) : this(title, changed, hint, caption, width, button, new PasswordBox()) { }

    private PDSecret(string title, Action<string> changed, string hint, string caption, double width, UIElement? button, PasswordBox box) : base(title, caption, button is null ? box : PD.H(8, box, button), said: true)
    {
        Box = box;
        box.Width = width;
        PDHint.SetText(box, hint);
        box.Named(title, hint.Length > 0 ? hint : PD.Unmarked(caption));
        box.PasswordChanged += (_, _) => changed(box.Password);
    }
}

/// <summary>A keyboard shortcut that works everywhere: click, press it, done; Escape keeps the old one, Delete removes it. "Ctrl+Alt+Shift+C"; "" = none.</summary>
public sealed class PDShortcut : PDLine
{
    /// <param name="recording">true while keys are read: the app turns its own shortcuts off, so the same one can be pressed again.</param>
    public PDShortcut(string title, string value, Action<string> changed, Action<bool>? recording = null, string caption = "") : base(title, caption, new Recorder(title, value, changed, recording), said: true) { }

    private sealed class Recorder : Border
    {
        private readonly PDButton _button, _clear;
        private string _value;
        private bool _on;
        private readonly Action<bool>? _recording;

        public Recorder(string title, string value, Action<string> changed, Action<bool>? recording)
        {
            (_value, _recording) = (value, recording);
            _button = new PDButton("", () => Record(!_on), "Click, then press the keys", small: true) { MinWidth = 150 };
            _clear = PDButton.OnlyIcon(PDGlyph.Close, "Remove shortcut", Remove, size: 11);
            Child = PD.H(4, _button, _clear);
            _button.PreviewKeyDown += (_, e) =>
            {
                if (!_on) return;
                e.Handled = true;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) { Record(false); return; }
                if (key == Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift) { Record(false); e.Handled = false; return; }
                if (key is Key.Delete or Key.Back && Keyboard.Modifiers == ModifierKeys.None)
                {
                    Record(false);
                    if (_value.Length > 0) Remove();
                    return;
                }
                if (Words(key) is not { } name)
                {
                    _button.Label(Held() is { Length: > 0 } held ? held + "…" : Ask);
                    return;
                }
                if (Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift) { _button.Label("Add Ctrl, Alt or Win"); return; }
                _value = Held() + name;
                Record(false);
                changed(_value);
            };
            _button.PreviewKeyUp += (_, e) =>
            {
                if (!_on) return;
                e.Handled = true;  // Space or Enter would click the button again
                if (Keyboard.Modifiers == ModifierKeys.None) _button.Label(Ask);
            };
            _button.LostKeyboardFocus += (_, _) => Record(false);
            Title = title;
            Show();

            void Remove()
            {
                _value = "";
                changed("");
                Show();
            }
        }

        private const string Ask = "Type shortcut…";
        private string Title { get; }

        private void Record(bool on)
        {
            if (_on == on) return;
            _on = on;
            _recording?.Invoke(on);
            Show();
        }

        private void Show()
        {
            _button.Label(_on ? Ask : _value.Length > 0 ? _value.Replace("+", " + ") : "Record Shortcut");
            _button.SetResourceReference(StyleProperty, _on ? "PD.Tinted" : "PD.Quiet");
            _button.Named($"{Title}: {(_value.Length > 0 ? _value : "none")}", "Click, then press the keys. Escape keeps the old shortcut, Delete removes it.");
            _clear.Visibility = _value.Length > 0 && !_on ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string Held()
        {
            var m = Keyboard.Modifiers;
            var win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
            return (m.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (m.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (win ? "Win+" : "");
        }

        private static string? Words(Key k) => k switch
        {
            >= Key.A and <= Key.Z or >= Key.F1 and <= Key.F24 => k.ToString(),
            >= Key.D0 and <= Key.D9 => k.ToString()[1..],
            >= Key.NumPad0 and <= Key.NumPad9 => k.ToString(),
            Key.Space or Key.Insert or Key.Delete or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Left or Key.Up or Key.Right or Key.Down or Key.Pause => k == Key.PageDown ? "PageDown" : k.ToString(),
            _ => null,
        };
    }
}

/// <summary>Anything else in a group, between hairlines: an editor, a row of buttons.</summary>
public sealed class PDBlock : Border
{
    public PDBlock(UIElement content)
    {
        Child = content;
        Padding = new Thickness(16, 9, 16, 10);
    }
}

/// <summary>Nothing in a group yet: what would be here and the button that adds the first one.</summary>
public sealed class PDNothing : Border
{
    public PDNothing(string text, string? glyph = null, UIElement? action = null)
    {
        if (glyph is null) { Child = PD.Fill(PD.Text(text, PDFont.Body, PDColor.SecondaryInk, wrap: true), right: action); Padding = new Thickness(16, 10, 12, 11); return; }
        var words = PD.Text(text, PDFont.Body, PDColor.SecondaryInk, wrap: true);
        words.TextAlignment = TextAlignment.Center;
        Child = PD.V(10, PD.Icon(glyph, 22, PDColor.Accent), words, action is null ? null : new Border { Child = action, HorizontalAlignment = HorizontalAlignment.Center });
        Padding = new Thickness(16, 20, 16, 20);
    }
}

/// <summary>A row of a <see cref="PDList"/>. Sign makes a fresh visual in place of Glyph. Said gives the title its own writing direction.
/// Control makes what the user can press at the right: a small button, a drop-down. Keep both functions in a field: a new one makes the row again.</summary>
public sealed record PDListItem(string Id, string Title, string Text = "", string? Glyph = null, bool Off = false,
    string Side = "", PDPill? Pill = null, Func<UIElement?>? Sign = null, bool Said = false, Func<UIElement?>? Control = null)
{
    public void Deconstruct(out string id, out string title, out string text, out string? glyph, out bool off) =>
        (id, title, text, glyph, off) = (Id, Title, Text, Glyph, Off);
}

/// <summary>A list to select in, with + and − under it: beside an editor (it fills the height), or in a group.</summary>
public sealed class PDList : Border
{
    private readonly ListBox _list = new() { Padding = new Thickness(0, 5, 0, 5) };
    private readonly ObservableCollection<Item> _rows = [];
    private readonly PDButton _remove;
    private readonly Func<string, bool> _removable;
    private readonly Action<string, int>? _moved;
    private readonly Func<string, IReadOnlyList<PDMenuEntry?>>? _menu;
    private readonly Action<string>? _opened;
    private readonly string _removeTip, _inUseTip;
    private readonly Border _end = new();
    private bool _filling;

    private readonly Border _dropLine = new() { Height = 2, Visibility = Visibility.Collapsed, SnapsToDevicePixels = true };
    private readonly DispatcherTimer _edgeScroll = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private Item? _pressed;
    private Point _pressPoint;
    private int _dropIndex = -1;

    /// <param name="selected">The chosen item's id.</param>
    /// <param name="removable">false for an item that is in use: − is off, with <paramref name="inUseTip"/>.</param>
    /// <param name="moved">The item's id and its zero-based index in the new order. Keep that order in the app.</param>
    /// <param name="menu">The entries for a row, made when its menu opens.</param>
    /// <param name="opened">The item's id on double-click, Enter or F2.</param>
    /// <param name="addMenu">The entries for +, when it opens a menu instead of calling <paramref name="add"/>.</param>
    public PDList(string name, Action<string> selected, string addTip, Action add, string removeTip, Action<string> remove,
        Func<string, bool>? removable = null, string inUseTip = "", Action<string, int>? moved = null,
        Func<string, IReadOnlyList<PDMenuEntry?>>? menu = null, Action<string>? opened = null, Func<IReadOnlyList<PDMenuEntry?>>? addMenu = null)
    {
        _removable = removable ?? (_ => true);
        (_moved, _menu, _opened) = (moved, menu, opened);
        _list.ItemsSource = _rows;
        _list.SetResourceReference(StyleProperty, "PD.List");
        _list.Named(name);
        _list.PassWheelOn(() => !PD.Scrolls(_list));
        _remove = PDButton.OnlyIcon(PDGlyph.Remove, removeTip, () => { if (Selected is { } id) remove(id); }, PDButtonKind.Quiet, 13);
        (_removeTip, _inUseTip) = (removeTip, inUseTip.Length > 0 ? inUseTip : removeTip);
        _list.SelectionChanged += (_, _) =>
        {
            if (_filling) return;
            Update();
            if (Selected is { } id) selected(id);
        };
        _list.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete || OnControl(e) || !_remove.IsEnabled || Selected is not { } id) return;
            e.Handled = true;
            remove(id);
        };
        if (moved is not null || menu is not null || opened is not null)
            _list.PreviewKeyDown += (_, e) => e.Handled = !OnControl(e) && Press(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        if (menu is not null)
            _list.PreviewMouseRightButtonUp += (_, e) =>
            {
                if (Hit(e) is not { } row) return;
                e.Handled = true;
                if (Choose(row) is { } chosen) ShowMenu(chosen, menu(chosen.Data.Id), PlacementMode.MousePoint);
            };
        if (moved is not null || opened is not null) _list.PreviewMouseLeftButtonDown += PointerDown;

        var plus = PDButton.OnlyIcon(PDGlyph.Add, addTip, addMenu is null ? add : () => { }, PDButtonKind.Quiet, 13);
        if (addMenu is not null) plus.Click += (_, _) => ShowMenu(plus, addMenu(), PlacementMode.Bottom);
        var bar = new Border { Child = PD.Fill(PD.H(8, plus, _remove), right: _end), Padding = new Thickness(12, 9, 12, 10), BorderThickness = new Thickness(0, 1, 0, 0) };
        bar.SetResourceReference(BorderBrushProperty, PDColor.Stroke);
        Child = PD.Fill(moved is null ? _list : WithDrag(), bottom: bar);
        CornerRadius = new CornerRadius(PDRadius.Group);
        SetResourceReference(BackgroundProperty, PDColor.Soft);
        Update();
    }

    /// <summary>The least height of a row; 0: as high as its words.</summary>
    public double RowHeight { get; init; }

    /// <summary>At the right of + and −: small buttons for the whole list.</summary>
    public UIElement? End { get => _end.Child; set => _end.Child = value; }

    internal void FocusSelected() => (_list.SelectedItem as ListBoxItem)?.Focus();

    public string? Selected => (_list.SelectedItem as Item)?.Data.Id;

    /// <summary>Updates the rows and keeps the selection by id.</summary>
    public void Set(IEnumerable<PDListItem> items) => Set(items, Selected);

    /// <summary>Updates the rows and sets the selection without calling the app.</summary>
    public void Set(IEnumerable<PDListItem> items, string? selected)
    {
        var next = items.ToArray();
        var changed = !_rows.Select(row => row.Data).SequenceEqual(next);
        var chosen = Array.FindLastIndex(next, item => item.Id == selected);
        if (!changed && _list.SelectedIndex == chosen)
        {
            // Whether a row is in use can change independently of its words.
            Update();
            return;
        }

        if (_edgeScroll.IsEnabled) StopDrag();
        var scroll = Scroll;
        var offset = scroll?.VerticalOffset ?? 0;
        var focused = _list.IsKeyboardFocusWithin;
        var previous = _list.SelectedItem;
        _filling = true;
        try
        {
            if (changed) Fill(next);
            if (_pressed is not null && !_rows.Contains(_pressed)) _pressed = null;
            _list.SelectedIndex = chosen;
            if (focused && (!_list.IsKeyboardFocusWithin || _list.SelectedItem != previous))
            {
                _list.UpdateLayout();
                (_list.SelectedItem as Control ?? _list).Focus();
            }
            scroll?.ScrollToVerticalOffset(offset);
        }
        finally { _filling = false; }
        Update();
    }

    private void Fill(PDListItem[] next)
    {
        var available = _rows.ToList();
        var order = new Item[next.Length];
        for (int i = 0; i < next.Length; i++)
        {
            var data = next[i];
            var at = available.FindIndex(row => row.Data.Id == data.Id);
            order[i] = at < 0 ? new Item { MinHeight = RowHeight } : available[at];
            if (at >= 0) available.RemoveAt(at);
            if (order[i].Data != data) order[i].DetachPill();
        }
        foreach (var row in available)
        {
            row.DetachPill();
            _rows.Remove(row);
        }
        for (int i = 0; i < next.Length; i++)
        {
            var row = order[i];
            if (row.Data != next[i]) row.Set(next[i]);
            var at = _rows.IndexOf(row);
            if (at < 0) _rows.Insert(i, row);
            else if (at != i) _rows.Move(at, i);
        }
    }

    /// <summary>Passes a key to the selected row. Returns true when the list handled it.</summary>
    public bool Press(Key key, ModifierKeys keys = ModifierKeys.None)
    {
        if (key == Key.Escape && _edgeScroll.IsEnabled)
        {
            StopDrag();
            return true;
        }
        if (_list.SelectedItem is not Item row) return false;
        switch (key)
        {
            case Key.Up or Key.Down when keys == ModifierKeys.Alt && _moved is not null:
                Move(row, _list.SelectedIndex + (key == Key.Up ? -1 : 1));
                return true;
            case Key.F2 or Key.Enter when keys == ModifierKeys.None && _opened is not null:
                _opened(row.Data.Id);
                return true;
            case Key.Apps when keys == ModifierKeys.None && _menu is not null:
            case Key.F10 when keys == ModifierKeys.Shift && _menu is not null:
                ShowMenu(row, _menu(row.Data.Id), PlacementMode.Bottom);
                return true;
            default: return false;
        }
    }

    private Item? Choose(Item row)
    {
        var id = row.Data.Id;
        _list.SelectedItem = row;
        if (_list.SelectedItem is not Item chosen || chosen.Data.Id != id) return null;
        chosen.Focus();
        return chosen;
    }

    private static void ShowMenu(FrameworkElement target, IReadOnlyList<PDMenuEntry?> entries, PlacementMode placement)
    {
        var menu = PDMenu.Make(entries);
        if (menu.Items.Count == 0) return;
        menu.Named(AutomationProperties.GetName(target));
        (menu.PlacementTarget, menu.Placement) = (target, placement);
        menu.IsOpen = true;
    }

    private void Move(Item row, int to)
    {
        var from = _rows.IndexOf(row);
        if (from < 0 || to < 0 || to >= _rows.Count || from == to) return;
        var id = row.Data.Id;
        _filling = true;
        try
        {
            _rows.Move(from, to);
            _list.SelectedItem = row;
            FocusSelected();
        }
        finally { _filling = false; }
        _moved!(id, to);
        if (_list.SelectedItem is not Item chosen || chosen.Data.Id != id) return;
        _list.ScrollIntoView(chosen);
        var at = _list.SelectedIndex;
        if (at != from)
            UIElementAutomationPeer.CreatePeerForElement(_list)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
                AutomationNotificationProcessing.MostRecent, $"{chosen.Data.Title}, position {at + 1} of {_rows.Count}", "PDList.Move");
    }

    private ScrollViewer? Scroll => _list.Template?.FindName("PART_ScrollViewer", _list) as ScrollViewer;

    private Item? Hit(MouseEventArgs e) => e.OriginalSource is DependencyObject source
        ? ItemsControl.ContainerFromElement(_list, source) as Item : null;

    /// <summary>It happened on what the user can press in a row, also in the list that a drop-down opened.</summary>
    private static bool OnControl(RoutedEventArgs e)
    {
        for (var at = e.OriginalSource as DependencyObject; at is not null and not Item; at = (at is Visual ? VisualTreeHelper.GetParent(at) : null) ?? LogicalTreeHelper.GetParent(at))
            if (at is ControlPlace) return true;
        return false;
    }

    private sealed class ControlPlace : Border;

    // With controls in the rows Tab goes from the chosen row to its own control, then out of the list.
    private void Tabs()
    {
        var any = _rows.Any(row => row.Place is not null);
        KeyboardNavigation.SetTabNavigation(_list, any ? KeyboardNavigationMode.Local : KeyboardNavigationMode.Once);
        _list.IsTabStop = !any;
        var stop = _list.SelectedItem as Item ?? _rows.FirstOrDefault();
        foreach (var row in _rows)
        {
            row.IsTabStop = !any || row == stop;
            if (row.Place is { } place) KeyboardNavigation.SetTabNavigation(place, row == stop ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
        }
    }

    private void PointerDown(object sender, MouseButtonEventArgs e)
    {
        if (OnControl(e)) { _pressed = null; return; }
        _pressed = Hit(e);
        _pressPoint = e.GetPosition(_list);
        if (e.ClickCount != 2 || _opened is null || _pressed is not { } row) return;
        _pressed = null;
        var id = row.Data.Id;
        e.Handled = true;
        Choose(row);
        _opened(id);
    }

    private Grid WithDrag()
    {
        _dropLine.SetResourceReference(BackgroundProperty, PDColor.Accent);
        var overlay = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Children = { _dropLine } };
        _list.PreviewMouseMove += PointerMove;
        _list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_edgeScroll.IsEnabled || _pressed is not { } row) { _pressed = null; return; }
            PlaceDrop(e.GetPosition(_list));
            var to = _dropIndex;
            var from = _rows.IndexOf(row);
            StopDrag();
            e.Handled = true;
            Move(row, to > from ? to - 1 : to);
        };
        _list.LostMouseCapture += (_, e) => { if (e.OriginalSource == _list) StopDrag(); };
        _list.Unloaded += (_, _) => StopDrag();
        _list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) =>
        {
            if (_edgeScroll.IsEnabled) PlaceDrop(Mouse.GetPosition(_list));
        }));
        _edgeScroll.Tick += (_, _) =>
        {
            var point = Mouse.GetPosition(_list);
            if (Scroll is not { } scroll) return;
            var view = Viewport(scroll);
            if (!view.Contains(point)) return;
            var edge = Math.Min(24, view.Height / 3);
            if (point.Y < view.Top + edge && scroll.VerticalOffset > 0)
                scroll.ScrollToVerticalOffset(Math.Max(0, scroll.VerticalOffset - 12));
            else if (point.Y > view.Bottom - edge && scroll.VerticalOffset < scroll.ScrollableHeight)
                scroll.ScrollToVerticalOffset(Math.Min(scroll.ScrollableHeight, scroll.VerticalOffset + 12));
        };
        return new Grid { Children = { _list, overlay } };
    }

    private void PointerMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { StopDrag(); return; }
        if (_pressed is null) return;
        var point = e.GetPosition(_list);
        if (!_edgeScroll.IsEnabled)
        {
            var distance = point - _pressPoint;
            if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (!Mouse.Capture(_list)) return;
            _edgeScroll.Start();
        }
        e.Handled = true;
        PlaceDrop(point);
    }

    private Rect Viewport(ScrollViewer scroll) => new(0, _list.Padding.Top, scroll.ViewportWidth, scroll.ViewportHeight);

    private void PlaceDrop(Point point)
    {
        if (_rows.Count == 0 || Scroll is not { } scroll || !Viewport(scroll).Contains(point))
        {
            _dropIndex = -1;
            _dropLine.Visibility = Visibility.Collapsed;
            return;
        }

        int index = 0;
        while (index < _rows.Count && point.Y >= _rows[index].TranslatePoint(new Point(0, _rows[index].ActualHeight / 2), _list).Y)
            index++;
        _dropIndex = index;
        var last = index == _rows.Count;
        var row = _rows[last ? index - 1 : index];
        var edge = row.TranslatePoint(new Point(0, last ? row.ActualHeight + row.Margin.Bottom : -row.Margin.Top), _list);
        var view = Viewport(scroll);
        Canvas.SetLeft(_dropLine, edge.X);
        Canvas.SetTop(_dropLine, Math.Clamp(edge.Y - _dropLine.Height / 2, view.Top, Math.Max(view.Top, view.Bottom - _dropLine.Height)));
        _dropLine.Width = row.ActualWidth;
        _dropLine.Visibility = Visibility.Visible;
    }

    private void StopDrag()
    {
        _pressed = null;
        if (!_edgeScroll.IsEnabled) return;
        _edgeScroll.Stop();
        _dropLine.Visibility = Visibility.Collapsed;
        _dropIndex = -1;
        if (_list.IsMouseCaptured) _list.ReleaseMouseCapture();
    }

    private void Update()
    {
        var ok = Selected is { } id && _removable(id);
        if (!Equals(_remove.ReadLocalValue(IsEnabledProperty), ok)) _remove.IsEnabled = ok;
        var tip = Selected is null || ok ? _removeTip : _inUseTip;
        if (!Equals(_remove.ToolTip, tip)) _remove.Tip(tip);
        Tabs();
    }

    private sealed class Item : ListBoxItem
    {
        public PDListItem Data { get; private set; } = null!;
        private Border? _pill;
        public ControlPlace? Place { get; private set; }

        public Item() => SetResourceReference(StyleProperty, "PD.CardItem");

        public void DetachPill()
        {
            // A changed row may be handed the same pill again.
            if (_pill is not null) _pill.Child = null;
        }

        public void Set(PDListItem data)
        {
            var ink = data.Off ? PDColor.SecondaryInk : PDColor.Ink;
            var title = data.Said ? PD.Said(data.Title, PDFont.BodyStrong, ink) : PD.Text(data.Title, PDFont.BodyStrong, ink);
            var words = PD.V(1, title, data.Text.Length > 0 ? PD.Text(data.Text, PDFont.Small, PDColor.SecondaryInk, lines: 2) : null);
            words.VerticalAlignment = VerticalAlignment.Center;
            var sign = data.Sign?.Invoke();
            var leading = sign is not null ? new Border { Child = sign, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }.Margin(1, 0, 10)
                : data.Glyph is null ? null : (UIElement)PD.Icon(data.Glyph, PDFont.Title.Size, data.Off ? PDColor.SecondaryInk : PDColor.Accent).Margin(1, 0, 10);
            UIElement main = words;
            if (data.Side.Length > 0)
            {
                var side = PD.Text(data.Side, PDFont.Small, PDColor.SecondaryInk).Margin(8);
                side.MaxWidth = 200;
                Grid.SetColumn(side, 1);
                main = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } },
                    Children = { words, side }
                };
            }
            _pill = data.Pill is null ? null : new Border { Child = data.Pill, VerticalAlignment = VerticalAlignment.Center }.Margin(8);
            Place = data.Control?.Invoke() is { } control ? new ControlPlace { Child = control, VerticalAlignment = VerticalAlignment.Center }.Margin(8) : null;
            Content = leading is null && _pill is null && Place is null ? main : PD.Fill(main, left: leading, right: Place is null ? _pill : PD.H(0, _pill, Place));

            var pillText = (data.Pill?.Child as PDStack)?.Children.OfType<TextBlock>().LastOrDefault();
            var pillWords = pillText is null ? "" : AutomationProperties.GetName(pillText);
            if (pillWords.Length == 0) pillWords = pillText?.Text ?? "";
            this.Named(string.Join(", ", new[] { data.Title, data.Side, pillWords, data.Off ? "Off" : "" }.Where(s => s.Length > 0).Distinct()));
            AutomationProperties.SetHelpText(this, data.Text);
            Data = data;
        }
    }
}

/// <summary>At the bottom of an editor that has its own Save: what is wrong or what happened at the left, the buttons at the right.</summary>
public sealed class PDSaveBar : Border
{
    private readonly DockPanel _said = new();
    private readonly TextBlock _words = PD.Text("", PDFont.BodyStrong with { Size = 13 }, wrap: true);

    public PDSaveBar(params UIElement?[] buttons)
    {
        AutomationProperties.SetLiveSetting(_words, AutomationLiveSetting.Polite);
        Child = new Row(_said, PD.H(8, buttons));
        Padding = new Thickness(24, 12, 24, 13);
        BorderThickness = new Thickness(0, 1, 0, 0);
        SetResourceReference(BorderBrushProperty, PDColor.Stroke);
    }

    /// <summary>In words: a problem (coral), something that worked (green), or what goes on (grey, no role).</summary>
    public void Say(string words, PDRole? role = null)
    {
        _said.Children.Clear();
        _words.Text = words;
        if (words.Length == 0) return;
        var ink = role is { } r ? PDColor.RoleInk(r) : PDColor.SecondaryInk;
        _words.SetResourceReference(TextBlock.ForegroundProperty, ink);
        if (role is not null) _said.Children.Add(PD.Icon(role == PDRole.Ready ? PDGlyph.Check : PDGlyph.Warning, 13, ink).Margin(0, 0, 7));
        _said.Children.Add(_words);
    }

    /// <summary>The words beside the buttons, or over them when they would not fit in one line there.</summary>
    private sealed class Row : Panel
    {
        private bool _over;

        public Row(UIElement words, UIElement buttons)
        {
            Children.Add(words);
            Children.Add(buttons);
        }

        protected override Size MeasureOverride(Size room)
        {
            UIElement words = InternalChildren[0], buttons = InternalChildren[1];
            buttons.Measure(room);
            words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var beside = room.Width - buttons.DesiredSize.Width - 12;
            _over = words.DesiredSize.Width > beside;
            words.Measure(new Size(_over ? room.Width : Math.Max(0, beside), double.PositiveInfinity));
            return new Size(double.IsInfinity(room.Width) ? words.DesiredSize.Width + buttons.DesiredSize.Width + 12 : room.Width,
                _over ? words.DesiredSize.Height + 9 + buttons.DesiredSize.Height : Math.Max(words.DesiredSize.Height, buttons.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size size)
        {
            UIElement words = InternalChildren[0], buttons = InternalChildren[1];
            Size w = words.DesiredSize, b = buttons.DesiredSize;
            words.Arrange(_over ? new Rect(0, 0, size.Width, w.Height) : new Rect(0, (size.Height - w.Height) / 2, Math.Max(0, size.Width - b.Width - 12), w.Height));
            buttons.Arrange(new Rect(Math.Max(0, size.Width - b.Width), size.Height - b.Height, b.Width, b.Height));
            return size;
        }
    }
}

/// <summary>
/// What sets something up, or asks: a title and a line on the header's colours, the settings, and the buttons at the bottom, the main one last and filled.
/// The content of a <see cref="PDWindow"/>, or of <see cref="PDWindow.Ask"/>.
/// </summary>
public sealed class PDSetupSheet : DockPanel
{
    public PDSetupSheet(string title, string text, UIElement? content, IEnumerable<UIElement> buttons, UIElement? leading = null, bool scrolls = false, UIElement? sign = null)
    {
        UIElement words = PD.V(4, PD.Text(title, PDFont.Sentence with { Size = 21 }, wrap: true).Heading(1), text.Length > 0 ? PD.Marked(text, PDFont.Body, PDColor.SecondaryInk, wrap: true) : null);
        var top = new Border { Child = sign is null ? words : PD.Fill(words, left: new Border { Child = sign, Margin = new Thickness(0, 0, 16, 0) }), Padding = new Thickness(24, 14, 24, 15) };
        top.SetResourceReference(Border.BackgroundProperty, PDColor.Hero);
        UIElement[] all = [.. buttons];
        var foot = all.Length == 0 && leading is null ? null : new Border { Child = PD.Fill(leading ?? new Border(), right: PD.H(8, all)), Padding = new Thickness(24, 14, 24, 18) };
        if (scrolls && foot is not null)
        {
            foot.BorderThickness = new Thickness(0, 1, 0, 0);
            foot.SetResourceReference(Border.BorderBrushProperty, PDColor.Stroke);
        }
        SetResourceReference(BackgroundProperty, PDColor.Window);
        SetDock(top, Dock.Top);
        Children.Add(top);
        if (foot is not null)
        {
            SetDock(foot, Dock.Bottom);
            Children.Add(foot);
        }
        var body = new Border { Child = content, Padding = content is null ? new Thickness(0) : new Thickness(24, 18, 24, scrolls || foot is null ? 18 : 4) };
        Children.Add(scrolls ? new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } : body);
    }
}
