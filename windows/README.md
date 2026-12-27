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
| A main window | `PDWindow` with a `PDWindowBar`: ring, sentence and chips in the title bar's row |
| Panels | `PDTray`, `PDPanelWindow`, `PDHeader`, `PDPanelList` (the header shrinks as the list scrolls), `PDRing`, `PDChip`, `PDBanner`, `PDHeading`, `PDEmpty`, `PDUndo` |
| Notifications | `PDPopup.Show` with a `PDPopupContent`: a small window that takes no focus, `PDPopup.MakeContent` for pictures |
| Settings and other windows with pages | `PDWindow`, `PDSettings` with `PDPage`, `PDPane`, `PDGroup`, `PDLine` and its kin `PDToggle`, `PDPicker`, `PDStepper`, `PDSegments`, `PDPair`, `PDField`, `PDSecret`, `PDShortcut`; `PDBlock`, `PDNothing`, `PDList`, `PDSaveBar`; a plain `CheckBox` or `RadioButton` for a choice in a row or a table |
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
