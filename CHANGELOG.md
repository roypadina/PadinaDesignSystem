# Changelog

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). What counts as breaking is in the [README](README.md#versions).

## [Unreleased]

### Added
- Windows: notification history with search, missed notifications, a timeline and current actions for each alert, and a retention setting. Apps can also record their update alerts.
- Windows: `windows/PadinaKit`, the parts that Windows apps share besides the look. Signed updates that wait while the app works, a setup that brings the old version back when the new one does not start, a guide with What's New, bug reports, anonymous usage data with a switch, and the base under them. How to use it: [windows/KIT.md](windows/KIT.md). A sample app is in `windows/KitSample`. Nothing changes for Mac apps.
- Windows: the usage data switch with one short line for Welcome windows (`UsageSettings.WelcomeGroup`), and `UsageData.AwaitingWelcome`: nothing is sent while it is set.
- Windows: drag a notification to another place or screen, and drop it near its usual place to put it back. A notification can wait for room behind the others, and apps can offer Snooze for 15 minutes, 1 hour or 4 hours.
- Windows: a preview can keep a feed’s notification spot. Buttons in custom notification content and open group rows can open a menu that holds the notification.
- Windows: a pop-up for a new version, with a choice of when it appears, and a link to the ready update in the tray menu and Settings. The update window and the guide show the changes from missed versions.

### Fixed
- Windows: a notification can arrive during a preview drag, and a notice that waits for room stays clear of other notifications even after they move. Quick drags keep their drop and an open Capsule stays open during a drag.
- Windows: update notices wait until they can appear and close safely on quit. A new offer shown in the update window needs no separate notice. With daily checks off, automatic installation can verify the known offer, and any replacement waits for the user to install it.
- Windows: replaying an old What's New picture leaves unseen releases for the next summary.
- Windows: the app's icon has smooth edges in notifications and in the panel's ring.
- Windows: after a click on a page in the Settings sidebar the window no longer keeps the mouse. It could not be closed by a screen reader then.

## [0.2.0] - 2026-12-28

Breaking by the README's rule: pop-ups with long titles look different.

### Added
- Windows: the same look as a WPF library in `windows/`, with its own gallery. Nothing changes for Mac apps.

### Fixed
- Windows: the same for `PDPopup` and `PDPopupGroup`: two lines of title and text before a closed one cuts them, all of it open, and a row's arrow only when there is more.
- Pop-ups can be read in full: a closed row or Capsule wraps its title and the line under it to two lines, an opened row and every other pop-up say them whole (and the quote), and a row's chevron shows only when opening adds something.

## [0.1.9] - 2026-12-26

### Fixed
- Settings sidebar: a long group name stays at 11 pt or more (0.1.8 let it go to about 10) and wraps to a second line when it still does not fit.

Nothing else looks different.

## [0.1.8] - 2026-12-26

### Fixed
- Settings sidebar: a long group name under the open page shrinks a little instead of ending in "…".

Nothing else looks different.

## [0.1.7] - 2026-12-26

### Added
- `PDTheme.example(_:)`: the lighter example text `PDField` shows in an empty field, for the `prompt` of any other field (a multiline or monospaced one).

Nothing that was there looks different.

## [0.1.6] - 2026-12-26

### Added
- Settings windows in the same look: `PDSettings` with a sidebar of pages and the open page's groups (none for a single page), `PDSettingsWindow.make`, `PDPane`, `PDGroup`.
- A line for each kind of setting, with the system's own controls: `PDToggle`, `PDPicker`, `PDStepper`, `PDField`, `PDLine` and `PDBlock` for the rest; `PDCaption`, `PDProblem` and `PDNothing` for words, errors and empty lists; `.pdItems()`, `.pdItem()` and `PDAddRemove` for a list with + and −; `.pdField()`; `PDSaveBar`.
- `PDSetupSheet` and `PDSetupStep`: a sheet that sets something up, with numbered steps.
- The guide says how to move an app's Settings, and what macOS allows for larger text.

Nothing that was there looks different.

## [0.1.5] - 2026-12-26

### Added
- `PDNotice.copy`: set it and a click on a notification's code or quote copies that text.

Nothing that was there looks different.

## [0.1.4] - 2026-12-26

### Fixed
- VoiceOver says "Warning" before a problem's banner (`PDBanner` with the `.fix` role).
- A notification button's menu pressed by keyboard is the system's menu, with arrows, Return and Esc. A click still opens the drawn one.

Nothing that was there looks different.

## [0.1.3] - 2026-12-26

### Added
- `PDNoticeView(compact: true)` and `PDNoticeBlock(compact: true)`: lower notifications in all four styles, for an app that shows many. A closed Capsule is 56 points high instead of 82, a group row 58 instead of 72, and a group has a footer only for "+N more". Off unless an app asks for it.

Nothing that was there looks different.

## [0.1.2] - 2026-12-26

### Added
- `PDNoticeAction.disabled`: a notification's button that cannot be used right now, dimmed.
- `PDNotice.close` on a lone notification and on the group block: its own words and tooltip for the ✕ and "Close All", for an app where closing does more than close ("Dismiss Reminder"). A group row's ✕ says its own title to VoiceOver too.

Nothing that was there looks different.

## [0.1.1] - 2026-12-26

### Added
- **Parts for an app's window**: `PDListRow` (an item in a window's list or on a card, with buttons that are always there), `.pdListSelection()` (the selected row of a `List`), `PDSection` (a titled card), `PDSheet` (a sheet's layout) and `PDDone` (one line that says something worked).
- `PDIcon.letters("S")`: initials in a circle or a tile, for people and agents.
- `PDFloats.system`: the system's own tooltips and menus, for an ordinary window, a sheet or a popover.
- `PDBanner(lines: nil)`: a long warning in full, where there is room.
- `PDRow(expands: false)`: for a row whose click opens a window, so VoiceOver does not call it collapsed.

Nothing that was there looks different.

## [0.1.0] - 2026-12-26

The first version.

### Added
- **Tokens**: colours by whose turn it is (`PDRole`, `PDTheme`) and three marks for what an item is (`PDMark`) for light, dark and Increase Contrast, one accent an app may set (`PDAccent`) with a contrast check, type, spacing, corners, and motion that respects Reduce Motion.
- **Panel parts**: header with ring and sentence, filter chips, banner, section heading, card, status circle, kind tile, pill, buttons, row in three sizes with its action, Dismiss and open details, Undo line, folded line, empty, loading and error states.
- **Notifications**: Island, Hairline and Capsule, and one block for several at once.
- **Tooltips and menus** (`PDFloatPanels`) that work in windows that are never key.
- **Gallery**: `swift run Gallery <folder>` draws every part in light and dark with made-up data.
- `Scripts/build-module.sh` for apps built with plain `swiftc`.

[Unreleased]: https://github.com/roypadina/PadinaDesignSystem/compare/0.1.3...HEAD
[0.1.3]: https://github.com/roypadina/PadinaDesignSystem/compare/0.1.2...0.1.3
[0.1.2]: https://github.com/roypadina/PadinaDesignSystem/compare/0.1.1...0.1.2
[0.1.1]: https://github.com/roypadina/PadinaDesignSystem/compare/0.1.0...0.1.1
[0.1.0]: https://github.com/roypadina/PadinaDesignSystem/releases/tag/0.1.0
