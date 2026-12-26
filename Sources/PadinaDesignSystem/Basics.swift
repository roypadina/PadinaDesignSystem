import AppKit
import SwiftUI

/// The icon in a circle: an SF Symbol, or a drawing of the app's own where no symbol reads at this size.
public struct PDIcon: ExpressibleByStringLiteral, Sendable {
    enum Kind: Sendable { case symbol(String), drawn(@Sendable (CGRect) -> Path), letters(String) }
    let kind: Kind

    public init(stringLiteral symbol: String) { kind = .symbol(symbol) }
    public init(_ symbol: String) { kind = .symbol(symbol) }
    /// Strokes `path`, drawn into a rectangle a little higher than wide.
    public static func drawn(_ path: @escaping @Sendable (CGRect) -> Path) -> PDIcon { PDIcon(kind: .drawn(path)) }
    /// A person's or an agent's initials, one or two letters.
    public static func letters(_ letters: String) -> PDIcon { PDIcon(kind: .letters(String(letters.prefix(2)).uppercased())) }
    private init(kind: Kind) { self.kind = kind }

    struct Drawing: Shape {
        let make: @Sendable (CGRect) -> Path
        nonisolated func path(in rect: CGRect) -> Path { make(rect) }
    }
}

/// An item's circle: its colour is whose turn it is (`PDRole`), its icon what kind of thing it is, and a dot while it is new.
/// VoiceOver skips it: the row says all three in words.
public struct PDCircle: View {
    let role: PDRole, icon: PDIcon, size: CGFloat, unread: Bool
    @Environment(\.pdTheme) private var theme

    /// 28 in a list, 24 in a slim row, 44 in a notification, 52 in an empty state.
    public init(_ role: PDRole, icon: PDIcon, size: CGFloat = 28, unread: Bool = false) {
        (self.role, self.icon, self.size, self.unread) = (role, icon, size, unread)
    }

    public var body: some View {
        Circle().fill(theme.tone(role).circle)
            .frame(width: size, height: size)
            .overlay { PDGlyph(icon: icon, size: size, share: 0.46, weight: .bold, color: theme.circleInk) }
            .overlay(alignment: .topTrailing) { if unread { PDNewDot() } }
            .accessibilityHidden(true)
    }
}

/// The icon in a circle or on a tile.
private struct PDGlyph: View {
    let icon: PDIcon, size: CGFloat, share: CGFloat, weight: Font.Weight, color: Color

    var body: some View {
        switch icon.kind {
        case .drawn(let path):
            PDIcon.Drawing(make: path).stroke(color, style: StrokeStyle(lineWidth: size * 0.075, lineCap: .round, lineJoin: .round))
                .frame(width: size * 0.46, height: size * 0.5)
        case .symbol(let name):
            Image(systemName: name).font(.system(size: size * share, weight: weight)).foregroundStyle(color)
        case .letters(let words):
            Text(verbatim: words).font(.system(size: size * (words.count > 1 ? 0.42 : 0.5), weight: .bold, design: .rounded)).foregroundStyle(color).fixedSize()
        }
    }
}

private struct PDNewDot: View {
    @Environment(\.pdTheme) private var theme

    var body: some View {
        Circle().fill(theme.accent).frame(width: 9, height: 9)
            .padding(2).background(Circle().fill(theme.surface))
            .offset(x: 4, y: -4)
    }
}

/// What kind of thing an item is, in the app's own word and icon. With a `mark` it has its own tile and its word comes first in the line under
/// the title: for a list that mixes kinds. Without one the item keeps its role's circle.
public struct PDKind: Sendable {
    public var word: String, icon: PDIcon, mark: PDMark?
    /// The word in a dense list, when `word` is long: "Doc" for "Document".
    public var short: String
    public init(_ word: String, short: String? = nil, icon: PDIcon, mark: PDMark? = nil) { (self.word, self.short, self.icon, self.mark) = (word, short ?? word, icon, mark) }
}

/// An item's tile: what kind of thing it is, by shape, colour and icon, and a dot while it is new. Whose turn it is stays with the pills and
/// the ring. VoiceOver skips it: the row says the kind first.
public struct PDTile: View {
    let mark: PDMark, icon: PDIcon, size: CGFloat, unread: Bool
    @Environment(\.pdTheme) private var theme

    /// The sizes of `PDCircle`.
    public init(_ mark: PDMark, icon: PDIcon, size: CGFloat = 28, unread: Bool = false) { (self.mark, self.icon, self.size, self.unread) = (mark, icon, size, unread) }

    public var body: some View {
        Outline(mark: mark).fill(theme.mark(mark).tile)
            .frame(width: size, height: size)
            .overlay { PDGlyph(icon: icon, size: size, share: 0.5, weight: .heavy, color: theme.mark(mark).icon).offset(y: mark == .bubble ? -size * 0.07 : 0) }
            .overlay(alignment: .topTrailing) { if unread { PDNewDot() } }
            .accessibilityHidden(true)
    }

    private struct Outline: Shape {
        let mark: PDMark

        func path(in r: CGRect) -> Path {
            switch mark {
            case .circle: return Path(ellipseIn: r)
            case .square: return Path(roundedRect: r.insetBy(dx: r.width * 0.035, dy: r.width * 0.035), cornerRadius: r.width * 0.26, style: .continuous)
            case .bubble:
                // A wide rounded bubble with its tail at the lower left.
                let body = CGRect(x: r.minX, y: r.minY + r.height * 0.04, width: r.width, height: r.height * 0.78)
                var tail = Path()
                tail.move(to: CGPoint(x: r.minX + r.width * 0.16, y: body.maxY - r.height * 0.16))
                tail.addLine(to: CGPoint(x: r.minX + r.width * 0.14, y: r.maxY))
                tail.addLine(to: CGPoint(x: r.minX + r.width * 0.52, y: body.maxY - 1))
                tail.closeSubpath()
                return Path(roundedRect: body, cornerRadius: r.width * 0.3, style: .continuous).union(tail)
            }
        }
    }
}

/// A kind's word in its mark's colour: the first word of the line under a title.
public struct PDKindWord: View {
    let word: String, mark: PDMark
    @Environment(\.pdTheme) private var theme
    @Environment(\.backgroundProminence) private var prominence

    public init(_ word: String, mark: PDMark) { (self.word, self.mark) = (word, mark) }

    public var body: some View {  // white on a window list's emphasized selection
        Text(verbatim: word).font(PDType.font(12, .bold)).foregroundStyle(prominence == .increased ? .white : theme.mark(mark).ink).fixedSize()
    }
}

/// A row's or a notification's sign: its kind's tile, or its role's circle.
struct PDSign: View {
    let kind: PDKind, role: PDRole, size: CGFloat
    var unread = false

    var body: some View {
        if let mark = kind.mark { PDTile(mark, icon: kind.icon, size: size, unread: unread) } else { PDCircle(role, icon: kind.icon, size: size, unread: unread) }
    }
}

/// A status in an icon and words, on its role's pale fill.
public struct PDPill: View, Equatable {
    public var text: String, symbol: String, role: PDRole
    /// The same in fewer words, each form shorter than the one before: used where the row has no room.
    public var shorter: [String]
    /// Its icon says enough beside other pills ("Delivered"); the words stay in its tooltip.
    public var iconOnly: Bool
    /// Why the item needs the user: filled in the role's own colour, so it is read first. A row does it by itself for its first status.
    public var filled: Bool
    var full: String?
    @Environment(\.pdTheme) private var theme

    public init(_ text: String, symbol: String, role: PDRole, shorter: [String] = [], iconOnly: Bool = false, filled: Bool = false) {
        (self.text, self.symbol, self.role, self.shorter, self.iconOnly, self.filled) = (text, symbol, role, shorter, iconOnly, filled)
    }

    nonisolated public static func == (a: PDPill, b: PDPill) -> Bool { a.text == b.text && a.symbol == b.symbol && a.role == b.role && a.shorter == b.shorter && a.iconOnly == b.iconOnly && a.filled == b.filled }

    /// The form with the `index`th fewer words (0: all of them); the full words go to its tooltip.
    func form(_ index: Int) -> PDPill {
        let forms = [text] + shorter
        var out = self
        out.text = forms[min(index, forms.count - 1)]
        out.full = out.text == text ? nil : text
        return out
    }

    /// With its words, also when it is `iconOnly`: alone on a line an icon says too little.
    var worded: PDPill {
        var out = self
        out.iconOnly = false
        return out
    }

    var strong: PDPill {
        var out = self
        out.filled = true
        return out
    }

    func icon(_ only: Bool = true) -> PDPill {
        var out = self
        out.iconOnly = iconOnly || only
        return out
    }

    public var body: some View {
        HStack(spacing: 4) {
            Image(systemName: symbol).font(.system(size: 10, weight: .bold)).accessibilityHidden(!iconOnly).accessibilityLabel(text)
            if !iconOnly { Text(verbatim: text).font(PDType.pill).lineLimit(1) }
        }
        .foregroundStyle(filled ? theme.circleInk : theme.tone(role).ink)
        .padding(.horizontal, iconOnly ? 5 : 8)
        .frame(height: 19)
        .background(Capsule().fill(filled ? theme.tone(role).circle : theme.tone(role).pill))
        .pdTip(iconOnly || full != nil ? full ?? text : nil)
    }
}

/// A pill-shaped button. One `filled` per panel or notification: the next step. `tinted`: the same step on a card that is not first.
/// Everything else is `quiet`.
public struct PDButtonStyle: ButtonStyle {
    public enum Kind: Sendable { case quiet, tinted, filled }
    let kind: Kind, small: Bool
    @Environment(\.isEnabled) private var enabled
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.pdTheme) private var theme

    public init(_ kind: Kind = .quiet, small: Bool = false) { (self.kind, self.small) = (kind, small) }

    public func makeBody(configuration: Configuration) -> some View {
        let edge = contrast == .increased && kind != .filled ? theme.ink : kind == .quiet ? theme.stroke : theme.accent
        configuration.label
            .labelStyle(SmallLabel(small: small))
            .font(PDType.font(small ? 11.5 : 12, kind == .quiet ? .semibold : .bold)).lineLimit(1)
            .padding(.horizontal, small ? 9 : PDSpace.inner).frame(height: small ? 22 : 26)
            .foregroundStyle(kind == .filled ? theme.onAccent : kind == .tinted ? theme.accent : theme.ink)
            // The edge is a fill under the fill: a stroked capsule draws stray ticks at its ends.
            .background { ZStack { Capsule().fill(edge); Capsule().inset(by: 1).fill(kind == .filled ? theme.accent : kind == .tinted ? theme.accentPale : theme.soft) } }
            .opacity(!enabled ? 0.6 : configuration.isPressed ? 0.8 : 1)
            .contentShape(Capsule())
    }

    /// A small button's icon is smaller and closer to its word.
    private struct SmallLabel: LabelStyle {
        let small: Bool

        func makeBody(configuration: Configuration) -> some View {
            if small {
                HStack(spacing: 4) { configuration.icon.font(.system(size: 8.5, weight: .bold)); configuration.title }
            } else {
                Label(configuration)
            }
        }
    }
}

extension View {
    /// The look of a button, with its tooltip: what it does in a few words, and its shortcut. Not optional: each button says it.
    public func pdButton(_ kind: PDButtonStyle.Kind = .quiet, small: Bool = false, tip: String) -> some View { buttonStyle(PDButtonStyle(kind, small: small)).pdTip(tip) }

    /// The soft rounded card a row sits in.
    public func pdCard() -> some View { modifier(PDCard()) }

    /// The selected card's outline.
    @ViewBuilder public func pdSelected(_ selected: Bool) -> some View { overlay { if selected { PDSelection() } } }
}

private struct PDCard: ViewModifier {
    @Environment(\.pdTheme) private var theme
    @Environment(\.colorSchemeContrast) private var contrast

    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: PDRadius.card, style: .continuous)
        content.background(shape.fill(theme.surface)).overlay(shape.strokeBorder(contrast == .increased ? theme.ink : theme.stroke))
    }
}

private struct PDSelection: View {
    @Environment(\.pdTheme) private var theme
    var body: some View {
        RoundedRectangle(cornerRadius: PDRadius.card, style: .continuous).strokeBorder(theme.accent, lineWidth: 2).allowsHitTesting(false).accessibilityHidden(true)
    }
}

/// A count and its role, for the ring and the legend.
public struct PDCount: Equatable, Sendable {
    public var role: PDRole, count: Int, words: String

    /// `words` after the count: "to fix". Default: the role's.
    public init(_ role: PDRole, _ count: Int, words: String? = nil) { (self.role, self.count, self.words) = (role, count, words ?? role.words) }
}

/// How much of what is open needs you, around the app's icon: an arc per role that does, from the top in the order given, and an empty
/// track for the rest. When nothing does, the calm roles close the ring.
public struct PDRing: View {
    let counts: [PDCount], size: CGFloat
    @Environment(\.pdTheme) private var theme

    /// Keep it at five counts or fewer: more arcs are unreadable.
    public init(_ counts: [PDCount], size: CGFloat) { (self.counts, self.size) = (counts.filter { $0.count > 0 }, size) }

    /// Where each arc starts and ends, 0...1, a gap between neighbours; a small share still shows as a short arc.
    static func arcs(_ counts: [Int]) -> [(from: Double, to: Double)] {
        let total = Double(counts.reduce(0, +))
        guard total > 0 else { return [] }
        let gap = counts.count > 1 ? 0.014 : 0, least = 0.03
        let shares = counts.map { max(least, Double($0) / total) }, sum = shares.reduce(0, +)
        var at = 0.0
        return shares.map { share in
            defer { at += share / sum }
            return (at + gap / 2, at + share / sum - gap / 2)
        }
    }

    /// What the arcs (and the legend) show: with something to do, only that.
    static func colored(_ counts: [PDCount]) -> [PDCount] {
        let mine = counts.filter(\.role.needsYou)
        return mine.isEmpty ? counts : mine
    }

    public var body: some View {
        let width = size * 0.11
        let colored = Self.colored(counts), rest = counts.reduce(0) { $0 + $1.count } - colored.reduce(0) { $0 + $1.count }
        ZStack {
            Circle().inset(by: width / 2).stroke(theme.track, lineWidth: width)
            ForEach(Array(zip(colored, Self.arcs(colored.map(\.count) + (rest > 0 ? [rest] : []))).enumerated()), id: \.offset) { _, arc in
                Circle().inset(by: width / 2).trim(from: arc.1.from, to: arc.1.to)
                    .stroke(theme.tone(arc.0.role).circle, lineWidth: width).rotationEffect(.degrees(-90))
            }
            Image(nsImage: PDApp.image).resizable().interpolation(.high)
                .frame(width: size * 0.6, height: size * 0.6)
        }
        .frame(width: size, height: size)
        .accessibilityHidden(true)  // the header says the counts
    }
}

/// Lays its views out left to right, on as many lines as they need.
public struct PDFlow: Layout {
    let spacing: CGFloat
    public init(spacing: CGFloat = 5) { self.spacing = spacing }

    private func frames(_ width: CGFloat, _ subviews: Subviews) -> [CGRect] {
        var at = CGPoint.zero, line: CGFloat = 0
        return subviews.map { view in
            var size = view.sizeThatFits(.unspecified)
            size.width = min(size.width, width)
            if at.x > 0, at.x + size.width > width { (at.x, at.y, line) = (0, at.y + line + spacing, 0) }
            defer { (at.x, line) = (at.x + size.width + spacing, max(line, size.height)) }
            return CGRect(origin: at, size: size)
        }
    }

    public func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let frames = frames(proposal.width ?? .greatestFiniteMagnitude, subviews)
        return CGSize(width: frames.map(\.maxX).max() ?? 0, height: frames.map(\.maxY).max() ?? 0)
    }

    public func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (view, frame) in zip(subviews, frames(bounds.width, subviews)) {
            view.place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY), proposal: ProposedViewSize(frame.size))
        }
    }
}

/// A borderless button that opens an AppKit menu below itself: a SwiftUI `Menu` closes on the first click in a menu-bar panel and does
/// not open in a notification. Give it a tooltip (`pdTip`) and an accessibility label.
public struct PDMenuButton<Label: View>: View {
    let menu: () -> NSMenu
    let label: Label
    @State private var anchor = Anchor()

    public init(menu: @escaping () -> NSMenu, @ViewBuilder label: () -> Label) { (self.menu, self.label) = (menu, label()) }

    public var body: some View {
        Button {
            guard let view = anchor.view else { return }
            let menu = menu(), at = NSPoint(x: 0, y: view.isFlipped ? view.bounds.maxY + 4 : -4)
            let front = { NSWorkspace.shared.frontmostApplication == .current }
            let wasFront = front(), opened = Date()
            if menu.popUp(positioning: nil, at: at, in: view) { return }
            // shortcut: if the app still wasn't active, opening the menu activates it and that closes the menu at once: reopen it once.
            // Drop when a menu-bar panel's activation is reliable on every macOS the apps support.
            if !wasFront, front(), Date().timeIntervalSince(opened) < 0.5 {
                DispatchQueue.main.async { menu.popUp(positioning: nil, at: at, in: view) }
            }
        } label: {
            label
        }
        .buttonStyle(.borderless)
        .fixedSize()
        .background(AnchorView(anchor: anchor))
    }

    private final class Anchor { weak var view: NSView? }

    private struct AnchorView: NSViewRepresentable {
        let anchor: Anchor
        func makeNSView(context: Context) -> NSView {
            let view = NSView()
            anchor.view = view
            return view
        }
        func updateNSView(_ view: NSView, context: Context) { anchor.view = view }
    }
}
