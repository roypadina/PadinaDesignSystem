import SwiftUI

/// The header's sentence, worded the same in every app: a count of what needs the user, or that nothing does.
public enum PDSentence {
    /// "3 of 8 need you", "Nothing needs you", "Nothing open".
    public static func needsYou(_ needs: Int, of open: Int) -> String {
        if open == 0 { return "Nothing open" }
        if needs == 0 { return "Nothing needs you" }
        return "\(needs) of \(open) \(needs == 1 ? "needs" : "need") you"
    }
}

/// How far a panel's list is scrolled. Its own object, so a scroll redraws the header only, not the list.
@MainActor @Observable public final class PDScroll {
    var offset: CGFloat
    /// `offset`: only for a picture of the small header.
    public init(offset: CGFloat = 0) { self.offset = offset }
}

/// How fresh the panel's data is, under the sentence.
public struct PDStatus: Equatable, Sendable {
    public var text: String, problem: Bool, tip: String

    /// "2 min ago · 3 new"; `problem`: "Offline · from 2 min ago", red with a crossed-out Wi-Fi sign. `tip`: "Refresh now (⌘R)".
    public init(_ text: String, problem: Bool = false, tip: String = "Refresh now (⌘R)") { (self.text, self.problem, self.tip) = (text, problem, tip) }
}

/// The top of a panel: the ring, one sentence, what the ring's colours mean, how fresh it is. It shrinks to one line as the list
/// scrolls: its height follows the scroll, so nothing jumps and there is no animation to reduce.
public struct PDHeader<Top: View, More: View>: View {
    let sentence: String, counts: [PDCount], tip: String, status: PDStatus?, refresh: (() -> Void)?, scroll: PDScroll?
    let top: Top, more: More
    @Environment(\.pdTheme) private var theme

    /// `counts`: the ring's arcs, in order. `tip`: the counts in full, for the ring's tooltip and VoiceOver ("2 to answer · 1 to pay").
    /// `top`: a line over the sentence, the app's name or a choice. `more`: a menu button at the right.
    public init(_ sentence: String, counts: [PDCount] = [], tip: String = "", status: PDStatus? = nil, scroll: PDScroll? = nil, refresh: (() -> Void)? = nil,
                @ViewBuilder top: () -> Top, @ViewBuilder more: () -> More) {
        (self.sentence, self.counts, self.tip, self.status, self.scroll, self.refresh) = (sentence, counts.filter { $0.count > 0 }, tip, status, scroll, refresh)
        (self.top, self.more) = (top(), more())
    }

    public var body: some View {
        let full = PDHeaderHeight.full, compact = PDHeaderHeight.compact
        let shrink = min(max(scroll?.offset ?? 0, 0), full - compact), small = shrink > (full - compact) * 0.6
        ZStack(alignment: .top) {
            if small { smallRow } else { fullRow.opacity(1 - shrink / (full - compact) * 1.4) }
        }
        .frame(maxWidth: .infinity).frame(height: full - shrink, alignment: .top)
        .clipped()
        .background(theme.hero)
        .overlay(alignment: .topTrailing) { more.padding(.top, 12).padding(.trailing, PDSpace.edge) }
    }

    private var ringTip: String { tip.isEmpty ? "How your open items stand" : "What needs you: \(tip)" }

    private var fullRow: some View {
        HStack(alignment: .center, spacing: 16) {
            PDRing(counts, size: 90).pdTip(ringTip)
            VStack(alignment: .leading, spacing: 5) {
                top.padding(.trailing, 28)
                Text(verbatim: sentence).font(PDType.sentence).foregroundStyle(theme.ink).lineLimit(2).minimumScaleFactor(0.85)
                    .accessibilityAddTraits(.isHeader)
                if !counts.isEmpty { legend }
                if let status { line(status) }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.leading, 16).padding(.trailing, PDSpace.edge)
        .frame(height: PDHeaderHeight.full)
    }

    private var smallRow: some View {
        HStack(spacing: 10) {
            PDRing(counts, size: 32).pdTip(ringTip)
            Text(verbatim: sentence).font(PDType.sentenceSmall).foregroundStyle(theme.ink).lineLimit(1).accessibilityAddTraits(.isHeader)
            Spacer(minLength: 4)
            if let status, let refresh {
                Button(action: refresh) { icon(status, 13).frame(width: 22, height: 22).contentShape(Rectangle()) }
                    .buttonStyle(.plain).pdTip("\(status.text). \(status.tip)")
                    .accessibilityLabel("Refresh").accessibilityValue(status.text).padding(.trailing, 26)
            }
        }
        .padding(.horizontal, PDSpace.edge).frame(height: PDHeaderHeight.compact)
    }

    /// Quiet, since an app refreshes by itself. Never disabled: dimmed words would be unreadable.
    @ViewBuilder private func line(_ status: PDStatus) -> some View {
        let words = Text(verbatim: status.text).font(PDType.font(12, status.problem ? .bold : .medium)).foregroundStyle(status.problem ? theme.tone(.fix).ink : theme.secondaryInk).lineLimit(1)
        if let refresh {
            Button(action: refresh) {
                HStack(spacing: 5) {
                    icon(status, 11)
                    words
                }
                .frame(height: 20).contentShape(Rectangle())
            }
            .buttonStyle(.plain).pdTip(status.tip)
            .accessibilityLabel("Refresh").accessibilityValue(status.text)
        } else {
            words.frame(height: 20)
        }
    }

    private func icon(_ status: PDStatus, _ size: CGFloat) -> some View {
        Image(systemName: status.problem ? "wifi.slash" : "arrow.clockwise").font(.system(size: size, weight: .bold))
            .foregroundStyle(status.problem ? theme.tone(.fix).ink : theme.accent)
    }

    /// The ring's colours in words: "1 to fix · 8 your turn · 1 ready".
    private var legend: some View {
        HStack(spacing: 9) {
            ForEach(Array(PDRing.colored(counts).enumerated()), id: \.offset) { _, item in
                HStack(spacing: 4) {
                    Circle().fill(theme.tone(item.role).circle).overlay(Circle().strokeBorder(theme.ink.opacity(0.35), lineWidth: 0.5)).frame(width: 8, height: 8)
                    Text(verbatim: "\(item.count) \(item.words)").font(PDType.meta).foregroundStyle(theme.ink).fixedSize()
                }
            }
        }
        .pdTip(tip)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(counts.map { "\($0.count) \($0.words)" }.joined(separator: ", ") + (tip.isEmpty ? "" : ". " + tip))
    }
}

public enum PDHeaderHeight {
    public static let full: CGFloat = 118, compact: CGFloat = 48
}

extension View {
    /// On the content of a panel's ScrollView: tells the header how far it is scrolled. `bar`: the height of what sits between the header and the
    /// list (chips, banners).
    public func pdScrolls(_ scroll: PDScroll, bar: CGFloat) -> some View {
        background(GeometryReader { g in
            let top = g.frame(in: .named("pd.list")).minY
            Color.clear.onAppear { scroll.offset = 0 }
                .onChange(of: top) { _, top in scroll.offset = PDHeaderHeight.full + bar - top }
        })
    }

    /// On the ScrollView: room for the header over it. A fixed inset, whatever the header's height: the list never moves by itself, and a row the
    /// arrows reach is never under it.
    public func pdUnderHeader(bar: CGFloat) -> some View {
        safeAreaInset(edge: .top, spacing: 0) { Color.clear.frame(height: PDHeaderHeight.full + bar).allowsHitTesting(false) }
            .coordinateSpace(.named("pd.list"))
    }
}

/// A filter chip's label, count first: an accent outline when chosen, a dot when it is not and something in it is new. An empty list is dimmed.
/// Put it in a plain Button (or a `PDMenuButton`, `chevron`), with a tooltip.
public struct PDChip: View {
    let title: String, count: Int?, chosen: Bool, new: Bool, chevron: Bool
    @Environment(\.pdTheme) private var theme

    public init(_ title: String, count: Int? = nil, chosen: Bool = false, new: Bool = false, chevron: Bool = false) {
        (self.title, self.count, self.chosen, self.new, self.chevron) = (title, count, chosen, new, chevron)
    }

    public var body: some View {
        let shape = RoundedRectangle(cornerRadius: PDRadius.chip, style: .continuous)
        HStack(spacing: 4) {
            Text(verbatim: [count.map(String.init), title].compactMap { $0 }.joined(separator: " ")).font(PDType.font(12, chosen ? .bold : .medium))
                .foregroundStyle(count == 0 && !chosen ? theme.secondaryInk : theme.ink).fixedSize()
            if chevron { Image(systemName: "chevron.down").font(.system(size: 9, weight: .bold)).foregroundStyle(theme.secondaryInk) }
        }
        .padding(.horizontal, 9).frame(height: 27)
        .background(shape.fill(theme.soft))
        .overlay(shape.strokeBorder(chosen ? theme.accent : .clear, lineWidth: 2))
        .overlay(alignment: .topTrailing) {
            if new && !chosen { Circle().fill(theme.accent).frame(width: 7, height: 7).padding(1.5).background(Circle().fill(theme.window)).offset(x: 3, y: -3) }
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .ignore)
        .accessibilityLabel([title, count.map(String.init), new ? "something new" : nil].compactMap { $0 }.joined(separator: ", "))
        .accessibilityAddTraits(chosen ? .isSelected : [])
    }
}

/// A problem in words with its way out: a pale strip over the list.
public struct PDBanner<Action: View>: View {
    let text: String, symbol: String, role: PDRole, lines: Int?, action: Action
    @Environment(\.pdTheme) private var theme

    /// `lines`: at most this many; nil in a window, where a longer text has room.
    public init(_ text: String, symbol: String = "exclamationmark.triangle.fill", role: PDRole = .fix, lines: Int? = 2, @ViewBuilder action: () -> Action) {
        (self.text, self.symbol, self.role, self.lines, self.action) = (text, symbol, role, lines, action())
    }

    public var body: some View {
        HStack(spacing: 8) {
            Image(systemName: symbol).font(.system(size: 12, weight: .bold)).accessibilityLabel("Warning").accessibilityHidden(role != .fix)
            Text(verbatim: text).font(PDType.font(12.5, .bold)).lineLimit(lines).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 4)
            action
        }
        .foregroundStyle(theme.tone(role).ink)
        .padding(.leading, 12).padding(.trailing, 7).padding(.vertical, 6).frame(minHeight: 34)
        .background(RoundedRectangle(cornerRadius: PDRadius.inner, style: .continuous).fill(theme.tone(role).pill))
    }
}

/// A list section's heading: "Your turn 3".
public struct PDHeading: View {
    let title: String, count: Int?
    @Environment(\.pdTheme) private var theme

    public init(_ title: String, count: Int? = nil) { (self.title, self.count) = (title, count) }

    public var body: some View {
        HStack(spacing: 6) {
            Text(verbatim: title).foregroundStyle(theme.ink)
            if let count { Text(verbatim: "\(count)").foregroundStyle(theme.secondaryInk) }
        }
        .font(PDType.heading).padding(.horizontal, 4).padding(.top, 8)
        .accessibilityElement(children: .combine).accessibilityAddTraits(.isHeader)
    }
}

/// Nothing to list: a big circle, one friendly line, what comes next and, when there is one, the way there.
public struct PDEmpty<Action: View>: View {
    let title: String, text: String, icon: PDIcon, role: PDRole, action: Action
    @Environment(\.pdTheme) private var theme

    /// `role`: `.ready` all clear, `.news` a start (with the button for it), `.fix` could not load, `.quiet` may be out of date.
    public init(_ title: String, text: String = "", icon: PDIcon = "checkmark", role: PDRole = .ready, @ViewBuilder action: () -> Action) {
        (self.title, self.text, self.icon, self.role, self.action) = (title, text, icon, role, action())
    }

    public var body: some View {
        VStack(spacing: 8) {
            PDCircle(role, icon: icon, size: 52).padding(.bottom, 4)
            Text(verbatim: title).font(PDType.emptyTitle).foregroundStyle(theme.ink)
            if !text.isEmpty { Text(verbatim: text).font(PDType.font(13)).foregroundStyle(theme.secondaryInk).frame(maxWidth: 300) }
            action.padding(.top, 6)
        }
        .multilineTextAlignment(.center)
        .frame(maxWidth: .infinity)
        .padding(.vertical, 28)
    }
}

extension PDEmpty where Action == EmptyView {
    public init(_ title: String, text: String = "", icon: PDIcon = "checkmark", role: PDRole = .ready) { self.init(title, text: text, icon: icon, role: role) { EmptyView() } }
}

/// The first load, when there is nothing to show yet.
public struct PDLoading: View {
    let title: String, text: String
    @Environment(\.pdTheme) private var theme

    public init(_ title: String, text: String = "The first time takes a moment.") { (self.title, self.text) = (title, text) }

    public var body: some View {
        VStack(spacing: 8) {
            ProgressView().controlSize(.regular).padding(.bottom, 6)
            Text(verbatim: title).font(PDType.emptyTitle).foregroundStyle(theme.ink)
            Text(verbatim: text).font(PDType.font(13)).foregroundStyle(theme.secondaryInk)
        }
        .frame(maxWidth: .infinity).padding(.vertical, 44)
        .accessibilityElement(children: .combine)
    }
}
