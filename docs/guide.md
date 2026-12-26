# Guide

One idea: **the user sees at a glance whether something needs them, and what to do about it.** Everything else steps back.

## Which part when

| You have | Use |
|---|---|
| A list in a menu-bar panel | `PDHeader`, chips if there is more than one list, `PDRow` on cards |
| Something that needs the user | `PDRow` `.roomy`; `.dense` in lists over 12 items (`pdDenseAbove`) |
| The first of them | the same row with `step:` ("Review it"). It has the panel's one filled button |
| Things that need nothing | folded into one `PDFold` line; opened, `.slim` rows |
| The one useful action on an item | `PDAction`: small on a closed card, filled on an open one |
| Something already going on | the action's `state` ("Starts at 14:30"), in the button's place |
| More about an item | `PDDetails` in the same card: next step, buttons, then facts. No second window |
| A problem | `PDBanner`: what is wrong and the button that fixes it |
| Nothing to show | `PDEmpty`; `PDLoading` only for the very first load |
| News while the user works elsewhere | `PDNoticeView` in `.island`. `.hairline` and `.capsule` are the user's choice in Settings |
| Two or more notifications at once | one `.group` block, never a stack |

Not for: a plain menu of commands (keep the system menu), Settings and other full windows (keep the system's own controls), dense keyboard-first lists.

## What the colours mean

A colour says **whose turn it is**. Warm needs the user, cool does not. The icon says what kind of thing it is. Always add a word: colour alone says nothing to some users.

| Role | Meaning | Examples |
|---|---|---|
| `.fix` coral | Broken or sent back; only the user can fix it | failed, signed out, rejected |
| `.turn` amber | The user's move | answer, decide, a reminder that is due |
| `.ready` mint | Done but for one last click | send it, pay it, pick it up |
| `.waiting` periwinkle | Someone or something else's move | scheduled, waiting for a reply |
| `.quiet` slate | Nothing to do | muted, read, idle |
| `.done` lavender | Over | delivered, closed |
| `.news` blue | Something happened, it asks for nothing | a new message, a finished job, a first start |

Many apps need only three or four of them. Do not invent a use for the rest. `.news` and `.waiting` have the same circle: in one header, count only one of them.

## The sentence

The header says one sentence. Use `PDSentence.needsYou(needs, of: open)`, so all apps count the same way:

- "3 of 9 need you", "1 of 9 needs you", "Nothing needs you", "Nothing open"
- Before the first load: "Getting your messages". Without an account: "Welcome!"
- Old or partial data is never a plain all-clear: "Clear, but not all loaded"

The number is the same one the menu-bar icon shows and the first list holds.

Other words: plain and short, sentence case, full words. Say what happened and to whom ("Sam asked you a question"), not a type ("New message event"). A button says what it does ("Pay Invoice"), its tooltip adds how and the shortcut ("Open in the browser (↩)"). An error says what is wrong and what to do; it does not apologise.

## Do

- One filled button in a panel or notification: the next step.
- Say a thing once. A pill that says "Overdue" needs no line that says it again.
- Put a tooltip on every button. `pdButton` asks for one.
- Keep the main action visible on a closed card and a closed notification.
- Open details in place, one short slide, none with Reduce Motion (`PDMotion.open`).
- Give VoiceOver the whole row in one sentence (`PDRowContent.spoken`) when the parts do not read well in order.

## Don't

- Colour something because it looks nice. No role fits? It is `.quiet`.
- Use the accent for a state, or a role's colour for a link.
- Add badges, borders or shadows to a part. Need something new? See below.
- Put more than five counts in the ring.
- Move things under the pointer. New rows wait until it leaves.
- Use `.help` for tooltips in a panel or notification: the system shows none in a window that is not key. Use `.pdTip`.

## What an app may change

| | |
|---|---|
| **May change** | one accent (`PDAccent`: links, the filled button, the selection, the "new" dot), the app's icon, its name, its own words and icons, which roles it uses |
| **Never** | what a role means and its colours, backgrounds and text colours, type, spacing, corners, motion, the shape of a part, the few words the parts add themselves |

So every app is known by its icon, name and accent, and a user who knows one app knows them all. Test the accent in one line:

```swift
XCTAssertEqual(PDTheme(accent: myAccent).contrastProblems(), [])
```

## A new part

It goes in when a second app needs it, not before. Until then it lives in the app, built from the tokens (`PDTheme`, `PDType`, `PDSpace`, `PDRadius`). A new part needs a sample in the gallery, so it is drawn and tested in light and dark.
