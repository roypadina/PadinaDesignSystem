# PadinaDesignSystem

The shared look of a family of small macOS menu-bar apps: a panel that opens with one sentence, cards coloured by whose turn it is, and notifications to match. SwiftUI, macOS 14 and later, light and dark, no dependencies.

<p>
  <img src="docs/pictures/panel-light.png" width="380" alt="A panel in light mode: a ring around the app's icon, the sentence 3 of 9 need you, filter chips, three cards and two folded lines">
  <img src="docs/pictures/panel-dark.png" width="380" alt="The same panel in dark mode">
</p>

It is small on purpose. A part is here only when more than one app uses it; what an app says (titles, icons, buttons) comes from the app. The parts add a few words of their own, such as "First:", "Close All" and "Refresh". They are in English and cannot be changed yet.

- [Guide](docs/guide.md): which part when, what the colours mean, how to word things, do and don't. One page.
- [AGENTS.md](AGENTS.md): steps for a coding agent that applies it to an app.
- [Changelog](CHANGELOG.md)

## Add it

**Swift package.** Pin the exact version: a new version may change how your app looks, so you choose when.

```swift
dependencies: [
    .package(url: "https://github.com/roypadina/PadinaDesignSystem", exact: "0.1.7")
],
targets: [
    .executableTarget(name: "MyApp", dependencies: ["PadinaDesignSystem"])
]
```

**Xcode project.** File › Add Package Dependencies…, paste the address, choose Exact Version.

**Plain `swiftc` build script.** It fetches once, checks the commit, and then needs no network:

```bash
PDS=build/PadinaDesignSystem PDS_COMMIT=<full commit id of the tag>
[ -d "$PDS" ] || git clone -q --depth 1 --branch 0.1.7 https://github.com/roypadina/PadinaDesignSystem "$PDS"
[ "$(git -C "$PDS" rev-parse HEAD)" = "$PDS_COMMIT" ] || { echo "PadinaDesignSystem is not the pinned commit" >&2; exit 1; }
"$PDS/Scripts/build-module.sh" build/pds arm64-apple-macos14
swiftc … -I build/pds -L build/pds -lPadinaDesignSystem
```

## Use it

```swift
import PadinaDesignSystem

var row = PDRowContent("Can you bring the blue folder tomorrow?", role: .turn, kind: PDKind("Message", icon: "bubble.left"))
row.place = "Sam Rivers"
row.age = "5m"
row.pills = [PDPill("Waiting for your answer", symbol: "arrowshape.turn.up.left", role: .turn)]

PDRow(row, action: PDAction("Reply", symbol: "arrowshape.turn.up.left.fill", tip: "Write an answer to Sam") { reply() })
    .pdCard()
```

[`Sources/Gallery/Samples.swift`](Sources/Gallery/Samples.swift) uses every part with made-up data, a whole panel included. Copy from there.

An app may set one accent colour, its icon and its name. Nothing else ([why](docs/guide.md#what-an-app-may-change)):

```swift
ContentView().environment(\.pdTheme, PDTheme(accent: PDAccent(light: 0x1F6B4F, dark: 0x9FE3C4)))
```

### Windows

The parts draw views; the app owns the windows. Tooltips and menus need a `PDFloatPanels` for each window, or nothing appears. Keep it as long as the window:

```swift
let floats = PDFloatPanels()   // with your own accent: PDFloatPanels(theme: myTheme)

// A panel under the menu-bar icon
let host = NSHostingView(rootView: MyPanel().environment(\.pdFloats, floats.floats))
panel.contentView = host
floats.attach(panel)
// each time before it closes: floats.detach(panel)
```

An ordinary window, a sheet or a popover is key when it is used, so the system's own tooltips work: `.environment(\.pdFloats, .system)`, and no `PDFloatPanels`.

A Settings window: `PDSettingsWindow.make(root)` around a `PDSettings` with your pages ([how to move an app's Settings](docs/guide.md#how-to-move-an-apps-settings)).

A notification sits in a window that never takes the keyboard:

```swift
let style = PDNoticeStyle.island, screen = NSScreen.main!.visibleFrame
let size = CGSize(width: style.windowSize.width, height: min(style.windowSize.height, screen.height - 24))
let window = NSPanel(contentRect: NSRect(x: screen.maxX - size.width + 12, y: screen.maxY - size.height - 12, width: size.width, height: size.height),
                     styleMask: [.nonactivatingPanel, .borderless], backing: .buffered, defer: false)
window.isReleasedWhenClosed = false
window.level = .statusBar
window.hidesOnDeactivate = false
window.backgroundColor = .clear
window.isOpaque = false
window.hasShadow = false       // the card draws its own

let view = PDNoticeView(notice, style: style, onDismiss: { close() }, onHover: { overCard = $0 })
let host = PDFirstMouseHostingView(rootView: view.environment(\.pdFloats, floats.floats))
host.sizingOptions = []        // the window keeps its size, the card opens inside it
window.contentView = host
window.orderFrontRegardless()
floats.attach(window) { overMenu = $0 }
AccessibilityNotification.Announcement(notice.spoken).post()   // VoiceOver does not notice such a window by itself
```

Hide it by a timer that waits while `overCard` or `overMenu` is true, then `floats.detach(window)` and `window.close()`. For `.group`, pass a `PDNoticeBlock` and set its `room` to `size.height - style.inset`: on a low screen it then shows fewer rows. Which notifications come, when, and how long they stay is up to the app.

## Parts

| | |
|---|---|
| **Header** `PDHeader`, `PDRing`, `PDStatus` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/header-dark.png"><img src="docs/pictures/header-light.png" width="380" alt="Header"></picture> |
| **Chips** `PDChip` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/chips-dark.png"><img src="docs/pictures/chips-light.png" width="380" alt="Filter chips"></picture> |
| **Rows** `PDRow`, `PDAction`, `PDOpen`, `.pdCard()` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/rows-dark.png"><img src="docs/pictures/rows-light.png" width="380" alt="Two rows, the first with its next step"></picture> |
| **Kinds** `PDKind`, `PDMark`, `PDTile` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/kinds-dark.png"><img src="docs/pictures/kinds-light.png" width="380" alt="A job, an invoice and a message, each with its own tile and coloured word, the reason in a filled pill"></picture> |
| **Dismiss** `PDDismiss`, `PDUndo` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/undo-dark.png"><img src="docs/pictures/undo-light.png" width="380" alt="Dismissed: Invoice from the print shop is overdue, with an Undo button"></picture> |
| **Open row** `PDDetails`, `PDFact` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/row-open-dark.png"><img src="docs/pictures/row-open-light.png" width="380" alt="An open row with its buttons and facts"></picture> |
| **Folded line** `PDFold`, `PDHairline` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/fold-dark.png"><img src="docs/pictures/fold-light.png" width="380" alt="A folded and an open group"></picture> |
| **Pills and circles** `PDPill`, `PDCircle` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/pills-dark.png"><img src="docs/pictures/pills-light.png" width="380" alt="Pills and circles in every role"></picture> |
| **Buttons** `.pdButton(_:tip:)` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/buttons-dark.png"><img src="docs/pictures/buttons-light.png" width="380" alt="Filled, tinted, quiet and small buttons"></picture> |
| **A window's rows** `PDListRow`, `.pdListSelection()` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/list-card-dark.png"><img src="docs/pictures/list-card-light.png" width="380" alt="Two people on cards, each with its buttons"></picture> |
| **Titled card, sheet** `PDSection`, `PDSheet`, `PDDone` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/sheet-dark.png"><img src="docs/pictures/sheet-light.png" width="380" alt="A sheet with a title, a field, a line that says Copied, and two buttons"></picture> |
| **Settings window** `PDSettings`, `PDSettingsPage`, `PDSettingsWindow`, `PDPane`, `PDGroup` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/settings-dark.png"><img src="docs/pictures/settings-light.png" width="380" alt="A Settings window: a sidebar with five pages, the open one's groups under it, and the page with switches, a pop-up, numbers and fields"></picture> |
| **Settings, line by line** `PDToggle`, `PDPicker`, `PDStepper`, `PDField`, `PDLine`, `PDBlock`, `PDCaption`, `PDProblem`, `PDNothing` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/settings-states-dark.png"><img src="docs/pictures/settings-states-light.png" width="380" alt="A key the shop did not accept, an empty list with a button, a disabled group, and Saved in the Keychain"></picture> |
| **A list and an editor** `.pdItems()`, `.pdItem()`, `PDAddRemove`, `PDSaveBar` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/settings-three-columns-dark.png"><img src="docs/pictures/settings-three-columns-light.png" width="380" alt="Three columns: the pages, a list of topics with plus and minus, and the chosen topic's settings with Revert and Save"></picture> |
| **Set something up** `PDSetupSheet`, `PDSetupStep` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/setup-sheet-dark.png"><img src="docs/pictures/setup-sheet-light.png" width="380" alt="A sheet with two numbered steps, the first done, a problem under the second"></picture> |
| **Empty, loading, error** `PDEmpty`, `PDLoading`, `PDBanner` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/error-dark.png"><img src="docs/pictures/error-light.png" width="380" alt="A problem in words over an empty state"></picture> |
| **Notifications** `PDNoticeView`: Island (the default), Hairline, Capsule | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/notice-island-dark.png"><img src="docs/pictures/notice-island-light.png" width="400" alt="Island"></picture> <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/notice-capsule-dark.png"><img src="docs/pictures/notice-capsule-light.png" width="400" alt="Capsule, closed"></picture> |
| **Several at once** `.group`, `PDNoticeBlock` | <picture><source media="(prefers-color-scheme: dark)" srcset="docs/pictures/notice-group-dark.png"><img src="docs/pictures/notice-group-light.png" width="400" alt="Three updates in one block"></picture> |

Also: colours `PDTheme`, `PDRole`; type `PDType`; spacing `PDSpace`; corners `PDRadius`; motion `PDMotion`; tooltips `.pdTip()` and `PDFloatPanels`; menus `PDMenuButton`; `PDContrast` to check a colour.

The pictures here follow your light or dark mode. See every part in every state, light and dark, with one command; it draws offscreen, no window opens:

```bash
swift run Gallery build/gallery
```

## Windows

The same look for WPF apps: [windows/](windows/README.md).

Use the [twin check](docs/twin.md) to track changes between a Mac app and its Windows twin.

## Versions

Apps pin an exact version. A release counts as **breaking** when an app has to change its code, or when any part looks different: another colour, size, spacing or wording. Before 1.0 a breaking release raises the middle number (0.1 to 0.2) and any other release the last one (0.1.0 to 0.1.1). The changelog says what to look at.

## Test

```bash
swift test
```

The tests check text contrast (4.5:1, and 7:1 with Increase Contrast), colours for colour-blind eyes, sizes, and that every button has words and a hint for VoiceOver.

## License

[MIT](LICENSE)
