import AppKit
import SwiftUI

// What floats beside a panel or a notification. A notification's window is never key, so neither `.help` tooltips nor a SwiftUI `Menu` work in it, and a
// menu-bar panel is no better. The parts draw their own in small child windows that never take the keyboard: a tooltip (0.5 s), a button's menu.

/// A row of a notification button's menu: a header, a divider, or an item that runs.
public struct PDMenuItem {
    enum Kind { case item, header, divider }
    let title: String, kind: Kind, run: (() -> Void)?

    public init(_ title: String, run: @escaping () -> Void) { (self.title, kind, self.run) = (title, .item, run) }
    private init(_ title: String, _ kind: Kind) { (self.title, self.kind, run) = (title, kind, nil) }
    public static func header(_ title: String) -> PDMenuItem { PDMenuItem(title, .header) }
    public static var divider: PDMenuItem { PDMenuItem("", .divider) }
}

/// Where the parts report what floats beside them. Frames are the view's, in its window (SwiftUI `.global`). Renders and
/// pictures leave the no-op default.
public struct PDFloats {
    /// A tooltip for a button (nil: hide).
    var tip: @MainActor (String?, CGRect) -> Void = { _, _ in }
    /// A button's menu opens below it.
    var menu: @MainActor ([PDMenuItem], CGRect) -> Void = { _, _ in }
    /// The tooltips are the system's.
    var isSystem = false

    /// For an ordinary window, a sheet or a popover, which are key when they are used: the system's own tooltips and menus, no `PDFloatPanels`
    /// needed. Not for a window that is never key: the system shows no tooltips there.
    public static var system: PDFloats { PDFloats(menu: openSystemMenu, isSystem: true) }
}

/// `items` as a system menu.
@MainActor func systemMenu(_ items: [PDMenuItem]) -> NSMenu {
    final class Item: NSMenuItem {
        var run: () -> Void = {}
        @objc func fire() { run() }
    }
    let menu = NSMenu()
    menu.autoenablesItems = false
    for item in items {
        switch item.kind {
        case .header: menu.addItem(.sectionHeader(title: item.title))
        case .divider: menu.addItem(.separator())
        case .item:
            let entry = Item(title: item.title, action: #selector(Item.fire), keyEquivalent: "")
            (entry.target, entry.run) = (entry, item.run ?? {})
            menu.addItem(entry)
        }
    }
    return menu
}

/// Below its button (`frame`, from the top left of the key window's content).
@MainActor private func openSystemMenu(_ items: [PDMenuItem], _ frame: CGRect) {
    guard let view = NSApp.keyWindow?.contentView else { return }
    let y = frame.maxY + 4
    systemMenu(items).popUp(positioning: nil, at: NSPoint(x: frame.minX, y: view.isFlipped ? y : view.bounds.maxY - y), in: view)
}

private struct PDFloatsKey: EnvironmentKey {
    static var defaultValue: PDFloats { PDFloats() }
}

extension EnvironmentValues {
    /// Set it on a panel's or a notification's root view, from a `PDFloatPanels` that is attached to its window. Without it there are no tooltips. `.system` in an ordinary window.
    public var pdFloats: PDFloats {
        get { self[PDFloatsKey.self] }
        set { self[PDFloatsKey.self] = newValue }
    }
}

extension View {
    /// With `copy`, it is a button that hands `text` over, and looks as before.
    @ViewBuilder func pdCopy(_ text: String, _ copy: ((String) -> Void)?, hint: String) -> some View {
        if let copy { Button { copy(text) } label: { self }.buttonStyle(.plain).accessibilityHint(hint).pointingHand() } else { self }
    }

    /// The pointing hand while the pointer is on it (macOS 14 has no `.pointerStyle`).
    func pointingHand(_ on: Bool = true) -> some View { modifier(PointingHand(on: on)) }
    /// What this does or means, in a few words and with its shortcut: a tooltip in a panel or a notification, and VoiceOver's hint. Not `.help`: the
    /// system shows none in a window that is not key. nil: none.
    public func pdTip(_ text: String?) -> some View { pdTip(text, spoken: true) }
    /// `spoken` false: VoiceOver has the same words already.
    func pdTip(_ text: String?, spoken: Bool) -> some View { modifier(EnvironmentTip(text: text ?? "", spoken: spoken)) }
    /// A tooltip under it after 0.5 s, and the pointing hand (`pointer`).
    func pdNoticeTip(_ text: String, floats: PDFloats, pointer: Bool = true) -> some View {
        modifier(Tip(text: text, floats: floats)).pointingHand(pointer)
    }
}

/// Where a view is in its window. Not view state: a list scrolls without redrawing its rows.
private final class FrameBox { var frame = CGRect.zero }

/// Keeps `box` at the view's frame in its window.
private struct FrameReader: View {
    let box: FrameBox
    var body: some View {
        GeometryReader { g in
            Color.clear.onAppear { box.frame = g.frame(in: .global) }.onChange(of: g.frame(in: .global)) { _, new in box.frame = new }
        }
    }
}

private struct EnvironmentTip: ViewModifier {
    let text: String, spoken: Bool
    @Environment(\.pdFloats) private var floats

    func body(content: Content) -> some View {
        if text.isEmpty { content } else { content.modifier(Tip(text: text, floats: floats)).accessibilityHint(spoken ? text : "") }
    }
}

private struct PointingHand: ViewModifier {
    let on: Bool
    @State private var pushed = false

    func body(content: Content) -> some View {
        content
            .onHover { inside in
                guard on, inside != pushed else { return }
                inside ? NSCursor.pointingHand.push() : NSCursor.pop()
                pushed = inside
            }
            // A view removed under the pointer never hears it leave.
            .onDisappear { if pushed { NSCursor.pop(); pushed = false } }
    }
}

private struct Tip: ViewModifier {
    let text: String
    let floats: PDFloats
    @State private var box = FrameBox()
    @State private var wait: Task<Void, Never>?
    @State private var inside = false

    func body(content: Content) -> some View { if floats.isSystem { content.help(text) } else { floating(content) } }

    private func floating(_ content: Content) -> some View {
        content
            .background(FrameReader(box: box))
            .onHover { inside in
                wait?.cancel()
                self.inside = inside
                guard inside else { return floats.tip(nil, .zero) }
                wait = Task { @MainActor in
                    try? await Task.sleep(for: .milliseconds(500))
                    // Clicked meanwhile: what it points at has done its work, or is gone.
                    let clicked = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: .leftMouseDown) < 0.5
                    if !Task.isCancelled, !clicked { floats.tip(text, box.frame) }
                }
            }
            .onDisappear {  // gone under the pointer: it never hears it leave
                wait?.cancel()
                if inside { floats.tip(nil, .zero) }
            }
    }
}

/// A pop-up button: runs its action, or opens its menu below itself.
struct NoticeButton<Label: View>: View {
    let action: PDNoticeAction
    let floats: PDFloats
    @ViewBuilder let label: () -> Label
    @State private var box = FrameBox()

    var body: some View {
        Button {
            floats.tip(nil, .zero)
            if let menu = action.menu { floats.menu(menu, box.frame) } else { action.run?() }
        } label: {
            HStack(spacing: 4) { label() }
        }
        .background(FrameReader(box: box))
    }
}

/// Who said it where (`context`; a lone pop-up's sentence has said it, and then a quote that only repeats it goes too), the quote
/// on a soft panel (`highlight` in amber), the next step, the other updates ("+2 more: …") and the quiet pills.
struct NoticeQuote: View {
    let content: PDNotice
    let lines: Int
    var context = true
    @Environment(\.pdTheme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 3) {
            if context, let context = content.context {
                Text(verbatim: context + ":").font(PDType.meta).foregroundStyle(theme.ink).lineLimit(PDNoticeLayout.openLines).fixedSize(horizontal: false, vertical: true)
            }
            if let detail = content.quote, !detail.isEmpty, lines > 0, context || detail != content.headline {
                Text(highlighted(detail)).font(PDType.meta).foregroundStyle(theme.ink).lineLimit(lines)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.horizontal, PDNoticeLayout.quotePadding.width).padding(.vertical, PDNoticeLayout.quotePadding.height)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(RoundedRectangle(cornerRadius: PDRadius.quote, style: .continuous).fill(theme.soft))
                    .pdCopy(detail, content.copy, hint: "Copy this text")
            }
            if let next = content.next {
                (Text("Next: ").fontWeight(.semibold) + Text(verbatim: next)).font(PDType.meta).foregroundStyle(theme.ink)
                    .lineLimit(PDNoticeLayout.openLines).fixedSize(horizontal: false, vertical: true).padding(.top, 1)
            }
            if !content.others.isEmpty {
                Text(verbatim: "+\(content.others.count) more: " + content.others.joined(separator: " · "))
                    .font(PDType.small).foregroundStyle(theme.secondaryInk).lineLimit(PDNoticeLayout.openLines).fixedSize(horizontal: false, vertical: true).padding(.top, 2)
            }
            if !content.pills.isEmpty {
                HStack(spacing: 5) { ForEach(content.pills, id: \.text) { PDPill($0.text, symbol: $0.symbol, role: .quiet) } }.padding(.top, 3)
            }
        }
    }

    /// The text with every `highlight` (case-insensitive) bold in amber.
    func highlighted(_ text: String) -> AttributedString {
        var out = AttributedString(text)
        guard let mark = content.highlight, !mark.isEmpty else { return out }
        var from = out.startIndex
        while let range = out[from...].range(of: mark, options: .caseInsensitive) {
            out[range].foregroundColor = theme.tone(.turn).ink
            out[range].font = PDType.font(11.5, .semibold)
            from = range.upperBound
        }
        return out
    }
}

/// A tooltip: what a button does, in a small bubble.
struct TipBubble: View {
    let text: String
    @Environment(\.pdTheme) private var theme

    var body: some View {
        let width = min(260, ceil((text as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 12)]).width) + 2)
        Text(verbatim: text).font(PDType.meta).foregroundStyle(theme.ink)
            .frame(width: width, alignment: .leading).fixedSize(horizontal: false, vertical: true)
            .padding(.horizontal, 10).padding(.vertical, 5)
            .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(theme.surface))
            .overlay(RoundedRectangle(cornerRadius: 10, style: .continuous).strokeBorder(theme.stroke))
            .accessibilityHidden(true)  // the button's hint says it
    }
}

/// A pop-up button's menu (Snooze ⌄): headers, dividers and items that highlight under the pointer.
struct FloatingMenu: View {
    let items: [PDMenuItem]
    let pick: (PDMenuItem) -> Void
    var onHover: (Bool) -> Void = { _ in }
    @Environment(\.pdTheme) private var theme
    @State private var hovered: Int?

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ForEach(Array(items.enumerated()), id: \.offset) { i, item in
                if item.kind == .divider {
                    Rectangle().fill(theme.stroke).frame(height: 1).padding(.vertical, 4).padding(.horizontal, 3)
                } else if item.kind == .header {
                    Text(verbatim: item.title).font(PDType.small).foregroundStyle(theme.secondaryInk)
                        .padding(.horizontal, 9).padding(.top, 4).padding(.bottom, 2)
                        .accessibilityAddTraits(.isHeader)
                } else {
                    Button { pick(item) } label: {
                        Text(verbatim: item.title).font(PDType.meta)
                            .foregroundStyle(hovered == i ? theme.onAccent : theme.ink)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 9).padding(.vertical, 5)
                            .background(RoundedRectangle(cornerRadius: 7, style: .continuous).fill(hovered == i ? theme.accent : .clear))
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .onHover { hovered = $0 ? i : hovered == i ? nil : hovered }
                    .pointingHand()
                }
            }
        }
        .padding(5)
        .frame(width: 270)
        .background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(theme.stroke))
        .onHover(perform: onHover)
    }
}

/// Shows the tooltips and menus of one window in child panels that never become key or activate the app. Keep one for each window (`floats` does not
/// keep it alive): pass `floats` to the root view, `attach` it once the window is there, and `detach` it when the window closes.
@MainActor
public final class PDFloatPanels {
    /// Each window gets its own look: the tooltips follow the app's accent.
    private let theme: PDTheme
    public init(theme: PDTheme = PDTheme()) { self.theme = theme }

    /// The pop-up's panel (or the open pop-up's window: only tooltips there).
    private weak var owner: NSWindow?
    /// The pointer is on the menu: the pop-up counts as hovered (its hide timer and held changes wait).
    private var onChildHover: (Bool) -> Void = { _ in }
    private var tipPanel: NSPanel?
    private var menuPanel: NSPanel?
    private var monitors: [Any] = []
    private var tipEnd: Any?
    /// The event that pressed the button, and how a system menu opens at a screen point. Tests replace both: nothing is shown there.
    var event: () -> NSEvent? = { NSApp?.currentEvent }
    var popUp: (NSMenu, NSPoint) -> Void = { $0.popUp(positioning: nil, at: $1, in: nil) }

    /// `onChildHover`: the pointer is on an open menu, or left it. Keep it apart from the notification's own `onHover`: a hide timer waits while either is true.
    public func attach(_ panel: NSWindow, onChildHover: @escaping (Bool) -> Void = { _ in }) {
        hideAll()
        (owner, self.onChildHover) = (panel, onChildHover)
    }

    /// The panel closes or steps aside: its floating parts go with it.
    public func detach(_ panel: NSWindow) {
        guard owner === panel else { return }
        hideAll()
        owner = nil
    }

    /// For the root view: `.environment(\.pdFloats, panels.floats)`.
    public var floats: PDFloats {
        PDFloats(tip: { [weak self] in self?.tip($0, $1) }, menu: { [weak self] in self?.menu($0, $1) })
    }

    /// The window hides but stays: its tooltip and menu go.
    public func hideAll() {
        tip(nil, .zero)
        close(menuPanel)
        menuPanel = nil
        monitors.forEach(NSEvent.removeMonitor)
        monitors = []
    }

    // MARK: Parts

    private func tip(_ text: String?, _ frame: CGRect) {
        close(tipPanel)
        tipPanel = nil
        tipEnd.map(NSEvent.removeMonitor)
        tipEnd = nil
        guard let text, menuPanel == nil, let anchor = screenRect(frame) else { return }
        tipPanel = show(TipBubble(text: text), mouse: false) { Self.below($0, anchor, in: $1) }
        // A click, a key or a scroll ends it: what it points at may move or go.
        tipEnd = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .keyDown, .scrollWheel]) { [weak self] event in
            MainActor.assumeIsolated { self?.tip(nil, .zero) }
            return event
        }
    }

    private func menu(_ items: [PDMenuItem], _ frame: CGRect) {
        guard menuPanel == nil else { return closeMenu() }  // a second click on the button closes it
        guard let anchor = screenRect(frame) else { return }
        hideAll()
        // Pressed without the mouse: the drawn menu lives in a window that never takes the keyboard, the system's own has arrows, Return and Esc.
        if Self.isKey(event()) {
            onChildHover(true)  // the notification waits while the menu is open
            popUp(systemMenu(items), NSPoint(x: anchor.minX, y: anchor.minY - 4))
            return onChildHover(false)
        }
        let view = FloatingMenu(items: items, pick: { [weak self] item in self?.closeMenu(); item.run?() },
                                 onHover: { [weak self] in self?.onChildHover($0) })
        menuPanel = show(view, mouse: true) { Self.below($0, anchor, in: $1, gap: 4) }
        // A click anywhere else closes it: in other apps (global) and in this one (local), but for its own button, which closes it itself.
        monitors = [NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
                        MainActor.assumeIsolated { self?.closeMenu() }
                    },
                    NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] event in
                        MainActor.assumeIsolated {
                            if let self, event.window !== self.menuPanel, !(event.window === self.owner && anchor.contains(NSEvent.mouseLocation)) { self.closeMenu() }
                        }
                        return event
                    }].compactMap { $0 }
    }

    static func isKey(_ event: NSEvent?) -> Bool { event?.type == .keyDown || event?.type == .keyUp }

    private func closeMenu() {
        guard menuPanel != nil else { return }
        close(menuPanel)
        menuPanel = nil
        monitors.forEach(NSEvent.removeMonitor)
        monitors = []
        onChildHover(false)
    }

    // MARK: Panels

    /// The owner's card frame on screen from a view's frame in the owner's window.
    private func screenRect(_ frame: CGRect) -> NSRect? {
        guard let owner, owner.isVisible, frame != .zero else { return nil }
        return NSRect(x: owner.frame.minX + frame.minX, y: owner.frame.maxY - frame.maxY, width: frame.width, height: frame.height)
    }

    private func show(_ view: some View, mouse: Bool, place: (CGSize, NSRect) -> NSRect) -> NSPanel? {
        guard let owner, let screen = owner.screen ?? NSScreen.main else { return nil }
        let host = PDFirstMouseHostingView(rootView: view.environment(\.pdTheme, theme))
        let size = host.fittingSize
        let panel = NSPanel(contentRect: place(size, screen.visibleFrame), styleMask: [.nonactivatingPanel, .borderless], backing: .buffered, defer: false)
        panel.isReleasedWhenClosed = false
        panel.isFloatingPanel = true
        panel.level = owner.level
        panel.hidesOnDeactivate = false
        panel.collectionBehavior = owner.collectionBehavior
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = true
        if !mouse { panel.ignoresMouseEvents = true }  // a tooltip never takes the pointer
        host.sizingOptions = []
        panel.contentView = host
        owner.addChildWindow(panel, ordered: .above)
        panel.alphaValue = 0
        panel.orderFrontRegardless()
        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion ? 0 : 0.12  // a fade only
            panel.animator().alphaValue = 1
        }
        return panel
    }

    private func close(_ panel: NSPanel?) {
        guard let panel else { return }
        panel.parent?.removeChildWindow(panel)
        // close, not orderOut: a hidden panel keeps its SwiftUI view alive and busy.
        panel.contentView = nil
        panel.close()
    }

    // MARK: Geometry (pure)

    /// A tooltip or menu: under its button, left edges level, inside the visible frame; above it when there is no room below.
    static func below(_ size: CGSize, _ anchor: NSRect, in visible: NSRect, gap: CGFloat = 6) -> NSRect {
        let x = max(visible.minX + 8, min(anchor.minX, visible.maxX - 8 - size.width))
        var y = anchor.minY - gap - size.height
        if y < visible.minY + 8 { y = anchor.maxY + gap }
        return NSRect(x: x, y: y, width: size.width, height: size.height)
    }
}

/// A notification's root view: clicks reach its buttons although its window never becomes key.
public final class PDFirstMouseHostingView<Content: View>: NSHostingView<Content> {
    override public func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}
