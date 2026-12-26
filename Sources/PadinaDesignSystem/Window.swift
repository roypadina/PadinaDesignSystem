import AppKit
import SwiftUI

// Parts for an app's own window: rows for its lists, titled cards, a sheet's layout. The title bar, split views, toolbar, menus and
// Settings stay the system's. In a window set `.environment(\.pdFloats, .system)`: its tooltips are the system's own.

/// An item in a window's list: its sign, title, place and pills, and at the right the buttons it always shows. It has no click of its own, so a
/// `List` can select it and the arrow keys move through it (`pdListSelection`); outside a `List`, put it on a card (`pdCard`).
public struct PDListRow<Trailing: View>: View {
    let content: PDRowContent, titleLines: Int, placeLines: Int, trailing: Trailing
    @Environment(\.pdTheme) private var theme

    /// `content`: a panel row's. `titleLines`: 2 in a narrow list. `placeLines`: 2 where the line under the title says a lot.
    public init(_ content: PDRowContent, titleLines: Int = 1, placeLines: Int = 1, @ViewBuilder trailing: () -> Trailing) {
        (self.content, self.titleLines, self.placeLines, self.trailing) = (content, titleLines, placeLines, trailing())
    }

    public var body: some View {
        HStack(alignment: .center, spacing: PDSpace.inner) {
            HStack(alignment: .top, spacing: PDSpace.inner) {
                PDSign(kind: content.kind, role: content.role, size: 28, unread: content.unread).pdTip(content.circleTip)
                VStack(alignment: .leading, spacing: 3) {
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text(verbatim: content.title).font(PDType.font(14, content.strong ? .bold : .medium))
                            .foregroundStyle(content.dimmed ? theme.secondaryInk : theme.ink).lineLimit(titleLines)
                        Spacer(minLength: 0)
                        if !content.age.isEmpty { Text(verbatim: content.age).font(PDType.pill).foregroundStyle(theme.secondaryInk).monospacedDigit().fixedSize() }
                    }
                    if content.kind.mark != nil || !under.isEmpty { line }
                    if !content.pills.isEmpty { PDFlow { ForEach(Array(content.shown.enumerated()), id: \.offset) { $0.element } }.padding(.top, 1) }
                }
            }
            .accessibilityElement(children: .ignore).accessibilityLabel(content.words)
            HStack(spacing: PDSpace.gap) { trailing }.fixedSize()
        }
        .padding(.horizontal, PDSpace.inner).padding(.vertical, 9)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var under: String {
        [[content.place, content.tag].filter { !$0.isEmpty }.joined(separator: " "), content.owner ?? "", content.news ?? ""].filter { !$0.isEmpty }.joined(separator: " · ")
    }

    private var line: some View {
        HStack(alignment: .firstTextBaseline, spacing: 0) {
            if let mark = content.kind.mark { PDKindWord(content.kind.word, mark: mark) }
            Text(verbatim: content.kind.mark == nil || under.isEmpty ? under : " · " + under).font(PDType.meta).foregroundStyle(theme.secondaryInk).lineLimit(placeLines).fixedSize(horizontal: false, vertical: placeLines > 1)
        }
    }
}

extension PDListRow where Trailing == EmptyView {
    public init(_ content: PDRowContent, titleLines: Int = 1, placeLines: Int = 1) { self.init(content, titleLines: titleLines, placeLines: placeLines) { EmptyView() } }
}

extension View {
    /// On a row of a `List`: the soft card with the accent's outline while it is selected, in place of the system's filled selection.
    public func pdListSelection(_ selected: Bool) -> some View { modifier(PDListSelection(selected: selected)) }
}

private struct PDListSelection: ViewModifier {
    let selected: Bool
    @Environment(\.pdTheme) private var theme

    func body(content: Content) -> some View {
        content
            .environment(\.backgroundProminence, .standard)  // the words keep their ink: the card behind them is pale
            .listRowSeparator(.hidden)
            .listRowInsets(EdgeInsets(top: 2, leading: 0, bottom: 2, trailing: 0))
            .listRowBackground(ZStack {
                theme.window  // hides the system's own fill
                if selected { RoundedRectangle(cornerRadius: PDRadius.card, style: .continuous).fill(theme.soft).pdSelected(true).padding(.vertical, 2).padding(.horizontal, 8) }
            })
    }
}

/// A card with a heading: a part of a detail pane. Its button is at the right of the heading.
public struct PDSection<Content: View, Trailing: View>: View {
    let title: String, symbol: String?, content: Content, trailing: Trailing
    @Environment(\.pdTheme) private var theme

    public init(_ title: String, symbol: String? = nil, @ViewBuilder content: () -> Content, @ViewBuilder trailing: () -> Trailing) {
        (self.title, self.symbol, self.content, self.trailing) = (title, symbol, content(), trailing())
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: PDSpace.gap) {
            HStack(spacing: PDSpace.gap) {
                if let symbol { Image(systemName: symbol).font(.system(size: 12, weight: .bold)).foregroundStyle(theme.accent).accessibilityHidden(true) }
                Text(verbatim: title).font(PDType.heading).foregroundStyle(theme.ink).accessibilityAddTraits(.isHeader)
                Spacer(minLength: 8)
                trailing
            }
            .frame(minHeight: 22)
            content.font(PDType.font(13)).foregroundStyle(theme.ink)
        }
        .padding(.horizontal, 12).padding(.top, 8).padding(.bottom, PDSpace.inner)
        .frame(maxWidth: .infinity, alignment: .leading)
        .pdCard()
    }
}

extension PDSection where Trailing == EmptyView {
    public init(_ title: String, symbol: String? = nil, @ViewBuilder content: () -> Content) { self.init(title, symbol: symbol, content: content) { EmptyView() } }
}

/// What a sheet or a small window says: a sign, a title, a line of text, the fields, and the buttons at the bottom right, the main one last and filled.
/// The app gives it its width, and each button its key.
public struct PDSheet<Content: View, Buttons: View>: View {
    let title: String, text: String, icon: PDIcon, role: PDRole, content: Content, buttons: Buttons
    @Environment(\.pdTheme) private var theme

    public init(_ title: String, text: String = "", icon: PDIcon, role: PDRole = .news, @ViewBuilder content: () -> Content, @ViewBuilder buttons: () -> Buttons) {
        (self.title, self.text, self.icon, self.role, self.content, self.buttons) = (title, text, icon, role, content(), buttons())
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: text.isEmpty ? .center : .top, spacing: 12) {
                PDCircle(role, icon: icon, size: 36)
                VStack(alignment: .leading, spacing: 3) {
                    Text(verbatim: title).font(PDType.headline).foregroundStyle(theme.ink).accessibilityAddTraits(.isHeader)
                    if !text.isEmpty { Text(verbatim: text).font(PDType.font(13)).foregroundStyle(theme.secondaryInk).fixedSize(horizontal: false, vertical: true) }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            content.font(PDType.font(13)).foregroundStyle(theme.ink)
            HStack(spacing: PDSpace.gap) {
                Spacer(minLength: 0)
                buttons
            }
        }
        .padding(20)
        .background(theme.window)
    }
}

/// Something worked, in one line that goes by itself: "Copied. Paste it into the chat."
public struct PDDone: View {
    let text: String
    public init(_ text: String) { self.text = text }
    public var body: some View { PDCheckLine(text: text, lines: nil).accessibilityElement(children: .combine) }
}
