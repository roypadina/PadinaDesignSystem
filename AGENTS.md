# For coding agents

Read [docs/guide.md](docs/guide.md) first: it is one page and it decides most questions.

## Apply it to an app

1. **Look first.** Render or screenshot the app's panel and notifications as they are, light and dark, with made-up data. Keep these pictures.
2. **Map, before any code.** For each kind of item write one line: role, icon and mark, what the row says, its one action, whether it can be dismissed. If the app has no "needs you", say so and stop: a restyle will not help.
3. **Add the package** at an exact version (README, "Add it"). Commit `Package.resolved`. Run the app's release script once in a copy: it must still work.
4. **Accent.** Keep the app's own colour as `PDAccent`, or leave the default. Add the one-line contrast test.
5. **Replace view by view**: header, list, details, states, notifications. Data, storage, network and what can be set stay as they are; the Settings window has its own list in the guide ("How to move an app's Settings"). Give each window its `PDFloatPanels` (README, "Windows"), or there are no tooltips and menus.
6. **Delete** the app's old theme, pop-up and button code that nothing uses now.
7. **Compare**: the same pictures again. Check light, dark, long names, right-to-left text, one item, sixty items, none, offline, first load. Then VoiceOver labels and keyboard.
8. **Show before and after** to the app's owner. Do not merge a new look nobody has seen.

## Rules

- Never copy a part's code into an app, and never restyle a part from outside. Something missing goes into this package only when a second app needs it.
- No app's types, words or names in this package. Samples use made-up people and things.
- Never judge a colour by eye: `PDContrast.ratio`, `PDTheme.contrastProblems()`.
- Nothing may appear on the user's screen while you work: the gallery and the tests draw offscreen.

## Change this package

```bash
swift build && swift test
swift run Gallery build/gallery    # then look at the pictures you changed
swift run Gallery docs/pictures panel header chips kinds undo rows row-open fold pills buttons error list-card sheet settings settings-states settings-three-columns setup-sheet notice-island notice-capsule notice-group    # the README's
```

- Where things are: `Tokens.swift` (colours, type, sizes, motion), `Basics.swift` (circle, kind tile, pill, buttons, ring), `Panel.swift` (header, chips, states), `Row.swift` (rows, details, Dismiss, Undo, fold), `Window.swift` (parts for an app's window), `Settings.swift` (Settings windows, their lines and sheets), `Tips.swift` (tooltips, menus), `Notices/` (notifications), `Sources/Gallery/Samples.swift` and `SettingsSamples.swift` (every part in use).
- A new or changed part needs a sample in the gallery and a line in `CHANGELOG.md`. A changed look is breaking (README, "Versions").
- No dependencies, no resource files, nothing newer than macOS 14 without `#available`: apps built with plain `swiftc` use it too.
- Tests that read what VoiceOver gets are in `VoiceOverTests.swift`; hover cannot be tested offscreen.
- `windows/` is the WPF twin: its rules are in `windows/README.md`. A colour that changes here changes in `windows/PadinaDesign/Look.cs` too.
