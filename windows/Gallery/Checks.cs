using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

        Is("every part has an example in Examples.cs", "", string.Join(", ", Examples.Missing()));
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

        // An "Unread" list: what is selected is read at once, and the list is filled without it.
        var unread = new PDRows();
        var left = new List<string> { "a", "b" };
        var opened = 0;
        void Unread() => unread.Set(left.Select(k => new PDRow(null, k) { Key = k, Details = () => new Border(), Opened = _ => { opened++; Unread(); } }));
        unread.Changed += () => { if (left.Count > 0 && unread.Selected.Count > 0) { left.Remove((string)unread.Selected[0]); Unread(); } };
        Unread();
        unread.Press(Key.Down);
        unread.Press(Key.Down);
        Is("a list may be filled again while it says what is selected", 0, left.Count);
        left.Add("c");
        Unread();
        All(unread).Single().IsOpen = true;
        Is("and while a row opens", true, opened is > 0 and < 5);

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
        Popups(Is);
        Snoozes(Is);
        var low = new Border { Width = 40, Height = 24 };
        var next = new Border { Width = 40, Height = 24 };
        var flow = new PDFlow(8, new Border { Width = 40, Height = 32 }, low, next);
        flow.Measure(new Size(100, 200));
        flow.Arrange(new Rect(0, 0, 100, 200));
        Is("a low part sits in the middle of its line", (new Vector(48, 4), new Vector(0, 40)), (VisualTreeHelper.GetOffset(low), VisualTreeHelper.GetOffset(next)));
        Is("a sheet without buttons has no strip for them", (2, 3), (new PDSetupSheet("Closing", "In a moment", null, []).Children.Count, new PDSetupSheet("Closing", "In a moment", null, [new PDButton("OK", () => { }, "")]).Children.Count));
        SettingsKeys(Is);
        SettingsList(Is);
        DataChecks.Run(Is);
        InputChecks.Run(Is);
        ShellChecks.Check(Is);
        return failed;
    }

    private static IEnumerable<string> Texts(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().SelectMany(c => c is TextBlock t ? [t.Text] : Texts(c));

    private static IEnumerable<DependencyObject> Logical(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().SelectMany(c => Logical(c).Prepend(c));

    private static void Popups(Action<string, object?, object?> isEqual)
    {
        var placed = new Dictionary<PDPopup, (FrameworkElement View, Rect Bounds)>();
        PDPopup.Offscreen = (new Rect(0, 0, 1024, 768), (popup, view, bounds) => placed[popup] = (view, bounds));
        PDPopupContent Notice(PDPopupLook look = PDPopupLook.Card) =>
            new(new PDSign(PDRole.Turn, PDGlyph.Warning, 44), "Check the mooring") { Look = look, Text = "The line is loose." };
        PDPopupGroupRow Row(string title) => new(new PDSign(PDRole.News, PDGlyph.Inbox, 26), title, "Ready to collect.");
        void Wait() => Application.Current.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        IEnumerable<PDButton> Buttons(DependencyObject root) =>
            LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(child => child is PDButton { Visibility: Visibility.Visible } button ? [button] : Buttons(child));
        PDButton? FindButton(FrameworkElement view, string name) => Buttons(view).FirstOrDefault(b => AutomationProperties.GetName(b) == name);
        void Click(FrameworkElement view, string name) =>
            (FindButton(view, name) ?? throw new InvalidOperationException($"Missing button: {name}")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var first = PDPopup.Show(Notice(), 1);
            var second = PDPopup.Show(Notice(), 30);
            first.Hover(true);
            isEqual("hover pauses both notification timers", true, first.TimerInterval is null && second.TimerInterval is null);
            second.Hover(true);
            first.Hover(false);
            isEqual("moving off one while over another keeps both paused", true, first.TimerInterval is null && second.TimerInterval is null);
            second.Hover(false);
            isEqual("hover gives the first notification at least two seconds", TimeSpan.FromSeconds(2), first.TimerInterval);
            isEqual("hover preserves the second notification’s longer time", true, second.TimerInterval > TimeSpan.FromSeconds(2));
            first.Close();
            second.Close();
            placed.Clear();

            var alone = PDPopup.Show(Notice());
            var low = placed[alone].Bounds;
            PDPopup.Covered = new Rect(600, 300, 412, 456);
            var beside = PDPopup.Show(Notice());
            Wait();
            isEqual("notifications stand above the open panel", true, placed[beside].Bounds.Bottom <= 290 && placed[alone].Bounds.Bottom < placed[beside].Bounds.Top);
            beside.Close();
            PDPopup.Covered = new Rect(600, 40, 412, 716);
            PDPopup.ScheduleReflow();
            Wait();
            isEqual("without room above the panel they stand in front of it", low, placed[alone].Bounds);
            PDPopup.Covered = null;
            alone.Close();
            placed.Clear();

            var opened = new List<bool>();
            var shape = new Border { Width = 200, Height = 40 };
            var edge = PDPopup.Show(Notice(PDPopupLook.Own) with { Place = PDPopupPlace.TopEdge, Body = shape, Opened = open => { opened.Add(open); shape.Height = open ? 120 : 40; } });
            var below = PDPopup.Show(Notice(PDPopupLook.Island) with { Place = PDPopupPlace.Top });
            var corner = PDPopup.Show(Notice());
            Wait();
            isEqual("one hangs from the top edge, in the middle, as wide as it asks", new Rect(412, 0, 200, 40), placed[edge].Bounds);
            isEqual("the next stands under it", (50.0, 302.0), (placed[below].Bounds.Top, placed[below].Bounds.Left));
            isEqual("the corner has a stack of its own", low, placed[corner].Bounds);
            edge.Hover(true);
            edge.Hover(true);
            Wait();
            isEqual("the pointer opens the app's own shape, and it grows", (1, 120.0), (opened.Count, placed[edge].Bounds.Height));
            edge.Pinned = true;
            edge.Hover(false);
            Wait();
            isEqual("pinned it stays open", 120.0, placed[edge].Bounds.Height);
            edge.Pinned = false;
            Wait();
            isEqual("and closes after that", "True,False", string.Join(",", opened));
            foreach (var popup in new[] { edge, below, corner }) popup.Close();
            placed.Clear();

            var group = PDPopupGroup.Show("Collections", [Row("Rope")]);
            var shown = placed.Single();
            group.Add(Row("Paint"));
            Wait();
            var grown = placed[shown.Key];
            isEqual("adding a row grows the shown group", true, grown.Bounds.Height > shown.Value.Bounds.Height);
            isEqual("a growing group keeps its lower edge", shown.Value.Bounds.Bottom, grown.Bounds.Bottom);
            isEqual("the added row has its own close action", true, FindButton(grown.View, "Close Paint") is not null);
            for (var i = 1; i <= 4; i++) group.Add(Row($"Buoy {i}"));
            Wait();
            isEqual("the sixth group row goes under more", null, FindButton(grown.View, "Close Buoy 4"));
            Click(grown.View, "Close Rope");
            Wait();
            isEqual("closing a row brings in the next one", true, FindButton(grown.View, "Close Buoy 4") is not null);
            group.Close();

            var rows = PDPopupGroup.MakeContent("Collections", [Row("Rope"), Row(string.Join(" ", Enumerable.Repeat("A very long title", 12)))]);
            isEqual("only a row that hides something has an arrow", "Hidden,Visible",
                string.Join(",", Logical(rows).OfType<TextBlock>().Where(t => t.Text == PDGlyph.Down).Select(t => t.Visibility)));

            var capsule = Notice(PDPopupLook.Capsule);
            var previous = PDPopup.Preview(capsule, 4);
            var preview = PDPopup.Preview(capsule, 4);
            isEqual("a new preview replaces the previous one", true, previous.Finished);
            var real = PDPopup.Show(capsule, 1);
            isEqual("a real notification ends the preview", true, preview.Finished);
            var collapsed = placed[real].Bounds.Height;
            real.Hover(true);
            Click(placed[real].View, "Keep open");
            real.Hover(false);
            Wait();
            isEqual("a pinned Capsule stays open after hover", true, placed[real].Bounds.Height > collapsed);
            isEqual("a pinned Capsule has no running timer", null, real.TimerInterval);
            Click(placed[real].View, "Close");
            isEqual("the close button dismisses a pinned Capsule", true, real.Finished);

            string Said(PDPopup popup) => placed[popup].View is { } view ? string.Join("|", Texts(view)) : "";
            var work = PDPopup.Show(Notice(PDPopupLook.Island) with { Buttons = [new("Start", Glyph: PDGlyph.Check)] }, 30);
            Wait();
            var sending = Notice() with { Progress = new(PDPopupPhase.Running, "Tying it up") };
            work.Hover(true);
            work.Update(sending);
            Wait();
            isEqual("a change waits while the pointer is on it", false, Said(work).Contains("Tying it up"));
            work.Hover(false);
            Wait();
            isEqual("and comes when the pointer has left", true, Said(work).Contains("Tying it up"));
            isEqual("work that runs takes the buttons' place", null, FindButton(placed[work].View, "Start"));
            work.Hover(true);
            work.Update(Notice() with { Progress = new(PDPopupPhase.Failed, "The rope broke") }, now: true);
            Wait();
            isEqual("what its own button did shows at once", true, Said(work).Contains("The rope broke"));
            var runs = 0;
            work.WhenFree(() => runs++);
            work.Close();
            isEqual("a change that waited is not lost when it closes", 1, runs);

            placed.Clear();
            var desk = new PDPixels(0, 0, 1024, 768);
            var spot = new PDPopupSpot(new PopupScreen("desktop", desk, desk, 1), new(42, 35));
            var moved = PDPopup.Show(Notice(), spot: spot);
            var next = PDPopup.Show(Notice());
            isEqual("the extra notice takes the empty corner", low, placed[next].Bounds);
            isEqual("the moved notice stays at its own place", new Point(42, 35), placed[moved].Bounds.TopLeft);
            moved.Close();
            next.Close();

            // Only one copy fits when the work area is this short.
            placed.Clear();
            PDPopup.Offscreen = (new Rect(0, 0, 1024, low.Height + 29), PDPopup.Offscreen!.Value.Place);
            var yields = PDPopup.Show(Notice() with { Yields = true }, 30);
            var ordinary = PDPopup.Show(Notice());
            isEqual("a later ordinary notice parks the yielding one", null, yields.TimerInterval);
            isEqual("the ordinary notice takes the corner", low.Height + 17, placed[ordinary].Bounds.Bottom);
            ordinary.Close();
            Wait();
            isEqual("the yielding notice comes back when room opens", true, yields.TimerInterval is not null);
            yields.Close();

            PDPopup.Offscreen = (new Rect(0, 0, 1024, 768), PDPopup.Offscreen!.Value.Place);
            var roomCorner = new PopupPoint(low.Left - 30, low.Top);
            foreach (var movedYields in new[] { false, true })
            {
                var nearCorner = new PDPopupSpot(new PopupScreen("desktop", desk, desk, 1), roomCorner);
                var yielding = PDPopup.Show(Notice() with { Yields = true }, 30, spot: movedYields ? nearCorner : null);
                var blocker = PDPopup.Show(Notice(), spot: movedYields ? null : nearCorner);
                isEqual("the yielding notice parks when either notice is moved", null, yielding.TimerInterval);
                blocker.Close();
                Wait();
                isEqual("the yielding notice returns to its own spot", movedYields ? new Point(roomCorner.X, roomCorner.Y) : low.TopLeft,
                    placed[yielding].Bounds.TopLeft);
                isEqual("the returned notice resumes its timer", true, yielding.TimerInterval is not null);
                yielding.Close();
            }

            bool free = false;
            var gated = PDPopup.Show(Notice() with { Yields = true, MayShow = () => free }, 30);
            isEqual("a notice can wait before it first appears", false, placed.ContainsKey(gated));
            free = true;
            PDPopup.ScheduleReflow();
            Wait();
            isEqual("a waiting notice appears without being shown again", true, placed.ContainsKey(gated));
            PDPopup.Offscreen = (new Rect(0, 0, 1024, low.Height + 29), PDPopup.Offscreen!.Value.Place);
            var occupying = PDPopup.Show(Notice());
            free = false;
            occupying.Close();
            Wait();
            isEqual("a parked notice still asks before it returns", null, gated.TimerInterval);
            free = true;
            PDPopup.ScheduleReflow();
            Wait();
            isEqual("an eligible parked notice returns", true, gated.TimerInterval is not null);
            gated.Close();
        }
        finally
        {
            foreach (var popup in placed.Keys) popup.Close();
            (PDPopup.Offscreen, PDPopup.Covered) = (null, null);
        }
    }

    private sealed class SnoozeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static void Snoozes(Action<string, object?, object?> isEqual)
    {
        var clock = new SnoozeClock();
        var snoozes = new PDSnoozes(clock);
        var woke = new List<string>();
        snoozes.Later("door", TimeSpan.FromMinutes(15), () => woke.Add("old"));
        snoozes.Later("door", TimeSpan.FromHours(1), () => woke.Add("door"));
        snoozes.Later("bell", TimeSpan.FromMinutes(15), () => woke.Add("bell"));
        snoozes.Cancel("bell");
        clock.Now += TimeSpan.FromMinutes(15);
        snoozes.Check();
        isEqual("only the replacement deadline counts", 0, woke.Count);
        isEqual("the door is still snoozed", true, snoozes.Contains("door"));
        clock.Now += TimeSpan.FromHours(2);
        snoozes.Check();
        isEqual("time asleep counts", "door", string.Join(",", woke));
        isEqual("the id is free after waking", false, snoozes.Contains("door"));

        snoozes.Later("rope", TimeSpan.Zero, snoozes.CancelAll);
        snoozes.Later("boat", TimeSpan.Zero, () => woke.Add("boat"));
        snoozes.Check();
        isEqual("cancel all during a wake cancels the other wakes", "door", string.Join(",", woke));
        isEqual("the boat is no longer snoozed", false, snoozes.Contains("boat"));

        var chosen = new List<double>();
        var button = PDSnooze.Button(time => chosen.Add(time.TotalMinutes), more: [null, new("Open dock", () => { })]);
        var (text, run, kind, glyph, items, keeps) = button;
        isEqual("a popup button can still be deconstructed into six values",
            ("Snooze", (Action?)null, PDButtonKind.Quiet, PDGlyph.Clock, button.Items, false),
            (text, run, kind, glyph, items, keeps));
        isEqual("the snooze button has a tip", "Show this pop-up again later", button.Tip);
        isEqual("there are three choices and the app can add more", "15 minutes,1 hour,4 hours,,Open dock",
            string.Join(",", button.Items!.Select(item => item?.Title)));
        foreach (var item in PDSnooze.Menu(time => chosen.Add(time.TotalMinutes))) item.Run!();
        isEqual("the three choices send their delays", "15,60,240", string.Join(",", chosen));
        isEqual("the Snooze tooltip explains what the button does", "Show this pop-up again later", button.Tip);
    }

    /// <summary>The arrow keys walk through every page: a page that opens fills the sidebar again and must not lose them.</summary>
    private static void SettingsKeys(Action<string, object?, object?> isEqual)
    {
        PDPage Page(string title, params string[] groups) => new(title, PDGlyph.Gear, () => new PDPane([.. groups.Select(g => new PDGroup(g, PD.Text(g, PDFont.Body)))]));
        var settings = new PDSettings([Page("General"), Page("Topics", "One", "Two", "Three"), Page("Look"), Page("About")]);
        using var source = new HwndSource(new HwndSourceParameters("settings check") { Width = 600, Height = 500, WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000 }) { RootVisual = new Border { Child = settings, Width = 600, Height = 500 } };
        void Wait() => settings.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Wait();
        var pages = settings.Children.OfType<DockPanel>().SelectMany(d => d.Children.OfType<ListBox>()).Single();
        ((ListBoxItem)pages.SelectedItem).Focus();
        string Walk(Key key, int times) => string.Join(" ", Enumerable.Range(0, times).Select(_ =>
        {
            (Keyboard.FocusedElement as UIElement)?.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
            Wait();
            return Keyboard.FocusedElement is ListBoxItem at && at == pages.SelectedItem ? AutomationProperties.GetName(at) : $"lost in {settings.Open}";
        }));
        isEqual("Down reaches every page and group", "Topics One Two Three Look About", Walk(Key.Down, 6));
        isEqual("Up goes back through the pages", "Look Topics General", Walk(Key.Up, 3));

        var keys = new List<string>();
        var shortcut = new PDShortcut("Open", "Ctrl+Alt+H", keys.Add);
        var record = ((PDStack)((Border)shortcut.Children[^1]).Child).Children.OfType<PDButton>().First();
        void Press(Key key) => record.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        record.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Press(Key.Escape);
        isEqual("Escape keeps the shortcut", 0, keys.Count);
        record.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Press(Key.Delete);
        isEqual("Delete removes it", ("", "Record Shortcut"), (string.Join("|", keys), ((TextBlock)record.Content).Text));
        isEqual("and says so once", 1, keys.Count);
    }

    private static void SettingsList(Action<string, object?, object?> isEqual)
    {
        var caption = new PDCaption("Sail with `harbor sail`, one ` alone, and a sentence that is long enough for four lines or more in a narrow window, whatever the letters measure.");
        var (told, more) = (caption.Children.OfType<TextBlock>().Single(), caption.Children.OfType<Button>().Single());
        void Wide(double width) { caption.Measure(new Size(width, double.PositiveInfinity)); caption.Arrange(new Rect(0, 0, width, caption.DesiredSize.Height)); }
        Wide(2000);
        isEqual("a short caption has no More", Visibility.Collapsed, more.Visibility);
        Wide(260);
        var folded = caption.DesiredSize.Height;
        isEqual("a long one folds to two lines", (Visibility.Visible, true), (more.Visibility, folded is > 28 and < 36));
        isEqual("a screen reader hears all of it, without the marks of code", true, AutomationProperties.GetName(told).StartsWith("Sail with harbor sail, one ` alone", StringComparison.Ordinal) && AutomationProperties.GetName(told).EndsWith("measure.", StringComparison.Ordinal));
        more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wide(260);
        isEqual("More opens it", (true, "Less"), (caption.DesiredSize.Height > folded + 14, AutomationProperties.GetName(more)));
        var words = string.Join(" ", Enumerable.Repeat("The boats sail in the order of the list", 12));
        var cut = new List<string>();
        foreach (var scale in new[] { 1, 1.1, 1.25, 1.5, 1.75, 2, 2.25 })
        {
            foreach (var font in new[] { PDFont.Caption, PDFont.Small, PDFont.Meta, PDFont.Body, PDFont.Title })
                foreach (var lines in new[] { 2, 3 }) Try($"{font.Size} pt, {lines} lines at {scale:P0}", PD.Text(words, font, lines: lines), font.Family.LineSpacing * font.Size, lines);
            foreach (var font in new[] { PDFont.Caption, PDFont.Body, PDFont.Title })
            {
                var free = PD.Text(words, font, wrap: true);
                free.Measure(new Size(300, 600));
                var one = font.Family.LineSpacing * font.Size;
                Try($"{font.Size} pt, wrapping, at {scale:P0}", PD.Text(words, font, wrap: true), one, (int)Math.Round(free.DesiredSize.Height / one));
            }
            Try($"caption at {scale:P0}", new PDCaption(words), 16, 2);
            Try($"caption with code at {scale:P0}", new PDCaption(words + " and `harbor plan --week` shows it. " + words), 16, 2);
            Try($"caption with code early at {scale:P0}", new PDCaption("Run `harbor plan` often. " + words), 16, 2);
            void Try(string what, FrameworkElement part, double line, int lines)
            {
                var root = new Border { Child = new StackPanel { Children = { part } }, Width = 300, UseLayoutRounding = true };
                VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
                root.Measure(new Size(300, 600));
                root.Arrange(new Rect(0, 0, 300, 600));
                root.UpdateLayout();
                var text = part as TextBlock ?? ((Panel)part).Children.OfType<TextBlock>().Single();
                var place = text.TransformToAncestor(root).Transform(new Point(0, 0));
                if (!Drawn(root, scale, new Rect(place.X + 4, place.Y + line * (lines - 1) + 3, 150, line - 6)) || part.ActualHeight > line * (lines + 0.5)) cut.Add(what);
            }
        }
        // The layout knows more lines than it draws: only the picture tells.
        static bool Drawn(Visual root, double scale, Rect at)
        {
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(300 * scale), (int)(400 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(root);
            var (x, y, w, h) = ((int)(at.X * scale), (int)(at.Y * scale), (int)(at.Width * scale), (int)(at.Height * scale));
            var pixels = new int[w * h];
            picture.CopyPixels(new Int32Rect(x, y, w, h), pixels, w * 4, 0);
            return pixels.Any(p => p != 0);
        }
        isEqual("the last line that fits has words, at every scale", "", string.Join("; ", cut));
        isEqual("the room follows the scale of now", new Rect(0, 0, 1280, 688), PDScreen.InUnits(0, 0, 1920, 1032, 144));
        var views = new List<string>();
        var segments = new PDSegments<string>("Range", [("d", "Day"), ("w", "Week"), ("m", "Month")], "w", views.Add);
        segments.Move(1);
        segments.Move(1);
        isEqual("the choice goes with the arrows and around", "m,d", string.Join(",", views));
        var every = 0;
        var picker = new PDPicker<int>("Check", [(1, "Often"), (2, "Rarely")], 1, _ => every++);
        var page = new Border { Child = picker };
        var turned = 0;
        page.MouseWheel += (_, _) => turned++;
        page.Measure(new Size(400, 100));
        page.Arrange(new Rect(0, 0, 400, 100));
        picker.Box.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
        isEqual("the wheel over a closed drop-down scrolls the page", (1, 0), (turned, every));

        var selections = 0;
        var signs = 0;
        var opened = "";
        var menus = "";
        var moves = new List<(string Id, int Index)>();
        var list = new PDList("Folders", _ => selections++, "Add a folder", () => { }, "Remove this folder", _ => { },
            moved: (id, index) => moves.Add((id, index)), opened: id => opened += id,
            menu: id => { menus += id; return []; });
        var pill = new PDPill("Ready", PDGlyph.Check, PDRole.Ready);
        var first = new PDListItem("a", "Garden", Pill: pill, Sign: () => { signs++; return new PDSign(PDMark.Circle, PDGlyph.Folder); });
        var second = new PDListItem("b", "בית ספר", Said: true);
        var third = new PDListItem("c", "Workshop");
        var box = ((DockPanel)list.Child).Children.OfType<Grid>().Single().Children.OfType<ListBox>().Single();
        list.Set([first, second, third], "b");
        var chosen = box.SelectedItem;
        var made = 0;
        Func<UIElement?> make = () => { made++; return new PDButton("Pay", () => { }, ""); };
        var rich = new PDList("Bills", _ => { }, "Add", () => { }, "Remove", _ => { }, opened: _ => { }) { RowHeight = 60 };
        var bills = ((DockPanel)rich.Child).Children.OfType<ListBox>().Single();
        rich.Set([new("a", "Rope", Control: make), new("b", "Paint", Control: make)], "b");
        rich.Set([new("a", "Rope", Control: make), new("b", "Paint", Control: make)], "b");
        isEqual("a control stays when its row does", 2, made);
        isEqual("only the chosen row is a Tab stop", "False,True", string.Join(",", bills.Items.OfType<ListBoxItem>().Select(row => row.IsTabStop)));
        isEqual("rows are as high as asked", true, bills.Items.OfType<ListBoxItem>().All(row => row.MinHeight == 60));
        list.Set([first with { }, second, third], "b");
        isEqual("an unchanged list keeps its rows", 1, signs);
        isEqual("an unchanged list keeps the selected container", chosen, box.SelectedItem);
        list.Set([first with { Side = "Local" }, second with { Text = "Shared" }, third]);
        isEqual("a changed list keeps the selection by id", "b", list.Selected);
        isEqual("changed content keeps the selected container", chosen, box.SelectedItem);
        isEqual("a changed row refreshes its sign", 2, signs);
        isEqual("the selected row updates its help", "Shared", AutomationProperties.GetHelpText((ListBoxItem)chosen));
        isEqual("Set does not call selected", 0, selections);

        list.Press(Key.Up, ModifierKeys.Alt);
        isEqual("Alt+Up moves the row to the first position", ("b", 0), moves.LastOrDefault());
        isEqual("Alt+Up keeps the selection", 0, box.SelectedIndex);
        list.Press(Key.Up, ModifierKeys.Alt);
        isEqual("Alt+Up at the top keeps the order", 1, moves.Count);
        list.Press(Key.Down, ModifierKeys.Alt);
        isEqual("Alt+Down moves the same row back", ("b", 1), moves.LastOrDefault());
        isEqual("Alt+Down keeps the selected container", chosen, box.SelectedItem);
        isEqual("reorder does not call selected", 0, selections);

        list.Press(Key.F2);
        list.Press(Key.Enter);
        isEqual("F2 and Enter both open the selected row", "bb", opened);
        list.Press(Key.Apps);
        list.Press(Key.F10, ModifierKeys.Shift);
        isEqual("Menu and Shift+F10 ask for the selected row's menu", "bb", menus);

        var folders = Enumerable.Range(1, 60).Select(i => new PDListItem($"folder-{i}", $"Folder {i}")).ToArray();
        list.Set(folders, folders[0].Id);
        using var source = new HwndSource(new HwndSourceParameters("list check") { Width = 320, Height = 260, WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000 })
        {
            RootVisual = new Border { Child = list, Width = 320, Height = 260 }
        };
        void Wait() => list.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Wait();
        var scroll = (ScrollViewer)box.Template.FindName("PART_ScrollViewer", box);
        scroll.ScrollToVerticalOffset(160);
        Wait();
        isEqual("the list scrolls", 160.0, scroll.VerticalOffset);
        folders[0] = folders[0] with { Title = "Archive" };
        list.Set(folders);
        Wait();
        isEqual("Set keeps the scroll position when a row changes", 160.0, scroll.VerticalOffset);
    }

    private static IEnumerable<PDRow> All(DependencyObject from) => LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().SelectMany(c => c is PDRow r ? [r] : All(c));
}
