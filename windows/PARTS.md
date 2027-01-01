# Every part, with an example

Made by `dotnet run --project windows/Gallery -- parts windows` from [Examples.cs](Gallery/Examples.cs): change it there. How to begin: [README](README.md).

- **Start**: [PDLook](#pdlook), [PDTray, PDPanelWindow](#pdtray-pdpanelwindow), [PDWindow](#pdwindow)
- **Words, icons, layout**: [PD.Text, PD.Said, PD.Runs](#pdtext-pdsaid-pdruns), [PD.V, PD.H, PD.Fill, PDFlow](#pdv-pdh-pdfill-pdflow), [PDGlyph, PDColor, PDCapsule](#pdglyph-pdcolor-pdcapsule)
- **Buttons and menus**: [PDButton](#pdbutton), [PDMenu, PDMenuEntry](#pdmenu-pdmenuentry)
- **Signs**: [PDSign, PDIcon, PDPill](#pdsign-pdicon-pdpill), [PDRing, PDCount](#pdring-pdcount)
- **Panel**: [PDHeader, PDSentence](#pdheader-pdsentence), [PDPanelList, PDRows, PDRow, PDDetails, PDFact](#pdpanellist-pdrows-pdrow-pddetails-pdfact), [PDStepBox, PDCode, PDSelectable](#pdstepbox-pdcode-pdselectable), [PDFold](#pdfold), [PDSearch, PDChips, PDChipItem](#pdsearch-pdchips-pdchipitem), [PDBanner, PDUndo](#pdbanner-pdundo), [PDEmpty](#pdempty)
- **Main window**: [PDWindowBar](#pdwindowbar), [PDColumns, PDColumn, PDSidebar, PDSidebarGroup, PDSidebarItem](#pdcolumns-pdcolumn-pdsidebar-pdsidebargroup-pdsidebaritem)
- **Notifications**: [PDPopup, PDPopupContent, PDPopupButton](#pdpopup-pdpopupcontent-pdpopupbutton), [PDPopupLook, PDPopupPlace](#pdpopuplook-pdpopupplace), [PDPopupProgress](#pdpopupprogress), [PDPopupGroup, PDPopupGroupRow](#pdpopupgroup-pdpopupgrouprow), [PDPopupSpot, PDPixels](#pdpopupspot-pdpixels), [Move your own notification](#move-your-own-notification), [PDSnooze, PDSnoozes](#pdsnooze-pdsnoozes)
- **Settings**: [PDSettings, PDPage, PDPane](#pdsettings-pdpage-pdpane), [PDGroup, PDToggle, PDPicker, PDStepper](#pdgroup-pdtoggle-pdpicker-pdstepper), [PDCaption, PD.Marked](#pdcaption-pdmarked), [PDField, PDSecret, PDShortcut](#pdfield-pdsecret-pdshortcut), [PDSegments, PDPair, PDLine](#pdsegments-pdpair-pdline), [PDBlock, PDNothing, PDSaveBar](#pdblock-pdnothing-pdsavebar), [PDSetupSheet](#pdsetupsheet)
- **Fields**: [PDRadios, PDChecks](#pdradios-pdchecks), [PDNumber, PDDateTime, PDTime, PDDays](#pdnumber-pddatetime-pdtime-pddays), [PDEditor](#pdeditor)
- **Lists and data**: [PDList, PDListItem](#pdlist-pdlistitem), [PDTable, PDTableColumn](#pdtable-pdtablecolumn), [PDUsageBar, PDCopyRow](#pdusagebar-pdcopyrow)
- **Tools**: [PDHint, PDScroll](#pdhint-pdscroll), [PDScreen](#pdscreen), [PDLater](#pdlater), [PDPicture](#pdpicture), [PDContrast](#pdcontrast)

## Start

### PDLook

Once, before the first window. The accent for light and dark, the name and the icon are the app's; the look then follows light, dark and contrast themes by itself.

```csharp
PDLook.Start(app, "Harbor", new PDAccent(0x2F66A8, 0xA3CBF5), icon);
```

### PDTray, PDPanelWindow

The icon at the clock and the panel over it. The panel closes on a click elsewhere and on Escape. `Fits = true` makes it only as high as its content.

```csharp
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
```

### PDWindow

Every other window. Without a height it is as high as its content. `Ask` is the question before something that cannot be undone.

```csharp
var window = new PDWindow("Harbor", new PDEmpty("No boats yet"), 860, 640);
window.Bring();   // in front, also when it was minimised
if (PDWindow.Ask(window, "Remove this boat?", "Its trips go with it.", "Remove", danger: true)) Remove();
```

## Words, icons, layout

### PD.Text, PD.Said, PD.Runs

`Text` for the app's own words, `Said` for words from outside: they get their own writing direction and an ellipsis. `Runs` puts several colours in one line. Emoji come in colour by themselves (`PDEmoji`, which WPF cannot do).

```csharp
V(6, Text("Good morning", PDFont.Headline),
    Text("Two boats sail today, and the third waits for its new mast.", PDFont.Body, PDColor.SecondaryInk, wrap: true),
    Said("הסירה חוזרת בשעה 17:30", PDFont.BodyStrong),
    Runs(PDFont.Meta, ("Request", PDColor.RoleInk(PDRole.Turn), true), (" · from the dock", PDColor.SecondaryInk, false)))
```

<img src="pictures/parts/pdtext.png" width="412" alt="PD.Text, PD.Said, PD.Runs">

### PD.V, PD.H, PD.Fill, PDFlow

Down, across, one that takes the room left by the others, and a row that breaks when it is full. The first number is the gap. `V` and `H` make a `PDStack`.

```csharp
V(10, Fill(Text("Takes the room that is left", PDFont.Body), left: Icon(PDGlyph.Folder, 16, PDColor.Accent).Margin(0, 0, 8), right: Text("12:40", PDFont.Meta)),
    H(8, new PDButton("Yes", Send, "Say yes"), new PDButton("No", Send, "Say no")),
    new PDFlow(6, new PDPill("Rope", "", PDRole.Quiet), new PDPill("Paint", "", PDRole.Quiet), new PDPill("Lanterns for the pier", "", PDRole.Quiet), new PDPill("Two spare oars", "", PDRole.Quiet)))
```

<img src="pictures/parts/pdv.png" width="412" alt="PD.V, PD.H, PD.Fill, PDFlow">

### PDGlyph, PDColor, PDCapsule

Icons by what they mean. Colours are names that follow the theme; a role has a colour for words, one for a circle and one for a pale surface.

```csharp
H(16, Icon(PDGlyph.Bell, 20, PDColor.Accent), Icon(PDGlyph.Warning, 20, PDColor.RoleInk(PDRole.Fix)),
    Box(Text("Own surface", PDFont.Body), PDColor.Soft, PDRadius.Card, 12, 6),
    new PDCapsule { Child = Text("Round ends", PDFont.Body), Padding = new Thickness(14, 5, 14, 6) }.Color(Border.BackgroundProperty, PDColor.Track))
```

<img src="pictures/parts/pdglyph.png" width="412" alt="PDGlyph, PDColor, PDCapsule">

## Buttons and menus

### PDButton

One filled button in a window: the next step. The tooltip says what happens.

```csharp
new PDFlow(8, new PDButton("Send", Send, "Send it to the harbour office", PDButtonKind.Filled, glyph: PDGlyph.Send),
    new PDButton("Answer", Send, "Write an answer", PDButtonKind.Tinted), new PDButton("Later", Send, "Ask again in an hour"),
    new PDButton("Remove", Remove, "Remove the boat", PDButtonKind.Danger), new PDButton("Copy", Send, "Copy the code", small: true),
    PDButton.OnlyIcon(PDGlyph.Refresh, "Look again", Send))
```

<img src="pictures/parts/pdbutton.png" width="512" alt="PDButton">

### PDMenu, PDMenuEntry

A menu under a button, or at the pointer. `null` is a line; `Items` opens a second menu.

```csharp
var button = new PDButton("More", () => { }, "More for this boat", menu: true);
button.Click += (_, _) => PDMenu.Below(button, [
    new("Rename…", Open, Key: "F2"), new("Show in the panel", Open, On: true), null,
    new("Move to", Items: [new("East dock", Send), new("West dock", Send)])]);
```

## Signs

### PDSign, PDIcon, PDPill

A circle for a state, a tile for a kind of thing, letters for a person; the pill says the state in words. Never the colour alone.

```csharp
H(12, new PDSign(PDRole.Turn, PDGlyph.Warning), new PDSign(PDMark.Square, PDGlyph.File), new PDSign(PDMark.Bubble, PDGlyph.Chat, isNew: true), new PDSign(PDRole.News, PDIcon.Initials("MK")),
    new PDPill("Your turn", PDGlyph.Clock, PDRole.Turn), new PDPill("Ready", PDGlyph.Check, PDRole.Ready))
```

<img src="pictures/parts/pdsign.png" width="452" alt="PDSign, PDIcon, PDPill">

### PDRing, PDCount

How many of each state, around the app's icon.

```csharp
new PDRing([new(PDRole.Turn, 2, "your turn"), new(PDRole.Ready, 3, "ready")], 86)
```

<img src="pictures/parts/pdring.png" width="152" alt="PDRing, PDCount">

## Panel

### PDHeader, PDSentence

The top of a panel: one sentence that says what matters, worded the same in every app, the counts behind it, when it was last looked at.

```csharp
new PDHeader(PDSentence.NeedsYou(2, 6), [new(PDRole.Turn, 2, "your turn"), new(PDRole.Ready, 4, "ready")], "2 min ago",
    refresh: Send, refreshTip: "Look now", more: () => [new("Settings…", Open), new("Quit", Open)])
```

<img src="pictures/parts/pdheader.png" width="452" alt="PDHeader, PDSentence">

### PDPanelList, PDRows, PDRow, PDDetails, PDFact

The list under the header, which shrinks as the list scrolls. Rows have keys: what is chosen, open and in view stays when the list is filled again. Call `rows.Focus()` when the panel opens, or the arrow keys do nothing.

```csharp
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
```

<img src="pictures/parts/pdpanellist.png" width="420" alt="PDPanelList, PDRows, PDRow, PDDetails, PDFact">

### PDStepBox, PDCode, PDSelectable

The one next step inside a row, a code to compare, and words the user may select.

```csharp
V(10, new PDStepBox("First: check that you both see the same code", new PDButton("Compare…", Open, "Show the code", PDButtonKind.Filled)),
    new PDCode("4711 0815"), new PDSelectable("Berth 14, east dock", PDFont.Body))
```

<img src="pictures/parts/pdstepbox.png" width="412" alt="PDStepBox, PDCode, PDSelectable">

### PDFold

Rows that need nothing, behind one line.

```csharp
new PDFold("3 more need nothing", [new PDRow(new PDSign(PDRole.Done, PDGlyph.Check), "Rope bought", strong: false)], open: true)
```

<img src="pictures/parts/pdfold.png" width="412" alt="PDFold">

### PDSearch, PDChips, PDChipItem

Search, and filters under it. What does not fit goes into More; the chosen one stays visible. With `capsule: true` the chips are a picker.

```csharp
var rows = new PDRows();
var search = new PDSearch("Search boats", Show, "Search boats") { Next = rows };   // Down goes to the list
var chips = new PDChips("Filter", Show);
chips.Set([new("all", "All", 12), new("turn", "Your turn", 2, IsNew: true), new("away", "At sea", 3), new("yard", "In the yard for the winter", 7)]);
chips.Selected = "all";
return V(9, search, chips);
```

<img src="pictures/parts/pdsearch.png" width="372" alt="PDSearch, PDChips, PDChipItem">

### PDBanner, PDUndo

What is wrong for the whole panel, and the way back after something was removed.

```csharp
V(8, new PDBanner("No connection. Trying again.", PDGlyph.Offline, action: new PDButton("Try now", Send, "Connect now", small: true)),
    new PDUndo("Boat removed", "Bring it back", Send))
```

<img src="pictures/parts/pdbanner.png" width="452" alt="PDBanner, PDUndo">

### PDEmpty

Nothing there: say why, and what to do.

```csharp
new PDEmpty("No boats yet", "Add one, and its trips show up here.", PDGlyph.Inbox, PDRole.News, new PDButton("Add a boat", Open, "Add the first boat", PDButtonKind.Filled))
```

<img src="pictures/parts/pdempty.png" width="412" alt="PDEmpty">

## Main window

### PDWindowBar

The sentence and the counts in the title bar's own row: set it as `window.Bar`.

```csharp
PDWindow.Frame(new PDWindowBar("1 of 3 needs you", [new(PDRole.Turn, 1, "your turn"), new(PDRole.Ready, 2, "ready")], "", new PDChip("Add", Open, "Add a boat")), new Border { Height = 40 })
```

<img src="pictures/parts/pdwindowbar.png" width="792" alt="PDWindowBar">

### PDColumns, PDColumn, PDSidebar, PDSidebarGroup, PDSidebarItem

Panes with a handle between them, and folders with counts. Both remember nothing by themselves: save what `changed` tells.

```csharp
var folders = new PDSidebar("Folders", Show);
folders.Set([new("docks", "Docks", [new("east", "East dock", PDGlyph.Folder, 3, IsNew: true), new("west", "West dock", PDGlyph.Folder)])]);
folders.Selected = "east";
return new PDColumns("Harbor", [new(folders, 140, 200, "Folder width"), new(new PDEmpty("Choose a boat"), 200, 300, "Boat width")], Save);
```

<img src="pictures/parts/pdcolumns.png" width="640" alt="PDColumns, PDColumn, PDSidebar, PDSidebarGroup, PDSidebarItem">

## Notifications

### PDPopup, PDPopupContent, PDPopupButton

`PDPopup.Show(content, seconds)` puts it over the tray, above an open panel; it takes no focus. 0 seconds: until it is answered. `closed` says why it went (`PDPopupCloseReason`). This look is Card. Pass a feed’s `spot` to `PDPopup.Preview(content, seconds, spot)` to keep its place in a preview. For a button in your own content, call `popup.OpenMenu(from, items, closed)`. Its action runs after the menu closes. `MenuIsOpen` tells you when to hold off redrawing.

```csharp
PDPopup.MakeContent(new(new PDSign(PDMark.Square, PDGlyph.File, 44), "Pay for the new sails?")
    {
        Text = "The sailmaker asks until Friday.", Pill = new("Needs you", PDGlyph.Clock, PDRole.Turn),
        Buttons = [new("Pay", Send, PDButtonKind.Filled), new("Later", Items: [new("In an hour", Send), new("Tomorrow", Send)])],
    })
```

<img src="pictures/parts/pdpopup.png" width="432" alt="PDPopup, PDPopupContent, PDPopupButton">

### PDPopupLook, PDPopupPlace

Capsule opens under the pointer, Hairline is quiet, Island is loud. `Place` moves one to the top of the screen. `Own` leaves the drawing to the app.

```csharp
V(12, PDPopup.MakeContent(new(new PDSign(PDRole.Ready, PDGlyph.Check, 36), "Rope arrived") { Look = PDPopupLook.Capsule, Text = "It lies in the shed." }),
    PDPopup.MakeContent(new(new PDSign(PDRole.News, PDGlyph.Clock, 36), "Tide table") { Look = PDPopupLook.Hairline, Text = "Tomorrow’s times were posted." }),
    PDPopup.MakeContent(new(new PDSign(PDRole.Fix, PDGlyph.Important, 44), "The pump stopped") { Look = PDPopupLook.Island, Role = PDRole.Fix, Text = "Switch to the spare." }))
```

<img src="pictures/parts/pdpopuplook.png" width="452" alt="PDPopupLook, PDPopupPlace">

### PDPopupProgress

What goes on, in the same place: call `popup.Update` with the next content. While the pointer is on it the change waits.

```csharp
PDPopup.MakeContent(new(new PDSign(PDMark.Bubble, PDGlyph.Chat, 44), "Answer to the harbour office") { Progress = new(PDPopupPhase.Running, "Sending your answer") })
```

<img src="pictures/parts/pdpopupprogress.png" width="432" alt="PDPopupProgress">

### PDPopupGroup, PDPopupGroupRow

Several at once in one block. `PDPopupGroup.Show` returns it; `Add` puts one more in. A button in an open row’s `Body` can call the group’s `OpenMenu`. Rows stay in place while `MenuIsOpen` is true. Use `WhenFree` to wait for the menu, pointer or drag before changing the group.

```csharp
PDPopupGroup.MakeContent("Dock updates", [
    new(new PDSign(PDRole.Turn, PDGlyph.Warning, 26), "East dock", "Water is 85 cm high.", StartsOpen: true),
    new(new PDSign(PDRole.Ready, PDGlyph.Check, 26), "Pier lights", "Ready for inspection.")])
```

<img src="pictures/parts/pdpopupgroup.png" width="452" alt="PDPopupGroup, PDPopupGroupRow">

### PDPopupSpot, PDPixels

Drag a notification by its card. Drop it near its usual corner or top edge to put it back. Keep its spot when a single notification becomes a group. Set `Yields` on a notice that should wait for room, including at a moved spot. A notice with `MayShow` waits while that function says false.

```csharp
var spot = new PDPopupSpot();
var popup = PDPopup.Show(new(new PDSign(PDRole.News, PDGlyph.Inbox), "Rope arrived"), spot: spot);
popup.Close();
PDPopupGroup.Show("Deliveries", [new(new PDSign(PDRole.News, PDGlyph.Inbox), "Rope", "In the shed.")], spot: spot);
```

### Move your own notification

Attach before its first placement. Use `Room` to measure on the moved screen, and pass the scale used to compute the normal pixel frame. Apply the returned frame without activation, again if WPF repositions it on a DPI change. Hold the hide timer while dragging. Detach before replacing the window. With a clear margin, give its size in units so the drawn card keeps its place.

```csharp
var spot = new PDPopupSpot();
var window = new Window();
spot.Attach(window, dragging: held => Save(held), inset: new Thickness(12, 8, 12, 80),
    menuOpen: () => false, blocksDrag: part => part is System.Windows.Controls.Primitives.TextBoxBase);
PDPixels frame = spot.Place(new PDPixels(480, 60, 420, 240), normalScale: 1.5);
Save(frame);
```

### PDSnooze, PDSnoozes

A clock button with three choices. The app shows the same notification again, using the same id. Snoozes are kept in memory while the app runs, and time the PC spends asleep counts.

```csharp
var snoozes = new PDSnoozes();
PDPopup.Show(new(new PDSign(PDRole.News, PDGlyph.Inbox), "Rope arrived")
{
    Buttons = [PDSnooze.Button(time => snoozes.Later("rope", time, Open))],
});
```

## Settings

### PDSettings, PDPage, PDPane

Pages at the left, groups at the right. Put it in a `PDWindow`. A page is made again each time it opens.

```csharp
new PDSettings([
    new("General", PDGlyph.Gear, () => new PDPane(new PDGroup("Startup", new PDToggle("Start with Windows", true, Save)))),
    new("Alerts", PDGlyph.Bell, () => new PDPane()),
    new("About", PDGlyph.Info, () => new PDPane())])
```

<img src="pictures/parts/pdsettings.png" width="780" alt="PDSettings, PDPage, PDPane">

### PDGroup, PDToggle, PDPicker, PDStepper

Lines in a group. Each saves at once, there is no OK button.

```csharp
new PDGroup("Alerts", "They wait while you are in a call.", null,
    new PDToggle("Show alerts", true, Save, "Off: they stay in the panel"),
    new PDPicker<int>("Look for news", [(15, "Every 15 minutes"), (60, "Every hour")], 60, Save),
    new PDStepper("Warn at", 80, 50, 95, 5, v => $"{v}%", Save))
```

<img src="pictures/parts/pdgroup.png" width="512" alt="PDGroup, PDToggle, PDPicker, PDStepper">

### PDCaption, PD.Marked

The words over a group, by themselves. More than two lines fold behind More; `code` between backticks is drawn as code, in the caption of a setting too. `PD.Marked` does the same for a sentence of the app's own. Words from outside go through `Said`, which leaves backticks alone.

```csharp
V(12, new PDCaption("Boats sail in the order of the list: drag to sort. Boats with the same number take turns and do not trade places before one is full. Run `harbor plan` to see the week."),
    Marked("Start it with `harbor sail`.", PDFont.Body))
```

<img src="pictures/parts/pdcaption.png" width="392" alt="PDCaption, PD.Marked">

### PDField, PDSecret, PDShortcut

Words, a password that is never shown again, and a global shortcut. `Problem` says what is wrong, under the line.

```csharp
new PDGroup("Office",
    new PDField("Address", "https://harbor.example", Save, "https://…") { Problem = "This server does not answer." },
    new PDSecret("Password", Save, "Saved. Type to replace it"),
    new PDShortcut("Open Harbor", "Ctrl+Alt+H", Save))
```

<img src="pictures/parts/pdfield.png" width="552" alt="PDField, PDSecret, PDShortcut">

### PDSegments, PDPair, PDLine

Two to four views; two short settings side by side; a line for a control of the app's own.

```csharp
V(12, new PDSegments<string>("Range", [("day", "Day"), ("week", "Week"), ("month", "Month")], "week", Show),
    new PDGroup("", new PDPair(new PDToggle("Calls", true, Save), new PDToggle("Messages", false, Save)),
        new PDLine("Trips this week", "Without the short ones", Text("14", PDFont.BodyStrong))))
```

<img src="pictures/parts/pdsegments.png" width="552" alt="PDSegments, PDPair, PDLine">

### PDBlock, PDNothing, PDSaveBar

Anything over the whole width of a group, a group with nothing in it, and the bar for an editor that has its own Save.

```csharp
var bar = new PDSaveBar(new PDButton("Revert", Send, "Back to what was saved"), new PDButton("Save", Send, "Save this boat", PDButtonKind.Filled));
bar.Say("Another boat has this name", PDRole.Fix);
return V(12, new PDGroup("Notes", new PDBlock(Text("The mast comes in spring.", PDFont.Body))), new PDGroup("Trips", new PDNothing("No trips yet")), bar);
```

<img src="pictures/parts/pdblock.png" width="552" alt="PDBlock, PDNothing, PDSaveBar">

### PDSetupSheet

One question or one step at a time, in a `PDWindow` without a height.

```csharp
new PDSetupSheet("Add a boat", "Its name shows up in the panel.", new PDGroup("", new PDField("Name", "", Save, "Seagull")),
    [new PDButton("Cancel", Open, "Add nothing"), new PDButton("Add", Send, "Add the boat", PDButtonKind.Filled)])
```

<img src="pictures/parts/pdsetupsheet.png" width="492" alt="PDSetupSheet">

## Fields

### PDRadios, PDChecks

One of a few, and several of a few. `null` is a check box that stands for a part. Give a wide one a `PDBlock`, a short one a `PDLine`.

```csharp
new PDGroup("", new PDBlock(new PDRadios<int>("Delivery", [new(0, "Each delivery", "As soon as a parcel is there"), new(1, "Once a day")], 0, Save)),
    new PDBlock(new PDChecks("Include", [new("Parcels", true), new("Some letters", null), new("Notices", false)], (at, on) => Save((at, on)))))
```

<img src="pictures/parts/pdradios.png" width="552" alt="PDRadios, PDChecks">

### PDNumber, PDDateTime, PDTime, PDDays

They take what the user types, show what is wrong while typing, and put it right on leaving. Dates and times follow the user's own format. Use `commitWhileTyping: false` when a number saves only on Enter, leaving the field or an arrow. `Words.Unit` can give the unit for the draft number.

```csharp
new PDGroup("", new PDNumber("Parcels", 12, 1, 60, "per trip", Save, allowsNone: true, commitWhileTyping: false),
    new PDDateTime("Next trip", friday, friday.AddDays(-7), Save),
    new PDTime("Opens at", new TimeOnly(8, 30), Save),
    new PDDays("Open on", new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Friday }, Save))
```

<img src="pictures/parts/pdnumber.png" width="492" alt="PDNumber, PDDateTime, PDTime, PDDays">

### PDEditor

Several lines, for a command or a note. `Limit` counts and warns, it does not cut.

```csharp
new PDEditor("Checklist", "Rope\nPaint", Save, height: 68, hint: "One item per line") { Limit = 40, Preview = text => string.Join(" · ", text.Split('\n')) }
```

<img src="pictures/parts/pdeditor.png" width="492" alt="PDEditor">

## Lists and data

### PDList, PDListItem

To choose, add and remove, beside an editor or in a group. `moved` lets the user sort by dragging, `opened` is for renaming, `Control` stands at the right of a row.

```csharp
var list = new PDList("Boats", Show, "Add a boat", Open, "Remove this boat", id => Remove(),
    moved: (id, index) => Save((id, index)), opened: Rename, menu: id => [new("Rename…", () => Rename(id))]);
list.Set([new("1", "Seagull", "East dock", PDGlyph.Folder, Pill: new("Ready", PDGlyph.Check, PDRole.Ready)), new("2", "Heron", "In the yard", PDGlyph.Folder, Off: true)], "1");
return list;
```

<img src="pictures/parts/pdlist.png" width="552" alt="PDList, PDListItem">

### PDTable, PDTableColumn

A log to read and copy from. A column without a width takes the room that is left. `KeepsEnd: true` is for paths: a long one loses its start.

```csharp
var table = new PDTable("Trips", new("Time", 64), new("Boat", 110), new("What"), new("Parcels", 70)) { Empty = new PDEmpty("No trips yet") };
table.Set([["09:42", "Seagull", "Came back", "12"], ["08:15", "Heron", "Sailed", "—"]]);
return table;
```

<img src="pictures/parts/pdtable.png" width="520" alt="PDTable, PDTableColumn">

### PDUsageBar, PDCopyRow

How much is used, always with the words beside it; and a command to copy.

```csharp
V(12, V(5, Fill(Text("Berths", PDFont.Body), right: Text("85% used", PDFont.Meta)), new PDUsageBar(85, PDRole.Turn)),
    new PDCopyRow("harbor status --all", "Copy the command"))
```

<img src="pictures/parts/pdusagebar.png" width="452" alt="PDUsageBar, PDCopyRow">

## Tools

### PDHint, PDScroll

Example words in a plain `TextBox`, and a scroll bar that never lies over the content. The library's own fields and pages have both.

```csharp
var box = new TextBox();
PDHint.SetText(box, "One item per line");
var page = new PDScroll(V(8, box, Text("A long page", PDFont.Body)));
Show(page);
```

### PDScreen

The room on a screen, right after a change of the scale too. `SystemParameters.WorkArea` is not.

```csharp
var room = PDScreen.Room();   // the main screen; with a window, the one it stands on
Log($"{room.Width} × {room.Height}");
```

### PDLater

Once, a moment after the last call: save while the user types.

```csharp
var save = new PDLater(TimeSpan.FromSeconds(1), Send);
save.Start();
```

### PDPicture

Draws anything to a PNG without a window, also over ssh and in CI: for tests and for the app's page.

```csharp
PDPicture.Save(new PDEmpty("No boats yet"), "empty.png", width: 420);
```

### PDContrast

Whether the app's own accent can be read everywhere. Empty is good: put it in a test.

```csharp
foreach (var problem in PDContrast.Problems(new PDAccent(0x2F66A8, 0xA3CBF5))) Log($"{problem}");
```
