using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PadinaDesign;

namespace Gallery;

internal static class ShellChecks
{
    public static void Check(Action<string, object?, object?> isEqual)
    {
        static void Layout(FrameworkElement view, double width)
        {
            view.Measure(new Size(width, 180));
            view.Arrange(new Rect(0, 0, width, 180));
        }

        static T Pattern<T>(FrameworkElement view, PatternInterface pattern) =>
            (T)UIElementAutomationPeer.CreatePeerForElement(view).GetPattern(pattern)!;

        var searches = new List<string>();
        var search = new PDSearch("Search", searches.Add);
        var field = search.Children.OfType<TextBox>().Single();
        var clear = search.Children.OfType<Button>().Single();
        search.Value = "תצלומים";
        isEqual("setting a search is silent", 0, searches.Count);
        isEqual("Hebrew searches keep their direction", FlowDirection.RightToLeft, field.FlowDirection);
        isEqual("a filled search shows Clear", Visibility.Visible, clear.Visibility);
        field.Text = "Garden";
        isEqual("typing reports once", "Garden", searches.Single());
        isEqual("Escape clears a filled search", true, search.Press(Key.Escape));
        isEqual("clearing reports once", "Garden|", string.Join("|", searches));
        isEqual("an empty search hides Clear", Visibility.Collapsed, clear.Visibility);
        isEqual("Escape leaves an empty search", false, search.Press(Key.Escape));
        isEqual("the search exposes its value", "", Pattern<IValueProvider>(field, PatternInterface.Value).Value);

        var selections = new List<string?>();
        var sidebar = new PDSidebar("Folders", selections.Add);
        var folders = Enumerable.Range(1, 40).Select(i => new PDSidebarItem($"folder-{i}", $"Folder {i}", PDGlyph.Folder)).ToArray();
        PDSidebarGroup[] groups = [new("shared", "Shared", folders), new("local", "Local", [new("archive", "Archive", PDGlyph.Folder)])];
        sidebar.Set(groups);
        using var source = new HwndSource(new HwndSourceParameters("shell check") { Width = 220, Height = 180, WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000 })
        {
            RootVisual = new Border { Child = sidebar, Width = 220, Height = 180 },
        };
        void Wait() => sidebar.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var stack = (StackPanel)sidebar.Content;
        sidebar.SetOpen("local", false);
        sidebar.Selected = "folder-2";
        Wait();
        sidebar.ScrollToVerticalOffset(150);
        Wait();
        sidebar.Set(groups);
        Wait();
        isEqual("sidebar refresh keeps the selected id", "folder-2", sidebar.Selected);
        isEqual("sidebar refresh keeps scroll", 150.0, sidebar.VerticalOffset);
        isEqual("sidebar refresh keeps a closed fold", ExpandCollapseState.Collapsed,
            Pattern<IExpandCollapseProvider>((FrameworkElement)stack.Children[2], PatternInterface.ExpandCollapse).ExpandCollapseState);
        isEqual("programmatic sidebar changes are silent", 0, selections.Count);
        var rows = (StackPanel)stack.Children[1];
        var folder = Pattern<ISelectionItemProvider>((FrameworkElement)rows.Children[2], PatternInterface.SelectionItem);
        folder.Select();
        folder.Select();
        isEqual("folder selection reports once", "folder-3", selections.Single());
        sidebar.FlowDirection = FlowDirection.RightToLeft;
        var local = (FrameworkElement)stack.Children[2];
        void PressLocal(Key key) => local.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        PressLocal(Key.Left);
        isEqual("Left opens a group in a mirrored sidebar", ExpandCollapseState.Expanded,
            Pattern<IExpandCollapseProvider>(local, PatternInterface.ExpandCollapse).ExpandCollapseState);
        PressLocal(Key.Left);
        isEqual("Left on an open group reaches its first folder", "archive", sidebar.Selected);
        PressLocal(Key.Right);
        isEqual("a fold hides its selected folder without changing the choice", "archive", sidebar.Selected);

        var resizes = new List<IReadOnlyList<double>>();
        var columns = new PDColumns("Panes", [new(new Border(), 80, 150, "First width"),
            new(new Border(), 90, 140, "Second width"), new(new Border(), 100, 180, "Third width")], resizes.Add);
        Layout(columns, 500);
        isEqual("the last column fills the remaining space", "150,140,208", string.Join(",", columns.Widths));
        Layout(columns, 265);
        isEqual("columns reach their least widths before clipping", "80,90,100", string.Join(",", columns.Widths));
        Layout(columns, 500);
        isEqual("a wider layout restores preferred widths", 150.0, columns.Widths[0]);
        columns.SetWidths([130, 110]);
        Layout(columns, 500);
        isEqual("restoring widths is silent", 0, resizes.Count);
        var divider = Pattern<IRangeValueProvider>(columns.Children.OfType<Thumb>().First(), PatternInterface.RangeValue);
        divider.SetValue(145);
        Layout(columns, 500);
        isEqual("the divider trades width with its neighbour", "145,95,258", string.Join(",", resizes.Single()));
        isEqual("the divider reports its new width", 145.0, divider.Value);
        divider.SetValue(145);
        isEqual("the same divider width is silent", 1, resizes.Count);

        PDChipItem[] options = [new("a", "All"), new("b", "Recent deliveries", IsNew: true), new("c", "תצלומי הגינה שסודרו לאחרונה")];
        var choices = new List<string?>();
        var chips = new PDChips("Filters", choices.Add, extra: () => [new("Manage…", () => { })]);
        chips.Set(options);
        chips.Selected = "c";
        Layout(chips, 105);
        var more = chips.Children.OfType<Decorator>().Single(slot => slot.Visibility == Visibility.Visible && slot.Child is PDButton);
        isEqual("the More button describes hidden news", "More, something new", AutomationProperties.GetName(more));
        isEqual("a narrow row keeps the chosen chip and More", 2, chips.Children.OfType<Decorator>().Count(slot => slot.Visibility == Visibility.Visible));
        isEqual("one visible button is a Tab stop", 1, chips.Children.OfType<Decorator>().Count(slot => ((Button)slot.Child).IsTabStop));
        var entries = chips.MenuEntries();
        isEqual("extra commands are at the end of More", "Manage…", entries.Last()?.Title);
        isEqual("setting the chip is silent", 0, choices.Count);
        var run = entries.Single(entry => entry?.Title.StartsWith("Recent deliveries", StringComparison.Ordinal) == true)!.Run!;
        run();
        run();
        isEqual("choosing an overflow chip reports once", "b", choices.Single());
        chips.Set(options.Reverse());
        isEqual("refresh keeps the chosen chip", "b", chips.Selected);

        chips.Set([new("a", "All"), new("b", "Recent deliveries from the harbour office"), new("c", "Mail")]);
        chips.Selected = "a";
        Layout(chips, 260);
        isEqual("a shorter chip does not jump over one that did not fit", "b, c", string.Join(", ", chips.MenuEntries().Take(2).Select(entry => entry!.Title == "Mail" ? "c" : "b")));

        var capsule = new PDChips("Collection", choices.Add, capsule: true);
        capsule.Set(options);
        capsule.Selected = "c";
        Layout(capsule, 600);
        isEqual("a wide capsule shows its segments", 3, capsule.Children.OfType<Decorator>().Count(slot => slot.Visibility == Visibility.Visible));
        Layout(capsule, 105);
        var picker = capsule.Children.OfType<Decorator>().Single(slot => slot.Visibility == Visibility.Visible);
        isEqual("a narrow capsule has an expandable picker", ExpandCollapseState.Collapsed,
            Pattern<IExpandCollapseProvider>(picker, PatternInterface.ExpandCollapse).ExpandCollapseState);
        isEqual("the picker includes the chosen item", options[2].Title, capsule.MenuEntries().Single(entry => entry?.On == true)?.Title);
    }
}
