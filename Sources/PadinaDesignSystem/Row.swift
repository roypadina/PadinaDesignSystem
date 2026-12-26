import AppKit
import SwiftUI

/// The step a card is about: a small button on a closed card, the filled one on the first and on an open card. Or, in the button's place, what
/// goes on already (`state`): "Starts at 14:30", "Running".
public struct PDAction {
    /// What goes on: `words` on a closed card, `line` in full on an open one.
    public struct State {
        public var words: String, line: String?, symbol: String
        public init(_ words: String, line: String? = nil, symbol: String) { (self.words, self.line, self.symbol) = (words, line, symbol) }
    }

    public struct Extra {
        public var title: String, tip: String, run: @MainActor () -> Void
        public init(_ title: String, tip: String, run: @escaping @MainActor () -> Void) { (self.title, self.tip, self.run) = (title, tip, run) }
    }

    public struct Menu {
        public var label: String, tip: String, make: @MainActor () -> NSMenu
        public init(_ label: String, tip: String, make: @escaping @MainActor () -> NSMenu) { (self.label, self.tip, self.make) = (label, tip, make) }
    }

    /// The button's words in full, and its one word on a closed card: "Copy Code", "Copy".
    public var title: String, short: String, symbol: String, tip: String
    /// nil: nothing to click, only `state`.
    public var run: (@MainActor () -> Void)?
    public var state: State?
    /// The button's tooltip while `state` is shown beside it (`tip` is then the state's).
    public var runTip: String?
    /// On an open card only: a second button for the same thing (Cancel), and every other choice behind a chevron.
    public var extra: Extra?
    public var menu: Menu?

    public init(_ title: String, short: String? = nil, symbol: String, tip: String, state: State? = nil, runTip: String? = nil, extra: Extra? = nil, menu: Menu? = nil,
                run: (@MainActor () -> Void)?) {
        (self.title, self.short, self.symbol, self.tip, self.state, self.runTip, self.extra, self.menu, self.run) = (title, short ?? title, symbol, tip, state, runTip, extra, menu, run)
    }
}

/// Where a card's item opens (a browser, a window): the filled button when the card has no `PDAction` to click, else a quiet one beside it.
public struct PDOpen {
    public var title: String, symbol: String, tip: String, run: @MainActor () -> Void
    public init(_ title: String = "Open", symbol: String = "arrow.up.right.square", tip: String, run: @escaping @MainActor () -> Void) {
        (self.title, self.symbol, self.tip, self.run) = (title, symbol, tip, run)
    }
}

/// `action` on a closed card.
struct PDActionChip: View {
    let action: PDAction

    var body: some View {
        if action.state == nil, let run = action.run {
            Button(action.short, systemImage: action.symbol, action: run).pdButton(.tinted, small: true, tip: action.tip).accessibilityLabel(action.title)
        } else if let state = action.state {
            PDPill(state.words, symbol: state.symbol, role: .waiting).fixedSize().pdTip(action.tip)
        }
    }
}

/// `action` and `open` where there is room, the main one filled (`filled`), then the action's other choices (`more`).
struct PDActionButtons: View {
    let action: PDAction?, open: PDOpen?
    var filled = true, more = false
    @Environment(\.pdTheme) private var theme

    var body: some View {
        if let action {
            if let state = action.state, !more { PDPill(state.words, symbol: state.symbol, role: .waiting).fixedSize().pdTip(action.tip) }
            if let run = action.run {
                Button(action.title, systemImage: action.symbol, action: run).pdButton(filled ? .filled : .tinted, tip: action.runTip ?? action.tip)
            }
            if more, let extra = action.extra { Button(extra.title, action: extra.run).pdButton(tip: extra.tip) }
            if action.run != nil { choices }
        }
        if let open { Button(open.title, systemImage: open.symbol, action: open.run).pdButton(filled && action?.run == nil ? .filled : .quiet, tip: open.tip) }
        if action?.run == nil { choices }
    }

    @ViewBuilder private var choices: some View {
        if more, let menu = action?.menu {
            PDMenuButton(menu: menu.make) {
                Image(systemName: "chevron.down").font(.system(size: 10, weight: .bold)).foregroundStyle(theme.ink)
                    .frame(width: 30, height: 26).background { ZStack { Capsule().fill(theme.stroke); Capsule().inset(by: 1).fill(theme.soft) } }
            }
            .pdTip(menu.tip).accessibilityLabel(menu.label)
        }
    }
}

/// What one row says, in the app's own words.
public struct PDRowContent {
    public var role: PDRole, icon: PDIcon, title: String
    /// What the icon says to the eye: "Invoice", "Message".
    public var kind: String
    /// What the circle's colour says, for its tooltip; default: the role's sentence.
    public var stateSentence: String?
    public var unread = false
    /// It needs you: a bold title.
    public var strong = false
    /// Muted, blocked: a grey title.
    public var dimmed = false
    public var pills: [PDPill] = []
    /// The pill that keeps its words on a one-line row: the status (an index in `pills`). Default: the first that is not quiet.
    public var status: Int?
    /// Under the title. "Print shop, second floor" gives way in its middle; "#1042" and "Work" stay; "sam wrote twice" goes first.
    public var place = "", tag = "", owner: String?, news: String?
    /// `place` in a dense or slim row; default: `place`.
    public var shortPlace: String?
    /// Right of the title: "5m".
    public var age = ""
    /// The whole row for VoiceOver; default: composed of the parts.
    public var spoken: String?

    public init(_ title: String, role: PDRole, icon: PDIcon, kind: String) { (self.title, self.role, self.icon, self.kind) = (title, role, icon, kind) }

    var lead: Int? { status ?? pills.firstIndex { $0.role != .quiet } ?? pills.indices.first }
    var under: [String] { [tag, owner ?? "", news ?? ""].filter { !$0.isEmpty } }
    var words: String {
        spoken ?? ([unread ? "New" : "", title, kind, [place, tag].filter { !$0.isEmpty }.joined(separator: " "), owner ?? ""] + pills.map(\.text) + [news ?? "", age]).filter { !$0.isEmpty }.joined(separator: ", ")
    }
    var circleTip: String {
        let state = stateSentence ?? role.sentence
        return "\(kind): \(state.prefix(1).lowercased() + state.dropFirst())" + (unread ? ". Dot: something new" : "")
    }
}

/// `roomy`: a title of two lines and a line of pills. `dense`, for lists over `pdDenseAbove` items: one line each. `slim`: what needs nothing.
public enum PDRowSize: Sendable { case roomy, dense, slim }

/// One item: circle, title, where and when, pills, its action. Opened, its details below; a double click opens the item itself (`open`). Put it on a card (`pdCard`), or several divided by
/// hairlines on one.
public struct PDRow<Details: View>: View {
    let content: PDRowContent, size: PDRowSize, step: String?, stepFilled: Bool, action: PDAction?, open: PDOpen?, details: Details?, click: (() -> Void)?
    @State private var hovering = false
    @Environment(\.pdTheme) private var theme

    /// `step`: the list's first row says what to do ("Pay it"), with the panel's one filled button; `stepFilled` false while another row is
    /// open and has it. `details` not nil: open. `click`: on the row, not on its details: text is selected and buttons are pressed there.
    public init(_ content: PDRowContent, size: PDRowSize = .roomy, step: String? = nil, stepFilled: Bool = true, action: PDAction? = nil, open: PDOpen? = nil,
                details: Details?, click: (() -> Void)? = nil) {
        (self.content, self.size, self.step, self.stepFilled, self.action, self.open, self.details, self.click) = (content, size, step, stepFilled, action, open, details, click)
    }

    /// Left of the words: details and hairlines start there.
    private var indent: CGFloat { size == .slim ? 46 : 50 }

    public var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .top, spacing: PDSpace.inner) {
                PDCircle(content.role, icon: content.icon, size: size == .slim ? 24 : 28, unread: content.unread).pdTip(content.circleTip)
                VStack(alignment: .leading, spacing: size == .slim ? 1 : 3) {
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text(verbatim: content.title)
                            .font(PDType.font(size == .slim ? 13 : 14, content.strong ? .bold : .medium))
                            .foregroundStyle(content.dimmed ? theme.secondaryInk : theme.ink)
                            .lineLimit(size == .roomy ? 2 : 1).fixedSize(horizontal: false, vertical: true)
                            .pdTip(content.title, spoken: false)
                        Spacer(minLength: 0)
                        trailing
                    }
                    if size == .roomy {
                        if !(content.place + content.under.joined()).isEmpty { place }
                        if let chip {
                            HStack(spacing: 8) {
                                pillLine.frame(maxWidth: .infinity, alignment: .leading)
                                chip
                            }
                            .padding(.top, 1)
                        } else if !content.pills.isEmpty {
                            PDFlow { ForEach(Array(content.pills.enumerated()), id: \.offset) { $0.element } }.padding(.top, 1)
                        }
                    } else {
                        oneLine
                    }
                }
            }
            .padding(.horizontal, PDSpace.inner).padding(.vertical, size == .slim ? 7 : 9)
            .contentShape(Rectangle())
            // One gesture: a second one for the double click would make every click wait for it.
            .onTapGesture { if let open, let event = NSApp.currentEvent, event.type == .leftMouseUp, event.clickCount == 2 { open.run() } else { click?() } }
            // Both outside the click area: a double click on a button must not open the item again.
            if let details {
                details.padding(.leading, indent).padding([.trailing, .bottom], PDSpace.inner)
            } else if let step {
                PDStep(step, filled: stepFilled, action: action, open: open).onTapGesture { click?() }.padding(.leading, 50).padding([.trailing, .bottom], PDSpace.inner)
            }
        }
        .onHover { hovering = $0 }
        .modifier(Spoken(content: content, step: step, action: action, open: open, isOpen: details != nil, click: click))
    }

    /// The action on a closed card; an open one, and the row that says what to do, have the full buttons below.
    private var chip: PDActionChip? { details == nil && step == nil ? action.map(PDActionChip.init) : nil }

    /// The pills on one line beside the action: all the words, a shorter status, then only the status in words.
    private var pillLine: some View {
        let pills = content.pills, first = content.lead
        func line(_ form: Int, iconOnly: Bool) -> some View {
            HStack(spacing: 5) {
                ForEach(Array(pills.enumerated()), id: \.offset) { i, pill in i == first ? pill.form(form) : pill.icon(iconOnly) }
            }
        }
        return ViewThatFits(in: .horizontal) {
            line(0, iconOnly: false)
            line(1, iconOnly: false)
            line(1, iconOnly: true)
            line(2, iconOnly: false)
            line(2, iconOnly: true)
        }
        .lineLimit(1)
    }

    /// First a long status gets shorter, then who did what, then the place in its middle: the tag at its end stays.
    private var oneLine: some View {
        HStack(spacing: PDSpace.gap) {
            let pills = content.pills, first = content.lead
            if let first {
                let lead = pills[first].worded
                if chip == nil {
                    lead.layoutPriority(1)
                } else {
                    ViewThatFits(in: .horizontal) { ForEach(0...lead.shorter.count, id: \.self) { lead.form($0) } }.layoutPriority(1)
                }
            }
            ForEach(Array(pills.enumerated().filter { $0.offset != first }), id: \.offset) { $0.element.icon().layoutPriority(2) }
            Text(verbatim: [content.shortPlace ?? content.place, content.tag].filter { !$0.isEmpty }.joined(separator: " ")).lineLimit(1).truncationMode(.middle).layoutPriority(2)
            ViewThatFits(in: .horizontal) {
                let more = [content.owner, content.news].compactMap { $0 }
                ForEach((0..<more.count).reversed(), id: \.self) { Text(verbatim: "· " + more[0...$0].joined(separator: " · ")).lineLimit(1) }
                Color.clear.frame(width: 0, height: 1)
            }
            if let chip {
                Spacer(minLength: 0)
                chip.fixedSize().layoutPriority(3)
            }
        }
        .font(PDType.meta).foregroundStyle(theme.secondaryInk)
    }

    /// The age; under the pointer, a button that opens the item.
    private var trailing: some View {
        ZStack(alignment: .trailing) {
            Text(verbatim: content.age).font(PDType.pill).foregroundStyle(theme.secondaryInk)
                .monospacedDigit().opacity(hovering && open != nil ? 0 : 1)
            if hovering, let open {
                Button(action: open.run) { Image(systemName: open.symbol).font(.system(size: 13, weight: .bold)).foregroundStyle(theme.accent) }
                    .buttonStyle(.plain).pdTip(open.tip)
            }
        }
        .fixedSize()
        .accessibilityHidden(true)  // the row's label and actions have both
    }

    /// "Print shop #1042 · Work · sam wrote twice": the news goes first, then the place's middle.
    private var place: some View {
        ViewThatFits(in: .horizontal) {
            if content.news != nil { placeLine(content.under) }
            placeLine(Array([content.tag, content.owner ?? ""].filter { !$0.isEmpty }))
        }
        .font(PDType.meta).foregroundStyle(theme.secondaryInk).lineLimit(1)
    }

    private func placeLine(_ under: [String]) -> some View {
        let joined = under.joined(separator: " · "), space = content.place.isEmpty || joined.isEmpty ? "" : content.tag.isEmpty ? " · " : " "
        return HStack(spacing: 0) {
            Text(verbatim: content.place).truncationMode(.middle)
            Text(verbatim: space + joined).fixedSize()
        }
    }

    /// One element with its words and actions; open, its details are inside it.
    private struct Spoken: ViewModifier {
        let content: PDRowContent, step: String?, action: PDAction?, open: PDOpen?, isOpen: Bool, click: (() -> Void)?

        func body(content view: Content) -> some View {
            view.accessibilityElement(children: isOpen ? .contain : .ignore)
                .accessibilityLabel(content.words + [action?.state?.words, step.map { "First: \($0)" }].compactMap { $0 }.map { ". " + $0 }.joined())
                .modifier(Clickable(isOpen: isOpen, click: click))
                .accessibilityActions {
                    if let open { Button(open.title, action: open.run) }
                    if let action, let run = action.run { Button(action.title, action: run) }
                }
        }
    }
}

/// A row that opens is a button that says so; one that does nothing on a click is not.
private struct Clickable: ViewModifier {
    let isOpen: Bool, click: (() -> Void)?

    func body(content: Content) -> some View {
        if let click {
            content.accessibilityValue(isOpen ? "Expanded" : "Collapsed").accessibilityAddTraits(.isButton).accessibilityAction { click() }
        } else {
            content
        }
    }
}

/// Over this many items a list is `dense`.
public let pdDenseAbove = 12

extension PDRow where Details == EmptyView {
    /// A closed row.
    public init(_ content: PDRowContent, size: PDRowSize = .roomy, step: String? = nil, stepFilled: Bool = true, action: PDAction? = nil, open: PDOpen? = nil, click: (() -> Void)? = nil) {
        self.init(content, size: size, step: step, stepFilled: stepFilled, action: action, open: open, details: nil, click: click)
    }
}

/// Where to start: the next step in words and the buttons for it, the action's first.
struct PDStep: View {
    let text: String, filled: Bool, action: PDAction?, open: PDOpen?
    @Environment(\.pdTheme) private var theme

    init(_ text: String, filled: Bool, action: PDAction?, open: PDOpen?) { (self.text, self.filled, self.action, self.open) = (text, filled, action, open) }

    var body: some View {
        let sentence = (Text(verbatim: "First: ").foregroundStyle(theme.secondaryInk) + Text(verbatim: text).fontWeight(.semibold)).font(PDType.font(13)).foregroundStyle(theme.ink)
            .lineLimit(2).fixedSize(horizontal: false, vertical: true)
        Group {
            if action == nil {
                HStack(spacing: 8) {
                    sentence
                    Spacer(minLength: 0)
                    PDActionButtons(action: nil, open: open, filled: filled)
                }
                .padding(.leading, PDSpace.inner).padding(.trailing, 5).padding(.vertical, 5)
            } else {  // two buttons with their full words: under the sentence
                VStack(alignment: .leading, spacing: 7) {
                    sentence
                    HStack(spacing: PDSpace.gap) { PDActionButtons(action: action, open: open, filled: filled) }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, PDSpace.inner).padding(.top, 8).padding(.bottom, 9)
            }
        }
        .background(RoundedRectangle(cornerRadius: PDRadius.inner, style: .continuous).fill(theme.soft))
    }
}

/// A label and what is said about it, a full sentence a line.
public struct PDFact: Equatable, Sendable {
    public var heading: String, lines: [String]
    public init(_ heading: String, _ lines: [String]) { (self.heading, self.lines) = (heading, lines) }
}

/// An opened row: a pale panel with the next step and the usual clicks first, then the facts. Everything else belongs in the row's
/// right-click menu.
public struct PDDetails<Buttons: View>: View {
    let step: String?, action: PDAction?, open: PDOpen?, facts: [PDFact], buttons: Buttons
    @Environment(\.pdTheme) private var theme

    /// `buttons`: the usual clicks after the action and Open, each a Button with `pdButton(tip:)`.
    public init(step: String? = nil, action: PDAction? = nil, open: PDOpen? = nil, facts: [PDFact] = [], @ViewBuilder buttons: () -> Buttons) {
        (self.step, self.action, self.open, self.facts, self.buttons) = (step, action, open, facts, buttons())
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            if let step {
                Text(verbatim: step).font(PDType.rowTitle).foregroundStyle(theme.ink).fixedSize(horizontal: false, vertical: true)
            }
            if let action, let state = action.state {
                PDPill(state.line ?? state.words, symbol: state.symbol, role: .waiting).pdTip(action.tip)
            }
            PDFlow(spacing: PDSpace.gap) {
                PDActionButtons(action: action, open: open, more: true)
                buttons
            }
            if !facts.isEmpty {
                Rectangle().fill(theme.stroke).frame(height: 1)
                Grid(alignment: .topLeading, horizontalSpacing: 10, verticalSpacing: PDSpace.gap) {
                    ForEach(Array(facts.enumerated()), id: \.offset) { _, fact in
                        GridRow {
                            Text(verbatim: fact.heading).font(PDType.meta).foregroundStyle(theme.secondaryInk).fixedSize()
                                .accessibilityAddTraits(.isHeader)
                            VStack(alignment: .leading, spacing: 1) {
                                ForEach(Array(fact.lines.enumerated()), id: \.offset) { _, line in
                                    Text(verbatim: line).font(PDType.meta).foregroundStyle(theme.ink).lineLimit(3)
                                        .fixedSize(horizontal: false, vertical: true).textSelection(.enabled)
                                }
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)
                        }
                    }
                }
            }
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: PDRadius.inner, style: .continuous).fill(theme.soft))
    }
}

/// What needs nothing, folded into one line: "3 waiting on others". A dot while something in it is new. Its open rows go below it on the same card,
/// each after a `PDHairline`.
public struct PDFold: View {
    let text: String, role: PDRole, icon: PDIcon, new: Bool, open: Bool, tip: String, toggle: () -> Void
    @Environment(\.pdTheme) private var theme

    public init(_ text: String, role: PDRole = .waiting, icon: PDIcon = "clock", new: Bool = false, open: Bool, tip: String = "Show them: nothing here needs you now",
                toggle: @escaping () -> Void) {
        (self.text, self.role, self.icon, self.new, self.open, self.tip, self.toggle) = (text, role, icon, new, open, tip, toggle)
    }

    public var body: some View {
        Button(action: toggle) {
            HStack(spacing: PDSpace.inner) {
                PDCircle(role, icon: icon, size: 24, unread: !open && new)
                Text(verbatim: text).font(PDType.rowTitle).foregroundStyle(theme.tone(role).ink)
                Spacer(minLength: 0)
                Image(systemName: open ? "chevron.up" : "chevron.down").font(.system(size: 11, weight: .bold)).foregroundStyle(theme.secondaryInk)
            }
            .padding(.horizontal, PDSpace.inner).padding(.vertical, 7)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .pdTip(open ? "Hide these" : tip)
        .accessibilityLabel(text + (!open && new ? ", new activity" : ""))
        .accessibilityValue(open ? "Expanded" : "Collapsed")
    }
}

/// Between two rows on one card: it starts under their words.
public struct PDHairline: View {
    @Environment(\.pdTheme) private var theme
    public init() {}
    public var body: some View { Rectangle().fill(theme.stroke).frame(height: 1).padding(.leading, 46) }
}
