# Guide

One idea: **the user sees at a glance whether something needs them, and what to do about it.** Everything else steps back.

## Which part when

| You have | Use |
|---|---|
| A list in a menu-bar panel | `PDHeader`, chips if there is more than one list, `PDRow` on cards |
| A list or detail pane in a window | `PDListRow` in a system `List` (or on cards), `PDSection` for each part of the detail; the title bar, sidebar and toolbar stay the system's |
| A sheet that asks one thing, a small window with a field | `PDSheet` around the system's own fields; "Are you sure?" stays the system's dialog |
| Something worked ("Copied") | `PDDone`, one line that goes by itself |
| Two or more kinds of item in one list | `PDKind` with a `mark`: its own tile, and its word first under the title |
| Something that needs the user | `PDRow` `.roomy`; `.dense` in lists over 12 items (`pdDenseAbove`) |
| The first of them | the same row with `step:` ("Review it"). It has the panel's one filled button |
| Things that need nothing | folded into one `PDFold` line; opened, `.slim` rows |
| The one useful action on an item | `PDAction`: small on a closed card, filled on an open one |
| Something the user is done with | `PDDismiss` on the card, then `PDUndo` for ten seconds |
| Something already going on | the action's `state` ("Starts at 14:30"), in the button's place |
| More about an item | `PDDetails` in the same card: next step, buttons, then facts. No second window |
| A problem | `PDBanner`: what is wrong and the button that fixes it |
| Nothing to show | `PDEmpty`; `PDLoading` only for the very first load |
| News while the user works elsewhere | `PDNoticeView` in `.island`. `.hairline` and `.capsule` are the user's choice in Settings |
| Two or more notifications at once | one `.group` block, never a stack |
| Notifications that come often, or an app whose own were small | the same styles with `compact: true` |
| A Settings or configuration window | `PDSettings` in a window from `PDSettingsWindow.make`; see [Settings](#settings) |
| A sheet that sets something up, or an editor with many settings | `PDSetupSheet`, with `PDSetupStep` when there is an order |

Not for: a plain menu of commands (keep the system menu), dense keyboard-first lists.

## What the colours mean

Two questions, two places. The **pill** says why an item needs the user, in the colour of whose turn it is: warm needs the user, cool does not. The **tile** says what the item is. No colour is in both lists. Always add an icon and a word: colour alone says nothing to some users.

### Whose turn it is: `PDRole`

The ring, the legend and the pills. The first pill of an item that needs the user is filled; every other pill is pale.

| Role | Meaning | Examples |
|---|---|---|
| `.fix` coral | Broken or sent back; only the user can fix it | failed, signed out, rejected |
| `.turn` amber | The user's move | answer, decide, a reminder that is due |
| `.ready` mint | Done but for one last click | send it, pay it, pick it up |
| `.waiting` periwinkle | Someone or something else's move | scheduled, waiting for a reply |
| `.quiet` slate | Nothing to do | muted, read, idle |
| `.done` lavender | Over | delivered, closed |
| `.news` blue | Something happened, it asks for nothing | a new message, a finished job, a first start |

### What it is: `PDMark`

| Mark | Colour and shape | For |
|---|---|---|
| `.circle` | Navy circle (pale in dark mode) | the most common kind |
| `.square` | Pink rounded square | a second kind |
| `.bubble` | Teal speech bubble | something people talk in |

Only for a list that mixes kinds. With one kind there is nothing to tell apart: leave `mark` out and the item keeps a circle in its role's colour. More than three kinds? Mark the three that matter; the rest keep the role's circle.

### Rules for both

Many apps need only three or four roles. Do not invent a use for the rest. `.news` and `.waiting` have the same circle: in one header, count only one of them.

## The sentence

The header says one sentence. Use `PDSentence.needsYou(needs, of: open)`, so all apps count the same way:

- "3 of 9 need you", "1 of 9 needs you", "Nothing needs you", "Nothing open"
- Before the first load: "Getting your messages". Without an account: "Welcome!"
- Old or partial data is never a plain all-clear: "Clear, but not all loaded"

The number is the same one the menu-bar icon shows and the first list holds.

Other words: plain and short, sentence case, full words. Say what happened and to whom ("Sam asked you a question"), not a type ("New message event"). A button says what it does ("Pay Invoice"), its tooltip adds how and the shortcut ("Open in the browser (↩)"). An error says what is wrong and what to do; it does not apologise.

## Do

- One filled button in a panel or notification: the next step.
- Let a dismissed item come back by itself when something new happens on it, and say so in the tooltip. ✕ on a notification closes only the notification.
- Say a thing once. A pill that says "Overdue" needs no line that says it again.
- Put a tooltip on every button. `pdButton` asks for one.
- Keep the main action visible on a closed card and a closed notification.
- Open details in place, one short slide, none with Reduce Motion (`PDMotion.open`).
- Give VoiceOver the whole row in one sentence (`PDRowContent.spoken`) when the parts do not read well in order.

## Don't

- Give a mark's colour to a state, or a role's to a kind.
- Colour something because it looks nice. No role fits? It is `.quiet`.
- Use the accent for a state, or a role's colour for a link.
- Add badges, borders or shadows to a part. Need something new? See below.
- Put more than five counts in the ring.
- Move things under the pointer. New rows wait until it leaves.
- Use `.help` for tooltips in a panel or notification: the system shows none in a window that is not key. Use `.pdTip`. In a window set `.environment(\.pdFloats, .system)`, and `.pdTip` is the system's tooltip there.

## Settings

Settings windows belong to the same family as the panel: its colours, cards and type around **the system's own** switches, pop-ups, steppers and fields. Never draw a control yourself: the system's bring the keyboard, VoiceOver and the user's own settings with them.

| Pages | What the window shows |
|---|---|
| Two or more | A sidebar with the pages. Under the open page its groups, when it has three or more with a title: a click or the arrow keys go there |
| One | No sidebar: the page's name in the title bar, at the width it needs (about 520) |
| With a list and an editor side by side | The sidebar, the list, the editor: three columns in a window about 940 wide, for all pages. The list is 200 wide, the editor ends in a `PDSaveBar`. Copy the `settings-three-columns` sample |

A page is a `PDPane` with `PDGroup`s; a page whose table fills the height is a `PDPane(scrolls: false)`. All pages share one window size, so nothing jumps. Two pages do get the sidebar: the place to look is the same in every app.

| The setting | The line |
|---|---|
| On or off | `PDToggle` |
| One of several | `PDPicker`; `radio: true` for up to three short ones |
| A number | `PDStepper`, with the value as people say it: "80%", "9 pt" |
| Words, a key | `PDField`; `secret: true` for a key; its button ("Connect") goes in the field's `button` |
| A value, a button, a slider, a colour, a shortcut, several controls | `PDLine` with the system's controls in it |
| Checkboxes, a preview, a lone button | `PDBlock` |
| A text editor | a `TextEditor` with `.pdField(height: 90)`, in a `PDBlock` |
| A multiline or monospaced field | a `TextField` with `.pdField(height:)` in a `PDLine`; `theme.example(…)` as its `prompt` |
| An item in a list ("Rule", "Folder") with its buttons | `PDLine(…, strong: true)`; the button that adds one is the group's `trailing` |
| A list to select in, with + and − | a system `List` with `.pdItems(count:)`, `.pdItem(selected:)` on its rows, `PDAddRemove` under it ("Edit…" and an Undo go in its `more`) |

- **Words.** The group's `caption` explains; it stands above the settings and folds after two lines. A line's own `caption` is a few words. Say in the caption why a disabled group is disabled.
- **Short settings** stand two in a row: `PDGroup(columns: 2)`.
- **States.** Wrong: `problem:` on the line it is about. Working or not: a `PDPill` with a word. Nothing yet: `PDNothing`, with a symbol and a button when the user should add something. Saved: nothing, a change is saved at once; `PDDone` only where a button saved it.
- **Buttons** in a line are `.pdButton(small: true, tip:)`. The one filled button of a sheet is its last.
- **Sheets.** `PDSetupSheet` sets something up or edits many settings; give a long one a height and `scrolls: true`, so its title and buttons stay. `PDSheet` asks one thing. "Are you sure?" stays the system's dialog.

### How to move an app's Settings

Same settings, words, order and defaults: a new look, not a reorganisation.

1. **List** every tab, sheet and small window (Welcome and About too), and render each one as it is. Dump all stored values.
2. **The window.** Replace the tab controller by one view and keep the function the rest of the app calls to open it:
   ```swift
   struct SettingsRoot: View {
       @AppStorage("settingsTab") private var page = "General"      // the key the app already uses
       var body: some View {
           PDSettings([PDSettingsPage("General", symbol: "gearshape") { GeneralPane() }, …], selection: $page)
       }
   }
   window = PDSettingsWindow.make(SettingsRoot(), autosave: "SettingsWindow")
   ```
   To open a page from elsewhere, write its title to that key first. Your own accent: `.environment(\.pdTheme, …)` on the root.
3. **Each tab:** `Form` becomes `PDPane`, `Section` becomes `PDGroup` (its footer is the `caption`), each row the line from the table. Keep every binding as it is. No `formStyle`, no `Divider`, no own background.
4. **Code that waited for the window to close** (a key saved then) looked for the old tab controller: use `onDisappear` and `NSWindow.willCloseNotification` with your own window.
5. **Sheets** become `PDSetupSheet` or stay `PDSheet`; keep each button's key (`.keyboardShortcut(.defaultAction)`, `.cancelAction`).
6. **Selectable text, context menus, drag to reorder, double-click, tooltips:** check that each one is still there.
7. **Compare:** pictures before and after, light and dark. Then use every control in both versions and compare the stored values: the same keys must change to the same values. That runs offscreen: host each page in a window that is never shown, and never use a menu of actions there, its items open dialogs on the screen.
8. **Delete** the old tab controller, footer styles and heights.

### Larger text

macOS has no setting that makes other apps' text larger: Apple's Text Size setting is followed by some of Apple's own apps only, and `dynamicTypeSize` changes nothing on the Mac (tried with the macOS 27 SDK). So the sizes here are fixed, nothing under 11 pt. What the parts do when words need more room, a long name or another language: the control moves under the name, and nothing is cut off. If macOS gives apps a way, it goes into `PDType` and every app gets it.

## What an app may change

| | |
|---|---|
| **May change** | one accent (`PDAccent`: links, the filled button, the selection, the "new" dot), the app's icon, its name, its own words and icons, which roles it uses, which kind has which mark |
| **Never** | what a role or a mark means and its colours, backgrounds and text colours, type, spacing, corners, motion, the shape of a part, the few words the parts add themselves |

So every app is known by its icon, name and accent, and a user who knows one app knows them all. Test the accent in one line:

```swift
XCTAssertEqual(PDTheme(accent: myAccent).contrastProblems(), [])
```

## A new part

It goes in when a second app needs it, not before. Until then it lives in the app, built from the tokens (`PDTheme`, `PDType`, `PDSpace`, `PDRadius`). A new part needs a sample in the gallery, so it is drawn and tested in light and dark.
