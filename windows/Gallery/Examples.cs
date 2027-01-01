using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PadinaDesign;
using static PadinaDesign.PD;

namespace Gallery;

/// <summary>One short example per part. <c>Gallery parts windows</c> writes PARTS.md from them: the code below as it stands, and what it draws.</summary>
internal static class Examples
{
    private sealed record Example(string Name, string Words, string Code, Func<FrameworkElement>? Make, double Width, double Height);

    private static readonly List<(string Title, List<Example> Items)> Chapters = [];

    private static void Chapter(string title) => Chapters.Add((title, []));

    /// <summary>What a page shows: drawn.</summary>
    private static void Part(string name, string words, double width, Func<FrameworkElement> make, double height = 0, [CallerArgumentExpression(nameof(make))] string code = "") =>
        Chapters[^1].Items.Add(new(name, words, code, make, width, height));

    /// <summary>What has no picture of its own: a window, a timer. Never run here.</summary>
    private static void Code(string name, string words, Action run, [CallerArgumentExpression(nameof(run))] string code = "") =>
        Chapters[^1].Items.Add(new(name, words, code, null, 0, 0));

    // What an app does with an answer. The examples only name it.
    private static void Save<T>(T value) { }
    private static void Show<T>(T value) { }
    private static void Open() { }
    private static void Send() { }
    private static void Remove() { }
    private static void Rename(string id) { }
    private static void Log(string words) { }
    private static readonly Application app = Application.Current;
    private static readonly ImageSource? icon = null;
    private static readonly System.Drawing.Icon trayIcon = System.Drawing.SystemIcons.Application;
    private static readonly DateTimeOffset friday = new(2027, 1, 15, 14, 0, 0, TimeSpan.Zero);

    static Examples()
    {
        Chapter("Start");
        Code("PDLook", "Once, before the first window. The accent for light and dark, the name and the icon are the app's; the look then follows light, dark and contrast themes by itself.", () =>
        {
            PDLook.Start(app, "Harbor", new PDAccent(0x2F66A8, 0xA3CBF5), icon);
        });
        Code("PDTray, PDPanelWindow", "The icon at the clock and the panel over it. The panel closes on a click elsewhere and on Escape. `Fits = true` makes it only as high as its content.", () =>
        {
            PDPanelWindow? panel = null;
            PDTray tray = null!;
            tray = new PDTray(trayIcon, TogglePanel, () => [new("Open Harbor", Open), null, new("Quit", app.Shutdown)]) { Tip = "Harbor, connected" };

            void TogglePanel()
            {
                if (panel is not null) { panel.Close(); return; }
                panel = new PDPanelWindow(420, 640) { Content = new PDEmpty("All done") };
                panel.Closed += (_, _) => (panel, tray.PanelClosed) = (null, DateTime.UtcNow);
                panel.ShowAtTray();
            }
        });
        Code("PDWindow", "Every other window. Without a height it is as high as its content. `Ask` is the question before something that cannot be undone.", () =>
        {
            var window = new PDWindow("Harbor", new PDEmpty("No boats yet"), 860, 640);
            window.Bring();   // in front, also when it was minimised
            if (PDWindow.Ask(window, "Remove this boat?", "Its trips go with it.", "Remove", danger: true)) Remove();
        });

        Chapter("Words, icons, layout");
        Part("PD.Text, PD.Said, PD.Runs", "`Text` for the app's own words, `Said` for words from outside: they get their own writing direction and an ellipsis. `Runs` puts several colours in one line. Emoji come in colour by themselves (`PDEmoji`, which WPF cannot do).", 380, () =>
            V(6, Text("Good morning", PDFont.Headline),
                Text("Two boats sail today, and the third waits for its new mast.", PDFont.Body, PDColor.SecondaryInk, wrap: true),
                Said("הסירה חוזרת בשעה 17:30", PDFont.BodyStrong),
                Runs(PDFont.Meta, ("Request", PDColor.RoleInk(PDRole.Turn), true), (" · from the dock", PDColor.SecondaryInk, false))));
        Part("PD.V, PD.H, PD.Fill, PDFlow", "Down, across, one that takes the room left by the others, and a row that breaks when it is full. The first number is the gap. `V` and `H` make a `PDStack`.", 380, () =>
            V(10, Fill(Text("Takes the room that is left", PDFont.Body), left: Icon(PDGlyph.Folder, 16, PDColor.Accent).Margin(0, 0, 8), right: Text("12:40", PDFont.Meta)),
                H(8, new PDButton("Yes", Send, "Say yes"), new PDButton("No", Send, "Say no")),
                new PDFlow(6, new PDPill("Rope", "", PDRole.Quiet), new PDPill("Paint", "", PDRole.Quiet), new PDPill("Lanterns for the pier", "", PDRole.Quiet), new PDPill("Two spare oars", "", PDRole.Quiet))));
        Part("PDGlyph, PDColor, PDCapsule", "Icons by what they mean. Colours are names that follow the theme; a role has a colour for words, one for a circle and one for a pale surface.", 380, () =>
            H(16, Icon(PDGlyph.Bell, 20, PDColor.Accent), Icon(PDGlyph.Warning, 20, PDColor.RoleInk(PDRole.Fix)),
                Box(Text("Own surface", PDFont.Body), PDColor.Soft, PDRadius.Card, 12, 6),
                new PDCapsule { Child = Text("Round ends", PDFont.Body), Padding = new Thickness(14, 5, 14, 6) }.Color(Border.BackgroundProperty, PDColor.Track)));

        Chapter("Buttons and menus");
        Part("PDButton", "One filled button in a window: the next step. The tooltip says what happens.", 480, () =>
            new PDFlow(8, new PDButton("Send", Send, "Send it to the harbour office", PDButtonKind.Filled, glyph: PDGlyph.Send),
                new PDButton("Answer", Send, "Write an answer", PDButtonKind.Tinted), new PDButton("Later", Send, "Ask again in an hour"),
                new PDButton("Remove", Remove, "Remove the boat", PDButtonKind.Danger), new PDButton("Copy", Send, "Copy the code", small: true),
                PDButton.OnlyIcon(PDGlyph.Refresh, "Look again", Send)));
        Code("PDMenu, PDMenuEntry", "A menu under a button, or at the pointer. `null` is a line; `Items` opens a second menu.", () =>
        {
            var button = new PDButton("More", () => { }, "More for this boat", menu: true);
            button.Click += (_, _) => PDMenu.Below(button, [
                new("Rename…", Open, Key: "F2"), new("Show in the panel", Open, On: true), null,
                new("Move to", Items: [new("East dock", Send), new("West dock", Send)])]);
        });

        Chapter("Signs");
        Part("PDSign, PDIcon, PDPill", "A circle for a state, a tile for a kind of thing, letters for a person; the pill says the state in words. Never the colour alone.", 420, () =>
            H(12, new PDSign(PDRole.Turn, PDGlyph.Warning), new PDSign(PDMark.Square, PDGlyph.File), new PDSign(PDMark.Bubble, PDGlyph.Chat, isNew: true), new PDSign(PDRole.News, PDIcon.Initials("MK")),
                new PDPill("Your turn", PDGlyph.Clock, PDRole.Turn), new PDPill("Ready", PDGlyph.Check, PDRole.Ready)));
        Part("PDRing, PDCount", "How many of each state, around the app's icon.", 120, () =>
            new PDRing([new(PDRole.Turn, 2, "your turn"), new(PDRole.Ready, 3, "ready")], 86));

        Chapter("Panel");
        Part("PDHeader, PDSentence", "The top of a panel: one sentence that says what matters, worded the same in every app, the counts behind it, when it was last looked at.", 420, () =>
            new PDHeader(PDSentence.NeedsYou(2, 6), [new(PDRole.Turn, 2, "your turn"), new(PDRole.Ready, 4, "ready")], "2 min ago",
                refresh: Send, refreshTip: "Look now", more: () => [new("Settings…", Open), new("Quit", Open)]));
        Part("PDPanelList, PDRows, PDRow, PDDetails, PDFact", "The list under the header, which shrinks as the list scrolls. Rows have keys: what is chosen, open and in view stays when the list is filled again. Call `rows.Focus()` when the panel opens, or the arrow keys do nothing.", 420, () =>
        {
            var rows = new PDRows();
            rows.Set(new PDHeading("Today"),
                new PDRow(new PDSign(PDMark.Square, PDGlyph.File), "Invoice for the new sails", when: "2h", status: [new PDPill("Your turn", PDGlyph.Clock, PDRole.Turn)])
                {
                    Key = "invoice", Launch = Open, Menu = () => [new("Mark as paid", Send)],
                    Details = () => new PDDetails("Pay it by Friday", buttons: [new PDButton("Pay", Send, "Open the bank", PDButtonKind.Filled)], facts: [new("For", "12 m of rope")]),
                },
                new PDRow(new PDSign(PDMark.Bubble, PDGlyph.Chat), "Which boat sails on Friday?", over: "Question from Noam", when: "yesterday", isNew: true) { Key = "question", Launch = Open });
            rows.Select("invoice", open: true);
            return new PDPanelList(rows.Margin(12, 8, 12, 12)) { Header = new PDHeader("1 of 2 needs you", [new(PDRole.Turn, 1, "your turn")]) };
        }, height: 420);
        Part("PDStepBox, PDCode, PDSelectable", "The one next step inside a row, a code to compare, and words the user may select.", 380, () =>
            V(10, new PDStepBox("First: check that you both see the same code", new PDButton("Compare…", Open, "Show the code", PDButtonKind.Filled)),
                new PDCode("4711 0815"), new PDSelectable("Berth 14, east dock", PDFont.Body)));
        Part("PDFold", "Rows that need nothing, behind one line.", 380, () =>
            new PDFold("3 more need nothing", [new PDRow(new PDSign(PDRole.Done, PDGlyph.Check), "Rope bought", strong: false)], open: true));
        Part("PDSearch, PDChips, PDChipItem", "Search, and filters under it. What does not fit goes into More; the chosen one stays visible. With `capsule: true` the chips are a picker.", 340, () =>
        {
            var rows = new PDRows();
            var search = new PDSearch("Search boats", Show, "Search boats") { Next = rows };   // Down goes to the list
            var chips = new PDChips("Filter", Show);
            chips.Set([new("all", "All", 12), new("turn", "Your turn", 2, IsNew: true), new("away", "At sea", 3), new("yard", "In the yard for the winter", 7)]);
            chips.Selected = "all";
            return V(9, search, chips);
        });
        Part("PDBanner, PDUndo", "What is wrong for the whole panel, and the way back after something was removed.", 420, () =>
            V(8, new PDBanner("No connection. Trying again.", PDGlyph.Offline, action: new PDButton("Try now", Send, "Connect now", small: true)),
                new PDUndo("Boat removed", "Bring it back", Send)));
        Part("PDEmpty", "Nothing there: say why, and what to do.", 380, () =>
            new PDEmpty("No boats yet", "Add one, and its trips show up here.", PDGlyph.Inbox, PDRole.News, new PDButton("Add a boat", Open, "Add the first boat", PDButtonKind.Filled)));

        Chapter("Main window");
        Part("PDWindowBar", "The sentence and the counts in the title bar's own row: set it as `window.Bar`.", 760, () =>
            PDWindow.Frame(new PDWindowBar("1 of 3 needs you", [new(PDRole.Turn, 1, "your turn"), new(PDRole.Ready, 2, "ready")], "", new PDChip("Add", Open, "Add a boat")), new Border { Height = 40 }));
        Part("PDColumns, PDColumn, PDSidebar, PDSidebarGroup, PDSidebarItem", "Panes with a handle between them, and folders with counts. Both remember nothing by themselves: save what `changed` tells.", 640, () =>
        {
            var folders = new PDSidebar("Folders", Show);
            folders.Set([new("docks", "Docks", [new("east", "East dock", PDGlyph.Folder, 3, IsNew: true), new("west", "West dock", PDGlyph.Folder)])]);
            folders.Selected = "east";
            return new PDColumns("Harbor", [new(folders, 140, 200, "Folder width"), new(new PDEmpty("Choose a boat"), 200, 300, "Boat width")], Save);
        }, height: 220);

        Chapter("Notifications");
        Part("PDPopup, PDPopupContent, PDPopupButton", "`PDPopup.Show(content, seconds)` puts it over the tray, above an open panel; it takes no focus. 0 seconds: until it is answered. `closed` says why it went (`PDPopupCloseReason`). This look is Card. Pass a feed’s `spot` to `PDPopup.Preview(content, seconds, spot)` to keep its place in a preview. For a button in your own content, call `popup.OpenMenu(from, items, closed)`. Its action runs after the menu closes. `MenuIsOpen` tells you when to hold off redrawing.", 400, () =>
            PDPopup.MakeContent(new(new PDSign(PDMark.Square, PDGlyph.File, 44), "Pay for the new sails?")
            {
                Text = "The sailmaker asks until Friday.", Pill = new("Needs you", PDGlyph.Clock, PDRole.Turn),
                Buttons = [new("Pay", Send, PDButtonKind.Filled), new("Later", Items: [new("In an hour", Send), new("Tomorrow", Send)])],
            }));
        Part("PDPopupLook, PDPopupPlace", "Capsule opens under the pointer, Hairline is quiet, Island is loud. `Place` moves one to the top of the screen. `Own` leaves the drawing to the app.", 420, () =>
            V(12, PDPopup.MakeContent(new(new PDSign(PDRole.Ready, PDGlyph.Check, 36), "Rope arrived") { Look = PDPopupLook.Capsule, Text = "It lies in the shed." }),
                PDPopup.MakeContent(new(new PDSign(PDRole.News, PDGlyph.Clock, 36), "Tide table") { Look = PDPopupLook.Hairline, Text = "Tomorrow’s times were posted." }),
                PDPopup.MakeContent(new(new PDSign(PDRole.Fix, PDGlyph.Important, 44), "The pump stopped") { Look = PDPopupLook.Island, Role = PDRole.Fix, Text = "Switch to the spare." })));
        Part("PDPopupProgress", "What goes on, in the same place: call `popup.Update` with the next content. While the pointer is on it the change waits.", 400, () =>
            PDPopup.MakeContent(new(new PDSign(PDMark.Bubble, PDGlyph.Chat, 44), "Answer to the harbour office") { Progress = new(PDPopupPhase.Running, "Sending your answer") }));
        Part("PDPopupGroup, PDPopupGroupRow", "Several at once in one block. `PDPopupGroup.Show` returns it; `Add` puts one more in. A button in an open row’s `Body` can call the group’s `OpenMenu`. Rows stay in place while `MenuIsOpen` is true. Use `WhenFree` to wait for the menu, pointer or drag before changing the group.", 420, () =>
            PDPopupGroup.MakeContent("Dock updates", [
                new(new PDSign(PDRole.Turn, PDGlyph.Warning, 26), "East dock", "Water is 85 cm high.", StartsOpen: true),
                new(new PDSign(PDRole.Ready, PDGlyph.Check, 26), "Pier lights", "Ready for inspection.")]));

        Code("PDPopupSpot, PDPixels", "Drag a notification by its card. Drop it near its usual corner or top edge to put it back. Keep its spot when a single notification becomes a group. Set `Yields` on a notice that should wait for room, including at a moved spot. A notice with `MayShow` waits while that function says false.", () =>
        {
            var spot = new PDPopupSpot();
            var popup = PDPopup.Show(new(new PDSign(PDRole.News, PDGlyph.Inbox), "Rope arrived"), spot: spot);
            popup.Close();
            PDPopupGroup.Show("Deliveries", [new(new PDSign(PDRole.News, PDGlyph.Inbox), "Rope", "In the shed.")], spot: spot);
        });
        Code("Move your own notification", "Attach before its first placement. Use `Room` to measure on the moved screen, and pass the scale used to compute the normal pixel frame. Apply the returned frame without activation, again if WPF repositions it on a DPI change. Hold the hide timer while dragging. Detach before replacing the window. With a clear margin, give its size in units so the drawn card keeps its place.", () =>
        {
            var spot = new PDPopupSpot();
            var window = new Window();
            spot.Attach(window, dragging: held => Save(held), inset: new Thickness(12, 8, 12, 80),
                menuOpen: () => false, blocksDrag: part => part is System.Windows.Controls.Primitives.TextBoxBase);
            PDPixels frame = spot.Place(new PDPixels(480, 60, 420, 240), normalScale: 1.5);
            Save(frame);
        });
        Code("PDSnooze, PDSnoozes", "A clock button with three choices. The app shows the same notification again, using the same id. Snoozes are kept in memory while the app runs, and time the PC spends asleep counts.", () =>
        {
            var snoozes = new PDSnoozes();
            PDPopup.Show(new(new PDSign(PDRole.News, PDGlyph.Inbox), "Rope arrived")
            {
                Buttons = [PDSnooze.Button(time => snoozes.Later("rope", time, Open))],
            });
        });

        Chapter("Settings");
        Part("PDSettings, PDPage, PDPane", "Pages at the left, groups at the right. Put it in a `PDWindow`. A page is made again each time it opens.", 780, () =>
            new PDSettings([
                new("General", PDGlyph.Gear, () => new PDPane(new PDGroup("Startup", new PDToggle("Start with Windows", true, Save)))),
                new("Alerts", PDGlyph.Bell, () => new PDPane()),
                new("About", PDGlyph.Info, () => new PDPane())]), height: 260);
        Part("PDGroup, PDToggle, PDPicker, PDStepper", "Lines in a group. Each saves at once, there is no OK button.", 480, () =>
            new PDGroup("Alerts", "They wait while you are in a call.", null,
                new PDToggle("Show alerts", true, Save, "Off: they stay in the panel"),
                new PDPicker<int>("Look for news", [(15, "Every 15 minutes"), (60, "Every hour")], 60, Save),
                new PDStepper("Warn at", 80, 50, 95, 5, v => $"{v}%", Save)));
        Part("PDCaption, PD.Marked", "The words over a group, by themselves. More than two lines fold behind More; `code` between backticks is drawn as code, in the caption of a setting too. `PD.Marked` does the same for a sentence of the app's own. Words from outside go through `Said`, which leaves backticks alone.", 360, () =>
            V(12, new PDCaption("Boats sail in the order of the list: drag to sort. Boats with the same number take turns and do not trade places before one is full. Run `harbor plan` to see the week."),
                Marked("Start it with `harbor sail`.", PDFont.Body)));
        Part("PDField, PDSecret, PDShortcut", "Words, a password that is never shown again, and a global shortcut. `Problem` says what is wrong, under the line.", 520, () =>
            new PDGroup("Office",
                new PDField("Address", "https://harbor.example", Save, "https://…") { Problem = "This server does not answer." },
                new PDSecret("Password", Save, "Saved. Type to replace it"),
                new PDShortcut("Open Harbor", "Ctrl+Alt+H", Save)));
        Part("PDSegments, PDPair, PDLine", "Two to four views; two short settings side by side; a line for a control of the app's own.", 520, () =>
            V(12, new PDSegments<string>("Range", [("day", "Day"), ("week", "Week"), ("month", "Month")], "week", Show),
                new PDGroup("", new PDPair(new PDToggle("Calls", true, Save), new PDToggle("Messages", false, Save)),
                    new PDLine("Trips this week", "Without the short ones", Text("14", PDFont.BodyStrong)))));
        Part("PDBlock, PDNothing, PDSaveBar", "Anything over the whole width of a group, a group with nothing in it, and the bar for an editor that has its own Save.", 520, () =>
        {
            var bar = new PDSaveBar(new PDButton("Revert", Send, "Back to what was saved"), new PDButton("Save", Send, "Save this boat", PDButtonKind.Filled));
            bar.Say("Another boat has this name", PDRole.Fix);
            return V(12, new PDGroup("Notes", new PDBlock(Text("The mast comes in spring.", PDFont.Body))), new PDGroup("Trips", new PDNothing("No trips yet")), bar);
        });
        Part("PDSetupSheet", "One question or one step at a time, in a `PDWindow` without a height.", 460, () =>
            new PDSetupSheet("Add a boat", "Its name shows up in the panel.", new PDGroup("", new PDField("Name", "", Save, "Seagull")),
                [new PDButton("Cancel", Open, "Add nothing"), new PDButton("Add", Send, "Add the boat", PDButtonKind.Filled)]));

        Chapter("Fields");
        Part("PDRadios, PDChecks", "One of a few, and several of a few. `null` is a check box that stands for a part. Give a wide one a `PDBlock`, a short one a `PDLine`.", 520, () =>
            new PDGroup("", new PDBlock(new PDRadios<int>("Delivery", [new(0, "Each delivery", "As soon as a parcel is there"), new(1, "Once a day")], 0, Save)),
                new PDBlock(new PDChecks("Include", [new("Parcels", true), new("Some letters", null), new("Notices", false)], (at, on) => Save((at, on))))));
        Part("PDNumber, PDDateTime, PDTime, PDDays", "They take what the user types, show what is wrong while typing, and put it right on leaving. Dates and times follow the user's own format. Use `commitWhileTyping: false` when a number saves only on Enter, leaving the field or an arrow. `Words.Unit` can give the unit for the draft number.", 460, () =>
            new PDGroup("", new PDNumber("Parcels", 12, 1, 60, "per trip", Save, allowsNone: true, commitWhileTyping: false),
                new PDDateTime("Next trip", friday, friday.AddDays(-7), Save),
                new PDTime("Opens at", new TimeOnly(8, 30), Save),
                new PDDays("Open on", new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Friday }, Save)));
        Part("PDEditor", "Several lines, for a command or a note. `Limit` counts and warns, it does not cut.", 460, () =>
            new PDEditor("Checklist", "Rope\nPaint", Save, height: 68, hint: "One item per line") { Limit = 40, Preview = text => string.Join(" · ", text.Split('\n')) });

        Chapter("Lists and data");
        Part("PDList, PDListItem", "To choose, add and remove, beside an editor or in a group. `moved` lets the user sort by dragging, `opened` is for renaming, `Control` stands at the right of a row.", 520, () =>
        {
            var list = new PDList("Boats", Show, "Add a boat", Open, "Remove this boat", id => Remove(),
                moved: (id, index) => Save((id, index)), opened: Rename, menu: id => [new("Rename…", () => Rename(id))]);
            list.Set([new("1", "Seagull", "East dock", PDGlyph.Folder, Pill: new("Ready", PDGlyph.Check, PDRole.Ready)), new("2", "Heron", "In the yard", PDGlyph.Folder, Off: true)], "1");
            return list;
        });
        Part("PDTable, PDTableColumn", "A log to read and copy from. A column without a width takes the room that is left. `KeepsEnd: true` is for paths: a long one loses its start.", 520, () =>
        {
            var table = new PDTable("Trips", new("Time", 64), new("Boat", 110), new("What"), new("Parcels", 70)) { Empty = new PDEmpty("No trips yet") };
            table.Set([["09:42", "Seagull", "Came back", "12"], ["08:15", "Heron", "Sailed", "—"]]);
            return table;
        }, height: 130);
        Part("PDUsageBar, PDCopyRow", "How much is used, always with the words beside it; and a command to copy.", 420, () =>
            V(12, V(5, Fill(Text("Berths", PDFont.Body), right: Text("85% used", PDFont.Meta)), new PDUsageBar(85, PDRole.Turn)),
                new PDCopyRow("harbor status --all", "Copy the command")));

        Chapter("Tools");
        Code("PDHint, PDScroll", "Example words in a plain `TextBox`, and a scroll bar that never lies over the content. The library's own fields and pages have both.", () =>
        {
            var box = new TextBox();
            PDHint.SetText(box, "One item per line");
            var page = new PDScroll(V(8, box, Text("A long page", PDFont.Body)));
            Show(page);
        });
        Code("PDScreen", "The room on a screen, right after a change of the scale too. `SystemParameters.WorkArea` is not.", () =>
        {
            var room = PDScreen.Room();   // the main screen; with a window, the one it stands on
            Log($"{room.Width} × {room.Height}");
        });
        Code("PDLater", "Once, a moment after the last call: save while the user types.", () =>
        {
            var save = new PDLater(TimeSpan.FromSeconds(1), Send);
            save.Start();
        });
        Code("PDPicture", "Draws anything to a PNG without a window, also over ssh and in CI: for tests and for the app's page.", () =>
        {
            PDPicture.Save(new PDEmpty("No boats yet"), "empty.png", width: 420);
        });
        Code("PDContrast", "Whether the app's own accent can be read everywhere. Empty is good: put it in a test.", () =>
        {
            foreach (var problem in PDContrast.Problems(new PDAccent(0x2F66A8, 0xA3CBF5))) Log($"{problem}");
        });
    }

    /// <summary>Parts that no example names.</summary>
    internal static IEnumerable<string> Missing()
    {
        var all = string.Concat(Chapters.SelectMany(c => c.Items).Select(e => $"{e.Name} {e.Words} {e.Code} "));
        return typeof(PDLook).Assembly.GetExportedTypes().Where(t => t.Name.StartsWith("PD", StringComparison.Ordinal) && !t.IsNested)
            .Select(t => t.Name.Split('`')[0]).Where(name => !Regex.IsMatch(all, $@"\b{name}\b")).Order();
    }

    /// <summary>Writes PARTS.md and its pictures into the folder.</summary>
    internal static void Write(string folder)
    {
        var pictures = Directory.CreateDirectory(Path.Combine(folder, "pictures", "parts")).FullName;
        var page = new StringBuilder("# Every part, with an example\n\nMade by `dotnet run --project windows/Gallery -- parts windows` from [Examples.cs](Gallery/Examples.cs): change it there. How to begin: [README](README.md).\n");
        foreach (var (title, items) in Chapters) page.Append($"\n- **{title}**: {string.Join(", ", items.Select(e => $"[{e.Name}](#{Anchor(e.Name)})"))}");
        page.Append('\n');
        foreach (var (title, items) in Chapters)
        {
            page.Append($"\n## {title}\n");
            foreach (var e in items)
            {
                page.Append($"\n### {e.Name}\n\n{e.Words}\n\n```csharp\n{Body(e.Code)}\n```\n");
                if (e.Make is null) continue;
                var file = $"{Anchor(e.Name.Split(',')[0])}.png";
                var made = e.Make();
                PDPicture.Save(e.Height > 0 ? made : made.Margin(16, 16, 16, 16), Path.Combine(pictures, file), e.Height > 0 ? e.Width : e.Width + 32, e.Height, scale: 1.5);
                page.Append($"\n<img src=\"pictures/parts/{file}\" width=\"{(e.Height > 0 ? e.Width : e.Width + 32)}\" alt=\"{e.Name}\">\n");
            }
        }
        File.WriteAllText(Path.Combine(folder, "PARTS.md"), page.ToString());
    }

    // As GitHub makes them.
    private static string Anchor(string name) => Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9 -]", "").Replace(' ', '-');

    private static string Body(string code)
    {
        var lines = Regex.Replace(code.Replace("\r", ""), @"^\(\) =>\s*", "").Split('\n');
        if (lines[0] == "{") lines = lines[1..^1];
        // The first line of an expression has lost its place; the others show how far the block stands in.
        var inner = lines.Skip(lines.Length > 1 && !lines[0].StartsWith(' ') ? 1 : 0).Where(l => l.Trim().Length > 0).ToArray();
        var least = inner.Length == 0 ? 0 : inner.Min(l => l.Length - l.TrimStart().Length);
        var hang = lines[0].StartsWith(' ') ? "" : "    ";
        return string.Join("\n", lines.Select((l, i) => i == 0 && hang.Length > 0 ? l : l.Trim().Length == 0 ? "" : hang + l[least..]));
    }
}
