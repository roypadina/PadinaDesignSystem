# Changelog

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). What counts as breaking is in the [README](README.md#versions).

## [Unreleased]

## [0.1.0] - 2026-12-26

The first version.

### Added
- **Tokens**: colours by whose turn it is (`PDRole`, `PDTheme`) and three marks for what an item is (`PDMark`) for light, dark and Increase Contrast, one accent an app may set (`PDAccent`) with a contrast check, type, spacing, corners, and motion that respects Reduce Motion.
- **Panel parts**: header with ring and sentence, filter chips, banner, section heading, card, status circle, kind tile, pill, buttons, row in three sizes with its action, Dismiss and open details, Undo line, folded line, empty, loading and error states.
- **Notifications**: Island, Hairline and Capsule, and one block for several at once.
- **Tooltips and menus** (`PDFloatPanels`) that work in windows that are never key.
- **Gallery**: `swift run Gallery <folder>` draws every part in light and dark with made-up data.
- `Scripts/build-module.sh` for apps built with plain `swiftc`.

[Unreleased]: https://github.com/roypadina/PadinaDesignSystem/compare/0.1.0...HEAD
[0.1.0]: https://github.com/roypadina/PadinaDesignSystem/releases/tag/0.1.0
