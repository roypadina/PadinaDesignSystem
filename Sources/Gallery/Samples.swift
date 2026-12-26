import AppKit
import PadinaDesignSystem
import SwiftUI

/// Every part with made-up data. The gallery draws them; the tests read the same ones for their labels.
@MainActor struct Sample {
    let name: String, size: CGSize, view: AnyView
    /// The bare desktop behind a notification.
    var desktop = false
    /// In the window that is in front: switches and pop-ups in their colours.
    var front = false

    init(_ name: String, _ width: CGFloat, _ height: CGFloat, desktop: Bool = false, front: Bool = false, @ViewBuilder _ view: () -> some View) {
        (self.name, size, self.desktop, self.front, self.view) = (name, CGSize(width: width, height: height), desktop, front, AnyView(view()))
    }

    static var all: [Sample] { parts + window + settings + notices }

    // MARK: Panel parts

    static var parts: [Sample] {
        [
            Sample("panel", 430, 640) { Panel() },
            Sample("panel-accent", 430, 640) { Panel().environment(\.pdTheme, PDTheme(accent: green)) },
            Sample("colours", 560, 368) { Colours() },
            Sample("type", 560, 285) { Types() },
            Sample("header", 430, 118) { header() },
            Sample("header-calm", 430, 118) {
                PDHeader("Nothing needs you", counts: [PDCount(.waiting, 5), PDCount(.quiet, 2)], status: PDStatus("just now"), refresh: {}) { appName } more: { more }
            },
            Sample("header-offline", 430, 118) {
                PDHeader("3 of 9 need you", counts: counts, tip: "1 to fix · 2 to answer", status: PDStatus("Offline · from 8 min ago", problem: true), refresh: {}) { appName } more: { more }
            },
            Sample("header-small", 430, 48) { header(PDScroll(offset: 100)) },
            Sample("chips", 430, 45) { chips.padding(9) },
            Sample("banner", 430, 60) { PDBanner("Work: signed out") { Button("Sign In…") {}.pdButton(tip: "Sign in again, in Settings") }.padding(13) },
            Sample("pills", 560, 150) { Pills() },
            Sample("buttons", 560, 70) { Buttons() },
            Sample("kinds", 560, 160) { Kinds() },
            Sample("undo", 430, 42) { PDUndo("Dismissed: Invoice from the print shop is overdue", tip: "Back when something new happens on it") {}.padding(.horizontal, PDSpace.edge).padding(.vertical, 8) },
            Sample("rows", 430, 300) {
                VStack(alignment: .leading, spacing: PDSpace.gap) {
                    PDHeading("Your turn", count: 2)
                    PDRow(invoice, step: "Pay it, or ask for a new date", action: pay, open: open, dismiss: dismiss) {}.pdCard()
                    PDRow(message, open: open, dismiss: noAnswer) {}.pdCard().pdSelected(true)
                }
                .padding(PDSpace.card)
            },
            Sample("rows-ended", 430, 252) {
                VStack(spacing: PDSpace.gap) {
                    PDRow(message, step: "See if Sam needs more", action: sent, open: open) {}.pdCard()
                    PDRow(message, action: sent, open: open, dismiss: dismiss) {}.pdCard()
                }
                .padding(PDSpace.card)
            },
            Sample("rows-dense", 430, 152) {
                VStack(spacing: PDSpace.gap) {
                    PDRow(message, size: .dense, action: reply, open: open, dismiss: dismiss) {}.pdCard()
                    PDRow(backup, size: .dense, action: waits, open: open) {}.pdCard()
                }
                .padding(PDSpace.card)
            },
            Sample("row-open", 430, 300) { PDRow(message, action: reply, open: open, dismiss: dismiss, details: details("Answer Sam before tomorrow morning", reply)) {}.pdCard().padding(PDSpace.card) },
            Sample("row-state", 430, 330) { PDRow(backup, action: waits, open: open, details: details("Nothing to do: it starts by itself", waits)) {}.pdCard().padding(PDSpace.card) },
            Sample("fold", 430, 162) {
                VStack(spacing: PDSpace.gap) {
                    PDFold("3 waiting on others", new: true, open: false) {}.pdCard()
                    fold.pdCard()
                }
                .padding(PDSpace.card)
            },
            Sample("empty", 430, 200) { PDEmpty("All clear", text: "Three things are waiting on others. You hear when it is your turn again.") },
            Sample("empty-start", 430, 230) {
                PDEmpty("Add your first account", text: "What needs you shows up here.", icon: "person.badge.plus", role: .news) {
                    Button("Add Account…") {}.pdButton(.filled, tip: "Sign in, in Settings")
                }
            },
            Sample("loading", 430, 200) { PDLoading("Loading your Work account") },
            Sample("error", 430, 260) {
                VStack(spacing: 0) {
                    PDBanner("Work: can't reach the server") { Button("Try Again") {}.pdButton(tip: "Check now instead of in 5 minutes") }.padding(.horizontal, PDSpace.edge).padding(.top, 12)
                    PDEmpty("Nothing to show yet", text: "It keeps trying. The reason is above.", icon: "wifi.exclamationmark", role: .fix)
                }
            },
        ]
    }

    // MARK: Window parts

    static var window: [Sample] {
        [
            Sample("list", 300, 250) {
                List(selection: .constant(1)) {
                    PDListRow(listed(message), titleLines: 2).tag(1).pdListSelection(true)
                    PDListRow(listed(backup)).tag(2).pdListSelection(false)
                }
                .listStyle(.plain).scrollContentBackground(.hidden)
            },
            Sample("list-card", 560, 204) {
                VStack(spacing: PDSpace.gap) {
                    PDListRow(person("Sam Rivers", "Two open chats")) {
                        Button("Rename…") {}.pdButton(tip: "Only you see this name")
                        Button("Remove…") {}.pdButton(tip: "Remove Sam from your list")
                    }
                    .pdCard()
                    PDListRow(person("Alex Moreno-Whitfield", "One open chat")) { Button("Rename…") {}.pdButton(tip: "Only you see this name") }.pdCard()
                    PDListRow(person("שירה", "אין שיחות פתוחות")).pdCard()
                }
                .padding(PDSpace.card)
            },
            Sample("section", 560, 124) {
                PDSection("Notes for Sam", symbol: "list.bullet.clipboard") {
                    Text(verbatim: "Bring the blue folder and the two keys. The front door sticks, so pull it hard.")
                } trailing: {
                    Button("Edit…") {}.pdButton(small: true, tip: "Change the notes")
                }
                .padding(PDSpace.card)
            },
            Sample("sheet", 460, 190) {
                PDSheet("Rename chat", text: "Sam sees the new name too.", icon: "pencil") {
                    TextField("Name", text: .constant("Blue folder")).textFieldStyle(.roundedBorder)
                    PDDone("Copied. Paste it into the chat.")
                } buttons: {
                    Button("Cancel") {}.pdButton(tip: "Keep the old name (Esc)")
                    Button("Rename") {}.pdButton(.filled, tip: "Rename it for both of you (↩)")
                }
            },
            Sample("banner-long", 560, 90) {
                PDBanner("The invoice from the print shop was sent twice, and the second one has another account number. Ask them by phone which one is right before you pay either of them.", lines: nil) {
                    Button("Dismiss") {}.pdButton(tip: "Take this warning away")
                }
                .padding(13)
            },
        ]
    }

    private static func listed(_ row: PDRowContent) -> PDRowContent {
        var row = row
        row.kind.mark = nil  // one kind of item in this list
        return row
    }
    private static func person(_ name: String, _ place: String) -> PDRowContent {
        var row = PDRowContent(name, role: .quiet, kind: PDKind("Person", icon: .letters(String(name.prefix(1))), mark: .circle))
        (row.strong, row.place) = (true, place)
        return row
    }

    // MARK: Notifications

    static var notices: [Sample] {
        func notice(_ name: String, _ content: PDNotice, _ style: PDNoticeStyle, height: CGFloat, open: Bool = true, compact: Bool = false, block: PDNoticeBlock? = nil) -> Sample {
            Sample(name, PDNoticeStyle.width + 48, height, desktop: true) {
                PDNoticeView(content, style: style, compact: compact, forceExpanded: open, block: block, onDismiss: {}).padding(.top, 20)
            }
        }
        var waiting = call
        (waiting.next, waiting.progress) = (nil, .init(.waiting, "Starts at 14:30 · Draft an answer"))
        waiting.progressActions = [PDNoticeAction("Start Now", symbol: "play.fill", tip: "Do not wait any longer", run: {}), PDNoticeAction("Cancel", tip: "Do not start it", run: {})]
        var failed = call
        failed.progress = .init(.failed, "Couldn't send your answer: the server did not reply")
        var running = call
        running.progress = .init(.running, "Sending your answer", symbol: "paperplane.fill")
        return [
            notice("notice-island", call, .island, height: 260),
            notice("notice-hairline", call, .hairline, height: 260),
            notice("notice-capsule", call, .capsule, height: 130, open: false),
            notice("notice-capsule-open", call, .capsule, height: 270),
            notice("notice-note", note, .island, height: 190),
            notice("notice-waiting", waiting, .island, height: 270),
            notice("notice-running", running, .island, height: 250),
            notice("notice-failed", failed, .island, height: 260),
            notice("notice-group", group, .group, height: 500),
            notice("notice-own-close", ownClose, .island, height: 250),
            notice("notice-compact-island", call, .island, height: 230, compact: true),
            notice("notice-compact-hairline", call, .hairline, height: 230, compact: true),
            notice("notice-compact-capsule", call, .capsule, height: 110, open: false, compact: true),
            notice("notice-compact-capsule-open", call, .capsule, height: 250, compact: true),
            notice("notice-compact-group", group, .group, height: 430, compact: true),
        ]
    }

    // MARK: Made-up data

    /// An accent an app may set; the test checks it like any app should.
    static let green = PDAccent(light: 0x1F6B4F, dark: 0x9FE3C4)
    static let counts = [PDCount(.fix, 1), PDCount(.turn, 2), PDCount(.waiting, 4), PDCount(.quiet, 2)]
    static let open = PDOpen(tip: "Open in the browser (↩)") {}
    static let reply = PDAction("Reply", symbol: "arrowshape.turn.up.left.fill", tip: "Write an answer to Sam", menu: .init("More answers", tip: "More: yes, no, call me later") { NSMenu() }) {}
    static let pay = PDAction("Pay Invoice", short: "Pay", symbol: "creditcard.fill", tip: "Pay it from your main account") {}
    static let sent = PDAction("Reply", symbol: "arrowshape.turn.up.left.fill", tip: "Write another answer to Sam", ended: .init("Answer sent 13:53", line: "Answer sent 13:53 · read by Sam", brief: "Sent 13:53", symbol: "checkmark.circle")) {}
    static let waits = PDAction("Start Now", symbol: "play.fill", tip: "Starts at 02:00. Open the card to start it now or cancel it",
                                state: .init("Starts at 02:00", line: "Starts at 02:00 · Nightly backup", symbol: "clock"), runTip: "Start it now instead of waiting",
                                extra: .init("Cancel", tip: "Do not start it tonight") {}) {}

    /// Three kinds in one list, so each has its mark.
    static let invoiceKind = PDKind("Invoice", icon: "doc.text.fill", mark: .square), messageKind = PDKind("Message", icon: "quote.opening", mark: .bubble)
    static let jobKind = PDKind("Job", icon: "externaldrive.fill", mark: .circle)
    static let dismiss = PDDismiss(tip: "Dismiss: off the list until something new happens on it (D)") {}
    static let noAnswer = PDDismiss("No Answer Needed", tip: "Off the list until Sam writes again (D)") {}

    static var invoice: PDRowContent {
        var row = PDRowContent("Invoice from the print shop is overdue", role: .fix, kind: invoiceKind)
        (row.unread, row.strong, row.age) = (true, true, "2d")
        row.pills = [PDPill("Overdue since Monday", symbol: "exclamationmark.triangle", role: .fix, shorter: ["Overdue"])]
        (row.place, row.tag, row.owner) = ("Print shop", "#1042", "Work")
        return row
    }
    static var message: PDRowContent {
        var row = PDRowContent("Can you bring the blue folder tomorrow?", role: .turn, kind: messageKind)
        (row.unread, row.strong, row.age) = (true, true, "5m")
        row.pills = [PDPill("Waiting for your answer", symbol: "arrowshape.turn.up.left", role: .turn, shorter: ["Your answer", "Answer"]), PDPill("Delivered", symbol: "checkmark", role: .quiet, iconOnly: true)]
        (row.place, row.owner, row.news) = ("Sam Rivers", "Personal", "sam wrote twice")
        return row
    }
    static var backup: PDRowContent {
        var row = PDRowContent("Back up the photo library", role: .waiting, kind: jobKind)
        row.age = "3h"
        row.pills = [PDPill("Waits for the night", symbol: "clock", role: .waiting)]
        (row.place, row.tag) = ("Home server", "#7")
        return row
    }
    static func details(_ step: String, _ action: PDAction) -> PDDetails<AnyView> {
        PDDetails(step: step, action: action, open: open,
                  facts: [PDFact("Latest", ["Sam asked for the blue folder, 5 min ago.", "\u{201C}It is on the shelf next to the door.\u{201D}"]), PDFact("Reminder", ["Comes back tomorrow at 09:00."])]) {
            AnyView(Group {
                Button("Mark as Read") {}.pdButton(tip: "Mark as read: it leaves the list (U)")
                Button("Remind…") {}.pdButton(tip: "Bring it back at a time you pick (R)")
            })
        }
    }

    static var call: PDNotice {
        var n = PDNotice("Question", role: .turn, symbol: "questionmark.bubble")
        n.kind = messageKind
        n.headline = "Sam asked you a question"
        (n.title, n.place, n.who) = ("Can you bring the blue folder tomorrow?", "Messages", "Sam · 4 min")
        (n.quote, n.highlight, n.next) = ("@alex it is on the shelf next to the door. I need it for the meeting at nine.", "@alex", "Answer before tomorrow morning")
        n.primary = PDNoticeAction("Reply", symbol: "arrowshape.turn.up.left.fill", prominent: true, tip: "Write an answer to Sam", short: "Reply", run: {})
        n.actions = [PDNoticeAction("Open", symbol: "arrow.up.right.square", display: .icon, tip: "Open the chat", run: {}),
                     PDNoticeAction("Snooze", symbol: "moon.zzz", tip: "Hide it now, show it again later", menu: [.header("Show it again:"), PDMenuItem("In 1 Hour") {}, .divider, PDMenuItem("Tomorrow at 9:00") {}])]
        n.badge = .init("Personal", symbol: "person.crop.circle")
        n.id = "call"
        return n
    }
    static var note: PDNotice {
        var n = PDNotice("Work was signed out", role: .fix, symbol: "exclamationmark.triangle.fill")
        (n.headline, n.quote, n.behavior) = (n.state, "The server asks for your password again. Nothing new comes in until you sign in.", .alwaysOpen)
        n.actions = [PDNoticeAction("Sign In…", symbol: "gearshape", prominent: true, tip: "Sign in again, in Settings", run: {})]
        n.id = "note"
        return n
    }
    /// Its ✕ does more than close, so it says so; its main step cannot be done right now.
    static var ownClose: PDNotice {
        var n = call
        n.close = PDNoticeAction("Decline Question", symbol: "xmark", tip: "Decline: Sam is told you will not answer", run: {})
        n.primary?.disabled = true
        return n
    }
    static var group: PDNotice {
        func row(_ base: PDNotice, _ id: String, _ edit: (inout PDNotice) -> Void = { _ in }) -> PDNotice {
            var n = base
            (n.id, n.close) = (id, PDNoticeAction("Close", symbol: "xmark", tip: "Close this notification only", run: {}))
            edit(&n)
            return n
        }
        var g = PDNotice("3 updates", role: .news, symbol: "tray")
        (g.stateDetail, g.behavior) = ("newest first", .alwaysOpen)
        g.primary = PDNoticeAction("Open Harbor", symbol: "arrow.up.right.square", prominent: true, tip: "Open the main window", run: {})
        g.rows = [
            row(call, "1") { ($0.urgent, $0.context, $0.pills) = (true, "Sam wrote in Messages", [.init("Seen on your phone", symbol: "iphone")]) },
            row(call, "2") { n in
                (n.role, n.state, n.symbol, n.kind) = (.ready, "Ready to send", "checkmark.circle", PDKind("Draft", icon: "envelope", mark: .square))
                (n.title, n.place, n.who) = ("Draft: agenda for the spring meeting", "Mail", "12 min")
                n.primary = PDNoticeAction("Send Mail", symbol: "paperplane.fill", prominent: true, tip: "Send the draft as it is", short: "Send", run: {})
            },
            row(call, "3") { n in
                (n.role, n.state, n.symbol, n.kind, n.primary) = (.done, "Delivered", "checkmark", PDKind("Parcel", icon: "shippingbox", mark: .circle), nil)
                (n.title, n.place, n.who) = ("Parcel with the new lamp", "Front desk", "1 h")
            },
        ]
        return g
    }

    // MARK: Pieces

    static func header(_ scroll: PDScroll? = nil) -> some View {
        PDHeader(PDSentence.needsYou(3, of: 9), counts: counts, tip: "1 to pay · 2 to answer", status: PDStatus("2 min ago · 3 new"), scroll: scroll, refresh: {}) { appName } more: { more }
    }
    static var appName: some View { AppName() }
    static var more: some View { More() }
    static var chips: some View {
        HStack(spacing: PDSpace.gap) {
            chip(PDChip("Need Me", count: 3, chosen: true), "Show what needs you")
            chip(PDChip("Messages", count: 5, new: true), "Show messages: 2 new")
            chip(PDChip("Bills", count: 2), "Show bills")
            chip(PDChip("Parcels", count: 0), "Show parcels")
            PDMenuButton(menu: { NSMenu() }) { PDChip("More", chevron: true) }.pdTip("More lists: Jobs, Muted").accessibilityLabel("More lists")
            Spacer(minLength: 0)
        }
    }
    private static func chip(_ chip: PDChip, _ tip: String) -> some View { Button {} label: { chip }.buttonStyle(.plain).pdTip(tip) }
    static var fold: some View {
        VStack(spacing: 0) {
            PDFold("1 waiting on others", open: true) {}
            PDHairline()
            PDRow(backup, size: .slim, open: open)
        }
    }
}

private struct AppName: View {
    @Environment(\.pdTheme) private var theme
    var body: some View { Text(verbatim: "Harbor").font(PDType.heading).foregroundStyle(theme.accent) }
}

private struct More: View {
    @Environment(\.pdTheme) private var theme
    var body: some View {
        PDMenuButton(menu: { NSMenu() }) { Image(systemName: "ellipsis.circle").font(.system(size: 16, weight: .semibold)).foregroundStyle(theme.accent).accessibilityLabel("More") }
            .pdTip("More: Settings, Quit")
    }
}

/// A whole panel, as an app would build it.
private struct Panel: View {
    @State private var scroll = PDScroll()
    @Environment(\.pdTheme) private var theme

    var body: some View {
        ZStack(alignment: .top) {
            ScrollView {
                VStack(alignment: .leading, spacing: PDSpace.gap) {
                    PDHeading("Your turn", count: 3)
                    PDRow(Sample.invoice, step: "Pay it, or ask for a new date", action: Sample.pay, open: Sample.open, dismiss: Sample.dismiss).pdCard()
                    PDRow(Sample.message, action: Sample.reply, open: Sample.open, dismiss: Sample.dismiss).pdCard()
                    PDRow(draft, action: PDAction("Send", symbol: "paperplane.fill", tip: "Send the draft as it is") {}, open: Sample.open, dismiss: Sample.dismiss).pdCard()
                    Sample.fold.pdCard().padding(.top, 2)
                    PDFold("2 quiet", role: .quiet, icon: "moon", open: false) {}.pdCard()
                }
                .padding(.horizontal, PDSpace.card).padding(.bottom, PDSpace.edge)
                .pdScrolls(scroll, bar: 45)
            }
            .pdUnderHeader(bar: 45)
            VStack(spacing: 0) {
                Sample.header(scroll)
                Sample.chips.padding(9).padding(.horizontal, 5).background(theme.window)
            }
        }
        .background(theme.window)
    }

    private var draft: PDRowContent {
        var row = PDRowContent("Agenda for the spring meeting", role: .ready, kind: PDKind("Draft", icon: "envelope", mark: .square))
        (row.strong, row.age, row.pills) = (true, "1h", [PDPill("Ready to send", symbol: "checkmark.circle", role: .ready)])
        (row.place, row.owner) = ("Mail", "Work")
        return row
    }
}

private struct Colours: View {
    @Environment(\.pdTheme) private var theme
    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            ForEach(PDRole.allCases, id: \.self) { role in
                HStack(spacing: 14) {
                    PDCircle(role, icon: PDIcon(Pills.symbols[role] ?? "circle"))
                    PDPill(role.words, symbol: Pills.symbols[role] ?? "circle", role: role).frame(width: 110, alignment: .leading)
                    Text(verbatim: ".\(role.rawValue)").font(PDType.code).foregroundStyle(theme.secondaryInk).frame(width: 60, alignment: .leading)
                    Text(verbatim: role.sentence).font(PDType.meta).foregroundStyle(theme.tone(role).ink)
                }
            }
            HStack(spacing: 8) {
                ForEach([("window", theme.window), ("surface", theme.surface), ("soft", theme.soft), ("heroTop", theme.heroTop), ("heroBottom", theme.heroBottom), ("stroke", theme.stroke), ("accent", theme.accent)], id: \.0) { name, color in
                    VStack(spacing: 4) {
                        RoundedRectangle(cornerRadius: PDRadius.quote).fill(color).overlay(RoundedRectangle(cornerRadius: PDRadius.quote).strokeBorder(theme.stroke)).frame(height: 44)
                        Text(verbatim: name).font(PDType.small).foregroundStyle(theme.secondaryInk)
                    }
                }
            }
            .padding(.top, 8)
        }
        .padding(20).frame(maxWidth: .infinity, alignment: .leading)
    }
}

private struct Types: View {
    @Environment(\.pdTheme) private var theme
    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            ForEach([("sentence", PDType.sentence, "3 of 9 need you"), ("headline", PDType.headline, "Sam asked you a question"), ("emptyTitle", PDType.emptyTitle, "All clear"),
                     ("title", PDType.title, "A row that needs you"), ("titleCalm", PDType.titleCalm, "A row that does not"), ("heading", PDType.heading, "Your turn 3"),
                     ("meta", PDType.meta, "Print shop #1042 · Work"), ("pill", PDType.pill, "Overdue"), ("small", PDType.small, "4 min"), ("code", PDType.code, "QB-204417")], id: \.0) { name, font, words in
                HStack(alignment: .firstTextBaseline, spacing: 16) {
                    Text(verbatim: name).font(PDType.code).foregroundStyle(theme.secondaryInk).frame(width: 90, alignment: .leading)
                    Text(verbatim: words).font(font).foregroundStyle(theme.ink)
                }
            }
        }
        .padding(20).frame(maxWidth: .infinity, alignment: .leading)
    }
}

private struct Pills: View {
    static let symbols: [PDRole: String] = [.fix: "exclamationmark.triangle", .turn: "arrowshape.turn.up.left", .ready: "checkmark.circle", .waiting: "clock", .quiet: "moon", .done: "checkmark", .news: "sparkles"]
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 14) { ForEach(PDRole.allCases, id: \.self) { PDCircle($0, icon: PDIcon(Self.symbols[$0]!), unread: $0 == .turn) } }
            PDFlow { ForEach(PDRole.allCases, id: \.self) { PDPill($0.words, symbol: Self.symbols[$0]!, role: $0) } }
            HStack(spacing: 5) { ForEach(PDRole.allCases, id: \.self) { PDPill($0.words, symbol: Self.symbols[$0]!, role: $0, iconOnly: true) } }
        }
        .padding(20).frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// The three marks, and the reason filled beside plain pills.
private struct Kinds: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            row(Sample.jobKind, "Home server #7", PDPill("Ready to start", symbol: "checkmark.circle", role: .ready), PDPill("Took 3 h last time", symbol: "clock", role: .waiting))
            row(Sample.invoiceKind, "Print shop #1042", PDPill("Overdue since Monday", symbol: "exclamationmark.triangle", role: .fix), PDPill("Paid by card", symbol: "creditcard", role: .quiet))
            row(Sample.messageKind, "Sam Rivers", PDPill("Waiting for your answer", symbol: "arrowshape.turn.up.left", role: .turn), PDPill("Delivered", symbol: "checkmark", role: .quiet))
        }
        .padding(20).frame(maxWidth: .infinity, alignment: .leading)
    }

    @Environment(\.pdTheme) private var theme

    private func row(_ kind: PDKind, _ place: String, _ reason: PDPill, _ other: PDPill) -> some View {
        var reason = reason
        reason.filled = true
        return HStack(spacing: 8) {
            PDTile(kind.mark!, icon: kind.icon)
            HStack(spacing: 0) { PDKindWord(kind.word, mark: kind.mark!); Text(verbatim: " · " + place).font(PDType.meta).foregroundStyle(theme.secondaryInk) }.frame(width: 190, alignment: .leading)
            reason
            other
        }
    }
}

private struct Buttons: View {
    var body: some View {
        HStack(spacing: PDSpace.gap) {
            Button("Pay Invoice", systemImage: "creditcard.fill") {}.pdButton(.filled, tip: "The one next step")
            Button("Pay Invoice", systemImage: "creditcard.fill") {}.pdButton(.tinted, tip: "The same step where another button is filled")
            Button("Open", systemImage: "arrow.up.right.square") {}.pdButton(tip: "Everything else")
            Button("Pay", systemImage: "creditcard.fill") {}.pdButton(.tinted, small: true, tip: "On a closed card")
            Button("Off") {}.pdButton(tip: "A button that is off").disabled(true)
        }
        .padding(20).frame(maxWidth: .infinity, alignment: .leading)
    }
}
