using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PadinaDesign;

namespace Gallery;

/// <summary>What pictures do not show: which rows a list selects and opens, and how a header follows the scroll. Runs with every drawing.</summary>
internal static class Checks
{
    public static int Failed()
    {
        var failed = 0;
        void Is(string what, object? want, object? got)
        {
            if (Equals(want, got)) return;
            failed++;
            Console.WriteLine($"check failed: {what}: {got}, not {want}");
        }

        var launched = "";
        PDRow Row(string key) => new(null, key) { Key = key, Details = () => new Border { Height = 200 }, Launch = () => launched += key };
        var rows = new PDRows();
        var changes = 0;
        rows.Changed += () => changes++;
        string Now() => string.Concat(rows.Selected);
        string Open() => string.Concat("abcdefgh".Where(c => Find(c)?.IsOpen == true));
        PDRow? Find(char c) => All(rows).FirstOrDefault(r => (string)r.Key! == $"{c}");
        void Fill(string keys, bool fold = false) => rows.Set([new PDHeading("Some"), .. keys.Select(k => Row($"{k}")), new PDFold("More", [Row("x"), Row("y")], fold)]);

        Fill("abcdefgh");
        Is("nothing is selected at first", "", Now());
        rows.Press(Key.Down);
        Is("the first Down", "a", Now());
        rows.Press(Key.Down);
        rows.Press(Key.Down, ModifierKeys.Shift);
        rows.Press(Key.Down, ModifierKeys.Shift);
        Is("Shift and Down select on the way", "bcd", Now());
        rows.Press(Key.Up, ModifierKeys.Shift);
        Is("Shift and Up go back", "bc", Now());
        rows.Press(Key.Enter);
        Is("Enter opens all that are selected", "bc", launched);
        rows.Press(Key.End);
        Is("End stops before a closed fold", "h", Now());
        rows.Press(Key.Down);
        Is("Down at the end stays", "h", Now());
        rows.Press(Key.Space);
        rows.Press(Key.Up);
        rows.Press(Key.Right);
        rows.Press(Key.Right);
        Is("Space and Right open", "gh", Open());
        rows.Press(Key.Left);
        Is("Left closes", "h", Open());
        Fill("abdefgh", true);
        Is("a new list keeps what is open", "h", Open());
        Is("a new list keeps what is selected", "g", Now());
        rows.Press(Key.A, ModifierKeys.Control);
        Is("Ctrl+A takes an open fold's rows too", "abdefghxy", Now());
        rows.Select("d");
        changes = 0;
        Fill("abefgh");
        Is("a row that is gone is not selected", "", Now());
        Is("and that is said once", 1, changes);
        Is("Space on nothing", false, rows.Press(Key.Space));
        rows.Press(Key.Down);
        Is("Down goes to the row in its place", "e", Now());

        var header = new PDHeader("2 of 6 need you", [new(PDRole.Turn, 2, "your turn")], "2 min ago", refresh: () => { });
        var list = new PDPanelList(rows) { Header = header, Bar = new Border { Height = 30 } };
        using var source = new HwndSource(new HwndSourceParameters("check") { Width = 400, Height = 500, WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000 }) { RootVisual = new Border { Child = list, Width = 400, Height = 500 } };
        void Wait() => list.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        double Top(string key) => All(rows).First(r => (string)r.Key! == key).TranslatePoint(new Point(), list).Y;
        Wait();
        double full = header.ActualHeight, first = Top("a");
        Is("the whole header", true, full is > 90 and < 140);
        list.Offset = 20;
        Wait();
        Is("20 down: the header is 20 lower", full - 20, header.ActualHeight);
        Is("20 down: so is the list", first - 20, Top("a"));
        list.Offset = 400;
        Wait();
        Is("far down: one line", 48.0, header.ActualHeight);
        list.Header = header = new PDHeader("Nothing needs you");
        Wait();
        Is("a new header keeps the size", 48.0, header.ActualHeight);
        rows.Press(Key.End);
        Wait();
        Is("End is in view", true, Top("y") is > 78 and < 480);
        for (var i = 0; i < 4; i++) rows.Press(Key.Up);
        Wait();
        Is("a row the keys reach is under the header's edge", true, Top(rows.Selected[0].ToString()!) >= 78);
        rows.Press(Key.Home);
        Wait();
        Is("Home shows the whole header", 0.0, list.Offset);
        return failed;
    }

    private static IEnumerable<PDRow> All(DependencyObject from) => LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().SelectMany(c => c is PDRow r ? [r] : All(c));
}
