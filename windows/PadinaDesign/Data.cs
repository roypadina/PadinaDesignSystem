using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PadinaDesign;

/// <summary>A decorative usage bar. Put the value in words beside it.</summary>
public sealed class PDUsageBar : FrameworkElement
{
    private static readonly DependencyProperty TrackProperty = BrushProperty("Track");
    private static readonly DependencyProperty StrokeProperty = BrushProperty("Stroke");
    private static readonly DependencyProperty FillProperty = BrushProperty("Fill");
    private static readonly DependencyProperty InkProperty = BrushProperty("Ink");
    private double _percent;
    private double? _tick;
    private PDRole _role;

    /// <summary>Draws the given percentage in the role's colour.</summary>
    public PDUsageBar(double percent, PDRole role, double height = 6)
    {
        Height = height;
        IsHitTestVisible = false;
        SetResourceReference(TrackProperty, PDColor.Track);
        SetResourceReference(StrokeProperty, PDColor.Stroke);
        SetResourceReference(InkProperty, PDColor.Ink);
        (Percent, Role) = (percent, role);
    }

    /// <summary>The fill, clamped to 0 through 100.</summary>
    public double Percent
    {
        get => _percent;
        set { _percent = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 100); InvalidateVisual(); }
    }

    /// <summary>The role that supplies the fill colour.</summary>
    public PDRole Role
    {
        get => _role;
        set { _role = value; SetResourceReference(FillProperty, PDColor.RoleCircle(value)); }
    }

    /// <summary>A mark at a fraction of the track, or null to hide it.</summary>
    public double? Tick
    {
        get => _tick;
        set { _tick = value is double tick && !double.IsNaN(tick) ? Math.Clamp(tick, 0, 1) : null; InvalidateVisual(); }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var (width, height) = (ActualWidth, ActualHeight);
        if (width <= 0 || height <= 0 || GetValue(InkProperty) is not Brush ink) return;

        var edge = ink.CloneCurrentValue();
        edge.Opacity *= 0.35;
        void Capsule(double length, Brush? fill, Brush? stroke)
        {
            var line = stroke is null ? 0 : Math.Min(0.5, Math.Min(length, height) / 2);
            var radius = (Math.Min(length, height) - line) / 2;
            drawing.DrawRoundedRectangle(fill, stroke is null ? null : new Pen(stroke, line),
                new Rect(line / 2, line / 2, length - line, height - line), radius, radius);
        }

        // In high contrast the stroke is the words' colour: there the track is empty with an edge.
        if (PDLook.HighContrast) Capsule(width, (Brush?)GetValue(TrackProperty), ink);
        else Capsule(width, (Brush?)GetValue(StrokeProperty), null);
        if (Percent > 0) Capsule(Math.Min(width, Math.Max(height, width * Percent / 100)), (Brush?)GetValue(FillProperty), edge);
        if (Tick is double tick)
        {
            var mark = Math.Min(2, width);
            drawing.DrawRoundedRectangle(ink, null, new Rect(Math.Clamp(width * tick - mark / 2, 0, width - mark), -2, mark, height + 4), 1, 1);
        }
    }

    private static DependencyProperty BrushProperty(string name) => DependencyProperty.Register(name, typeof(Brush),
        typeof(PDUsageBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}

/// <summary>A selectable command or address with a button that copies all of it.</summary>
public sealed class PDCopyRow : Border
{
    private readonly string _text;
    private readonly PDButton _button;
    private readonly PDLater _reset;
    private string _copyLabel = "Copy";
    private bool _copying;

    /// <summary>Shows up to two lines. The tip describes what the button copies.</summary>
    public PDCopyRow(string text, string tip)
    {
        _text = text;
        var words = new PDSelectable(text, PDFont.Code)
        {
            MaxHeight = Math.Ceiling(2 * PDFont.Code.Size * PDFont.Code.Family.LineSpacing) + 2, IsReadOnlyCaretVisible = true, VerticalAlignment = VerticalAlignment.Center,
        }.Named(text).Tip(text).Margin(8, 2, 10, 2);
        words.SetResourceReference(FocusVisualStyleProperty, "PD.Focus");
        _button = new PDButton(_copyLabel, Copy, tip, small: true) { MinWidth = 84, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetLiveSetting(_button, AutomationLiveSetting.Polite);
        _reset = new PDLater(TimeSpan.FromSeconds(2), () => _button.Label(_copyLabel));
        Child = PD.Fill(words, right: _button);
        Padding = new Thickness(4);
        CornerRadius = new CornerRadius(PDRadius.Quote);
        SetResourceReference(BackgroundProperty, PDColor.Soft);
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.6;
    }

    /// <summary>The button's usual label.</summary>
    public string CopyLabel { get => _copyLabel; init { _copyLabel = value; _button.Label(value); } }

    /// <summary>The button's label for two seconds after a successful copy.</summary>
    public string CopiedLabel { get; init; } = "Copied";

    /// <summary>The button's label when the clipboard stays busy.</summary>
    public string RetryLabel { get; init; } = "Try again";

    private async void Copy()
    {
        if (_copying) return;
        _copying = true;
        _reset.Stop();
        try
        {
            var copied = await PDClipboard.Copy(_text);
            _button.Label(copied ? CopiedLabel : RetryLabel);
            UIElementAutomationPeer.CreatePeerForElement(_button)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            if (copied) _reset.Start();
        }
        finally { _copying = false; }
    }
}

/// <summary>
/// A title and a width in device-independent units. Flexible columns share the remaining width. <paramref name="KeepsEnd"/>: words that are too long lose their
/// start, for paths ("…\Code\docs").
/// </summary>
public sealed record PDTableColumn(string Title, double Width = 0, bool KeepsEnd = false);

/// <summary>One line that ends in full and starts with "…" when it is too long. WPF only cuts the end.</summary>
internal sealed class PDTail : Decorator
{
    private readonly string _text;
    private readonly int[] _starts;
    private readonly TextBlock _line;

    public PDTail(string text, PDFont font, string ink)
    {
        _text = text;
        _starts = StringInfo.ParseCombiningCharacters(text);
        Child = _line = PD.Said(text, font, ink);
    }

    protected override Size MeasureOverride(Size room)
    {
        // The fewest letters that must go.
        int least = 0, most = _starts.Length;
        if (Wide(0) > room.Width)
        {
            while (least < most)
            {
                var cut = (least + most) / 2;
                if (Wide(cut) > room.Width) least = cut + 1;
                else most = cut;
            }
            Wide(least);
        }
        return base.MeasureOverride(room);

        double Wide(int cut)
        {
            PDEmoji.Fill(_line, cut == 0 ? _text : "…" + (cut < _starts.Length ? _text[_starts[cut]..] : ""));
            _line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return _line.DesiredSize.Width;
        }
    }
}

/// <summary>A read-only, single-selection log with fixed column titles. Ctrl+C copies the selected row.</summary>
public sealed class PDTable : Border
{
    private readonly ObservableCollection<Row> _rows = [];
    private readonly PDTableColumn[] _columns;
    private readonly TableList _list;
    private readonly Border _empty = new() { Visibility = Visibility.Collapsed };
    private double? _pendingOffset;
    private bool _copying;

    /// <summary>Builds a table with the given accessible name and columns.</summary>
    public PDTable(string name, params PDTableColumn[] columns)
    {
        _columns = [.. columns];
        _list = new TableList(this) { ItemsSource = _rows, Visibility = Visibility.Collapsed }.Named(name);
        _list.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, Copy,
            (_, e) => e.CanExecute = _list.SelectedItem is Row && !_copying));

        var titles = Cells(columns.Select(column => column.Title).ToArray(), PDFont.SmallStrong, PDColor.SecondaryInk, titles: true).Margin(15, 0, 15, 0);
        var header = new Border { Child = titles, Padding = new Thickness(0, 7, 0, 7), BorderThickness = new Thickness(0, 0, 0, 1) }
            .Color(BorderBrushProperty, PDColor.Stroke);
        Child = PD.Fill(new Grid { Children = { _list, _empty } }, top: header);
        CornerRadius = new CornerRadius(PDRadius.Group);
        SetResourceReference(BackgroundProperty, PDColor.Soft);
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.6;
    }

    /// <summary>The view below the titles when there are no rows.</summary>
    public UIElement? Empty
    {
        get => _empty.Child;
        set { _empty.Child = value; UpdateEmpty(); }
    }

    /// <summary>Updates the log. Prepending rows keeps the same selection and visible rows.</summary>
    public void Set(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var scroll = _list.Scroll;
        var offset = _pendingOffset ?? scroll?.VerticalOffset ?? 0;
        // How many are new at the top; a log with a limit loses as many at its end.
        int added = _rows.Count == 0 ? rows.Count : 0;
        while (added < rows.Count && !_rows.Take(rows.Count - added).Select((row, i) => Matches(row, rows[i + added])).All(equal => equal)) added++;
        if (added < rows.Count || _rows.Count == 0)
        {
            // Keep the old row objects so selection and keyboard focus survive new entries.
            var keepView = _rows.Count > 0;
            while (_rows.Count > rows.Count - added && _rows.Count > 0) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < added; i++) _rows.Insert(i, MakeRow(rows[i]));
            if (added > 0 && keepView) RestoreOffset(scroll, offset + added);
        }
        else
        {
            var selected = _list.SelectedItem as Row;
            var focused = _list.IsKeyboardFocusWithin;
            _rows.Clear();
            foreach (var row in rows) _rows.Add(MakeRow(row));
            if (selected is not null) _list.SelectedItem = _rows.FirstOrDefault(row => row.Cells.SequenceEqual(selected.Cells));
            if (focused && _rows.Count > 0 && !_list.IsKeyboardFocusWithin) _list.Focus();
            RestoreOffset(scroll, offset);
        }
        UpdateEmpty();
    }

    protected override Size MeasureOverride(Size room) => base.MeasureOverride(
        _rows.Count > 0 && double.IsPositiveInfinity(room.Height) ? new Size(room.Width, 320) : room);

    private void RestoreOffset(ScrollViewer? scroll, double offset)
    {
        if (scroll is null) return;
        // ScrollViewer applies the offset at layout. More rows may arrive before then.
        if (_pendingOffset is null) Dispatcher.InvokeAsync(() => { _pendingOffset = null; }, DispatcherPriority.Background);
        _pendingOffset = offset;
        scroll.ScrollToVerticalOffset(offset);
    }

    private void UpdateEmpty()
    {
        _list.Visibility = _rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = _rows.Count == 0 && Empty is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private Row MakeRow(IReadOnlyList<string> values)
    {
        var cells = _columns.Select((_, i) => Cell(values, i)).ToArray();
        return new Row(cells, string.Join(", ", _columns.Select((column, i) => $"{column.Title}: {cells[i]}")));
    }

    private static bool Matches(Row row, IReadOnlyList<string> values) => row.Cells.Select((cell, i) => cell == Cell(values, i)).All(equal => equal);
    private static string Cell(IReadOnlyList<string> values, int i) => i < values.Count ? values[i] : "";

    private Grid Cells(string[] values, PDFont font, string ink, bool titles = false)
    {
        var grid = new Grid();
        for (int i = 0; i < _columns.Length; i++)
        {
            var width = _columns[i].Width;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width > 0 ? new GridLength(width) : new GridLength(1, GridUnitType.Star) });
            var line = values[i].ReplaceLineEndings(" ");
            FrameworkElement words = _columns[i].KeepsEnd && !titles ? new PDTail(line, font, ink) : PD.Said(line, font, ink);
            words.Margin = new Thickness(0, 0, 10, 0);
            if (values[i].Length > 0) words.ToolTip = new ToolTip { Content = PD.Said(values[i], font, wrap: true), MaxWidth = 440 };
            Grid.SetColumn(words, i);
            grid.Children.Add(words);
        }
        return grid;
    }

    private async void Copy(object sender, ExecutedRoutedEventArgs e)
    {
        if (_copying || _list.SelectedItem is not Row row) return;
        _copying = true;
        try { await PDClipboard.Copy(string.Join('\t', row.Cells)); }
        finally { _copying = false; }
    }

    // WPF can ask for the name of a row whose container has yet to be made.
    private sealed class Row(string[] cells, string spoken)
    {
        public string[] Cells { get; } = cells;
        public override string ToString() => spoken;
    }

    private sealed class TableList : ListBox
    {
        private readonly PDTable _table;

        public TableList(PDTable table)
        {
            _table = table;
            SetResourceReference(StyleProperty, "PD.List");
            SetResourceReference(FocusVisualStyleProperty, "PD.Focus");
            this.PassWheelOn(() => !PD.Scrolls(this));
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
            VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0));
            VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Item);
        }

        public ScrollViewer? Scroll => GetTemplateChild("PART_ScrollViewer") as ScrollViewer;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            // This shared template normally scrolls its content as a single visual.
            if (Scroll is { } scroll) scroll.CanContentScroll = true;
        }

        protected override DependencyObject GetContainerForItemOverride() => new ListBoxItem()
            .Color(StyleProperty, "PD.CardItem");  // the chosen row has its outline: a second one for the keys would lie around it

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            var row = (Row)item;
            var container = (ListBoxItem)element;
            container.Named(row.ToString());
            container.Content = _table.Cells(row.Cells, PDFont.Meta, PDColor.Ink);
        }
    }
}

/// <summary>A multi-line field with optional validation, a character count and a calculated preview.</summary>
public sealed class PDEditor : Border
{
    private readonly TextBox _box;
    private readonly TextBlock _problem = PD.Text("", PDFont.SmallStrong, PDColor.RoleInk(PDRole.Fix), wrap: true);
    private readonly TextBlock _count = PD.Text("", PDFont.Caption, PDColor.SecondaryInk, wrap: true);
    private readonly TextBlock _heading = PD.Text("Preview", PDFont.SmallStrong).Heading(2);
    private readonly TextBlock _preview = PD.Text("", PDFont.Body, wrap: true);
    private readonly PDStack _previewBlock;
    private readonly DockPanel _problemRow;
    private bool _setting;
    private int? _limit;
    private Func<string, string>? _formatPreview;
    private Func<int, int, string> _limitWords = (count, limit) => $"{count:N0} of {limit:N0} characters";

    /// <summary>Builds a wrapping field. Return adds a line and Tab moves to the next control.</summary>
    public PDEditor(string name, string value, Action<string> changed, double height = 90, bool code = true, string hint = "")
    {
        var font = code ? PDFont.Code : PDFont.Body;
        _box = new TextBox
        {
            Text = value, Height = height, AcceptsReturn = true, AcceptsTab = false,
            FontFamily = font.Family, FontSize = font.Size, FontWeight = font.Weight,
            FlowDirection = PD.Direction(value.Length > 0 ? value : hint), TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Stretch, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        }.Named(name, hint);
        PDHint.SetText(_box, hint);
        AutomationProperties.SetLiveSetting(_problem, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        _problemRow = PD.Fill(_problem, left: PD.Icon(PDGlyph.Warning, 12, PDColor.RoleInk(PDRole.Fix)).Margin(0, 0, 6));
        _problemRow.Visibility = _count.Visibility = Visibility.Collapsed;
        _previewBlock = PD.V(3, _heading, _preview);
        _previewBlock.Visibility = Visibility.Collapsed;
        Child = PD.V(5, _box, _problemRow, _count, _previewBlock);

        _box.TextChanged += (_, _) =>
        {
            _box.FlowDirection = PD.Direction(Text.Length > 0 ? Text : hint);
            UpdateCount();
            UpdatePreview();
            if (!_setting) changed(Text);
        };
        _box.PreviewKeyDown += (_, e) =>
        {
            if (Done is not { } done || e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            if (!e.IsRepeat) done();
        };
    }

    /// <summary>The current value. Setting it from code leaves the change callback quiet.</summary>
    public string Text
    {
        get => _box.Text;
        set
        {
            var setting = _setting;
            _setting = true;
            try { _box.Text = value; }
            finally { _setting = setting; }
        }
    }

    /// <summary>What is wrong with the field. Empty words hide the message.</summary>
    public string Problem
    {
        get => _problem.Text;
        set
        {
            _problemRow.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            SetStatus(_problem, value);
        }
    }

    /// <summary>The suggested maximum number of characters. The entire value is still editable.</summary>
    public int? Limit { get => _limit; set { _limit = value; UpdateCount(); } }

    /// <summary>Formats the current count and limit in the app's words.</summary>
    public Func<int, int, string> LimitWords { get => _limitWords; set { _limitWords = value; UpdateCount(); } }

    /// <summary>Turns the current value into a preview. Null hides it.</summary>
    public Func<string, string>? Preview { get => _formatPreview; set { _formatPreview = value; UpdatePreview(); } }

    /// <summary>The heading over the preview.</summary>
    public string PreviewTitle { get => _heading.Text; set { _heading.Text = value; _heading.FlowDirection = PD.Direction(value); } }

    /// <summary>The action for Ctrl+Enter, when supplied.</summary>
    public Action? Done { get; set; }

    private void UpdateCount()
    {
        _count.Visibility = Limit is null ? Visibility.Collapsed : Visibility.Visible;
        if (Limit is not int limit) { SetStatus(_count, ""); return; }
        var count = new StringInfo(Text).LengthInTextElements;
        _count.SetResourceReference(TextBlock.ForegroundProperty, count > limit ? PDColor.RoleInk(PDRole.Fix) : PDColor.SecondaryInk);
        SetStatus(_count, LimitWords(count, limit));
    }

    private void UpdatePreview()
    {
        _previewBlock.Visibility = Preview is null ? Visibility.Collapsed : Visibility.Visible;
        _preview.Text = Preview?.Invoke(Text) ?? "";
        _preview.FlowDirection = PD.Direction(_preview.Text);
    }

    private void SetStatus(TextBlock status, string words)
    {
        if (status.Text == words) return;
        status.Text = words;
        status.FlowDirection = PD.Direction(words);
        AutomationProperties.SetItemStatus(_box, Problem.Length > 0 ? Problem : _count.Text);
        if (status.IsVisible) UIElementAutomationPeer.CreatePeerForElement(status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}

internal static class PDClipboard
{
    internal static async Task<bool> Copy(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (attempt > 0) await Task.Delay(80);
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            // WPF uses OLE for the clipboard and may wait for it to become free.
            var worker = new Thread(() =>
            {
                try { Clipboard.SetDataObject(text, true); result.SetResult(true); }
                catch (ExternalException) { result.SetResult(false); }
                catch (Exception error) { result.SetException(error); }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            if (await result.Task) return true;
        }
        return false;
    }
}
