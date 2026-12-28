# The same look for Windows apps

A WPF library (.NET 10, no packages) with the parts of this package for Windows: the same colours, cards, header, pills, sidebar and sheets, on Windows' own controls, Segoe UI Variable, Segoe Fluent Icons and Windows' title bar. [The guide](../docs/guide.md) applies here too: which part when, what the colours mean, how words read.

![Settings](pictures/settings-light.png)
![A panel](pictures/panel-dark.png)

## Use it

Pin it as source, at a commit:

```
git submodule add https://github.com/roypadina/PadinaDesignSystem external/PadinaDesignSystem
```

```xml
<ProjectReference Include="..\..\external\PadinaDesignSystem\windows\PadinaDesign\PadinaDesign.csproj" />
```

```csharp
using static PadinaDesign.PD;

PDLook.Start(app, "Harbor", new PDAccent(0x2F66A8, 0xA3CBF5), icon);   // once; follows light, dark and contrast themes from then on
var pages = new[] { new PDPage("General", PDGlyph.Gear, () => new PDPane(
    new PDGroup("Startup", new PDToggle("Start with Windows", on, Save)))) };
new PDWindow("Harbor Settings", new PDSettings(pages), 860, 640).Bring();
```

Parts are plain WPF elements made in code. Colours are resources (`PDColor`), so what an app draws itself follows light and dark too: `Text("Hi", PDFont.Body)`, `element.SetResourceReference(…, PDColor.Soft)`.

| For | Parts |
|---|---|
| Words, icons, layout | `PD.Text`, `PD.Said` (words from outside, in their own direction), `PD.V`, `PD.H`, `PD.Fill`, `PDFlow`, `PDGlyph` |
| Items | `PDRow` with its `PDDetails` and `PDFact`, `PDRows` (the list: arrow keys, selection with Ctrl and Shift, what is open stays open), `PDSign` (a role's circle, a kind's tile, initials), `PDPill`, `PDStepBox`, `PDFold`, `PDCode`, `PDSelectable` |
| A main window | `PDWindow` with a `PDWindowBar`: ring, sentence and chips in the title bar's row. `PDSidebar` for folders, `PDColumns` for resizable panes and `PDSearch` for a search field. |
| Filters and account pickers | `PDChips` keeps the selected filter visible and moves overflow into More. With `capsule: true`, the picker becomes a drop-down when it needs room. |
| Panels | `PDTray`, `PDPanelWindow`, `PDHeader`, `PDPanelList` (the header shrinks as the list scrolls), `PDRing`, `PDChip`, `PDBanner`, `PDHeading`, `PDEmpty`, `PDUndo` |
| Notifications | `PDPopup.Show` displays a `PDPopupContent` in a window that takes no focus. Choose Card, Capsule, Hairline or Island with `Look`. Set `Role` for the state colour, put custom content in Card’s `Body` and use `Clicked` for a card without action buttons. `PDPopupGroup.Show` collects rows in one block and `Add` adds a row to it. Hover pauses all timers. `PDPopup.Preview` shows a single preview until it closes, another replaces it, or a real notification arrives. Both `MakeContent` methods draw without a window. `Progress` adds a line about work that waits, runs or failed. `popup.Update` says something else in the same place; while the pointer is on it the change waits (`WhenFree` does that for any change). Buttons with a `Glyph` give up their words when the line is too short. `Place` moves one to the middle of the top, or hangs it from the screen's edge. With `Look = Own` the `Body` is the whole notification, drawn by the app; `Opened` tells it when the pointer came or left, `popup.Pinned` keeps it open. An open `PDPanelWindow` pushes the ones over the tray up. |
| Settings and other windows with pages | `PDWindow`, `PDSettings` with `PDPage`, `PDPane`, `PDGroup`, `PDLine` and its kin `PDToggle`, `PDPicker`, `PDStepper`, `PDSegments`, `PDPair`, `PDField`, `PDSecret`, `PDShortcut`; `PDBlock`, `PDNothing`, `PDSaveBar`; a plain `CheckBox` or `RadioButton` for a choice in a row or a table |
| Settings inputs | `PDRadios<T>` for one choice, `PDChecks` for columns of check boxes, `PDNumber` for a bounded integer, `PDDateTime` and `PDTime` for local date and time fields, `PDDays` for a week of toggles |
| A list in Settings | `PDList` with + and −, optional `addMenu`, and `PDListItem` with a sign, right-side words and a pill. `Said: true` uses the title's writing direction. `Set(items)` keeps the selected id and scroll position. With `moved`, drag or press Alt+Up or Alt+Down to move a row and save its zero-based index. With `menu`, right-click or press Menu or Shift+F10. With `opened`, double-click or press Enter or F2. `Control` puts a button or a drop-down at the right of a row, `RowHeight` makes rows higher, `End` holds buttons for the whole list beside + and −. See `list-accounts`, `list-controls` and `list-plain` in the gallery. |
| Usage, commands, logs and long fields | `PDUsageBar` beside the value in words, `PDCopyRow` with clipboard feedback, `PDTable` with fixed titles and Ctrl+C, `PDEditor` with optional count and preview |
| Sheets | `PDSetupSheet` in a `PDWindow`; `PDWindow.Ask` for "Are you sure?" |
| Buttons and menus | `PDButton` (a tooltip is not optional), `PDMenu` |
| Pictures | `PDPicture.Save`: draws any screen to a PNG without a window, also over ssh and in CI |

A list whose rows open, under a header that shrinks:

```csharp
rows.Set(items.Select(i => new PDRow(sign, i.Title, when: i.Age, hover: open) { Key = i.Id, Details = () => new PDDetails(i.Step, buttons: […], facts: […]), Launch = () => Open(i), Menu = … }));
var body = new PDPanelList(rows) { Header = new PDHeader(…), Bar = chips };   // set Header again for new words; rows.Selected has the chosen keys
rows.Focus();                                                                // when the panel opened
```

What differs from the Mac: 14 pt words and 32 pt controls as in Windows 11, the title bar and its buttons are Windows', the panel stands at the lower right over the tray, the page is a rounded sheet beside the sidebar.

## Change it

```
dotnet run --project windows/Gallery -- pictures            # on Windows; builds on macOS and Linux too
dotnet run --project windows/Gallery -- show panel-rows     # one sample in a window, to try it
```

A new or changed part needs a sample in `Gallery/Samples.cs`, and what a picture does not show a line in `Gallery/Checks.cs`: every drawing runs them. No app's names or words in here.
