using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using PadinaDesign;
using static PadinaDesign.PD;
using System.Globalization;
using System.Windows.Markup;

namespace Gallery;

internal static class Samples
{
    /// <summary>Name, content, width, height (0 = its own), title bar.</summary>
    public static readonly (string Name, Func<FrameworkElement> Make, double Width, double Height, string? Title)[] All =
    [
        ("settings", () => Settings("General"), 780, 620, "Harbor Settings"),
        ("settings-three-columns", () => Settings("Topics"), 900, 560, "Harbor Settings"),
        ("list-accounts", Accounts, 540, 0, null),
        ("list-plain", PlainList, 280, 0, null),
        ("list-controls", ListWithControls, 620, 0, null),
        ("panel", Panel, 420, 640, null),
        ("panel-rows", () => Rows(0), 420, 640, null),
        ("panel-rows-half", () => Rows(34), 420, 640, null),
        ("panel-rows-small", () => Rows(200), 420, 640, null),
        ("panel-states", States, 420, 0, null),
        ("window", MainWindow, 1000, 600, "Harbor"),
        ("popup", () => PDPopup.MakeContent(new(new PDSign(PDMark.Square, PDGlyph.Shield, 44), "Maya wants to join the talk")
        {
            Text = "“Sails for the regatta” with Dana", Line = Runs(PDFont.Meta, ("Request", PDColor.MarkInk(PDMark.Square), true), (" · from a phone", PDColor.SecondaryInk, false)), Code = "talk-0928-8758",
            Note = "Allow once lasts until the talk ends.", Pill = new PDPill("Needs you", PDGlyph.Shield, PDRole.Turn, true), More = "+1 more waiting",
            Buttons = [new("Allow once", Nothing, PDButtonKind.Filled), new("Allow for…", Items: []), new("Always allow", Nothing), new("Deny", Nothing), new("Copy ID", Nothing, Glyph: PDGlyph.Copy, Keeps: true), new("Later", Nothing)],
        }), 400, 0, null),
        ("popup-moved", MovedPopups, 860, 480, null),
        ("popup-snooze", SnoozePopup, 420, 0, null),
        ("popup-waiting", () => PDPopup.MakeContent(Asked(new(PDPopupPhase.Waiting, "Starts at 14:30 · Draft an answer", null, new PDPopupButton("Start now", Nothing), new PDPopupButton("Cancel", Nothing)))), 420, 0, null),
        ("popup-running", () => PDPopup.MakeContent(Asked(new(PDPopupPhase.Running, "Sending your answer", PDGlyph.Send)) with { Look = PDPopupLook.Card }), 400, 0, null),
        ("popup-failed", () => PDPopup.MakeContent(Asked(new(PDPopupPhase.Failed, "Could not send your answer: the server did not reply"))), 420, 0, null),
        ("popup-capsule-running", () => PDPopup.MakeContent(Asked(new(PDPopupPhase.Running, "Sending your answer", PDGlyph.Send)) with { Look = PDPopupLook.Capsule }), 420, 0, null),
        ("popup-capsule-waiting", () => PDPopup.MakeContent(Asked(new(PDPopupPhase.Waiting, "Starts at 14:30", null, new PDPopupButton("Start now", Nothing))) with { Look = PDPopupLook.Capsule }, expanded: true), 420, 0, null),
        ("popup-short", () => PDPopup.MakeContent(Asked(null)), 330, 0, null),
        ("popup-news", () => PDPopup.MakeContent(new(new PDSign(PDRole.News, PDGlyph.Inbox, 44), "A parcel arrived") { Text = "Pick it up at the front desk by Friday." }), 400, 0, null),
        ("popup-capsule", () => PDPopup.MakeContent(DockNotice(PDPopupLook.Capsule)), 420, 0, null),
        ("popup-capsule-open", () => PDPopup.MakeContent(DockNotice(PDPopupLook.Capsule), expanded: true), 420, 0, null),
        ("popup-hairline", () => PDPopup.MakeContent(DockNotice(PDPopupLook.Hairline, critical: true)), 420, 0, null),
        ("popup-island", () => PDPopup.MakeContent(DockNotice(PDPopupLook.Island)), 420, 0, null),
        ("popup-group", () => DockNotices(open: false), 420, 0, null),
        ("popup-group-open", () => DockNotices(open: true), 420, 0, null),
        ("popup-group-own", () => PDPopupGroup.MakeContent("", [
            new(new PDPill("Warning", PDGlyph.Warning, PDRole.Turn, filled: true), "East dock", "Rises until 18:20", StartsOpen: true) { Side = Text("85 cm", PDFont.BodyStrong), OpenSide = Text("85 cm", PDFont.BodyStrong), Body = new PDCapsule { Height = 8, Width = 220, HorizontalAlignment = HorizontalAlignment.Left }.Color(Border.BackgroundProperty, PDColor.RoleCircle(PDRole.Turn)) },
            new(new PDPill("Critical", PDGlyph.Important, PDRole.Fix, filled: true), "West dock with a rather long name for its row", "Over the edge") { Side = Text("112 cm", PDFont.BodyStrong) },
        ], n => new PDPill($"{n} alerts", PDGlyph.Important, PDRole.Fix)), 420, 0, null),
        ("popup-island-body", () => PDPopup.MakeContent(new(new PDSign(PDRole.Turn, PDGlyph.Warning, 44), "East dock")
        {
            Look = PDPopupLook.Island, Role = PDRole.Turn, Text = "85 cm of 100 cm",
            Body = V(6, Fill(Text("East dock", PDFont.Headline), right: Text("85 cm", PDFont.Page)), new PDCapsule { Height = 13, Width = 300, HorizontalAlignment = HorizontalAlignment.Left }.Color(Border.BackgroundProperty, PDColor.RoleCircle(PDRole.Turn))),
        }), 420, 0, null),
        ("popup-body", DockMeter, 400, 0, null),
        ("emoji-cut", () => V(3, [.. Enumerable.Range(0, 16).Select(i => (UIElement)new Border { Width = 150 + i * 9, HorizontalAlignment = HorizontalAlignment.Left, Child = Text("✅ Saved 💾 and read 📖 today", PDFont.Body) })]).Margin(12, 12, 12, 12), 340, 0, null),
        ("captions", Captions, 520, 0, null),
        ("small-parts", SmallParts, 520, 0, null),
        ("settings-parts", () => V(16,
            new PDSegments<string>("Range", [("d", "Day"), ("w", "Week"), ("m", "Month")], "w", _ => { }),
            new PDGroup("Alerts", new PDPair(new PDToggle("Calls", true, _ => { }), new PDToggle("Messages", false, _ => { }, "Also while a call is on.")),
                new PDSecret("Key", _ => { }, "Saved. Type to replace it", button: new PDButton("Check", Nothing, "Ask the server", small: true)) { Problem = "The server does not know this key. Copy it again from its Settings page." },
                new PDField("Folder", "C:\\Harbor", _ => { }, button: new PDButton("Choose…", Nothing, "Pick a folder", small: true)))).Margin(20, 20, 20, 20), 660, 0, null),
        ("checks", () => V(16,
            new PDGroup("Rules", [.. new (string Words, bool? On, bool Can)[] { ("All boats · over 5 knots", true, true), ("Some of them", null, true), ("Only at night", false, true), ("Needs a mast", true, false), ("Needs an oar", false, false) }
                .Select(c => (UIElement)new PDBlock(new CheckBox { Content = Text(c.Words, PDFont.Body), IsThreeState = c.On is null, IsChecked = c.On, IsEnabled = c.Can }.Named(c.Words)))]),
            H(14, new RadioButton { Content = Text("Warning", PDFont.Body), IsChecked = true }.Named("Warning"), new RadioButton { Content = Text("Critical", PDFont.Body) }.Named("Critical"),
                new RadioButton { Content = Text("Not here", PDFont.Body), IsEnabled = false }.Named("Not here"), new CheckBox { IsChecked = true }.Named("In a table"))).Margin(20, 20, 20, 20), 440, 0, null),
        ("window-bar", () => PDWindow.Frame(new PDWindowBar("1 of 3 needs you", [new(PDRole.Turn, 1, "your turn"), new(PDRole.Waiting, 2, "waiting")], "1 to answer", new PDChip("Talks", Nothing, "", 2, chosen: true), new PDChip("People", Nothing, "", 2, isNew: true), new PDChip("Log", Nothing, "")), Talks()), 940, 560, null),
        ("sheet", Sheet, 480, 0, "Harbor"),
        ("ask", () => new PDSetupSheet("Remove this topic?", "Harbor stops listening to it and deletes its messages.", null, [Quiet("Cancel"), new PDButton("Remove", Nothing, "", PDButtonKind.Danger)]), 420, 0, "Harbor"),
        ("parts", Parts, 640, 0, null),
        ("glyphs", Glyphs, 640, 0, null),
        ("emoji", Emoji, 460, 0, null),
        ("data-usage", DataUsage, 390, 0, null),
        ("data-copy", DataCopy, 350, 0, null),
        ("data-table", () => DataTable(empty: false), 620, 320, null),
        ("data-table-empty", () => DataTable(empty: true), 620, 0, null),
        ("data-table-off", () => DataTable(empty: false, off: true), 620, 154, null),
        ("data-editor", DataEditor, 470, 0, null),
        ("inputs-choices", InputChoices, 560, 0, null),
        ("inputs-fields", InputFields, 420, 0, null),
        ("inputs-hebrew", HebrewInputs, 420, 0, null),
        ("shell", () => Shell(false), 1000, 460, "Collections"),
        ("shell-narrow", () => Shell(true), 536, 460, "Collections"),
    ];

    private static FrameworkElement SnoozePopup() => PDPopup.MakeContent(DockNotice(PDPopupLook.Island) with
    {
        Buttons = [new("Open", Nothing, PDButtonKind.Filled), PDSnooze.Button(_ => { })],
    });

    private static FrameworkElement MovedPopups()
    {
        var area = new Rect(0, 0, 860, 446);
        var desktop = new Canvas().Color(Canvas.BackgroundProperty, PDColor.Track);
        var taskbar = new Rectangle { Width = area.Width, Height = 34 }.Color(Shape.FillProperty, PDColor.Hero);
        Canvas.SetTop(taskbar, area.Bottom);
        desktop.Children.Add(taskbar);
        var at = new Dictionary<PDPopup, (FrameworkElement View, Rect Bounds)>();
        var work = new PDPixels(0, 0, (int)area.Width, (int)area.Height);
        var moved = new PDPopupSpot(new PopupScreen("desktop", work with { Height = 480 }, work, 1), new(52, 75));
        PDPopup.Offscreen = (area, (popup, view, bounds) => at[popup] = (view, bounds));
        try
        {
            PDPopup.Show(DockNotice(PDPopupLook.Island), spot: moved);
            PDPopup.Show(new(new PDSign(PDRole.News, PDGlyph.Inbox, 44), "A parcel arrived")
            {
                Look = PDPopupLook.Island, Text = "Pick it up at the front desk by Friday.",
            });
            foreach (var (view, bounds) in at.Values)
            {
                view.Width = bounds.Width;
                view.Height = bounds.Height;
                Canvas.SetLeft(view, bounds.Left);
                Canvas.SetTop(view, bounds.Top);
                desktop.Children.Add(view);
            }
        }
        finally
        {
            foreach (var popup in at.Keys) popup.Close();
            PDPopup.Offscreen = null;
        }
        return desktop;
    }

    private static PDPopupContent Asked(PDPopupProgress? progress) => new(new PDSign(PDMark.Bubble, PDGlyph.Chat, 40), "Dana asked you a question")
    {
        Look = PDPopupLook.Island, Text = "Can you bring the blue folder tomorrow?", Line = Runs(PDFont.Meta, ("Message", PDColor.MarkInk(PDMark.Bubble), true), (" · Messages", PDColor.SecondaryInk, false)),
        Pill = new PDPill("Question", PDGlyph.Chat, PDRole.Turn, true), Progress = progress,
        Buttons = [new("Reply", Nothing, PDButtonKind.Filled, PDGlyph.Send), new("Open", Nothing, Glyph: PDGlyph.Open), new("Remind me", Items: [], Glyph: PDGlyph.Clock), new("Mark read", Nothing, Glyph: PDGlyph.Check)],
    };

    private static void Nothing() { }
    private static void Nothing<T>(T _) { }
    private static PDButton Quiet(string s, bool small = false) => new(s, Nothing, s, small: small);

    private static PDPopupContent DockNotice(PDPopupLook look, bool critical = false)
    {
        var (role, glyph) = critical ? (PDRole.Fix, PDGlyph.Important) : (PDRole.Turn, PDGlyph.Warning);
        var title = critical ? "Pump stopped on Pier 3" : "Water is rising on the east dock";
        if (look == PDPopupLook.Capsule) title += " by the ferry ramp";
        return new(new PDSign(role, glyph, 44), title)
        {
            Look = look, Role = role,
            Text = critical ? "Switch to the spare pump before the next tide." : "The water is 85 cm high. Check the lines before high tide.",
        };
    }

    private static FrameworkElement DockNotices(bool open)
    {
        return PDPopupGroup.MakeContent("Dock updates",
        [
            new(new PDSign(PDRole.Turn, PDGlyph.Warning, 26), "East dock", "Warning. Water is 85 cm high.", open),
            new(new PDSign(PDRole.Fix, PDGlyph.Important, 26), "Pier 3 pump", "Critical. The pump stopped. Switch to the spare.", StartsOpen: true),
            new(new PDSign(PDRole.News, PDGlyph.Inbox, 26), "Supply shed", "New life jackets arrived."),
            new(new PDSign(PDRole.Turn, PDGlyph.Warning, 26), "West dock gate", "Warning. The latch is loose."),
            new(new PDSign(PDRole.Ready, PDGlyph.Check, 26), "Pier lights", "Ready for inspection."),
            new(new PDSign(PDRole.News, PDGlyph.Clock, 26), "Tide table", "Tomorrow’s times were posted."),
        ]);
    }

    private static FrameworkElement DockMeter()
    {
        var meter = new ProgressBar { Height = 9, Maximum = 100, Value = 85, Focusable = false }.Named("East dock water level, 85 of 100 centimetres")
            .Color(Control.ForegroundProperty, PDColor.RoleCircle(PDRole.Turn)).Color(Control.BackgroundProperty, PDColor.Track);
        return PDPopup.MakeContent(DockNotice(PDPopupLook.Card) with
        {
            Body = V(4, Text("85 cm of 100 cm", PDFont.BodyStrong), meter),
            Text = "Check the lines before high tide.",
        });
    }

    private static FrameworkElement Settings(string open)
    {
        PDPage[] pages =
        [
            new("General", PDGlyph.Gear, () => new PDPane(
                new PDGroup("", "Harbor keeps running when its window is closed.", null,
                    new PDToggle("Start with Windows", true, Nothing), new PDToggle("Show in the tray", true, Nothing, "Off: open Harbor from the Start menu")),
                new PDGroup("Checking", new PDPicker<int>("Look for news", [(15, "Every 15 minutes"), (60, "Every hour")], 60, Nothing), new PDStepper("Warn at", 80, 50, 95, 5, v => $"{v}%", Nothing)),
                new PDGroup("Server", "The key is kept encrypted for your Windows account and sent only to this server. Ask whoever runs the server for one.", null,
                    new PDField("Address", "https://harbor.example", Nothing), new PDSecret("Key", Nothing, "optional")),
                new PDGroup("Shortcut", "", null, new PDShortcut("Open Harbor", "Ctrl+Alt+H", Nothing), new PDShortcut("Look for news now", "", Nothing)),
                new PDGroup("Notifications", new PDLine("Allowed by Windows", control: H(8, new PDPill("Allowed", PDGlyph.Check, PDRole.Ready), Quiet("Send a test", true)))))),
            new("People", PDGlyph.People, () => new Border()),
            new("Topics", PDGlyph.Bell, Topics),
            new("About", PDGlyph.Info, () => new Border()),
        ];
        return new PDSettings(pages, open);
    }

    private static UIElement Topics()
    {
        var list = new PDList("Topics", Nothing, "Add a topic", Nothing, "Remove this topic", Nothing) { Width = 216, Margin = new Thickness(24, 4, 0, 24) };
        list.Set([new("1", "Garden", "Notification, copies text", PDGlyph.Bell), new("2", "Kitchen", "Notification", PDGlyph.Bell), new("3", "בית ספר", "Off", PDGlyph.BellOff, true)], "1");
        var bar = new PDSaveBar(Quiet("Revert"), new PDButton("Save", Nothing, "", PDButtonKind.Filled));
        bar.Say("Another topic has this name", PDRole.Fix);
        var name = new PDField("Name", "Garden", Nothing) { Problem = "Another topic has this name" };
        return Fill(Fill(new PDPane(
            new PDGroup("Topic", name, new PDPicker<string>("Sound", [("bell", "Bell"), ("none", "None")], "bell", Nothing)),
            new PDGroup("Quiet hours", "Messages still arrive in the panel.", null, new PDToggle("No notifications at night", true, Nothing), new PDToggle("Also on weekends", false, Nothing))), bottom: bar), left: list);
    }

    private static FrameworkElement Accounts()
    {
        static UIElement Sign() => new PDSign(PDRole.Quiet, PDGlyph.Person, 26);
        var list = new PDList("Accounts", Nothing, "Add an account", Nothing, "Remove this account", Nothing,
            moved: (_, _) => { }, opened: Nothing,
            menu: _ => [new("Rename…", Nothing), null, new("Remove", Nothing)],
            addMenu: () => [new("Add a local account…", Nothing), new("Add a shared account…", Nothing)]);
        list.Set([
            new("1", "Maya", "maya@example.com", Side: "Local account", Pill: new("Ready", PDGlyph.Check, PDRole.Ready), Sign: Sign, Said: true),
            new("2", "Dana", "dana@example.com", Side: "Shared account", Pill: new("Invite sent", PDGlyph.Clock, PDRole.Waiting), Sign: Sign, Said: true),
            new("3", "Noam", Off: true, Side: "Local account", Pill: new("Off", PDGlyph.Pause, PDRole.Quiet), Sign: Sign, Said: true),
            new("4", "יעל מהקבוצה שמארגנת את כל ההפלגות בחופשת הקיץ", Side: "Shared account", Pill: new("Ready", PDGlyph.Check, PDRole.Ready), Sign: Sign, Said: true),
            new("5", "Sasha and everyone who looks after the boats on the far side of the lake", Side: "Shared account", Pill: new("Ready", PDGlyph.Check, PDRole.Ready), Sign: Sign, Said: true),
            new("6", "Sam", "sam@example.com", Side: "Local account", Pill: new("Check details", PDGlyph.Warning, PDRole.Fix), Sign: Sign, Said: true),
        ], "1");
        return list.Margin(16, 16, 16, 16);
    }

    private static FrameworkElement ListWithControls()
    {
        static UIElement Rank(string chosen)
        {
            var box = new ComboBox { Width = 116, SelectedIndex = 0 }.Named("Priority");
            foreach (var words in new[] { chosen, "1", "2", "3" }) box.Items.Add(new ComboBoxItem { Content = words });
            return box;
        }
        var list = new PDList("Accounts", Nothing, "Add an account", Nothing, "Remove from the list", Nothing,
            moved: (_, _) => { }, opened: Nothing, menu: _ => [new("Rename…", Nothing), new("Move up", Nothing)])
        { RowHeight = 60, End = H(8, new PDButton("Import 2 found", Nothing, "", small: true), new PDButton("Check sign-ins", Nothing, "", small: true)) };
        list.Set([
            new("1", "Work", "maya@example.com\nwork · C:\\Harbor\\work", Pill: new("Signed in", PDGlyph.Check, PDRole.Ready), Control: () => Rank("Default (1)")),
            new("2", "Home", "home · C:\\Harbor\\home", Control: () => H(8, new PDButton("Sign in…", Nothing, "", small: true), Rank("Default (1)"))),
            new("3", "תצלומי הגינה", "photos · C:\\Harbor\\a folder with a rather long name in it", Said: true, Pill: new("No key", PDGlyph.Warning, PDRole.Turn), Control: () => Rank("Default (10)")),
        ], "2");
        return list.Margin(16, 16, 16, 16);
    }

    private static FrameworkElement Captions()
    {
        const string Long = "The list order is also the order of the trips: drag to sort. Boats with a lower number sail first; boats with the same number take turns and do not trade places before one is full. Run `harbor plan --week` to see the plan, and `harbor plan --help` for the rest.";
        var open = new PDCaption(Long);
        open.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        return V(16,
            new PDGroup("Short", "Run `harbor status` to see it.", null, new PDToggle("Sail at night", false, Nothing, "Needs `lamps = on` in the plan")),
            new PDGroup("Long", Long, new PDButton("Add…", Nothing, "", small: true), new PDToggle("Sail at night", false, Nothing)),
            open,
            new PDCaption("ההפלגות יוצאות לפי הסדר ברשימה: אפשר לגרור כדי לשנות. סירות עם מספר נמוך יוצאות קודם, ולכל סירה נקבע תור אחד בכל יום, חוץ מימי חג שבהם המזח סגור והפעילות עוברת ליום הבא. להצגת התוכנית: `harbor plan --week`.") { FlowDirection = FlowDirection.RightToLeft },
            new PDCaption("One ` alone stays, and so do two in a row: ``.")).Margin(16, 16, 16, 16);
    }

    private static FrameworkElement PlainList()
    {
        var list = new PDList("Folders", Nothing, "Add a folder", Nothing, "Remove this folder", Nothing);
        list.Set([new("1", "Garden", Glyph: PDGlyph.Folder), new("2", "Kitchen", Glyph: PDGlyph.Folder), new("3", "Workshop", Glyph: PDGlyph.Folder)], "2");
        return list.Margin(16, 16, 16, 16);
    }

    private static PDRow Row(PDSign sign, string title, string kind, string kindColor, string rest, UIElement pill, UIElement? trailing, UIElement? details = null) =>
        new(sign, title, line: Runs(PDFont.Meta, (kind, kindColor, true), (rest, PDColor.SecondaryInk, false)), status: trailing is null ? [pill] : null, actions: trailing is null ? null : [pill], trailing: trailing, details: details);

    private static FrameworkElement Panel() => Fill(
        new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = V(7,
                Row(new PDSign(PDMark.Circle, PDGlyph.People), "Compare the code with Maya", "Connection", PDColor.MarkInk(PDMark.Circle), " · Takes a few seconds", new PDPill("Only you can confirm", PDGlyph.Shield, PDRole.Turn, true), null,
                    new PDStepBox("First: check that you both see the same code", new PDButton("Compare…", Nothing, "", PDButtonKind.Filled, glyph: PDGlyph.Shield))),
                Row(new PDSign(PDMark.Bubble, PDGlyph.Chat, isNew: true), "Which boat sails on Friday?", "Question", PDColor.MarkInk(PDMark.Bubble), " · Noam · 5 min ago", new PDPill("Waits for you", PDGlyph.Clock, PDRole.Turn), new PDButton("Answer", Nothing, "", PDButtonKind.Tinted, small: true)),
                Row(new PDSign(PDMark.Square, PDGlyph.File), "Invoice for the new sails", "Invoice", PDColor.MarkInk(PDMark.Square), " · Dana · yesterday", new PDPill("Paid", PDGlyph.Check, PDRole.Ready), Quiet("Open", true)),
                new PDFold("3 more need nothing", [], glyph: PDGlyph.Clock)).Margin(14, 12, 14, 12),
        },
        top: new PDHeader("2 of 6 need you", [new(PDRole.Turn, 2, "your turn"), new(PDRole.Waiting, 4, "waiting")], "2 min ago · 3 new", refresh: Nothing, more: () => []),
        bottom: new Border { Child = H(7, Quiet("Open Harbor"), Quiet("Settings")), Padding = new Thickness(14, 10, 14, 11), BorderThickness = new Thickness(0, 1, 0, 0) }.Color(Border.BorderBrushProperty, PDColor.Stroke));

    /// <summary>Rows that open and are selected, under a header that shrinks: drawn as if scrolled by <paramref name="offset"/>.</summary>
    private static FrameworkElement Rows(double offset)
    {
        PDPanelList body = null!;
        PDHeader Head(string sentence) => new(sentence, [new(PDRole.Turn, 9, "your turn"), new(PDRole.Waiting, 3, "waiting")], "2 min ago · 3 new", refresh: Nothing, refreshTip: "Look now (Ctrl+R)", more: () => []);
        PDRow Item(string key, string title, string kind, string rest, PDPill pill, string when)
        {
            var pay = new PDButton("Pay", Nothing, "Pay it", PDButtonKind.Tinted, small: true);
            return new(new PDSign(PDMark.Square, PDGlyph.File), title, when: when, line: Runs(PDFont.Meta, (kind, PDColor.MarkInk(PDMark.Square), true), (rest, PDColor.SecondaryInk, false)),
            actions: [pill], trailing: pay, hover: PDButton.OnlyIcon(PDGlyph.Open, "Open in the browser", Nothing))
            {
                Key = key, Launch = () => body.Header = Head($"Opened {key}"), Menu = () => [new("Open", Nothing, "Enter")], Opened = open => pay.Visibility = open ? Visibility.Collapsed : Visibility.Visible,
                Details = () => new PDDetails("Pay it by Friday", buttons: [new PDButton("Pay", Nothing, "Pay it", PDButtonKind.Filled), Quiet("Open"), Quiet("Remind me…")],
                    facts: [new("Latest", "Dana sent it yesterday, with the delivery note."), new("For", "12.4 m of rope", "Two sails, repaired"), new("הערה", "לשלם עד יום שישי")]),
            };
        }
        var rows = new PDRows();
        rows.Set([new PDHeading("Yours", Quiet("Mark Read", true)), .. Enumerable.Range(1, 9).Select(i => Item($"{i}", i == 2 ? "Invoice for the new sails, the mast and everything else that came with them" : $"Invoice {1040 + i}", "Invoice", " · Print shop", new PDPill("Your turn", PDGlyph.Clock, PDRole.Turn), $"{i}h")),
            new PDFold("2 waiting on others", [.. new[] { "A", "B" }.Select(k => Item(k, $"Invoice {k}", "Invoice", " · Boat yard", new PDPill("Waiting", PDGlyph.Clock, PDRole.Waiting), "2d"))], glyph: PDGlyph.Clock)]);
        rows.Select("2", open: true);
        rows.Press(System.Windows.Input.Key.Down, System.Windows.Input.ModifierKeys.Shift);
        rows.Loaded += (_, _) => rows.Focus();
        return body = new PDPanelList(rows.Margin(14, 6, 14, 12))
        {
            Header = Head("9 of 12 need you"),
            Bar = H(6, new PDChip("All", Nothing, "", chosen: true), new PDChip("Unread", Nothing, "", 2)).Margin(14, 10, 14, 4), Offset = offset,
        };
    }

    private static FrameworkElement States() => V(12,
        new PDHeader("Nothing open", [], "Offline · from 20 min ago", true, Nothing),
        V(10, new PDBanner("Connection lost. News comes in once it is back.", PDGlyph.Offline, action: Quiet("Try now", true)), new PDBanner("Garden is muted until 14:30.", PDGlyph.BellOff, PDRole.Waiting, Quiet("Unmute", true)),
            H(6, new PDChip("All", Nothing, "", chosen: true), new PDChip("Unread", Nothing, "", 2), new PDChip("All topics", Nothing, "", chevron: true)),
            new PDEmpty("No messages yet", "Messages from your topics show up here.", PDGlyph.Inbox, PDRole.News, new PDButton("Add a topic", Nothing, "", PDButtonKind.Filled)),
            new PDUndo("Deleted: Invoice for the new sails", "", Nothing)).Margin(14, 0, 14, 14));

    private static FrameworkElement Talks()
    {
        var list = V(4, new PDRow(new PDSign(PDMark.Bubble, PDGlyph.Chat), "Sails for the regatta", line: Text("Dana · 9:31", PDFont.Meta, PDColor.SecondaryInk), status: [new PDPill("Active · 2 people", "", PDRole.News)]) { Selected = true },
            new PDRow(new PDSign(PDMark.Bubble, PDGlyph.Chat), "Friday's checklist", line: Text("Noam · yesterday", PDFont.Meta, PDColor.SecondaryInk), status: [new PDPill("Nobody answered yet", "", PDRole.Turn)]));
        PDRow Said(string who, string letters, PDMark mark, string text, string when) => new(new PDSign(mark, PDIcon.Initials(letters)), who, when: when, line: new PDSelectable(text, PDFont.Body), details: Text("Seen 9:20", PDFont.Small, PDColor.SecondaryInk));
        var talk = Fill(V(10, Said("You", "RO", PDMark.Circle, "The mast order is in. Can you check the length again?", "9:14").Margin(70), Said("Dana", "DA", PDMark.Bubble, "12.4 m, measured twice. נבדק שוב הבוקר.", "9:22").Margin(0, 0, 70)).Margin(24, 16, 24),
            top: Fill(V(1, Text("Sails for the regatta", PDFont.Headline), Text("Dana · since Monday", PDFont.Meta, PDColor.SecondaryInk)), right: H(8, new PDButton("Send", Nothing, "", PDButtonKind.Filled, glyph: PDGlyph.Send), Quiet("Edit…"))).Margin(24, 16, 20, 14));
        return Fill(talk, left: new Border { Width = 270, Child = list, Padding = new Thickness(10, 12, 10, 12), BorderThickness = new Thickness(0, 0, 1, 0) }.Color(Border.BorderBrushProperty, PDColor.Stroke));
    }

    private static FrameworkElement MainWindow()
    {
        PDPage[] pages = [new("Talks", PDGlyph.Chat, Talks, () => 2),
            new("People", PDGlyph.People, () => new Border(), () => 1), new("Log", PDGlyph.Clock, () => new Border())];
        return new PDSettings(pages, titles: false, foot: new PDButton("Settings", Nothing, "", PDButtonKind.OnHero, glyph: PDGlyph.Gear) { HorizontalAlignment = HorizontalAlignment.Left });
    }

    private static FrameworkElement Sheet() => new PDSetupSheet("Compare the code", "Call Maya. Both of you must see the same eight numbers.",
        V(16, new PDCode("0928 8758"), new PDGroup("", new PDToggle("Remember this computer", true, Nothing))), [Quiet("They differ"), new PDButton("Same code", Nothing, "", PDButtonKind.Filled)]);

    private static FrameworkElement Parts()
    {
        PDButton Off(PDButton b) { b.IsEnabled = false; return b; }
        return V(16,
            H(8, new PDButton("Next step", Nothing, "", PDButtonKind.Filled), new PDButton("Next step", Nothing, "", PDButtonKind.Tinted), Quiet("Other"), new PDButton("Remove", Nothing, "", PDButtonKind.Danger), Off(new PDButton("Off", Nothing, "", PDButtonKind.Filled)), new PDButton("Plain", Nothing, "", PDButtonKind.Plain)),
            H(8, new PDButton("Copy", Nothing, "", PDButtonKind.Tinted, true, PDGlyph.Copy), Quiet("Mark Read", true), PDButton.OnlyIcon(PDGlyph.Add, "Add", Nothing, PDButtonKind.Quiet), PDMenu.Button(() => [])),
            new PDFlow(6, [.. Enum.GetValues<PDRole>().Select(r => new PDPill(r.ToString(), PDGlyph.Bell, r))]),
            new PDFlow(6, [.. Enum.GetValues<PDRole>().Select(r => new PDPill(r.ToString(), PDGlyph.Bell, r, true))]),
            H(10, [.. Enum.GetValues<PDRole>().Select(r => new PDSign(r, PDGlyph.Bell)), .. Enum.GetValues<PDMark>().Select(m => new PDSign(m, PDGlyph.Chat, isNew: true))]),
            new PDRow(new PDSign(PDRole.News, PDGlyph.Text), "חבילה הגיעה לנקודת האיסוף", over: "Garden", when: "18:03", isNew: true, line: Said("אפשר לאסוף עד יום חמישי. Bring an ID.", PDFont.Body, PDColor.SecondaryInk, lines: 2), actions: [Quiet("Copy", true)]),
            new PDRow(new PDSign(PDRole.News, PDGlyph.Text), "A very long title that a script made from a whole sentence and that has no room on one line of the card", over: "Kitchen", when: "Yesterday 18:03",
                line: Text("And then words that go on for a while, so that the second line of them ends in three dots because there is no more room here for all of it, only when the card opens in place.", PDFont.Body, PDColor.SecondaryInk, lines: 2)),
            new PDGroup("Excluded folders", new PDNothing("No folders yet.", PDGlyph.Folder, Quiet("Add a folder…", true)))).Margin(20, 20, 20, 20);
    }

    private static FrameworkElement SmallParts()
    {
        ComboBox Box(double width, params object[] entries)
        {
            var box = new ComboBox { Width = width, SelectedIndex = 0 }.Named("Boats");
            foreach (var e in entries) box.Items.Add(new ComboBoxItem { Content = e });
            return box;
        }
        var table = new PDTable("Trips", new("Boat", 90), new("Folder", KeepsEnd: true)) { Height = 130 };
        table.Set([["Lark", @"C:\Users\harbor\Documents\Trips\2026\The long way around the island\Lark"], ["Heron", @"C:\Trips\Heron"], ["Teal", "~/מסמכים/הפלגות/קיץ/הדרך הארוכה סביב האי/ברווז"]]);
        return V(14,
            new Border { Child = H(4, PDButton.OnlyIcon(PDGlyph.Refresh, "Look again", Nothing, PDButtonKind.OnHero), PDButton.OnlyIcon(PDGlyph.Gear, "Settings", Nothing, PDButtonKind.OnHero), PDMenu.Button(() => [], kind: PDButtonKind.OnHero)), Padding = new Thickness(12, 8, 12, 8) }.Color(Border.BackgroundProperty, PDColor.Hero),
            H(8, Quiet("Buy the crew a coffee ☕"), new PDButton("Coffee ☕", Nothing, "", PDButtonKind.Filled, small: true), new PDButton("Send", Nothing, "", glyph: PDGlyph.Send), new PDButton("Copy", Nothing, "", small: true, glyph: PDGlyph.Copy)),
            H(8, Box(130, "Lark"), Box(130, "The boat with the longest name"), Box(150, Said("Heron, at the far pier", PDFont.Body, wrap: true))),
            H(8, new PDPill("Near limit", PDGlyph.Warning, PDRole.Turn, true), new PDPill("Moved", PDGlyph.Send, PDRole.News, true), new PDPill("At limit", PDGlyph.Important, PDRole.Fix), new PDPill("Ready", PDGlyph.Check, PDRole.Ready)),
            new PDUsageBar(40, PDRole.Turn),
            new PDGroup("Keys", new PDShortcut("Open Harbor", "", Nothing)),
            table).Margin(18, 16, 18, 16);
    }

    private static FrameworkElement Glyphs() => new PDFlow(10, [.. typeof(PDGlyph).GetFields().Select(f => new Border { Width = 92, Child = V(4, Icon((string)f.GetValue(null)!, 22), Text(f.Name, PDFont.Small, PDColor.SecondaryInk)) })]).Margin(16, 16, 16, 16);

    private static FrameworkElement Emoji() => V(10,
        Text("✅ Weekend checklist", PDFont.Page).Heading(1),
        Text("⚠️ Check before you leave", PDFont.Headline).Heading(2),
        Text("💾 Save the list, close the door 🚪 and cancel the old reminder ❌. The family 👨‍👩‍👧 can find the new list on the fridge.", PDFont.Body, wrap: true),
        Said("התוכנית לסוף השבוע 🇮🇱 אושרה 👍🏽. מתחילים במשימה 1️⃣ ועוברים על הרשימה יחד.", PDFont.Title, wrap: true),
        Text("✅ The checklist is saved 💾 and ready for everyone to read 👍🏽", PDFont.Meta).Margin(0, 0, 190, 0)).Margin(20, 20, 20, 20);

    private static FrameworkElement DataUsage()
    {
        FrameworkElement Meter(string label, double percent, PDRole role, string surface, double? tick = null) =>
            Box(V(6, Said(label, PDFont.Body, wrap: true), new PDUsageBar(percent, role) { Tick = tick }.Margin(0, 2, 0, 2)), surface, PDRadius.Card, 12, 9);
        return V(6,
            Meter("62% used", 62, PDRole.Waiting, PDColor.Surface, 0.8),
            Meter("0% used", 0, PDRole.Quiet, PDColor.Soft),
            Meter("100% used. Remove some old entries to make room for new ones.", 100, PDRole.Fix, PDColor.Hero, 0.8),
            Meter("פחות מאחוז אחד בשימוש", 0.5, PDRole.Ready, PDColor.Hero)).Margin(16, 16, 16, 16);
    }

    private static FrameworkElement DataCopy() => V(8,
        new PDCopyRow("print --preview", "Copy the example command"),
        new PDCopyRow("print --include-notes --include-attachments --double-sided --sort-by-section --show-page-count --preview", "Copy the full command"),
        new PDCopyRow("הדפס --תצוגה-מקדימה", "העתקת הפקודה") { CopyLabel = "העתקה", CopiedLabel = "הועתק", RetryLabel = "ניסיון חוזר" },
        new PDCopyRow("print --draft", "Copy when a draft is ready") { IsEnabled = false },
        new PDCopyRow("print --summary", "Copy the summary command again") { CopyLabel = "Try again" },
        new PDCopyRow("print --contents", "Copy the contents command") { CopyLabel = "Copied" }).Margin(16, 16, 16, 16);

    private static FrameworkElement DataTable(bool empty, bool off = false)
    {
        var table = new PDTable("Activity", new("Time", 64), new("Result", 86), new("Item", 116), new("Change"), new("Total", 60))
        {
            Empty = new PDEmpty("No activity yet", "Changes will appear here as they happen.", PDGlyph.Clock),
            IsEnabled = !off,
        };
        if (!empty)
        {
            table.Set([ ["09:42", "Failed", "Checklist", "The original draft is longer than the available room for this column.", "—"],
                ["09:38", "Ready", "רשימת ציוד", "הקובץ מוכן לבדיקה", "12"],
                .. Enumerable.Range(0, 240).Select(i => (IReadOnlyList<string>)["09:30", "Saved", "Supplies", "Counted and recorded", $"{i}"])]);
        }
        return table.Margin(16, 16, 16, 16);
    }

    private static FrameworkElement DataEditor() => V(12,
        new PDEditor("Checklist", "Rope\r\nPaint", Nothing, height: 68, hint: "One item per line")
        { Limit = 40, Preview = text => string.Join(" · ", text.Split("\r\n")), Done = Nothing },
        new PDEditor("Stock note", "This note is long enough to wrap and is too long for the label that will be printed.", Nothing, height: 68, code: false)
        { Limit = 30, Problem = "Shorten the note before printing the label." },
        new PDEditor("הערות", "", Nothing, height: 68, code: false, hint: "הוסיפו פריט לרשימה")
        { Limit = 150, LimitWords = (count, limit) => $"תווים: {count} מתוך {limit}" },
        new PDEditor("Saved note", "הפתק נשמר\r\nהפריטים מוכנים", Nothing, height: 68, code: false) { IsEnabled = false }).Margin(16, 16, 16, 16);

    private static FrameworkElement InputChoices() => new PDGroup("",
        new PDBlock(new PDRadios<int>("Delivery", [new(0, "Each delivery", "As soon as a parcel is ready."), new(1, "Daily summary"),
            new(2, "Only parcels that need a signature or special handling at the collection desk", "This includes deliveries held for an inspection.")], 0, Nothing)),
        new PDBlock(new PDRadios<int>("Unavailable choices", [new(0, "Hold for collection"), new(1, "Leave at the desk")], 0, Nothing) { IsEnabled = false }),
        new PDLine("Delivery method", control: new PDRadios<int>("Delivery method", [new(0, "At the door"), new(1, "At the desk")], 0, Nothing))
        { Problem = "Door delivery is unavailable for oversized parcels." },
        new PDBlock(new PDChecks("Include", [new("Parcels", true), new("Some letters", null), new("Notices", false),
            new("Items that need a signature from the person who collects them", true), new("Oversized items", false, false)], (_, _) => { })),
        new PDLine("Collection", "Choose at least one location.", new PDChecks("Locations", [new("Front desk", false), new("Side entrance", false)], (_, _) => { }))
        { Problem = "Choose a location to continue." }).Margin(12, 12, 12, 12);

    private static FrameworkElement InputFields()
    {
        var day = new DateTimeOffset(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);
        var wrong = new PDNumber("Reminders", 4, 1, 8, "per day", Nothing, commitWhileTyping: false);
        var keep = new PDNumber("Keep trips", 1, 1, 365, "", Nothing,
            words: new(Unit: days => days == 1 ? "day" : "days"), commitWhileTyping: false);
        wrong.Box.Text = "24";
        var badTime = new PDTime("Last collection from the parcel desk", new TimeOnly(17, 45), Nothing);
        badTime.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<TextBox>()).Single().Text = "28:45";
        return new PDGroup("",
            new PDNumber("Parcels", 12, 1, 60, "per trip", Nothing, allowsNone: true),
            new PDNumber("Letters", null, 1, 60, "per trip", Nothing, allowsNone: true), wrong, keep,
            new PDDateTime("First collection", day, day.AddDays(-1), Nothing),
            new PDDateTime("The final collection before the entrance closes", day.AddDays(1), day, Nothing,
                "The collection desk closes early on public holidays.") { IsEnabled = false },
            new PDDateTime("Requested collection", day, day, Nothing) { Problem = "Collections start on this date." },
            new PDTime("Opens at", new TimeOnly(8, 30), Nothing),
            badTime, new PDTime("Closes at", new TimeOnly(17, 45), Nothing) { IsEnabled = false },
            new PDDays("Collection days", new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday }, Nothing,
                "Choose the days the collection desk is open."),
            new PDDays("Days for oversized parcels that need a separate delivery", new HashSet<DayOfWeek>(), Nothing)
            { Problem = "Choose at least one day." },
            new PDDays("Holiday hours", new HashSet<DayOfWeek>(), Nothing) { IsEnabled = false }).Margin(12, 12, 12, 12);
    }

    private static FrameworkElement HebrewInputs()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("he-IL");
            var day = new DateTimeOffset(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);
            return new PDGroup("",
                new PDBlock(new PDRadios<int>("איסוף", [new(0, "כל חבילה", "ברגע שהיא מוכנה לאיסוף"), new(1, "סיכום יומי")], 1, Nothing)),
                new PDBlock(new PDChecks("תכולה", [new("חבילות", true), new("מכתבים", null), new("הודעות", false)], (_, _) => { })),
                new PDNumber("חבילות", 5, 1, 20, "בכל נסיעה", Nothing, allowsNone: true,
                    words: new("לכל היותר", "ללא הגבלה", "הגדלת {0}", "הקטנת {0}")),
                new PDDateTime("איסוף ראשון", day, day, Nothing, words: new("פתיחת לוח שנה", "הקודם", "הבא", "יש לבחור תאריך זמין", "יש להזין שעה", "תאריך {0}", "שעת {0}")),
                new PDTime("שעת פתיחה", new TimeOnly(8, 30), Nothing, invalid: "יש להזין שעה"),
                new PDDays("ימי איסוף", new HashSet<DayOfWeek> { DayOfWeek.Sunday, DayOfWeek.Tuesday, DayOfWeek.Thursday }, Nothing))
            {
                Language = XmlLanguage.GetLanguage("he-IL"), FlowDirection = FlowDirection.RightToLeft
            }.Margin(12, 12, 12, 12);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    private static FrameworkElement Shell(bool narrow)
    {
        var sidebar = new PDSidebar("Folders", Nothing);
        sidebar.Set([
            new("shared", "Shared folders", [
                new("garden", "Garden", PDGlyph.Folder, 3, IsNew: true, Menu: () => [new("Rename…", Nothing)]),
                new("hebrew", "תיקיית תצלומים משותפת", PDGlyph.Picture, 12),
                new("workshop", "Workshop", PDGlyph.Folder, Warning: "Connection lost"),
                new("library", "Library", PDGlyph.Folder, Enabled: false),
                new("notes", "Notes from the winter exhibition and everything we collected there", PDGlyph.File),
            ]),
            new("local", "On this device", [new("archive", "Archive", PDGlyph.Folder)], InitiallyOpen: false),
        ]);
        sidebar.Selected = "garden";

        PDChipItem[] items = [
            new("all", "All", 12),
            new("garden", "Garden", 3, IsNew: true),
            new("hebrew", "תצלומים חדשים", 2, IsNew: true),
            new("workshop", "Workshop", Warning: "Connection lost"),
            new("library", "Library", Enabled: false),
            new("notes", "Notes from the winter exhibition", 7),
        ];
        var filters = new PDChips("Filters", Nothing, extra: () => [new("Manage folders…", Nothing)]);
        filters.Set(items);
        filters.Selected = "notes";
        var picker = new PDChips("Collection", Nothing, capsule: true);
        picker.Set(items[..^1]);
        picker.Selected = "garden";

        var rows = new PDRows();
        string[] titles = ["Seed packets for spring", "תצלומים חדשים מהגינה", "Planting notes"];
        void Search(string value) => rows.Set(titles.Where(t => t.Contains(value, StringComparison.CurrentCultureIgnoreCase))
            .Select(t => new PDRow(new PDSign(PDRole.News, PDGlyph.File), t) { Key = t }));
        var search = new PDSearch("Search notes", Search, "Search notes") { Next = rows, Value = narrow ? "תצלומים" : "" };
        Search(search.Value);
        var results = Fill(rows, top: search.Margin(0, 0, 0, 10)).Margin(12, 12, 12, 12);
        var detail = V(12, filters, picker, new PDBanner("Connection lost. The last saved notes are available.", PDGlyph.Offline)).Margin(12, 12, 12, 12);
        return new PDColumns("Collections", [new(sidebar, 130, 206, "Folder width"), new(results, 126, 230, "Results width"), new(detail, 172, 360, "Detail width")])
        {
            FlowDirection = narrow ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
    }

}
