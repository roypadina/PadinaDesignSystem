using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using PadinaDesign;

namespace Gallery;

internal static class InputChecks
{
    /// <summary>Checks input values, layout and accessibility with known date and time formats.</summary>
    internal static void Run(Action<string, object?, object?> isEqual)
    {
        var previous = CultureInfo.CurrentCulture;
        var previousUI = CultureInfo.CurrentUICulture;
        try
        {
            var twelveHour = new CultureInfo("en-US", useUserOverride: false);
            twelveHour.DateTimeFormat.ShortTimePattern = "h:mm tt";
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = twelveHour;

            var picked = new List<int>();
            var radios = new PDRadios<int>("Collection method", [new(1, "At the desk"), new(2, "At the door", "Ring the bell")], 1, picked.Add);
            var choices = Children<RadioButton>(radios).ToArray();
            radios.Value = 2;
            isEqual("radio setter is silent", 0, picked.Count);
            isEqual("only the selected radio is checked and tabbable", true, choices[1].IsChecked == true && choices[1].IsTabStop &&
                choices[0].IsChecked == false && !choices[0].IsTabStop);
            isEqual("radio details are available to screen readers", "Ring the bell", Peer(choices[1]).GetHelpText());
            var selection = (ISelectionProvider)Peer(radios).GetPattern(PatternInterface.Selection)!;
            isEqual("radio group exposes one required selection", true, selection.IsSelectionRequired && !selection.CanSelectMultiple && selection.GetSelection().Length == 1);
            var first = (ISelectionItemProvider)Peer(choices[0]).GetPattern(PatternInterface.SelectionItem)!;
            first.Select();
            Wait();
            first.Select();
            Wait();
            isEqual("selection reports the radio change once", "1", string.Join(",", picked));

            var toggled = new List<(int, bool)>();
            var checks = new PDChecks("Types", [new("Parcels", true), new("Letters", false), new("Forms", false, false), new("Notices", false)],
                (index, on) => toggled.Add((index, on)));
            var boxes = Children<CheckBox>(checks).ToArray();
            checks[1] = null;
            isEqual("check setter is silent", 0, toggled.Count);
            var toggle = (IToggleProvider)Peer(boxes[1]).GetPattern(PatternInterface.Toggle)!;
            isEqual("the check peer exposes a mixed value", ToggleState.Indeterminate, toggle.ToggleState);
            toggle.Toggle();
            Wait();
            isEqual("toggling mixed checks the right box once", true, checks[1] == true && toggled.SequenceEqual([(1, true)]));
            Layout(checks, 710);
            isEqual("checks use all the columns that fit", true, LayoutInformation.GetLayoutSlot(boxes[3]).X > 0 &&
                boxes.Select(b => LayoutInformation.GetLayoutSlot(b).Width).Distinct().Count() == 1);
            Layout(checks, 220);
            isEqual("checks reflow to one column", 0.0, LayoutInformation.GetLayoutSlot(boxes[1]).X);

            var numbers = new List<int?>();
            var number = new PDNumber("Parcels", 4, 1, 8, "per trip", numbers.Add, allowsNone: true);
            var numberBox = number.Box;
            var mode = Children<ComboBox>(number).Single();
            number.Value = 5;
            isEqual("number setter is silent", 0, numbers.Count);
            isEqual("number exposes an editable value", true, Peer(numberBox).GetPattern(PatternInterface.Value) is IValueProvider { Value: "5", IsReadOnly: false });
            numberBox.Text = "999999999999999999999999999999";
            isEqual("a draft above range shows a problem", true, number.Problem.Length > 0);
            isEqual("the draft has not changed the stored number", 5, number.Value);
            number.Settle();
            number.Settle();
            isEqual("settling clamps and reports once", true, numbers.SequenceEqual([8]) && numberBox.Text == "8" && number.Problem == "");
            Children<PDButton>(number).Single(b => AutomationProperties.GetName(b) == "Decrease Parcels").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            isEqual("the step arrow reports one step", true, numbers.SequenceEqual([8, 7]));
            mode.SelectedIndex = 1;
            mode.SelectedIndex = 0;
            isEqual("unlimited is null and returning restores the last number", true, numbers.SequenceEqual([8, 7, null, 7]));

            var commits = new List<int?>();
            var keep = new PDNumber("Keep trips", 7, 1, 365, "", commits.Add,
                words: new(Unit: at => at == 1 ? "day" : "days"), commitWhileTyping: false);
            keep.Box.Text = "1";
            Wait();
            isEqual("a commit-only number keeps its draft and uses the singular unit", true,
                commits.Count == 0 && Children<TextBlock>(keep).Any(words => words.Text == "day"));
            keep.Settle();
            isEqual("the draft commits once", true, commits.SequenceEqual([1]));

            var times = new List<TimeOnly>();
            var time = new PDTime("Opening", new TimeOnly(9, 59), times.Add);
            var clock = Children<PDTimeBox>(time).Single();
            isEqual("time uses the 12-hour format", "9:59 AM", clock.Text);
            clock.CaretIndex = 0;
            clock.Step(1);
            clock.Step(1);
            isEqual("hour stepping keeps its place when hours gain a digit", new TimeOnly(11, 59), time.Value);
            clock.CaretIndex = 4;
            clock.Step(1);
            isEqual("minute stepping carries into the next hour and period", new TimeOnly(12, 0), time.Value);
            clock.CaretIndex = clock.Text.Length;
            clock.Step(1);
            isEqual("stepping the period changes it by twelve hours", new TimeOnly(0, 0), time.Value);
            clock.Text = "not a time";
            isEqual("a bad time draft appears on the line", true, time.Problem.Length > 0);
            clock.Commit();
            isEqual("a bad draft restores the time without a callback", true, time.Problem.Length == 0 && times.Count == 4);

            var moments = new List<DateTimeOffset>();
            var earliest = new DateTimeOffset(2027, 1, 15, 12, 0, 20, TimeSpan.Zero);
            var dateTime = new PDDateTime("Collection", earliest.AddHours(-1), earliest, moments.Add);
            var date = Children<DatePicker>(dateTime).Single();
            Layout(dateTime, 420);
            isEqual("earliest is rounded up to a displayed minute", earliest.AddSeconds(40), dateTime.Value);
            isEqual("the calendar excludes prior days", earliest.ToLocalTime().Date, date.DisplayDateStart);
            isEqual("date exposes the native calendar expansion pattern", true, Peer(date).GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider);
            dateTime.Value = earliest.AddDays(1);
            isEqual("date-time setter is silent", 0, moments.Count);
            var nextDay = date.SelectedDate!.Value.AddDays(1);
            date.SelectedDate = nextDay;
            Wait();
            isEqual("calendar selection reports once", true, moments.Count == 1 && dateTime.Value.ToLocalTime().Date == nextDay);

            var twentyFourHour = new CultureInfo("en-GB", useUserOverride: false);
            twentyFourHour.DateTimeFormat.ShortTimePattern = "HH:mm";
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = twentyFourHour;
            var time24 = new PDTime("Closing", new TimeOnly(19, 35), _ => { });
            var clock24 = Children<PDTimeBox>(time24).Single();
            isEqual("time uses the 24-hour format", "19:35", clock24.Text);
            ((IValueProvider)Peer(clock24).GetPattern(PatternInterface.Value)!).SetValue("8:05");
            isEqual("a typed hour may omit the leading zero", new TimeOnly(8, 5), time24.Value);

            var daysChanged = new List<IReadOnlySet<DayOfWeek>>();
            var days = new PDDays("The days when the collection desk is open", new HashSet<DayOfWeek> { DayOfWeek.Monday }, daysChanged.Add);
            var dayButtons = Children<ToggleButton>(days).ToArray();
            isEqual("the week starts on the culture's first day", "Monday", Peer(dayButtons[0]).GetName());
            isEqual("days have one tab stop", 1, dayButtons.Count(b => b.IsTabStop));
            days.Value = new HashSet<DayOfWeek> { DayOfWeek.Wednesday };
            isEqual("day setter is silent", 0, daysChanged.Count);
            var monday = (IToggleProvider)Peer(dayButtons[0]).GetPattern(PatternInterface.Toggle)!;
            monday.Toggle();
            Wait();
            isEqual("the day announces and reports its new state once", true, monday.ToggleState == ToggleState.On &&
                daysChanged.Count == 1 && daysChanged[0].SetEquals([DayOfWeek.Monday, DayOfWeek.Wednesday]));
            Layout(days, 420);
            var body = days.Children.OfType<PDFlow>().Single();
            isEqual("all seven buttons fit on one row at 420", 1, dayButtons.Select(b => LayoutInformation.GetLayoutSlot(b).Y).Distinct().Count());
            isEqual("the row moves under a long title", true, LayoutInformation.GetLayoutSlot(body).Y > LayoutInformation.GetLayoutSlot((FrameworkElement)days.Children[0]).Bottom);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUI;
        }

        static IEnumerable<T> Children<T>(DependencyObject root) => LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()
            .SelectMany(child => child is T found ? [found] : Children<T>(child));
        static AutomationPeer Peer(UIElement control) => UIElementAutomationPeer.CreatePeerForElement(control)!;
        static void Wait() => Application.Current.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        static void Layout(FrameworkElement root, double width)
        {
            root.Measure(new Size(width, double.PositiveInfinity));
            root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        }
    }
}
