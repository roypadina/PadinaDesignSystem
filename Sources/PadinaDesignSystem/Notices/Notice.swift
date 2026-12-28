import AppKit
import SwiftUI

/// The shapes a notification can have; the user picks one per kind of notification.
public enum PDNoticeStyle: String, Codable, Sendable, CaseIterable {
    /// A plain card with flat buttons.
    case hairline
    /// One row that opens under the pointer or by its pin.
    case capsule
    /// A card in the header's colours: the default.
    case island
    /// Two or more at once share this block: a row each, opened in place by a click.
    case group

    /// The card at its most; it sizes to its content inside this, top-aligned.
    public var expandedHeight: CGFloat {
        switch self {
        case .hairline, .capsule, .island: 900
        case .group: PDNoticeLayout.maxHeight
        }
    }

    /// Closed; nil: it never closes.
    public var collapsedHeight: CGFloat? { self == .capsule ? 82 : nil }
    /// A closed Capsule that is `compact`.
    public static let compactCapsuleHeight: CGFloat = 56
    var hasGradient: Bool { self == .island || self == .group }

    /// Transparent, around the card, for its shadow (sides and bottom).
    public var inset: CGFloat { 24 }
    /// The window's size, or less on a low screen (`PDNoticeBlock.room`): fixed for its life, the card opens inside it. Clicks pass through what is fully transparent, unless the window ever
    /// sets `ignoresMouseEvents`, even to false.
    public var windowSize: CGSize { CGSize(width: PDNoticeStyle.width + 2 * inset, height: expandedHeight + inset) }
    public static let width: CGFloat = 420
}

/// A button on a notification.
public struct PDNoticeAction {
    public enum Display: Sendable { case titleAndIcon, title, icon }
    /// `run` and `menu` nil: a plain label ("+2").
    public var title: String, symbol: String?, display: Display
    /// The one filled button.
    public var prominent: Bool
    /// The tooltip and VoiceOver's hint: what it does, in a few words.
    public var tip: String
    public var run: (() -> Void)?
    /// Opens this menu below the button (Snooze ⌄); `run` is not used.
    public var menu: [PDMenuItem]?
    /// Its word on a closed Capsule or group row ("Copy"): set it for the notification's main step, which then shows there too, without opening.
    public var short: String?
    /// A menu beside it has it too, so it goes first when the row has no room.
    public var inMenu: Bool
    /// Dimmed, and a click does nothing: it cannot be done right now.
    public var disabled = false
    var padding: CGFloat

    public init(_ title: String, symbol: String? = nil, display: Display = .titleAndIcon, prominent: Bool = false, tip: String, short: String? = nil, inMenu: Bool = false,
                menu: [PDMenuItem]? = nil, run: (() -> Void)? = nil) {
        (self.title, self.symbol, self.display, self.prominent, self.tip, self.short, self.inMenu, self.menu, self.run) = (title, symbol, display, prominent, tip, short, inMenu, menu, run)
        padding = display != .icon ? 10 : symbol == "chevron.down" ? 4 : 7
    }
}

/// What a notification says; every style draws the same content.
public struct PDNotice {
    public enum Behavior: Sendable {
        /// A Capsule opens on hover or by its pin.
        case collapsible
        /// A message to read: open in every style.
        case alwaysOpen
        /// A summary: a Capsule stays one row.
        case neverOpens
    }

    /// Something that goes on about it, in place of its buttons; `.waiting` keeps them below its line.
    public struct Progress: Equatable, Sendable {
        public enum Phase: Sendable { case waiting, starting, running, failed }
        public var phase: Phase, text: String
        /// While it runs.
        public var symbol: String
        public init(_ phase: Phase, _ text: String, symbol: String = "gearshape.2") { (self.phase, self.text, self.symbol) = (phase, text, symbol) }
    }

    /// A sign and its words.
    public struct Mark: Sendable, Equatable {
        public var text: String, symbol: String
        public init(_ text: String, symbol: String) { (self.text, self.symbol) = (text, symbol) }
    }

    public var role: PDRole, symbol: String
    /// What kind of thing it is: its sign, and with a mark the first word of the `place` line; default: `symbol` in the role's circle.
    public var kind: PDKind?
    var sign: PDKind { kind ?? PDKind("", icon: PDIcon(symbol)) }
    /// What it is about, in a word or two: "Question".
    public var state: String
    /// Added to `state` where there is room: "3 updates".
    public var stateDetail: String?
    /// One plain sentence that says what happened ("Sam asked you a question"): its biggest words. Default: `state`.
    public var headline: String?
    public var title: String?
    /// Where: "Print shop #1042".
    public var place: String?
    /// Under `place`, monospaced behind its symbol: a number, a code. Shortened in its middle, whole in its tooltip.
    public var code: Mark?
    /// What `code` is, for VoiceOver: "Order".
    public var codeLabel = "Code"
    /// Under `place` without a code: a plain line.
    public var subtitle: String?
    /// At the right: who and how long ago, "sam · 4 min".
    public var who: String?
    /// Above the quote in a group row: "Sam wrote in Messages".
    public var context: String?
    /// What was said.
    public var quote: String?
    /// 0 hides the quote where the pop-up is open; otherwise it is said whole there.
    public var quoteLines = 3
    /// After "Next:", when the sentence does not say it: "Answer before tomorrow".
    public var next: String?
    /// Marked inside the quote: the user's "@name".
    public var highlight: String?
    /// The rest it stands for, newest first: "+2 more: …".
    public var others: [String] = []
    /// Quiet pills where it is open: "Seen on your phone".
    public var pills: [Mark] = []
    /// At the end of the buttons: an account.
    public var badge: Mark?
    /// Set: a click on the code or the quote hands its text over (to the pasteboard). Nothing in a notification can be selected.
    public var copy: ((String) -> Void)?
    /// The main step. A Capsule keeps it in its top row, so it never moves under the pointer.
    public var primary: PDNoticeAction?
    public var actions: [PDNoticeAction] = []
    public var progress: Progress?
    /// A `.waiting` progress's own buttons.
    public var progressActions: [PDNoticeAction] = []
    public var behavior = Behavior.collapsible
    /// The group block's items, newest first: at most five, and as many as fit, then "+N more".
    public var rows: [PDNotice] = []
    /// A group row's identity: its open state follows it when rows come and go. Give each its own.
    public var id = ""
    /// A group row that starts open: it needs reading or an answer.
    public var urgent = false
    /// A group row's ✕; "Close All" runs every row's. On a lone notification and on the group itself: the words, tooltip and `disabled` of its ✕ or "Close All",
    /// for an app where closing does more than close ("Dismiss Reminder"); `run` is not used there, `onDismiss` is.
    public var close: PDNoticeAction?

    public init(_ state: String, role: PDRole, symbol: String) { (self.state, self.role, self.symbol) = (state, role, symbol) }

    /// All of it in one sentence. VoiceOver does not hear of a window that is never key: post it when the notification appears
    /// (`AccessibilityNotification.Announcement(notice.spoken).post()`).
    public var spoken: String {
        [state, stateDetail, headline == state ? nil : headline, who, title, place, code?.text ?? subtitle, next.map { "Next: " + $0 }].compactMap { $0 }.joined(separator: ", ")
    }
}

/// A notification in its style, inside a fixed frame (`PDNoticeStyle.windowSize`), top-centred: a card opens inside it and the empty area stays
/// transparent. Host it in a borderless, non-activating panel that never becomes key, in a `PDFirstMouseHostingView` with `sizingOptions = []`, and give it a
/// `PDFloatPanels` for its tooltips and menus. The guide shows the whole set-up.
public struct PDNoticeView: View {
    let shape: PDNoticeStyle, content: PDNotice, pinned: Bool, forceExpanded: Bool, block: PDNoticeBlock?
    let onTap: (() -> Void)?, onDismiss: () -> Void, onPin: () -> Void, onHover: (Bool) -> Void
    let compact: Bool
    var width: CGFloat { PDNoticeStyle.width }

    /// `forceExpanded`: drawn open without the pointer, for pictures. `block`: a group's open rows and room. `onTap`: a click on the card (nil:
    /// none). `onHover`: the pointer came, or left 0.3 s ago: a hide timer waits meanwhile. `compact`: a lower card for an app that shows many: a smaller
    /// sign and headline, a closed Capsule of one line and its state, the rest once it is open. A group with a `block` takes it from there. The same window fits both.
    public init(_ content: PDNotice, style: PDNoticeStyle, compact: Bool = false, pinned: Bool = false, forceExpanded: Bool = false, block: PDNoticeBlock? = nil,
                onTap: (() -> Void)? = nil, onDismiss: @escaping () -> Void, onPin: @escaping () -> Void = {}, onHover: @escaping (Bool) -> Void = { _ in }) {
        (self.content, shape, self.pinned, self.forceExpanded, self.block) = (content, style, pinned, forceExpanded, block)
        (self.onTap, self.onDismiss, self.onPin, self.onHover) = (onTap, onDismiss, onPin, onHover)
        self.compact = compact
        _ownBlock = State(initialValue: PDNoticeBlock(compact: compact))
    }

    @Environment(\.pdTheme) var theme
    @Environment(\.pdFloats) var floats
    @Environment(\.colorSchemeContrast) var contrast
    @Environment(\.accessibilityReduceMotion) var reduceMotion
    @State var hovering = false
    @State var hoverGeneration = 0
    /// The block's state when the app passes none, kept across updates.
    @State var ownBlock: PDNoticeBlock

    public var body: some View {
        Group {
            switch shape {
            case .hairline: hairlineCard
            case .capsule: capsuleCard
            case .island: islandCard
            case .group: groupCard
            }
        }
        .frame(width: width + 2 * shape.inset)
        .frame(minHeight: 0, idealHeight: shape.windowSize.height, maxHeight: shape.windowSize.height, alignment: .top)  // a lower window: the card stays at its top
        .onChange(of: hovering) { _, inside in onHover(inside) }
    }

    // MARK: Hairline, Island

    /// The plain card: flat buttons.
    var hairlineCard: some View { lone(RoundedRectangle(cornerRadius: PDRadius.notice, style: .continuous), plain: true) }

    /// The default: the open pop-up's header as a card, soft buttons.
    var islandCard: some View { lone(RoundedRectangle(cornerRadius: PDRadius.island, style: .continuous), plain: false) }

    func lone(_ shapeView: RoundedRectangle, plain: Bool) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 6) {
                SourceTag()
                statePill(withDetail: true).layoutPriority(1)
                Spacer(minLength: 6)
                if let who = content.who { whoText(who) }
                closeButton
            }
            .frame(height: 20)
            HStack(alignment: .top, spacing: compact ? 10 : 12) {
                PDSign(kind: content.sign, role: content.role, size: compact ? 28 : 44)
                VStack(alignment: .leading, spacing: compact ? 1 : 2) {
                    headline(lines: PDNoticeLayout.openLines)
                    itemLines(content, titleFont: PDType.rowTitle, titleLines: PDNoticeLayout.openLines)
                    quoteBlock(content, lines: PDNoticeLayout.wholeQuote(content), context: false).padding(.top, compact ? 4 : 6)
                }
            }
            .padding(.top, compact ? 5 : 9)
            ViewThatFits(in: .horizontal) {  // level with the text while the buttons have room there, else from the card's edge
                actionRow(includePrimary: true, plain: plain).padding(.leading, compact ? 38 : 56)
                actionRow(includePrimary: true, plain: plain)
                actionRow(includePrimary: true, plain: plain, fit: .fewer).padding(.leading, compact ? 38 : 56)
                actionRow(includePrimary: true, plain: plain, fit: .fewer)
                actionRow(includePrimary: true, plain: plain, fit: .lines)
            }
            .padding(.top, compact ? 7 : 11)
        }
        .padding(.leading, 14).padding(.trailing, 12).padding(.top, compact ? 8 : 10).padding(.bottom, compact ? 9 : 13)
        .frame(width: width, alignment: .topLeading)
        .modifier(card(shapeView))
    }

    /// What every shape is drawn on: its surface, its edge and shadow, its hover and click area.
    func card(_ shapeView: RoundedRectangle) -> NoticeCard {
        NoticeCard(shape: shapeView, gradient: shape.hasGradient, hovering: $hovering, generation: $hoverGeneration, onTap: onTap)
    }

    /// The sentence that says what happened.
    func headline(lines: Int) -> some View {
        Text(verbatim: content.headline ?? content.state).font(compact ? PDType.font(15, .bold) : PDType.headline).foregroundStyle(theme.ink).lineLimit(lines)
            .fixedSize(horizontal: false, vertical: true)
    }

    // MARK: Capsule

    @ViewBuilder var capsuleCard: some View { if compact { compactCapsule } else { regularCapsule } }

    /// Its state and what happened, 56 pt high (more for a second line); open, what a regular one says at once comes under it.
    var compactCapsule: some View {
        let open = isOpen
        return VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .top, spacing: 10) {
                PDSign(kind: content.sign, role: content.role, size: 32).padding(.top, 6)
                VStack(alignment: .leading, spacing: 1) {
                    HStack(spacing: 6) {
                        SourceTag()
                        statePill(withDetail: false)
                        Spacer(minLength: 4)
                        if pinnable { pinButton }
                        closeButton
                    }
                    .frame(height: 21)
                    HStack(alignment: .top, spacing: 10) {
                        Text(verbatim: content.headline ?? content.state).font(PDType.title).foregroundStyle(theme.ink)
                            .lineLimit(open ? PDNoticeLayout.openLines : PDNoticeLayout.closedLines).fixedSize(horizontal: false, vertical: true)
                            .padding(.vertical, 2.5).frame(maxWidth: .infinity, alignment: .leading)
                            .pdTip(open ? nil : PDNoticeLayout.cut(content.headline ?? "", shown: PDNoticeLayout.closedLines, width: width - 84 - (content.primary.map { PDNoticeLayout.width([$0]) } ?? 0), font: PDType.nsFont(14, .bold)))
                        if let primary = content.primary { button(primary, plain: false, short: true, height: 22).layoutPriority(1) }
                    }
                }
                .padding(.vertical, 6)
            }
            .frame(minHeight: PDNoticeStyle.compactCapsuleHeight, alignment: .top)
            .accessibilityElement(children: .contain)
            if open {
                VStack(alignment: .leading, spacing: 0) {
                    if let title = content.title { Text(verbatim: title).font(PDType.meta).foregroundStyle(theme.secondaryInk).lineLimit(PDNoticeLayout.openLines).fixedSize(horizontal: false, vertical: true) }
                    itemLines(content, titleFont: PDType.rowTitle, titleLines: 0)
                    quoteBlock(content, lines: PDNoticeLayout.wholeQuote(content), context: false).padding(.top, 4)
                    ViewThatFits(in: .horizontal) { ForEach(Fit.allCases, id: \.self) { actionRow(includePrimary: false, plain: false, fit: $0) } }.padding(.top, 7)
                }
                .padding(.leading, 42).padding(.bottom, 10)
            }
        }
        .padding(.leading, 13).padding(.trailing, 14)
        .frame(width: width, alignment: .topLeading)
        .modifier(card(RoundedRectangle(cornerRadius: PDRadius.capsule - 2, style: .continuous)))  // a full half circle draws stray ticks at its ends
        .animation(openAnimation, value: open)
    }

    var regularCapsule: some View {
        let open = isOpen
        return VStack(alignment: .leading, spacing: 0) {
            // The top part stays put when the pill opens: the primary action never moves under the pointer.
            HStack(alignment: .top, spacing: 12) {
                PDSign(kind: content.sign, role: content.role, size: 44).padding(.top, 6.5)
                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 6) {
                        SourceTag()
                        statePill(withDetail: false)
                        Spacer(minLength: 4)
                        if pinnable { pinButton }
                        closeButton
                    }
                    .frame(height: 22)
                    HStack(alignment: .top, spacing: 10) {
                        let lines = open ? PDNoticeLayout.openLines : PDNoticeLayout.closedLines
                        let room = width - 96 - (content.primary.map { PDNoticeLayout.width([$0]) } ?? 0)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(verbatim: content.headline ?? content.state).font(PDType.title).foregroundStyle(theme.ink)
                                .lineLimit(lines).fixedSize(horizontal: false, vertical: true)
                            // Open, a quote that stands in for the title is said once: in its panel below.
                            if let line = content.title ?? (open && content.quoteLines > 0 ? nil : content.quote) {
                                (open ? Text(verbatim: line) : kindWord(content) + Text(verbatim: line)).font(PDType.meta).foregroundStyle(theme.secondaryInk)
                                    .lineLimit(lines).fixedSize(horizontal: false, vertical: true)
                                    .pdTip(open ? nil : PDNoticeLayout.cut(line, shown: PDNoticeLayout.closedLines, width: room, font: PDType.nsFont(12, .medium)))
                            }
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        if let primary = content.primary { button(primary, plain: false, short: true).layoutPriority(1).padding(.top, 4) }
                    }
                }
            }
            .padding(.vertical, 12.5)
            .frame(minHeight: 82, alignment: .top)
            .accessibilityElement(children: .contain)
            if open {
                VStack(alignment: .leading, spacing: 0) {
                    itemLines(content, titleFont: PDType.rowTitle, titleLines: 0)
                    quoteBlock(content, lines: PDNoticeLayout.wholeQuote(content), context: false).padding(.top, 6)
                    ViewThatFits(in: .horizontal) { ForEach(Fit.allCases, id: \.self) { actionRow(includePrimary: false, plain: false, fit: $0) } }.padding(.top, 10)
                }
                .padding(.leading, 56).padding(.bottom, 14)
            }
        }
        .padding(.leading, 16).padding(.trailing, 14)
        .frame(width: width, alignment: .topLeading)
        .modifier(card(RoundedRectangle(cornerRadius: PDRadius.capsule, style: .continuous)))
        .animation(openAnimation, value: open)
    }

    // MARK: Group

    var blockState: PDNoticeBlock { block ?? ownBlock }

    /// The group block: a header, a card per item, then "+N more" and the one
    /// filled button. Its top stays put; a click that opens or closes a row only grows or shrinks it downward. Hover never
    /// changes its size.
    var groupCard: some View {
        let state = blockState
        let rows = Self.told(content.rows.isEmpty ? [content] : content.rows)
        let shown = state.shown(rows)
        let more = rows.count - shown
        var main = content.primary
        if rows.contains(where: { $0.primary?.short != nil }) { main?.prominent = false }  // an open row's main step is the filled one
        return VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 7) {
                SourceTag()
                SourceTag.dot(13)
                Text(Image(systemName: content.symbol)).foregroundStyle(theme.tone(content.role).ink).fixedSize().accessibilityHidden(true)
                // The block's title: a second line fits the header, and it keeps its words before the detail does.
                Text(verbatim: content.state).font(PDType.rowTitle).foregroundStyle(theme.ink).lineLimit(2).layoutPriority(1)
                if let detail = content.stateDetail { Text(verbatim: "· " + detail).foregroundStyle(theme.secondaryInk) }
                Spacer(minLength: 4)
                button(closeAllAction(rows), plain: false).fixedSize()
            }
            .font(PDType.meta).lineLimit(1)
            .frame(height: PDNoticeLayout.header)
            .accessibilityElement(children: .contain)
            .accessibilityLabel([content.state, content.stateDetail].compactMap { $0 }.joined(separator: ", "))
            .accessibilityAddTraits(.isHeader)
            ForEach(rows.prefix(shown), id: \.id) { row in
                groupRow(row, open: state.isOpen(row), toggle: state.always || !PDNoticeLayout.hasMore(row, compact: state.compact) ? nil : { state.toggle(row) })
            }
            HStack(spacing: 8) {
                if more > 0 { Text(verbatim: "+\(more) more").font(PDType.meta).foregroundStyle(theme.secondaryInk).lineLimit(1) }
                Spacer(minLength: 4)
                if let main, more > 0 || !state.compact { button(main, plain: false) }
            }
            .frame(height: PDNoticeLayout.footer(more: more, compact: state.compact))
        }
        .padding(.leading, 14).padding(.trailing, 11)
        .frame(width: width, height: state.height(rows), alignment: .topLeading)
        .modifier(card(RoundedRectangle(cornerRadius: PDRadius.island, style: .continuous)))
        .animation(PDMotion.block(reduceMotion), value: state.expanded)
        .animation(PDMotion.block(reduceMotion), value: state.closed)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(content.state)
    }

    /// Rows without an `id` of their own get one by their place, or two would share a view and an open state.
    static func told(_ rows: [PDNotice]) -> [PDNotice] {
        var seen = Set<String>()
        return rows.enumerated().map { i, row in
            var row = row
            if row.id.isEmpty || !seen.insert(row.id).inserted { row.id = "row \(i)" }
            return row
        }
    }

    /// "Close All": every row's ✕ (the hidden "+N more" rows too); a row without one is left alone. The last row's closes the pop-up.
    static func closeAll(_ rows: [PDNotice]) {
        for row in rows where row.close?.disabled != true { row.close?.run?() }
    }

    /// "Close All", or the group's own words for it.
    func closeAllAction(_ rows: [PDNotice]) -> PDNoticeAction {
        var action = PDNoticeAction(content.close?.title ?? "Close All", tip: content.close?.tip ?? "Close every notification; nothing else changes") { Self.closeAll(rows); onDismiss() }
        action.disabled = content.close?.disabled ?? false
        return action
    }

    /// One row. Its top never moves: state and who, title, place (two lines each), the chevron when there is more. Open, both are whole and it adds the code, who said it where,
    /// the quote, "+N more", the quiet pills and every button, the main step first and filled; without one the footer holds the card's one
    /// filled button. Closed, the main step is a small button beside the place. `toggle` nil: no chevron (always open, or nothing more to show).
    func groupRow(_ row: PDNotice, open: Bool, toggle: (() -> Void)?) -> some View {
        let buttons = PDNoticeLayout.rowButtons(row)
        let step = PDNoticeLayout.step(row, open: open)
        let compact = blockState.compact && !PDNoticeLayout.isMessage(row)
        return VStack(alignment: .leading, spacing: 0) {
            if compact { compactTop(row, open: open, step: step, toggle: toggle) } else {
            HStack(alignment: .top, spacing: 10) {
                PDSign(kind: row.sign, role: row.role, size: 28)
                VStack(alignment: .leading, spacing: 1) {
                    HStack(spacing: 6) {
                        PDPill([row.state, row.stateDetail].compactMap { $0 }.joined(separator: " · "), symbol: row.symbol, role: row.role).strong
                            .layoutPriority(1)
                        if let who = row.who { whoText(who) }
                    }
                    .lineLimit(1)
                    .frame(height: 18)
                    itemLines(row, titleFont: PDType.rowTitle, titleLines: open ? PDNoticeLayout.openLines : PDNoticeLayout.closedLines, code: open, metaLines: open ? PDNoticeLayout.openLines : PDNoticeLayout.closedLines,
                              metaRoom: step == nil ? 0 : PDNoticeLayout.stepRoom, titleWidth: PDNoticeLayout.titleWidth)
                }
                .accessibilityElement(children: .combine)
                Spacer(minLength: 4)
                if let toggle {
                    iconButton(open ? "chevron.up" : "chevron.down", label: open ? "Hide Details" : "Show Details",
                               help: open ? "Hide the details and buttons" : "Show the details and buttons", action: toggle)
                } else {
                    Color.clear.frame(width: 22, height: 22).accessibilityHidden(true)
                }
                if let close = row.close, let run = close.run {
                    iconButton(close.symbol ?? "xmark", label: "\(close.title) \(row.title ?? row.state)", help: close.tip, disabled: close.disabled, action: run)
                }
            }
            .padding(.vertical, 10)
            .frame(height: PDNoticeLayout.top(row, open: open), alignment: .top)
            .contentShape(Rectangle())
            .onTapGesture { toggle?() }
            .pointingHand(toggle != nil)
            .overlay(alignment: .bottomTrailing) {
                if let step, let run = step.run {
                    Button(step.short ?? step.title, systemImage: step.symbol ?? "play.fill", action: run).pdButton(.tinted, small: true, tip: step.tip).disabled(step.disabled)
                        .accessibilityLabel(step.title).pointingHand().padding(.bottom, 8)
                }
            }
            }
            if open {
                VStack(alignment: .leading, spacing: 0) {
                    quoteBlock(row, lines: PDNoticeLayout.wholeQuote(row), context: true)
                    if PDNoticeLayout.buttons(row) > 0 {
                    Group {
                        if row.progress?.phase == .waiting {
                            waitingRow(row, lines: 1) { rowOf(buttons) }
                        } else if let run = row.progress {
                            HStack(spacing: 6) {
                                runLine(run, lines: PDNoticeLayout.openLines)
                                Spacer(minLength: 4)
                            }
                        } else {
                            rowOf(buttons)
                        }
                    }
                    .frame(height: PDNoticeLayout.buttons(row), alignment: .top).padding(.top, 8)
                    }
                }
                .padding(.leading, PDNoticeLayout.indent)
                .frame(height: PDNoticeLayout.openHeight(row, compact: compact) - PDNoticeLayout.top(row, open: true, compact: compact), alignment: .top)
                .transition(.opacity)
            }
        }
        .background {  // each row its own card on the gradient, a gap between them
            let card = RoundedRectangle(cornerRadius: 13, style: .continuous)
            card.fill(theme.surface).overlay(card.strokeBorder(contrast == .increased ? theme.ink : theme.stroke))
                .padding(.horizontal, -7).padding(.vertical, 2)
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(row.spoken + (toggle == nil ? "" : open ? ", open" : ", closed"))
    }

    /// A compact row's top: its state and who, then the title with the main step beside it; the place once it is open.
    private func compactTop(_ row: PDNotice, open: Bool, step: PDNoticeAction?, toggle: (() -> Void)?) -> some View {
        HStack(alignment: .top, spacing: 10) {
            PDSign(kind: row.sign, role: row.role, size: 28).padding(.top, 7)
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: 6) {
                    HStack(spacing: 6) {
                        PDPill([row.state, row.stateDetail].compactMap { $0 }.joined(separator: " · "), symbol: row.symbol, role: row.role).strong.layoutPriority(1)
                        if let who = row.who { whoText(who) }
                    }
                    .lineLimit(1).accessibilityElement(children: .combine)
                    Spacer(minLength: 0)
                    if let toggle {
                        iconButton(open ? "chevron.up" : "chevron.down", label: open ? "Hide Details" : "Show Details",
                                   help: open ? "Hide the details and buttons" : "Show the details and buttons", action: toggle)
                    }
                    if let close = row.close, let run = close.run {
                        iconButton(close.symbol ?? "xmark", label: "\(close.title) \(row.title ?? row.state)", help: close.tip, disabled: close.disabled, action: run)
                    }
                }
                .frame(height: 22)
                HStack(alignment: .top, spacing: 8) {
                    itemLines(row, titleFont: PDType.rowTitle, titleLines: open ? PDNoticeLayout.openLines : PDNoticeLayout.closedLines, code: open, place: open, metaLines: PDNoticeLayout.openLines,
                              titleWidth: PDNoticeLayout.textWidth(row, open: open, compact: true))
                        .padding(.top, 2).accessibilityElement(children: .combine)
                    Spacer(minLength: 0)
                    if let step, let run = step.run {
                        Button(step.short ?? step.title, systemImage: step.symbol ?? "play.fill", action: run).pdButton(.tinted, small: true, tip: step.tip).disabled(step.disabled)
                            .accessibilityLabel(step.title).pointingHand().fixedSize()
                    }
                }
            }
        }
        .padding(.vertical, 7)
        .frame(height: PDNoticeLayout.top(row, open: open, compact: true), alignment: .top)
        .contentShape(Rectangle())
        .onTapGesture { toggle?() }
        .pointingHand(toggle != nil)
    }

    /// A group row's buttons, on one line or two.
    private func rowOf(_ buttons: [PDNoticeAction]) -> some View {
        PDFlow(spacing: 6) { ForEach(Array(buttons.enumerated()), id: \.offset) { _, action in button(action, plain: false) } }
    }

    // MARK: Shared parts

    /// Capsule and Island: open while hovered or pinned; a message is always open, a summary never.
    var isOpen: Bool {
        switch content.behavior {
        case .alwaysOpen: true
        case .neverOpens: shape.collapsedHeight == nil
        case .collapsible: shape.collapsedHeight == nil || forceExpanded || hovering || pinned
        }
    }

    var pinnable: Bool { shape.collapsedHeight != nil && content.behavior == .collapsible }
    var openAnimation: Animation? { PDMotion.notice(reduceMotion) }
    /// Symbol and word on the level's pill: the state never rests on colour. None when the sentence says the same words (a note).
    @ViewBuilder func statePill(withDetail: Bool) -> some View {
        if content.headline != content.state {
            SourceTag.dot(12)
            PDPill(withDetail ? [content.state, content.stateDetail].compactMap { $0 }.joined(separator: " · ") : content.state,
                     symbol: content.symbol, role: content.role).strong
        }
    }

    /// "Invoice · " in its mark's colour; nothing for a kind without a mark.
    func kindWord(_ c: PDNotice) -> Text {
        guard let kind = c.kind, let mark = kind.mark else { return Text(verbatim: "") }
        return Text(verbatim: kind.word).fontWeight(.bold).foregroundStyle(theme.mark(mark).ink) + Text(verbatim: " · ")
    }

    func whoText(_ who: String) -> some View {
        Text(verbatim: who).font(PDType.small).foregroundStyle(theme.secondaryInk).lineLimit(1).layoutPriority(0.5)
    }

    /// The title (`titleLines`; 0: none, the Capsule has it in its top row), the place and, with `code`, the code (or `subtitle`).
    /// `titleWidth`: what the title wraps in (default: a lone card's).
    func itemLines(_ c: PDNotice, titleFont: Font, titleLines: Int, code showsCode: Bool = true, place showsPlace: Bool = true, metaLines: Int = PDNoticeLayout.openLines, metaRoom: CGFloat = 0, titleWidth: CGFloat = 338) -> some View {
        VStack(alignment: .leading, spacing: 1) {
            if titleLines > 0, let title = c.title {
                Text(verbatim: title).font(titleFont).foregroundStyle(theme.ink).lineLimit(titleLines)
                    .fixedSize(horizontal: false, vertical: true).padding(.bottom, 1)
                    .pdTip(PDNoticeLayout.cut(title, shown: titleLines, width: titleWidth))
            }
            Group {
                if showsPlace, let meta = c.place { (kindWord(c) + Text(verbatim: meta)).font(PDType.meta).foregroundStyle(theme.secondaryInk).padding(.trailing, metaRoom) }
                if !showsCode {
                    EmptyView()
                } else if let code = c.code {
                    (Text(Image(systemName: code.symbol)) + Text(verbatim: " " + code.text))
                        .font(PDType.code).foregroundStyle(theme.secondaryInk).truncationMode(.middle)
                        .pdNoticeTip(c.copy == nil ? code.text : "\(code.text), click to copy", floats: floats, pointer: false).accessibilityLabel("\(c.codeLabel) \(code.text)")
                        .pdCopy(code.text, c.copy, hint: "Copy")
                } else if let sub = c.subtitle {
                    Text(verbatim: sub).font(PDType.meta).foregroundStyle(theme.secondaryInk)
                }
            }
            .lineLimit(metaLines).fixedSize(horizontal: false, vertical: true)
        }
    }

    func quoteBlock(_ c: PDNotice, lines: Int, context: Bool) -> some View { NoticeQuote(content: c, lines: lines, context: context) }

    func badgeView(_ badge: PDNotice.Mark) -> some View {
        HStack(spacing: 3) {
            Text(Image(systemName: badge.symbol)).accessibilityHidden(true)
            Text(verbatim: badge.text)
        }
        .font(PDType.small).foregroundStyle(theme.secondaryInk).lineLimit(1).fixedSize()
    }

    /// How the buttons take less room, in this order: no button is ever cut, the main step's least of all.
    enum Fit: CaseIterable {
        case all
        /// Without those the chevron's menu has too.
        case fewer
        /// And on as many lines as they need.
        case lines
    }

    /// The button row, then the account.
    @ViewBuilder func actionRow(includePrimary: Bool, plain: Bool, fit: Fit = .all) -> some View {
        if content.progress?.phase == .waiting {
            waitingRow(content, lines: 2) { buttonRow(includePrimary: includePrimary, plain: plain, fit: fit) }
        } else if let run = content.progress { runLine(run, lines: PDNoticeLayout.openLines) } else { buttonRow(includePrimary: includePrimary, plain: plain, fit: fit) }
    }

    /// What a run on the item is doing, in place of its buttons: a spinner while it starts, the main step's symbol once it runs, a
    /// warning and the error when it didn't start.
    func runLine(_ run: PDNotice.Progress, lines: Int) -> some View {
        HStack(spacing: 7) {
            switch run.phase {
            case .waiting, .starting: ProgressView().controlSize(.small).frame(width: 16, height: 16)
            case .running: Text(Image(systemName: run.symbol)).foregroundStyle(theme.tone(.ready).ink)
            case .failed: Text(Image(systemName: "exclamationmark.triangle.fill")).foregroundStyle(theme.tone(.fix).ink)
            }
            Text(verbatim: run.text).foregroundStyle(run.phase == .failed ? theme.ink : theme.secondaryInk).lineLimit(lines)
                .fixedSize(horizontal: false, vertical: true)
        }
        .font(PDType.rowTitle)
        .frame(minHeight: 26, alignment: .leading)
        .accessibilityElement(children: .combine)
    }

    @ViewBuilder func buttonRow(includePrimary: Bool, plain: Bool, fit: Fit) -> some View {
        let actions = ((includePrimary ? [content.primary].compactMap { $0 } : []) + content.actions).filter { fit == .all || !$0.inMenu }
        let buttons = ForEach(Array(actions.enumerated()), id: \.offset) { _, action in button(action, plain: plain) }
        if fit == .lines {
            PDFlow(spacing: 6) {
                buttons
                if let badge = content.badge { badgeView(badge).frame(height: 26) }
            }
        } else {
            HStack(spacing: 6) {
                // At their full width: beside a spacer a stack offers each only its share, and cut "Snooze" with room to spare.
                HStack(spacing: 6) { buttons }.fixedSize()
                if let badge = content.badge {
                    Spacer(minLength: 4)
                    badgeView(badge)
                }
            }
        }
    }

    /// `short`: with its short word (a closed pop-up).
    @ViewBuilder func button(_ action: PDNoticeAction, plain: Bool, short: Bool = false, height: CGFloat = 26) -> some View {
        let title = short ? action.short ?? action.title : action.title
        if action.run != nil || action.menu != nil {
            NoticeButton(action: action, floats: floats) {
                switch (action.display, action.symbol) {
                case (.icon, let symbol?): Text(Image(systemName: symbol)).fixedSize()  // never squeezed away by long titles
                case (.titleAndIcon, let symbol?): HStack(spacing: 5) { Text(Image(systemName: symbol)); Text(verbatim: title).lineLimit(1) }
                default: Text(verbatim: title).lineLimit(1)
                }
                if action.menu != nil { Text(Image(systemName: "chevron.down")).font(.system(size: 8, weight: .bold)).fixedSize() }
            }
            .buttonStyle(NoticeButtonStyle(theme: theme, prominent: action.prominent, plain: plain, padding: action.padding, height: height))
            .disabled(action.disabled)
            .pdNoticeTip(action.tip, floats: floats)
            .accessibilityLabel(action.title)
            .accessibilityHint(action.tip)
        } else {
            Text(verbatim: action.title).font(PDType.button).foregroundStyle(theme.secondaryInk).fixedSize().frame(height: 26)
                .pdNoticeTip(action.tip, floats: floats, pointer: false)
                .accessibilityLabel(action.tip)
        }
    }

    func iconButton(_ symbol: String, label: String, help: String, disabled: Bool = false, action: @escaping () -> Void) -> some View {
        Button {
            floats.tip(nil, .zero)  // the row may move: its tooltip goes now
            action()
        } label: {
            Text(Image(systemName: symbol)).font(Font.system(size: 11, weight: .bold)).frame(width: 22, height: 22).contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .foregroundStyle(theme.secondaryInk)
        .disabled(disabled)
        .pdNoticeTip(help, floats: floats)
        .accessibilityLabel(label)
        .accessibilityHint(help)
    }

    var closeButton: some View {
        iconButton("xmark", label: content.close?.title ?? "Close", help: content.close?.tip ?? "Close", disabled: content.close?.disabled ?? false, action: onDismiss)
    }

    var pinButton: some View {
        iconButton(pinned ? "pin.fill" : "pin", label: pinned ? "Collapse" : "Keep Open",
                   help: pinned ? "Let it collapse when the pointer leaves" : "Keep it open", action: onPin)
    }

}

/// A pop-up's card: the gradient or the plain surface, a soft edge (2 pt of ink under Increase Contrast), its shadow, and the
/// hover and click area.
struct NoticeCard: ViewModifier {
    let shape: RoundedRectangle
    let gradient: Bool
    @Binding var hovering: Bool
    @Binding var generation: Int
    let onTap: (() -> Void)?
    @Environment(\.pdTheme) private var theme
    @Environment(\.colorSchemeContrast) private var contrast

    func body(content: Content) -> some View {
        content
            .background(shape.fill(LinearGradient(colors: gradient ? [theme.heroTop, theme.heroBottom] : [theme.surface, theme.surface],
                                                  startPoint: .top, endPoint: .bottom)))
            .clipShape(shape)
            .overlay(shape.strokeBorder(contrast == .increased ? theme.ink : theme.stroke, lineWidth: contrast == .increased ? 2 : 1))
            .shadow(color: theme.shadow, radius: 12, y: 6)
            .modifier(HoverOpen(hovering: $hovering, generation: $generation, shape: shape, onTap: onTap))
    }
}

/// A group block's rows: one opened by a click at a time (an accordion), or all open (`always`). An urgent row starts open
/// and stays open until its own click closes it.
@MainActor @Observable public final class PDNoticeBlock {
    /// The row a click opened, by its id.
    public var expanded: String?
    /// Urgent rows a click closed.
    public var closed: Set<String> = []
    public var always = false
    /// The card's most: on a screen lower than `windowSize`, the window's own height minus `inset`. Rows that don't fit fold into "+N more".
    public var room: CGFloat = .greatestFiniteMagnitude

    /// Lower rows: a closed one has no place line, and there is a footer only for "+N more" (its button comes with it).
    public let compact: Bool

    /// The most rows a block shows; the rest are "+N more".
    nonisolated public static let maxRows = 5

    public init(always: Bool = false, compact: Bool = false) { (self.compact, self.always) = (compact, always) }

    /// A row with nothing more to show (`PDNoticeLayout.hasMore`) is never open.
    public func isOpen(_ row: PDNotice) -> Bool { PDNoticeLayout.hasMore(row, compact: compact) && (always || expanded == row.id || (row.urgent && !closed.contains(row.id))) }

    /// A click on a row: a closed one opens and the row a click opened before closes; an open one closes.
    public func toggle(_ row: PDNotice) {
        if isOpen(row) {
            if expanded == row.id { expanded = nil }
            if row.urgent { closed.insert(row.id) }
        } else {
            expanded = row.id
            closed.remove(row.id)
        }
    }

    func rowHeight(_ row: PDNotice) -> CGFloat { isOpen(row) ? PDNoticeLayout.openHeight(row, compact: compact) : PDNoticeLayout.top(row, open: false, compact: compact) }
    public func shown(_ rows: [PDNotice]) -> Int { PDNoticeLayout.shown(rows.map(rowHeight), room: room, compact: compact) }
    public func height(_ rows: [PDNotice]) -> CGFloat { PDNoticeLayout.height(rows.map(rowHeight), shown: shown(rows), compact: compact) }
}

/// The group block's geometry, pure: header, rows (each its own card), footer ("+N more", the button). A row's
/// open height follows its text: the title's lines and the quote's (measured at the card's width, as SwiftUI wraps them).
enum PDNoticeLayout {
    static let maxRows = PDNoticeBlock.maxRows
    static let header: CGFloat = 36
    /// A closed row: state line, title, place.
    static let row: CGFloat = 72
    /// The code (or the subtitle), open rows only.
    static let codeLine: CGFloat = 16
    static let titleLine: CGFloat = 17
    /// The quiet pills and their gap, open rows only.
    static let pillsLine: CGFloat = 25
    static let line: CGFloat = 15
    /// A line of a code or of "+N more".
    static let smallLine: CGFloat = 14
    /// Lines of a closed row's title, and of the text under it, before they are cut.
    static let closedLines = 2
    /// Where a pop-up is open it says everything: these are only ceilings against a runaway text.
    static let openLines = 10
    static let maxQuoteLines = 20
    /// Beside a closed row's step button, the place wraps this much earlier.
    static let stepRoom: CGFloat = 36
    static let footer: CGFloat = 44
    /// A compact closed row: state line and title.
    static let compactRow: CGFloat = 58
    /// The place, open compact rows only.
    static let placeLine: CGFloat = 10
    static func footer(more: Int, compact: Bool) -> CGFloat { !compact ? footer : more > 0 ? 38 : 7 }
    static var width: CGFloat { PDNoticeStyle.width }
    /// The block's panel never needs more: rows that do not fit fold into "+N more".
    static let maxHeight: CGFloat = 1700

    /// Left of a row's text: its circle and the gap.
    static let indent: CGFloat = 38
    /// Around the quote in its panel.
    static let quotePadding = NSSize(width: 9, height: 6)

    /// Beside the chevron and the ✕, with the gaps around them.
    static var titleWidth: CGFloat { textWidth - 10 - 4 - 10 - 22 - 10 - 22 }

    /// The main step a closed row shows beside its text.
    static func step(_ r: PDNotice, open: Bool) -> PDNoticeAction? { open || r.progress != nil ? nil : r.primary.flatMap { $0.short == nil ? nil : $0 } }

    /// What a row's title wraps in. Compact: the chevron and the ✕ are in the line above, the step is beside the text.
    static func textWidth(_ r: PDNotice, open: Bool, compact: Bool) -> CGFloat {
        compact ? textWidth - 8 - (step(r, open: open).map { width([$0]) + 8 } ?? 0) : titleWidth + (r.close == nil ? 32 : 0)
    }

    static func titleLines(_ r: PDNotice, open: Bool = true, compact: Bool = false) -> Int {
        lines(r.title, font: PDType.nsFont(13, .semibold), width: textWidth(r, open: open, compact: compact), max: open ? openLines : closedLines)
    }

    static func placeLines(_ r: PDNotice, open: Bool = true, compact: Bool = false) -> Int {
        let word = r.kind.flatMap { $0.mark == nil ? nil : $0.word + " · " } ?? ""
        return lines(r.place.map { word + $0 }, font: PDType.nsFont(12, .medium), width: textWidth(r, open: open, compact: compact) - (!compact && step(r, open: open) != nil ? stepRoom : 0),
                     max: open ? openLines : closedLines)
    }

    /// The code (or the subtitle), open rows only.
    static func codeHeight(_ r: PDNotice, compact: Bool) -> CGFloat {
        let width = textWidth(r, open: true, compact: compact)
        if let code = r.code { return codeLine + CGFloat(lines(code.text, font: .monospacedSystemFont(ofSize: 11, weight: .medium), width: width - 18, max: openLines) - 1) * smallLine }
        return r.subtitle == nil ? 0 : codeLine + CGFloat(max(lines(r.subtitle, font: PDType.nsFont(12, .medium), width: width, max: openLines), 1) - 1) * line
    }

    /// Opening the row shows something a closed one does not: more parts, or text the closed one cuts. False: no chevron.
    static func hasMore(_ r: PDNotice, compact: Bool) -> Bool {
        let compact = compact && !isMessage(r)
        if wholeQuote(r) > 0 && r.quote?.isEmpty == false || r.context != nil || r.next != nil || r.code != nil || r.subtitle != nil || r.progress != nil { return true }
        if !r.others.isEmpty || !r.pills.isEmpty || compact && r.place != nil { return true }
        let buttons = rowButtons(r)
        if !buttons.isEmpty && !(buttons.count == 1 && r.primary?.short != nil) { return true }
        func cut(_ text: String?, _ font: NSFont, _ width: CGFloat) -> Bool { lines(text, font: font, width: width, max: openLines) > closedLines }
        return cut(r.title, PDType.nsFont(13, .semibold), textWidth(r, open: false, compact: compact))
            || placeLines(r, open: true, compact: compact) > closedLines || placeLines(r, open: false, compact: compact) != placeLines(r, open: true, compact: compact)
    }

    /// The title when `shown` lines of `width` cut it: its tooltip.
    static func cut(_ title: String, shown: Int, width: CGFloat, font: NSFont = PDType.nsFont(13, .semibold)) -> String? { lines(title, font: font, width: width, max: 9) > shown ? title : nil }
    static func wholeQuote(_ r: PDNotice) -> Int { r.quoteLines == 0 ? 0 : maxQuoteLines }
    static func quoteLines(_ row: PDNotice) -> Int {
        row.quoteLines == 0 ? 0 : lines(row.quote, font: PDType.nsFont(12, .medium), width: width - 25 - indent - 2 * quotePadding.width, max: maxQuoteLines)
    }

    /// The row's top part: closed, or open with the whole title and place and the code. A message has only its state line.
    static func top(_ r: PDNotice, open: Bool, compact: Bool = false) -> CGFloat {
        if isMessage(r) { return message }
        let title = CGFloat(titleLines(r, open: open, compact: compact) - 1) * titleLine
        let place = CGFloat(max(placeLines(r, open: open, compact: compact) - 1, 0)) * line
        let base = compact ? compactRow + (open && r.place != nil ? placeLine + place : 0) : row + place
        return base + title + (open ? codeHeight(r, compact: compact) : 0)
    }
    static let message: CGFloat = 40
    static func isMessage(_ r: PDNotice) -> Bool { r.title == nil && r.place == nil }

    /// Open: the top, who said it where, the quote, "+N more" and the buttons.
    static func openHeight(_ r: PDNotice, compact: Bool = false) -> CGFloat {
        let quote = quoteLines(r)
        func said(_ text: String?, _ one: CGFloat, _ each: CGFloat, _ font: NSFont = PDType.nsFont(12, .medium)) -> CGFloat {
            text == nil ? 0 : one + CGFloat(max(lines(text, font: font, width: textWidth, max: openLines), 1) - 1) * each
        }
        let others = r.others.isEmpty ? nil : "+\(r.others.count) more: " + r.others.joined(separator: " · ")
        let buttons = buttons(r)
        return top(r, open: true, compact: compact) + said(r.context.map { $0 + ":" }, 18, line) + (quote == 0 ? 0 : CGFloat(quote) * line + 2 * quotePadding.height)
            + said(r.next.map { "Next: " + $0 }, 18, line) + said(others, 19, smallLine, PDType.nsFont(11, .medium))
            + (r.pills.isEmpty ? 0 : pillsLine) + (buttons == 0 ? 0 : 8 + buttons) + 10
    }

    /// The buttons' row, or the run line in its place (its words wrap); 0 when there is neither.
    static func buttons(_ r: PDNotice) -> CGFloat {
        if let run = r.progress, run.phase != .waiting {
            let words = CGFloat(lines(run.text, font: PDType.nsFont(13, .semibold), width: textWidth - 23, max: openLines)) * titleLine
            return run.phase == .failed ? max(40, words + 6) : max(26, words)
        }
        if r.progress == nil && rowButtons(r).isEmpty { return 0 }
        return (r.progress == nil ? 26 : 58) + (width(rowButtons(r)) > textWidth ? 32 : 0)  // a waiting run's line is above them
    }

    /// Beside a row's circle.
    static var textWidth: CGFloat { width - 25 - indent }

    /// A row's buttons in order: the main one (Copy Code, Reply) first, filled when it is an main step's, the rest as icons;
    /// where they don't fit one line, without those the chevron's menu has too.
    static func rowButtons(_ row: PDNotice) -> [PDNoticeAction] {
        let all = [row.primary].compactMap { $0 } + row.actions
        let main = all.firstIndex { $0.prominent } ?? (row.primary == nil ? nil : 0)
        let ordered = (main.map { [all[$0]] } ?? []) + all.enumerated().filter { $0.offset != main }.map(\.element)
        let buttons = ordered.enumerated().map { i, action in
            var a = action
            a.prominent = i == 0 && a.short != nil
            if i > 0 || main == nil, a.symbol != nil { (a.display, a.padding) = (.icon, 7) }
            return a
        }
        return width(buttons) > textWidth ? buttons.filter { !$0.inMenu } : buttons
    }

    /// At least what the buttons take on one line (a symbol counts as the widest one).
    static func width(_ buttons: [PDNoticeAction]) -> CGFloat {
        buttons.reduce(CGFloat(buttons.count - 1) * 6) { sum, a in
            let words = a.display == .icon && a.symbol != nil ? 0 : (a.title as NSString).size(withAttributes: [.font: PDType.nsFont(12, .bold)]).width
            let symbol: CGFloat = a.symbol == nil || a.display == .title ? 0 : 18
            return sum + 2 * a.padding + words.rounded(.up) + symbol + (words > 0 && symbol > 0 ? 5 : 0) + (a.menu == nil ? 0 : 13)
        }
    }

    /// Lines `text` wraps to at `width` (at least 1, at most `max`); 0 for no text.
    static func lines(_ text: String?, font: NSFont, width: CGFloat, max: Int) -> Int {
        guard let text, !text.isEmpty else { return 0 }
        let height = (text as NSString).boundingRect(with: NSSize(width: width, height: .greatestFiniteMagnitude),
                                                     options: [.usesLineFragmentOrigin], attributes: [.font: font]).height
        return min(max, Swift.max(1, Int((height / NSLayoutManager().defaultLineHeight(for: font)).rounded())))
    }

    /// Rows shown (each at its height): at most `maxRows`, and only as many as fit `room` (at least one).
    static func shown(_ heights: [CGFloat], room: CGFloat, compact: Bool = false) -> Int {
        var count = min(heights.count, maxRows)
        while count > 1, height(heights, shown: count, compact: compact) > room { count -= 1 }
        return count
    }

    static func height(_ heights: [CGFloat], shown: Int, compact: Bool = false) -> CGFloat {
        header + heights.prefix(shown).reduce(0, +) + footer(more: heights.count - shown, compact: compact)
    }
}

/// The pop-up's buttons. Custom on purpose: the panel is never key, so system `.borderedProminent` buttons would draw in their
/// grey inactive look. `prominent` fills with the accent (one per notification); the rest have a soft fill (an edge only under
/// Increase Contrast). `plain` (Hairline): flat until hovered.
struct NoticeButtonStyle: ButtonStyle {
    let theme: PDTheme
    var prominent = false
    var plain = false
    var padding: CGFloat = 10
    var height: CGFloat = 26

    func makeBody(configuration: Configuration) -> some View {
        Face(cfg: configuration, style: self)
    }

    private struct Face: View {
        let cfg: Configuration
        let style: NoticeButtonStyle
        @State private var hover = false
        @Environment(\.colorSchemeContrast) private var contrast
        @Environment(\.isEnabled) private var enabled

        var body: some View {
            let theme = style.theme
            cfg.label
                .font(PDType.button)
                .padding(.horizontal, style.padding)
                .frame(height: style.height)
                .foregroundStyle(style.prominent ? theme.onAccent : theme.ink)
                .background(Capsule().fill(style.prominent ? theme.accent : hover ? theme.stroke : style.plain ? .clear : theme.soft))
                .overlay(Capsule().strokeBorder(contrast == .increased && !style.prominent ? theme.ink : .clear, lineWidth: 1.5))
                .opacity(!enabled ? 0.6 : style.prominent && hover ? 0.92 : 1)  // never brighten the fill: the text would lose contrast
                .scaleEffect(cfg.isPressed ? 0.97 : 1)
                .contentShape(Capsule())
                .onHover { hover = $0 }
        }
    }
}

/// Hover opens a compact pop-up; it ends 0.3 s after the pointer leaves, so a pass across the edge doesn't flicker it. The hit
/// area is the card's shape, not the transparent inset around it.
struct HoverOpen<S: Shape>: ViewModifier {
    @Binding var hovering: Bool
    @Binding var generation: Int
    let shape: S
    let onTap: (() -> Void)?

    func body(content: Content) -> some View {
        content
            .contentShape(shape)
            .onTapGesture { onTap?() }
            .onHover { inside in
                generation += 1
                if inside {
                    hovering = true
                } else {
                    let mine = generation
                    Task { @MainActor in
                        try? await Task.sleep(for: .milliseconds(300))
                        if generation == mine { hovering = false }
                    }
                }
            }
    }
}

extension PDNoticeView {
    /// A run that starts later ("Starts at 14:30 · Nightly backup") with its own buttons, above the item's.
    func waitingRow(_ c: PDNotice, lines: Int, @ViewBuilder buttons: () -> some View) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Text(Image(systemName: "clock")).foregroundStyle(theme.tone(.waiting).ink).accessibilityHidden(true)
                Text(verbatim: c.progress?.text ?? "").foregroundStyle(theme.ink).lineLimit(lines).fixedSize(horizontal: false, vertical: true)
                    .pdNoticeTip(c.progress?.text ?? "", floats: floats, pointer: false)
                Spacer(minLength: 4)
                ForEach(Array(c.progressActions.enumerated()), id: \.offset) { _, action in button(action, plain: false).fixedSize() }
            }
            .font(PDType.meta).frame(minHeight: 26)
            buttons()
        }
    }
}

