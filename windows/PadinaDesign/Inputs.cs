using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Effects;
using Calendar = System.Windows.Controls.Calendar;
using static PadinaDesign.PD;

namespace PadinaDesign;

/// <summary>One of several choices, each with a title and an optional detail. Up and Down choose within the group.</summary>
public sealed class PDRadios<T> : Border
{
    /// <summary>A value and the words that describe it.</summary>
    public sealed record Option(T Value, string Title, string Detail = "");

    private readonly Option[] _options;
    private readonly Choice[] _buttons;
    private readonly Action<T> _changed;
    private int _selected;

    /// <summary>Makes a group with one of its options selected.</summary>
    public PDRadios(string name, IEnumerable<Option> options, T value, Action<T> changed)
    {
        _options = options.ToArray();
        _changed = changed;
        _selected = IndexOf(value);
        var group = Guid.NewGuid().ToString();
        _buttons = _options.Select(option =>
        {
            var button = new Choice(this)
            {
                GroupName = group, IsTabStop = false, MinHeight = 26,
                Content = V(1, Said(option.Title, PDFont.Body, wrap: true),
                    option.Detail.Length > 0 ? Said(option.Detail, PDFont.Caption, PDColor.SecondaryInk, wrap: true) : null)
            }.Named(option.Title, option.Detail);
            button.SetResourceReference(StyleProperty, typeof(RadioButton));
            return button;
        }).ToArray();
        this.Named(name);
        Child = V(4, _buttons);
        Select(_selected);
        for (var i = 0; i < _buttons.Length; i++)
        {
            var index = i;
            _buttons[i].Checked += (_, _) =>
            {
                if (index == _selected) return;
                Select(index);
                _changed(Value);
            };
        }
    }

    /// <summary>The selected option. Setting it is silent.</summary>
    public T Value { get => _options[_selected].Value; set => Select(IndexOf(value)); }

    private int IndexOf(T value)
    {
        var index = Array.FindIndex(_options, option => EqualityComparer<T>.Default.Equals(option.Value, value));
        return index >= 0 ? index : throw new ArgumentOutOfRangeException(nameof(value));
    }

    private void Select(int index)
    {
        _buttons[_selected].IsTabStop = false;
        _selected = index;
        _buttons[index].IsTabStop = true;
        _buttons[index].SetCurrentValue(ToggleButton.IsCheckedProperty, true);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Up or Key.Down) || e.Source is not Choice button) return;
        var index = Array.IndexOf(_buttons, button);
        if (index < 0) return;
        var next = _buttons[(index + (e.Key == Key.Up ? -1 : 1) + _buttons.Length) % _buttons.Length];
        e.Handled = true;
        next.Focus();
        next.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this);

    private sealed class Choice(PDRadios<T> group) : RadioButton
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new ChoicePeer(this, group);
    }

    private sealed class ChoicePeer(Choice button, PDRadios<T> group) : RadioButtonAutomationPeer(button), ISelectionItemProvider
    {
        IRawElementProviderSimple ISelectionItemProvider.SelectionContainer => ProviderFromPeer(CreatePeerForElement(group));
    }

    private sealed class GroupPeer(PDRadios<T> owner) : FrameworkElementAutomationPeer(owner), ISelectionProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override string GetClassNameCore() => "PDRadios";
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);
        public bool CanSelectMultiple => false;
        public bool IsSelectionRequired => true;
        public IRawElementProviderSimple[] GetSelection() => [ProviderFromPeer(CreatePeerForElement(owner._buttons[owner._selected]))];
    }
}

/// <summary>Related check boxes in equally wide columns. Activating a mixed box checks it.</summary>
public sealed class PDChecks : Panel
{
    /// <summary>A check box's label, initial state and availability. A null value is mixed.</summary>
    public sealed record Option(string Title, bool? Value, bool Enabled = true);

    private const double Gap = 8;
    private static double Least => 12 * PDFont.Body.Size;
    private readonly List<double> _heights = [];
    private int _columns;

    /// <summary>Makes the boxes in reading order and reports the index and new state when one is toggled.</summary>
    public PDChecks(string name, IEnumerable<Option> options, Action<int, bool> changed)
    {
        this.Named(name);
        foreach (var (option, index) in options.Select((option, index) => (option, index)))
        {
            var box = new Choice(on => changed(index, on))
            {
                Content = Said(option.Title, PDFont.Body, wrap: true), IsChecked = option.Value,
                IsEnabled = option.Enabled, IsThreeState = true, MinHeight = 26, HorizontalAlignment = HorizontalAlignment.Stretch
            }.Named(option.Title);
            box.SetResourceReference(StyleProperty, typeof(CheckBox));
            Children.Add(box);
        }
    }

    /// <summary>The state of a box. Setting it is silent.</summary>
    public bool? this[int index]
    {
        get => ((Choice)Children[index]).IsChecked;
        set => ((Choice)Children[index]).SetCurrentValue(ToggleButton.IsCheckedProperty, value);
    }

    protected override Size MeasureOverride(Size room)
    {
        if (Children.Count == 0) return new Size();
        _columns = double.IsPositiveInfinity(room.Width) ? Children.Count : (int)Math.Clamp((room.Width + Gap) / (Least + Gap), 1, Children.Count);
        var width = double.IsPositiveInfinity(room.Width) ? _columns * (Least + Gap) - Gap : room.Width;
        var cell = CellWidth(width);
        _heights.Clear();
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            child.Measure(new Size(cell, double.PositiveInfinity));
            if (i % _columns == 0) _heights.Add(0);
            _heights[^1] = Math.Max(_heights[^1], child.DesiredSize.Height);
        }
        return new Size(width, _heights.Sum() + (_heights.Count - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (Children.Count == 0) return size;
        var cell = CellWidth(size.Width);
        double y = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var column = i % _columns;
            var height = _heights[i / _columns];
            Children[i].Arrange(new Rect(column * (cell + Gap), y, cell, height));
            if (column == _columns - 1) y += height + Gap;
        }
        return size;
    }

    private double CellWidth(double width) => Math.Max(0, (width - (_columns - 1) * Gap) / _columns);

    protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this);

    private sealed class GroupPeer(PDChecks owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
        protected override string GetClassNameCore() => nameof(PDChecks);
    }

    private sealed class Choice(Action<bool> changed) : CheckBox
    {
        protected override void OnToggle()
        {
            var on = IsChecked != true;
            SetCurrentValue(IsCheckedProperty, on);
            changed(on);
        }
    }
}

/// <summary>An integer setting with a unit, step buttons and an optional unlimited choice.</summary>
public sealed class PDNumber : PDLine
{
    /// <summary>Labels for the limit choices and arrows, and the range problem. In an arrow label, {0} is the setting's title.</summary>
    public sealed record Words(string Limited = "At most", string None = "No limit", string Increase = "Increase {0}", string Decrease = "Decrease {0}",
        Func<int, int, string>? Range = null, Func<int, string>? Unit = null);

    internal TextBox Box { get; }
    private readonly ComboBox? _mode;
    private readonly PDButton _less, _more;
    private readonly FrameworkElement _finite;
    private readonly Border? _unit;
    private readonly Func<int, string>? _unitText;
    private readonly PDLater _later;
    private readonly Action<int?> _changed;
    private readonly int _least, _most;
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly string _range;
    private int? _value;
    private int _lastFinite;
    private bool _setting;

    /// <summary>Makes a bounded field. When <paramref name="allowsNone"/> is true, null means unlimited.</summary>
    /// <param name="commitWhileTyping">Whether a valid draft is saved after a pause. Enter, leaving the field and the arrows always commit.</param>
    public PDNumber(string title, int? value, int least, int most, string unit, Action<int?> changed,
        bool allowsNone = false, string caption = "", Words? words = null, bool commitWhileTyping = true)
        : this(title, value, least, most, unit, changed, caption, words ?? new(), new PDFlow(8), allowsNone ? new ComboBox() : null, commitWhileTyping) { }

    private PDNumber(string title, int? value, int least, int most, string unit, Action<int?> changed,
        string caption, Words words, PDFlow body, ComboBox? mode, bool commitWhileTyping) : base(title, caption, body)
    {
        if (least > most) throw new ArgumentOutOfRangeException(nameof(least));
        (_least, _most, _lastFinite, _changed, _mode) = (least, most, least, changed, mode);
        _range = words.Range?.Invoke(least, most) ?? $"Enter a number from {least} to {most}.";
        Box = new TextBox
        {
            Width = Math.Max(90, 38 + 9 * Math.Max(least.ToString(_culture).Length, most.ToString(_culture).Length)),
            TextAlignment = TextAlignment.Right, FlowDirection = FlowDirection.LeftToRight,
            Padding = new Thickness(9, 5, 26, 6)
        }.Named(title);
        _more = PDSteps.Arrow(PDGlyph.Up, string.Format(_culture, words.Increase, title), () => Step(1));
        _less = PDSteps.Arrow(PDGlyph.Down, string.Format(_culture, words.Decrease, title), () => Step(-1));
        var field = PDSteps.Field(Box, _more, _less);
        _unitText = words.Unit;
        if (unit.Length > 0 || _unitText is not null)
            _unit = new Border { Child = Said(unit, PDFont.Body, wrap: true), MinHeight = 32 };
        _finite = new PDFlow(6, field, _unit);
        if (mode is not null)
        {
            mode.Named(title);
            mode.Items.Add(new ComboBoxItem { Content = words.Limited });
            mode.Items.Add(new ComboBoxItem { Content = words.None });
            body.Children.Add(mode);
            mode.PassWheelOn(() => !mode.IsDropDownOpen);
            mode.SelectionChanged += (_, _) =>
            {
                if (!_setting && mode.SelectedIndex >= 0) Change(mode.SelectedIndex == 1 ? null : _lastFinite, format: true);
            };
        }
        body.Children.Add(_finite);
        _later = new PDLater(TimeSpan.FromMilliseconds(700), () =>
        {
            if (IsEnabled && Parse(out var draft) && draft >= _least && draft <= _most) Change((int)draft, format: false);
        });
        Value = value;
        Box.TextChanged += (_, _) =>
        {
            if (_setting) return;
            UpdateDraft();
            if (commitWhileTyping) _later.Start();
        };
        Box.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Up or Key.Down or Key.Enter)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Settle();
            else Step(e.Key == Key.Up ? 1 : -1);
        };
        Box.LostKeyboardFocus += (_, e) => { if (IsEnabled && IsLoaded && e.NewFocus is not (System.Windows.Controls.ContextMenu or MenuItem)) Settle(); };  // its own menu: Paste comes next
        IsEnabledChanged += (_, _) => { if (!IsEnabled) Set(_value, format: true); };
        Unloaded += (_, _) => Set(_value, format: true);

    }

    /// <summary>The last accepted value. Assigning a value clamps it and leaves the callback silent.</summary>
    public int? Value
    {
        get => _value;
        set
        {
            if (value is null && _mode is null) throw new ArgumentNullException(nameof(value));
            Set(value is int n ? Math.Clamp(n, _least, _most) : null, format: true);
        }
    }

    private bool Parse(out BigInteger number)
    {
        number = default;
        return !Box.Text.Contains('\0') && BigInteger.TryParse(Box.Text, NumberStyles.Integer, _culture, out number);
    }
    private int Bounded(BigInteger number) => number < _least ? _least : number > _most ? _most : (int)number;
    private int Settled() => Parse(out var number) ? Bounded(number) : _lastFinite;
    internal void Settle() { if (_value is not null) Change(Settled(), format: true); }
    private void Step(int by) { if (_value is not null) Change(Bounded((long)Settled() + by), format: true); }

    private void UpdateDraft()
    {
        var at = Settled();
        if (_unit is not null && _unitText?.Invoke(at) is { } unit && (_unit.Child as TextBlock)?.Text != unit)
            _unit.Child = Said(unit, PDFont.Body, wrap: true);
        (_less.IsEnabled, _more.IsEnabled) = (at > _least, at < _most);
        var problem = Parse(out var draft) && (draft < _least || draft > _most) ? _range : "";
        if (Problem == problem) return;
        Problem = problem;
        AutomationProperties.SetItemStatus(Box, problem);
        if (problem.Length > 0) PDInputFeedback.Say(Box, problem);
    }

    private void Set(int? value, bool format)
    {
        _later.Stop();
        _value = value;
        if (value is int n) _lastFinite = n;
        _setting = true;
        try
        {
            if (format)
            {
                if (_mode is not null) _mode.SelectedIndex = value is null ? 1 : 0;
                _finite.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
                Box.Text = value?.ToString(_culture) ?? "";
            }
            UpdateDraft();
        }
        finally { _setting = false; }
    }

    private void Change(int? value, bool format)
    {
        var before = _value;
        Set(value, format);
        if (value == before) return;
        if (format && value is not null) PDInputFeedback.Say(Box, Box.Text);
        _changed(value);
    }
}

/// <summary>A setting with one toggle for each day, in the user's week order.</summary>
public sealed class PDDays : PDLine
{
    private readonly ToggleButton[] _buttons = new ToggleButton[7];
    private readonly DayOfWeek[] _days;

    /// <summary>Makes a day row. Left and Right move between days, and Space toggles the focused day.</summary>
    public PDDays(string title, IReadOnlySet<DayOfWeek> value, Action<IReadOnlySet<DayOfWeek>> changed, string caption = "")
        : this(title, value, changed, caption, new PDFlow(4)) { }

    private PDDays(string title, IReadOnlySet<DayOfWeek> value, Action<IReadOnlySet<DayOfWeek>> changed, string caption, PDFlow body)
        : base(title, caption, body)
    {
        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        _days = Enumerable.Range(0, 7).Select(i => (DayOfWeek)(((int)format.FirstDayOfWeek + i) % 7)).ToArray();
        for (var i = 0; i < _days.Length; i++)
        {
            var day = _days[i];
            var name = format.GetDayName(day);
            var button = _buttons[i] = new DayButton(() => changed(Value))
            {
                Content = Said(format.GetAbbreviatedDayName(day), PDFont.Caption), IsTabStop = i == 0,
                Padding = new Thickness(5, 0, 5, 1), Height = 28, MinWidth = 32
            }.Named(name).Tip(name);
            button.GotKeyboardFocus += (_, _) =>
            {
                foreach (var other in _buttons) other.IsTabStop = other == button;
            };
            button.Checked += (_, _) => Paint(button);
            button.Unchecked += (_, _) => Paint(button);
            Paint(button);
            body.Children.Add(button);
        }
        body.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Left or Key.Right) || e.Source is not ToggleButton button) return;
            var index = Array.IndexOf(_buttons, button);
            if (index < 0) return;
            var step = e.Key == Key.Right ? 1 : -1;
            if (body.FlowDirection == FlowDirection.RightToLeft) step = -step;
            e.Handled = true;
            _buttons[(index + step + _buttons.Length) % _buttons.Length].Focus();
        };
        Value = value;
    }

    /// <summary>A snapshot of the selected days. Setting it is silent.</summary>
    public IReadOnlySet<DayOfWeek> Value
    {
        get => _days.Where((_, i) => _buttons[i].IsChecked == true).ToHashSet();
        set
        {
            for (var i = 0; i < _days.Length; i++) _buttons[i].SetCurrentValue(ToggleButton.IsCheckedProperty, value.Contains(_days[i]));
        }
    }

    private static void Paint(ToggleButton button) => button.SetResourceReference(StyleProperty, button.IsChecked == true ? "PD.Tinted" : "PD.Quiet");

    private sealed class DayButton(Action changed) : ToggleButton
    {
        protected override void OnToggle()
        {
            base.OnToggle();
            changed();
        }
    }
}

internal static class PDInputFeedback
{
    internal static void Say(FrameworkElement control, string value)
    {
        if (!control.IsLoaded) return;
        UIElementAutomationPeer.CreatePeerForElement(control)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
            AutomationNotificationProcessing.MostRecent, value, AutomationProperties.GetName(control));
    }
}

/// <summary>A local date and time setting, with a calendar and a lower bound on the instant.</summary>
public sealed class PDDateTime : PDLine
{
    /// <summary>Calendar labels and draft problems. In an automation name, {0} is the setting's title; in the words for a wrong time it is an example.</summary>
    public sealed record Words(string Calendar = "Open calendar", string Previous = "Previous", string Next = "Next",
        string InvalidDate = "That date is not available. The last one was kept.", string InvalidTime = "Enter a time such as {0}.",
        string DateName = "{0} date", string TimeName = "{0} time");

    private readonly DatePicker _date;
    private readonly PDTimeBox _time;
    private readonly DateTimeOffset _earliest;
    private readonly Action<DateTimeOffset> _changed;
    private readonly TimeZoneInfo _zone = TimeZoneInfo.Local;
    private DateTimeOffset _value;
    private bool _setting;

    /// <summary>Makes a date and time field using the user's short date and time formats and local time zone.</summary>
    public PDDateTime(string title, DateTimeOffset value, DateTimeOffset earliest, Action<DateTimeOffset> changed,
        string caption = "", Words? words = null)
        : this(title, value, earliest, changed, caption, words ?? new(), new PDFlow(8)) { }

    private PDDateTime(string title, DateTimeOffset value, DateTimeOffset earliest, Action<DateTimeOffset> changed,
        string caption, Words words, PDFlow body) : base(title, caption, body)
    {
        _changed = changed;
        _time = new PDTimeBox(string.Format(CultureInfo.CurrentCulture, words.TimeName, title));
        var ticks = earliest.UtcTicks;
        var precision = _time.Precision;
        _earliest = new DateTimeOffset(Math.Min(DateTime.MaxValue.Ticks, ticks + (precision - ticks % precision) % precision), TimeSpan.Zero);
        _date = PDInputCalendar.Make(string.Format(CultureInfo.CurrentCulture, words.DateName, title), words);
        _date.DisplayDateStart = Local(_earliest).Date;
        body.Children.Add(_date);
        body.Children.Add(_time);
        Value = value;

        _date.SelectedDateChanged += (_, _) =>
        {
            if (_setting) return;
            if (_date.SelectedDate is { } date)
            {
                var before = _value;
                Choose(date, _time.Draft, 0);
                if (_value != before) PDInputFeedback.Say(_date, _date.Text);
            }
            else Value = _value;
        };
        _date.DateValidationError += (_, e) =>
        {
            e.ThrowException = false;
            Problem = words.InvalidDate;
            AutomationProperties.SetItemStatus(_date, Problem);
            PDInputFeedback.Say(_date, Problem);
        };
        // The field is back at the last good date by now: the words go when the user returns to it.
        _date.GotKeyboardFocus += (_, _) =>
        {
            if (Problem != words.InvalidDate) return;
            Problem = "";
            AutomationProperties.SetItemStatus(_date, "");
        };
        _time.Invalid += invalid => Problem = invalid ? PDTimeBox.Example(words.InvalidTime) : "";
        _time.Chosen += (time, days) => Choose(Local(_value).Date, time, days);
        Unloaded += (_, _) => { _date.IsDropDownOpen = false; Value = _value; };
    }

    /// <summary>The chosen instant, bounded by the earliest moment. Assigning it is silent.</summary>
    public DateTimeOffset Value
    {
        get => _value;
        set
        {
            var ticks = value.UtcTicks;
            var rounded = new DateTimeOffset(ticks - ticks % _time.Precision, TimeSpan.Zero);
            _value = rounded < _earliest ? _earliest : rounded;
            var local = Local(_value);
            _setting = true;
            try
            {
                _date.SetCurrentValue(DatePicker.SelectedDateProperty, local.Date);
                _date.SetCurrentValue(DatePicker.DisplayDateProperty, local.Date);
                _time.Value = TimeOnly.FromDateTime(local.DateTime);
                Problem = "";
                AutomationProperties.SetItemStatus(_date, "");
            }
            finally { _setting = false; }
        }
    }

    private DateTimeOffset Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, _zone);

    private void Choose(DateTime date, TimeOnly time, int days)
    {
        var ticks = date.Ticks + time.Ticks + days * TimeSpan.TicksPerDay;
        var local = new DateTime(Math.Clamp(ticks, DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks));
        var before = _value;
        Value = FromLocal(local);
        if (before == _value) return;
        _changed(_value);
    }

    private DateTimeOffset FromLocal(DateTime date)
    {
        // A clock change can skip the typed time. Move forward to the first available minute.
        while (_zone.IsInvalidTime(date) && date.Ticks <= DateTime.MaxValue.Ticks - TimeSpan.TicksPerMinute) date = date.AddMinutes(1);
        if (!_zone.IsAmbiguousTime(date)) return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date, _zone));
        var offsets = _zone.GetAmbiguousTimeOffsets(date);
        var previous = Local(_value).Offset;
        if (offsets.Contains(previous) && new DateTimeOffset(date, previous) >= _earliest) return new DateTimeOffset(date, previous);
        var first = new DateTimeOffset(date, offsets.Max());
        return first >= _earliest ? first : new DateTimeOffset(date, offsets.Min());
    }
}

/// <summary>Two small arrows at the right end of a field. The keys do the same, so Tab passes them.</summary>
internal static class PDSteps
{
    public static PDButton Arrow(string glyph, string name, Action step)
    {
        var arrow = PDButton.OnlyIcon(glyph, name, step, size: 9);
        (arrow.Width, arrow.Height, arrow.Focusable) = (19, 14, false);
        return arrow;
    }

    public static Grid Field(TextBox box, PDButton up, PDButton down)
    {
        var steps = V(0, up, down).Margin(0, 0, 3);
        (steps.HorizontalAlignment, steps.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Center);
        return new Grid { FlowDirection = FlowDirection.LeftToRight, Children = { box, steps } };
    }
}

/// <summary>A time of day in the user's short time format. Up and Down, or the arrows, step the part at the caret; the hour when the field has no caret.</summary>
public sealed class PDTime : PDLine
{
    private readonly PDTimeBox _time;

    /// <summary>Makes a time field, with caller-supplied wording for an invalid draft if needed; {0} in it is an example.</summary>
    public PDTime(string title, TimeOnly value, Action<TimeOnly> changed, string caption = "", string invalid = "Enter a time such as {0}.",
        string later = "Later: {0}", string earlier = "Earlier: {0}")
        : this(title, value, changed, caption, invalid, new PDTimeBox(title) { Padding = new Thickness(9, 5, 26, 6) }, later, earlier) { }

    private PDTime(string title, TimeOnly value, Action<TimeOnly> changed, string caption, string invalid, PDTimeBox time, string later, string earlier)
        : base(title, caption, PDSteps.Field(time, PDSteps.Arrow(PDGlyph.Up, string.Format(CultureInfo.CurrentCulture, later, title), () => time.Step(1)),
            PDSteps.Arrow(PDGlyph.Down, string.Format(CultureInfo.CurrentCulture, earlier, title), () => time.Step(-1))))
    {
        _time = time;
        Value = value;
        time.Invalid += wrong => Problem = wrong ? PDTimeBox.Example(invalid) : "";
        time.Chosen += (chosen, _) =>
        {
            var before = Value;
            Value = chosen;
            if (Value != before) changed(Value);
        };
    }

    /// <summary>The time of day at the precision of the displayed format. Setting it is silent.</summary>
    public TimeOnly Value { get => _time.Value; set => _time.Value = value; }
}

internal sealed class PDTimeBox : TextBox
{
    private const long HalfDay = 12 * TimeSpan.TicksPerHour;
    // Keep quoted text and escaped characters out of the list of parts that can be stepped.
    private static readonly Regex Tokens = new("""'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*"|\\.|%?(?:H+|h+|m+|s+|t+)|:""");
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly string[] _patterns;
    private readonly Regex _positions;
    private readonly long[] _steps;
    private TimeOnly _value;

    internal event Action<TimeOnly, int>? Chosen;
    internal event Action<bool>? Invalid;
    internal long Precision { get; }

    internal PDTimeBox(string title)
    {
        this.Named(title);
        this.Tip(title);
        SetResourceReference(StyleProperty, typeof(TextBox));
        MinWidth = 108;
        VerticalAlignment = VerticalAlignment.Center;
        var pattern = _culture.DateTimeFormat.ShortTimePattern;
        _patterns = [pattern, Tokens.Replace(pattern, m => m.Value is "HH" or "hh" or "mm" or "ss" ? "%" + m.Value[0] : m.Value)];
        var positions = new StringBuilder(@"^\s*");
        var steps = new List<long>();
        var at = 0;
        foreach (Match token in Tokens.Matches(pattern))
        {
            positions.Append(Regex.Escape(pattern[at..token.Index]));
            var step = token.Value[^1] switch
            {
                'H' or 'h' when token.Value[0] != '\\' => TimeSpan.TicksPerHour,
                'm' when token.Value[0] != '\\' => TimeSpan.TicksPerMinute,
                's' when token.Value[0] != '\\' => TimeSpan.TicksPerSecond,
                't' when token.Value[0] != '\\' => HalfDay,
                _ => 0
            };
            if (step == 0) positions.Append(Regex.Escape(new TimeOnly().ToString(token.Length == 1 ? "%" + token.Value : token.Value, _culture)));
            else
            {
                steps.Add(step);
                positions.Append(step == HalfDay ? "(.*?)" : @"(\p{Nd}{1,2})");
            }
            at = token.Index + token.Length;
        }
        positions.Append(Regex.Escape(pattern[at..])).Append(@"\s*$");
        _positions = new Regex(positions.ToString());
        _steps = steps.ToArray();
        Precision = _steps.Contains(TimeSpan.TicksPerSecond) ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute;
        TextChanged += (_, _) => Invalid?.Invoke(!Parse(out _));
        LostKeyboardFocus += (_, e) => { if (IsEnabled && IsLoaded && e.NewFocus is not (System.Windows.Controls.ContextMenu or MenuItem)) Commit(); };
        IsEnabledChanged += (_, _) => { if (!IsEnabled) Value = _value; };
        Unloaded += (_, _) => Value = _value;
    }

    internal TimeOnly Value
    {
        get => _value;
        set
        {
            _value = new TimeOnly(value.Ticks - value.Ticks % Precision);
            var text = Format(_value);
            if (Text != text) Text = text;
        }
    }

    internal TimeOnly Draft => Parse(out var time) ? time : _value;
    private bool Parse(out TimeOnly time) => TimeOnly.TryParseExact(Text, _patterns, _culture, DateTimeStyles.AllowWhiteSpaces, out time);
    internal static string Example(string words) => string.Format(CultureInfo.CurrentCulture, words, new TimeOnly(17, 45).ToString("t", CultureInfo.CurrentCulture));
    private string Format(TimeOnly time) => time.ToString("t", _culture);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Enter or Key.Up or Key.Down)) return;
        e.Handled = true;
        if (e.Key == Key.Enter) Commit();
        else Step(e.Key == Key.Up ? 1 : -1);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TimePeer(this);

    private sealed class TimePeer(PDTimeBox owner) : TextBoxAutomationPeer(owner), IValueProvider
    {
        void IValueProvider.SetValue(string value)
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            if (owner.IsReadOnly) throw new InvalidOperationException();
            owner.SetCurrentValue(TextProperty, value);
            owner.Commit();
        }
    }

    internal void Commit()
    {
        if (Text == Format(_value)) return;
        var before = _value;
        Chosen?.Invoke(Draft, 0);
        if (_value != before) PDInputFeedback.Say(this, Text);
    }

    internal void Step(int by)
    {
        var time = Draft;
        var parts = _positions.Match(Text).Groups;
        if (parts.Count == 1) parts = _positions.Match(Format(time)).Groups;
        var part = 1;
        while (part < parts.Count - 1 && CaretIndex > parts[part].Index + parts[part].Length) part++;
        var offset = parts.Count > part ? CaretIndex - parts[part].Index : 0;
        var step = _steps.Length >= part ? _steps[part - 1] : TimeSpan.TicksPerMinute;
        var delta = step == HalfDay ? (time.Hour < 12 ? HalfDay : -HalfDay) : by * step;
        var next = time.Add(TimeSpan.FromTicks(delta), out var days);
        var before = _value;
        Chosen?.Invoke(next, days);
        var newParts = _positions.Match(Text).Groups;
        if (newParts.Count > part) CaretIndex = newParts[part].Index + Math.Clamp(offset, 0, newParts[part].Length);
        if (_value != before) PDInputFeedback.Say(this, Text);
    }
}

// Keep DatePicker's native keyboard, calendar navigation and automation while using the field and theme resources.
internal static class PDInputCalendar
{
    internal static DatePicker Make(string title, PDDateTime.Words words) => new DatePicker
    {
        Template = PickerTemplate(words.Calendar), CalendarStyle = CalendarStyle(words), SelectedDateFormat = DatePickerFormat.Short,
        FirstDayOfWeek = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek
    }.Named(title);

    private static ControlTemplate PickerTemplate(string tip)
    {
        var root = Part<DockPanel>("PART_Root");
        var open = Button("PART_Button", tip, "\uE787", Dock.Right, 14);
        open.SetValue(UIElement.FocusableProperty, false);
        root.AppendChild(open);
        var popup = Part<Popup>("PART_Popup");
        popup.SetValue(UIElement.FocusableProperty, false);
        popup.SetValue(Popup.StaysOpenProperty, false);
        popup.SetValue(Popup.AllowsTransparencyProperty, true);
        popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
        popup.SetValue(Popup.VerticalOffsetProperty, 2d);
        popup.SetBinding(Popup.PlacementTargetProperty, new Binding { RelativeSource = RelativeSource.TemplatedParent });
        root.AppendChild(popup);
        var date = Part<DatePickerTextBox>("PART_TextBox");
        date.SetResourceReference(FrameworkElement.StyleProperty, typeof(TextBox));
        date.SetValue(FrameworkElement.MinWidthProperty, 112d);
        date.SetBinding(AutomationProperties.NameProperty, new Binding
        {
            Path = new PropertyPath("(0)", AutomationProperties.NameProperty), RelativeSource = RelativeSource.TemplatedParent
        });
        root.AppendChild(date);
        return new ControlTemplate(typeof(DatePicker)) { VisualTree = root };
    }

    private static Style CalendarStyle(PDDateTime.Words words)
    {
        var face = Part<Border>("PART_Root");
        face.SetResourceReference(Border.BackgroundProperty, PDColor.Surface);
        face.SetResourceReference(Border.BorderBrushProperty, PDColor.Stroke);
        face.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(PDRadius.Chip));
        face.SetValue(Border.PaddingProperty, new Thickness(8));
        face.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 2, 8, 10));
        face.SetValue(UIElement.EffectProperty, new DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Direction = 270, Opacity = 0.22 });
        var item = Part<CalendarItem>("PART_CalendarItem");
        item.SetValue(FrameworkElement.StyleProperty, new Style(typeof(CalendarItem))
        {
            Setters = { new Setter(Control.TemplateProperty, ItemTemplate(words)) }
        });
        face.AppendChild(item);
        return new Style(typeof(Calendar))
        {
            Setters =
            {
                new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Calendar)) { VisualTree = face }),
                new Setter(Control.FontFamilyProperty, PDFont.Body.Family), new Setter(Control.FontSizeProperty, PDFont.Body.Size),
                new Setter(Control.ForegroundProperty, new DynamicResourceExtension(PDColor.Ink)),
                new Setter(Calendar.CalendarDayButtonStyleProperty, CellStyle(typeof(CalendarDayButton), CalendarDayButton.IsSelectedProperty)),
                new Setter(Calendar.CalendarButtonStyleProperty, CellStyle(typeof(CalendarButton), CalendarButton.HasSelectedDaysProperty))
            }
        };
    }

    private static ControlTemplate ItemTemplate(PDDateTime.Words words)
    {
        var root = Part<StackPanel>("PART_Root");
        var header = Part<DockPanel>();
        header.AppendChild(Button("PART_PreviousButton", words.Previous, "\uE76B", Dock.Left));
        header.AppendChild(Button("PART_NextButton", words.Next, PDGlyph.Right, Dock.Right));
        header.AppendChild(Button("PART_HeaderButton", null, null, Dock.Left));
        root.AppendChild(header);
        root.AppendChild(Part<MonthGrid>("PART_MonthView"));
        root.AppendChild(Part<YearGrid>("PART_YearView"));
        var template = new ControlTemplate(typeof(CalendarItem)) { VisualTree = root };
        var mode = new Binding(nameof(Calendar.DisplayMode)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Calendar), 1) };
        foreach (var view in new[] { CalendarMode.Month, CalendarMode.Year, CalendarMode.Decade })
        {
            var hidden = view == CalendarMode.Month ? "PART_YearView" : "PART_MonthView";
            template.Triggers.Add(new DataTrigger { Binding = mode, Value = view, Setters = { new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, hidden) } });
        }
        var heading = Part<TextBlock>();
        heading.SetValue(TextBlock.FontSizeProperty, PDFont.Caption.Size);
        heading.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        heading.SetValue(TextBlock.PaddingProperty, PD.Spare);
        heading.SetResourceReference(TextBlock.ForegroundProperty, PDColor.SecondaryInk);
        heading.SetBinding(TextBlock.TextProperty, new Binding());
        template.Resources.Add(CalendarItem.DayTitleTemplateResourceKey, new DataTemplate { VisualTree = heading });
        return template;
    }

    private static Style CellStyle(Type type, DependencyProperty selected)
    {
        var style = new Style(type);
        var face = Part<Border>("Face");
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(PDRadius.Field));
        face.SetValue(Border.PaddingProperty, new Thickness(4, 2, 5, 2));
        face.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        face.SetResourceReference(Border.BackgroundProperty, PDColor.Surface);
        var content = Part<ContentPresenter>();
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(content);
        var template = new ControlTemplate(type) { VisualTree = face };
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(PDColor.Ink)));
        style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, new DynamicResourceExtension("PD.Focus")));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 30d));
        style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, type == typeof(CalendarDayButton) ? 30d : 52d));
        Paint(UIElement.IsMouseOverProperty, Border.BackgroundProperty, PDColor.SoftHover);
        if (type == typeof(CalendarDayButton))
        {
            Paint(CalendarDayButton.IsInactiveProperty, Control.ForegroundProperty, PDColor.SecondaryInk, null);
            Paint(CalendarDayButton.IsTodayProperty, Border.BorderBrushProperty, PDColor.Accent);
            Paint(CalendarDayButton.IsHighlightedProperty, Border.BackgroundProperty, PDColor.AccentPale);
            Paint(CalendarDayButton.IsBlackedOutProperty, Control.ForegroundProperty, PDColor.SecondaryInk, null);
        }
        Paint(UIElement.IsKeyboardFocusedProperty, Border.BorderBrushProperty, PDColor.ControlEdge);
        Paint(selected, Border.BackgroundProperty, PDColor.Accent);
        Paint(selected, Border.BorderBrushProperty, PDColor.Accent);
        Paint(selected, Control.ForegroundProperty, PDColor.OnAccent, null);
        template.Triggers.Add(new Trigger { Property = UIElement.IsEnabledProperty, Value = false, Setters = { new Setter(UIElement.OpacityProperty, 0.5, "Face") } });
        return style;

        void Paint(DependencyProperty property, DependencyProperty target, string color, string? part = "Face")
        {
            var brush = new DynamicResourceExtension(color);
            template.Triggers.Add(new Trigger { Property = property, Value = true, Setters = { part is null ? new Setter(target, brush) : new Setter(target, brush, part) } });
        }
    }

    private static FrameworkElementFactory Button(string part, string? name, string? glyph, Dock dock, double size = 11)
    {
        var button = Part<Button>(part);
        button.SetValue(DockPanel.DockProperty, dock);
        button.SetValue(FrameworkElement.MinHeightProperty, 28d);
        button.SetValue(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center);
        button.SetResourceReference(FrameworkElement.StyleProperty, "PD.Plain");
        if (name is not null)
        {
            button.SetValue(AutomationProperties.NameProperty, name);
            button.SetValue(ToolTipService.ToolTipProperty, name);
        }
        if (glyph is not null)
        {
            button.SetValue(FrameworkElement.WidthProperty, 28d);
            var icon = Part<PDGlyphText>();
            icon.SetValue(TextBlock.TextProperty, glyph);
            icon.SetValue(TextBlock.FontFamilyProperty, PDFont.IconFamily);
            icon.SetValue(TextBlock.FontSizeProperty, size);
            button.AppendChild(icon);
        }
        return button;
    }

    private static FrameworkElementFactory Part<T>(string name = "") where T : DependencyObject => new(typeof(T), name.Length == 0 ? null : name);

    /// <summary>The grid CalendarItem fills with weekday labels and days.</summary>
    public sealed class MonthGrid() : CalendarGrid(7, 7);
    /// <summary>The grid CalendarItem fills with months or years.</summary>
    public sealed class YearGrid() : CalendarGrid(4, 3);
    /// <summary>A calendar grid sized before CalendarItem adds its cells.</summary>
    public abstract class CalendarGrid : Grid
    {
        protected CalendarGrid(int columns, int rows)
        {
            for (var i = 0; i < columns; i++) ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i < rows; i++) RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
    }
}
