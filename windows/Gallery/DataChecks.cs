using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PadinaDesign;

namespace Gallery;

internal static class DataChecks
{
    internal static void Run(Action<string, object?, object?> isEqual)
    {
        var bar = new PDUsageBar(-5, PDRole.Quiet) { Tick = 1.5 };
        isEqual("usage below zero leaves the track empty", 0.0, bar.Percent);
        isEqual("usage tick stays on the track", 1.0, bar.Tick);
        bar.Percent = 150;
        bar.Role = PDRole.Fix;
        isEqual("usage stops at full", 100.0, bar.Percent);
        isEqual("usage can change role", PDRole.Fix, bar.Role);
        isEqual("the decorative usage bar has no automation peer", null, UIElementAutomationPeer.CreatePeerForElement(bar));

        const string path = @"C:\Harbor\Trips\Around the island\Lark";
        var tail = new PDTail(path, PDFont.Meta, PDColor.Ink);
        var line = (TextBlock)tail.Child;
        tail.Measure(new Size(2000, 40));
        isEqual("a path with room stays whole", path, line.Text);
        tail.Measure(new Size(110, 40));
        isEqual("a long one loses its start, not its end", (true, true, true), (line.Text.StartsWith('…'), line.Text.EndsWith(@"\Lark", StringComparison.Ordinal), line.DesiredSize.Width is > 90 and <= 110));
        tail.Measure(new Size(2000, 40));
        isEqual("and gets it back", path, line.Text);
        tail.Measure(new Size(3, 40));
        isEqual("no room at all is no fault", "…", line.Text);

        var copy = new PDCopyRow("הדפס --טיוטה", "Copy the example command") { CopyLabel = "העתקה" };
        var copyLayout = (DockPanel)copy.Child;
        var words = copyLayout.Children.OfType<PDSelectable>().Single();
        var button = copyLayout.Children.OfType<PDButton>().Single();
        words.ApplyTemplate();
        isEqual("copy text is read-only", true, words.IsReadOnly);
        isEqual("copy text has a two-line viewport", 2.0, Math.Floor(words.MaxHeight / (words.FontSize * words.FontFamily.LineSpacing)));
        isEqual("copy text keeps its own direction", FlowDirection.RightToLeft, words.FlowDirection);
        isEqual("copy has a replaceable button name", "העתקה", AutomationProperties.GetName(button));

        var changes = new List<string>();
        var editor = new PDEditor("Note", "Draft", changes.Add) { Limit = 1, Preview = text => $"[{text}]" };
        var editorLayout = (PDStack)editor.Child;
        var box = editorLayout.Children.OfType<TextBox>().Single();
        var preview = ((PDStack)editorLayout.Children[^1]).Children.OfType<TextBlock>().Last();
        editor.Text = "שָׁ😀";
        isEqual("programmatic text changes keep the callback quiet", 0, changes.Count);
        isEqual("count uses characters including emoji and combining marks", "2 of 1 characters", AutomationProperties.GetItemStatus(box));
        isEqual("an over-limit value stays whole", "שָׁ😀", editor.Text);
        isEqual("the editor follows Hebrew", FlowDirection.RightToLeft, box.FlowDirection);
        isEqual("a programmatic edit updates the preview", "[שָׁ😀]", preview.Text);
        editor.Problem = "Shorten the note.";
        isEqual("the editor reports the problem on the field", "Shorten the note.", AutomationProperties.GetItemStatus(box));
        editor.Problem = "";
        isEqual("clearing the problem restores the count", "2 of 1 characters", AutomationProperties.GetItemStatus(box));
        box.AppendText("\r\nשורה");
        isEqual("a native edit calls back once with the current text", (1, editor.Text), (changes.Count, changes.LastOrDefault()));
        isEqual("the editor accepts Return and leaves on Tab", (true, false), (box.AcceptsReturn, box.AcceptsTab));
        isEqual("the editor exposes a value pattern", true, UIElementAutomationPeer.CreatePeerForElement(box)?.GetPattern(PatternInterface.Value) is not null);

        var empty = new TextBlock { Text = "No entries" };
        var table = new PDTable("Activity", new("Time", 68), new("Entry")) { Empty = empty };
        var body = ((DockPanel)table.Child).Children.OfType<Grid>().Single();
        var list = body.Children.OfType<ListBox>().Single();
        isEqual("an empty table shows its empty view", Visibility.Visible, ((Border)empty.Parent).Visibility);
        var rows = Enumerable.Range(0, 240).Select(i => (IReadOnlyList<string>)[$"09:{i % 60:00}", $"פריט {i}"]).ToArray();
        table.Set(rows);
        using var source = new HwndSource(new HwndSourceParameters("data check")
        {
            Width = 420, Height = 280, WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000,
        }) { RootVisual = new Border { Child = table, Width = 420, Height = 280 } };
        void Wait() => list.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Wait();
        isEqual("rows replace the empty view", Visibility.Collapsed, ((Border)empty.Parent).Visibility);
        isEqual("rows have a selection pattern", true, UIElementAutomationPeer.CreatePeerForElement(list)?.GetPattern(PatternInterface.Selection) is not null);
        var scroll = (ScrollViewer)list.Template.FindName("PART_ScrollViewer", list);
        scroll.ScrollToVerticalOffset(30);
        Wait();
        list.SelectedIndex = 31;
        Wait();
        isEqual("the table scrolls by rows", 30.0, scroll.VerticalOffset);
        var visible = list.ItemContainerGenerator.ContainerFromIndex(31);
        isEqual("the row's name includes each column title", "Time: 09:31, Entry: פריט 31", visible is null ? null : AutomationProperties.GetName(visible));
        isEqual("the row can be copied using the standard command", true, ApplicationCommands.Copy.CanExecute(null, list));
        isEqual("offscreen rows have no container", null, list.ItemContainerGenerator.ContainerFromIndex(150));
        var selected = list.SelectedItem;
        IReadOnlyList<string>[] newer = [["10:00", "New row"], .. rows.Select(row => (IReadOnlyList<string>)row.ToArray())];
        table.Set(newer);
        table.Set([["10:01", "Newest row"], .. newer]);
        Wait();
        isEqual("new rows keep the old row selected", selected, list.SelectedItem);
        isEqual("consecutive prepends keep the visible rows", 32.0, scroll.VerticalOffset);
        IReadOnlyList<string>[] full = [["10:01", "Newest row"], .. newer];
        table.Set([["10:02", "One more"], .. full[..^1]]);
        Wait();
        isEqual("a log with a limit keeps the old row selected", selected, list.SelectedItem);
        isEqual("and the visible rows", 33.0, scroll.VerticalOffset);
        table.Set([]);
        isEqual("clearing the rows shows the empty view again", Visibility.Visible, ((Border)empty.Parent).Visibility);
    }
}
