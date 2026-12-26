import AppKit
import SwiftUI

// Parts for Settings and other configuration windows: pages beside a sidebar, titled groups, one line per setting, sheets. The switches, pop-ups,
// steppers and fields are the system's own, so the keyboard and VoiceOver work as everywhere on the Mac.

// MARK: - The window

/// A page of a Settings window: its name and symbol in the sidebar, and what it shows, usually a `PDPane`.
public struct PDSettingsPage: Identifiable {
    public let title: String, symbol: String
    let content: AnyView
    public var id: String { title }

    public init(_ title: String, symbol: String, @ViewBuilder content: () -> some View) { (self.title, self.symbol, self.content) = (title, symbol, AnyView(content())) }
}

/// What a Settings window shows. Two pages or more: a sidebar with the pages, and under the open one its groups when it has three or more; a click or
/// the arrow keys go there. One page: no sidebar, its name in the title bar. Put it in a window from `PDSettingsWindow.make`.
public struct PDSettings: View {
    let pages: [PDSettingsPage]
    @Binding var selection: String
    @State private var groups: [String] = []
    @State private var group: String?
    @State private var jump: PDJump?
    @Environment(\.pdTheme) private var theme

    /// `selection`: the open page's title. Keep it (`@AppStorage`), so the window opens where it was left. An unknown title shows the first page.
    public init(_ pages: [PDSettingsPage], selection: Binding<String>) { (self.pages, _selection) = (pages, selection) }

    public var body: some View {
        if let page = pages.first(where: { $0.title == selection }) ?? pages.first {
            HStack(spacing: 0) {
                if pages.count > 1 {
                    PDSidebar(pages: pages, open: page.title, groups: groups.count > 2 ? groups : [], group: group) { title, name in
                        if title != page.title { (selection, groups, jump) = (title, [], nil) }
                        group = name
                        if let name { jump = PDJump(group: name, count: (jump?.count ?? 0) + 1) }
                    }
                    .frame(width: 196).background(theme.hero)
                    theme.stroke.frame(width: 1)
                }
                VStack(alignment: .leading, spacing: 0) {
                    let title = Text(verbatim: page.title).foregroundStyle(theme.ink).lineLimit(1).accessibilityAddTraits(.isHeader)
                    if pages.count > 1 {
                        title.font(PDType.sentence).padding(.horizontal, 24).padding(.top, 14).padding(.bottom, 8)
                    } else {
                        title.font(PDType.title).padding(.horizontal, 80).frame(maxWidth: .infinity).frame(height: 38).background(theme.hero)
                            .overlay(alignment: .bottom) { theme.stroke.frame(height: 1) }
                    }
                    page.content.id(page.title)
                        .environment(\.pdJump, jump)
                        .onPreferenceChange(PDGroupNames.self) { groups = $0 }
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                }
            }
            .background(theme.window)
            .background(PDWindowTitle(title: page.title))
            .ignoresSafeArea()
            .modifier(PDWindowControls())
        }
    }
}

/// The window around `PDSettings`: the page runs up to its top edge, the height is the user's, minimise and zoom are dimmed as in every Settings window.
@MainActor public enum PDSettingsWindow {
    /// `width`: 780 for pages of settings, about 940 when a page has a list and an editor side by side (`resizesWidth` then lets the user widen it).
    /// `autosave`: the name its place is kept under. The app keeps the window and shows it; it is not released on close.
    public static func make(_ root: some View, width: CGFloat = 780, height: CGFloat = 660, resizesWidth: Bool = false, autosave: String? = nil) -> NSWindow {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: width, height: height), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        // In a plain view: as the window's own content a hosting view takes the least size away again.
        let host = NSHostingView(rootView: root), holder = NSView(frame: NSRect(x: 0, y: 0, width: width, height: height))
        host.sizingOptions = []  // the window has its size, whatever the page
        host.frame = holder.bounds
        host.autoresizingMask = [.width, .height]
        holder.addSubview(host)
        window.contentView = holder
        window.contentMinSize = NSSize(width: width, height: min(480, height))
        window.contentMaxSize = NSSize(width: resizesWidth ? 10_000 : width, height: 10_000)
        window.setContentSize(NSSize(width: width, height: height))
        window.standardWindowButton(.miniaturizeButton)?.isEnabled = false
        window.standardWindowButton(.zoomButton)?.isEnabled = false
        window.center()
        if let autosave {
            window.setFrameAutosaveName(autosave)
            // A place kept by an earlier version of the window may be narrower or lower than this one can be.
            let size = window.contentRect(forFrameRect: window.frame).size
            let fits = NSSize(width: resizesWidth ? max(size.width, width) : width, height: max(size.height, window.contentMinSize.height))
            if fits != size { window.setContentSize(fits) }
        }
        return window
    }
}

/// The system's controls in the accent, and its tooltips: this window is key while it is used.
private struct PDWindowControls: ViewModifier {
    @Environment(\.pdTheme) private var theme
    func body(content: Content) -> some View { content.tint(theme.accent).environment(\.pdFloats, .system) }
}

/// The title bar shows no title, but the Window menu, Mission Control and VoiceOver name the window by it.
private struct PDWindowTitle: NSViewRepresentable {
    let title: String
    final class Probe: NSView {
        var title = "" { didSet { window?.title = title } }
        override func viewDidMoveToWindow() { window?.title = title }
    }
    func makeNSView(context: Context) -> Probe { Probe() }
    func updateNSView(_ view: Probe, context: Context) { if view.title != title { view.title = title } }
}

/// A system `List`: the arrow keys and VoiceOver walk through the pages and the open page's groups.
private struct PDSidebar: View {
    let pages: [PDSettingsPage], open: String, groups: [String], group: String?
    let go: (_ page: String, _ group: String?) -> Void
    @FocusState private var focused: Bool
    @Environment(\.pdTheme) private var theme

    private struct Row: Hashable { let page: String, group: String? }

    var body: some View {
        let current = Row(page: open, group: group.flatMap { groups.contains($0) ? $0 : nil })
        List(selection: Binding<Row?>(get: { current }, set: { if let row = $0, row != current { go(row.page, row.group) } })) {
            ForEach(pages) { page in
                let isOpen = page.title == open
                HStack(spacing: 8) {
                    Image(systemName: page.symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(isOpen ? theme.onAccent : theme.accent)
                        .frame(width: 24, height: 24).background(Circle().fill(isOpen ? theme.accent : theme.surface.opacity(0.75))).accessibilityHidden(true)
                    Text(verbatim: page.title).font(PDType.font(13, isOpen ? .bold : .medium)).foregroundStyle(theme.ink).lineLimit(1)
                }
                .frame(height: 28).modifier(look(Row(page: page.title, group: nil), current))
                if isOpen {
                    ForEach(groups, id: \.self) { name in
                        Text(verbatim: name).font(PDType.font(12, name == current.group ? .bold : .medium)).foregroundStyle(name == current.group ? theme.ink : theme.secondaryInk).lineLimit(2)
                            .minimumScaleFactor(0.92).allowsTightening(true).fixedSize(horizontal: false, vertical: true)  // 11 pt at least, then a second line
                            .frame(maxWidth: .infinity, minHeight: 21, alignment: .leading).contentShape(Rectangle())
                            .simultaneousGesture(TapGesture().onEnded { go(page.title, name) })  // a click on the one that is already chosen goes there again
                            .accessibilityHint("Goes to this part of \(page.title)")
                            .padding(.leading, 32).modifier(look(Row(page: page.title, group: name), current))
                    }
                }
            }
        }
        .listStyle(.sidebar).scrollContentBackground(.hidden)
        .environment(\.sidebarRowSize, .small).environment(\.defaultMinListRowHeight, 20)
        .focused($focused)
        .accessibilityLabel("Pages")
        .padding(.top, 38)  // the window's buttons
    }

    private func look(_ row: Row, _ current: Row) -> RowLook { RowLook(tag: row, selected: row == current, focused: focused, theme: theme) }

    private struct RowLook: ViewModifier {
        let tag: Row, selected: Bool, focused: Bool, theme: PDTheme
        func body(content: Content) -> some View {
            let shape = RoundedRectangle(cornerRadius: 6, style: .continuous)
            content.tag(tag)
                .environment(\.backgroundProminence, .standard)
                .listRowSeparator(.hidden).listRowInsets(EdgeInsets())
                .listRowBackground(ZStack { if selected { shape.fill(theme.track); if focused { shape.strokeBorder(theme.accent, lineWidth: 1.5) } } }.padding(.horizontal, 8))
        }
    }
}

/// Where the sidebar sends a pane; `count` tells a second click on the same group from none.
struct PDJump: Equatable { var group: String, count: Int }

private struct PDJumpKey: EnvironmentKey { static let defaultValue: PDJump? = nil }

extension EnvironmentValues {
    var pdJump: PDJump? { get { self[PDJumpKey.self] } set { self[PDJumpKey.self] = newValue } }
}

/// The titles of a page's groups, top to bottom: the sidebar lists them, so no app keeps a second list.
struct PDGroupNames: PreferenceKey {
    static let defaultValue: [String] = []
    static func reduce(value: inout [String], nextValue: () -> [String]) { value += nextValue() }
}

// MARK: - A page

/// A page's groups, one under another; it scrolls when the window is lower. `scrolls: false` for a page whose table or list fills the height.
public struct PDPane<Content: View>: View {
    let scrolls: Bool, content: Content
    @Environment(\.pdTheme) private var theme
    @Environment(\.pdJump) private var jump
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    public init(scrolls: Bool = true, @ViewBuilder content: () -> Content) { (self.scrolls, self.content) = (scrolls, content()) }

    public var body: some View {
        Group {
            if scrolls {
                ScrollViewReader { reader in
                    ScrollView { groups }
                        .onChange(of: jump) { _, jump in if let jump { withAnimation(PDMotion.open(reduceMotion)) { reader.scrollTo(jump.group, anchor: .top) } } }
                }
            } else {
                groups.frame(maxHeight: .infinity, alignment: .top)
            }
        }
        .font(PDType.font(13)).foregroundStyle(theme.ink).tint(theme.accent)
        .background(theme.window, ignoresSafeAreaEdges: [])
    }

    private var groups: some View {
        VStack(alignment: .leading, spacing: 18) { content }
            .padding(.horizontal, 20).padding(.top, 4).padding(.bottom, 18).frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// Settings that belong together: a title, a line about them, and the settings (`PDLine` and its kin). `trailing`: one small button at the right of the
/// title ("Add Rule…").
public struct PDGroup<Content: View, Trailing: View>: View {
    let title: String, caption: String, columns: Int, content: Content, trailing: Trailing
    @State private var pointedAt = false
    @AccessibilityFocusState private var spoken: Bool
    @Environment(\.pdTheme) private var theme
    @Environment(\.pdJump) private var jump
    @Environment(\.colorSchemeContrast) private var contrast

    /// `columns`: 2 for short settings (switches, small numbers). They read left to right.
    public init(_ title: String = "", caption: String = "", columns: Int = 1, @ViewBuilder content: () -> Content, @ViewBuilder trailing: () -> Trailing) {
        (self.title, self.caption, self.columns, self.content, self.trailing) = (title, caption, columns, content(), trailing())
    }

    public var body: some View {
        let shape = RoundedRectangle(cornerRadius: PDRadius.inner, style: .continuous)
        VStack(alignment: .leading, spacing: 7) {
            if !title.isEmpty || !caption.isEmpty {
                VStack(alignment: .leading, spacing: 2) {
                    if !title.isEmpty {
                        HStack(spacing: PDSpace.gap) {
                            Text(verbatim: title).font(PDType.title).foregroundStyle(theme.ink).accessibilityAddTraits(.isHeader).accessibilityFocused($spoken)
                            Spacer(minLength: 8)
                            trailing
                        }
                        .frame(minHeight: 20)
                    }
                    if !caption.isEmpty { PDCaption(caption) }
                }
                .padding(.horizontal, 4)
            }
            rows.padding(.vertical, 2).background(theme.soft).clipShape(shape)
                // Pointed at from the sidebar: seen also when the page had nothing to scroll.
                .overlay { if pointedAt { shape.strokeBorder(theme.accent, lineWidth: 2) } else if contrast == .increased { shape.strokeBorder(theme.ink) } }
        }
        .id(title)
        .preference(key: PDGroupNames.self, value: title.isEmpty ? [] : [title])
        .task(id: jump) {
            guard let jump, jump.group == title else { return pointedAt = false }
            (pointedAt, spoken) = (true, true)
            try? await Task.sleep(for: .seconds(1.2))
            pointedAt = false
        }
    }

    // Each line draws the hairline above itself; the first one's is cut off here, so lines may come and go.
    private var rows: some View {
        Group {
            if columns > 1 {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 0, alignment: .top), count: columns), spacing: 0) { content }
            } else {
                VStack(alignment: .leading, spacing: 0) { content }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading).padding(.top, -1).clipped()
    }
}

extension PDGroup where Trailing == EmptyView {
    public init(_ title: String = "", caption: String = "", columns: Int = 1, @ViewBuilder content: () -> Content) {
        self.init(title, caption: caption, columns: columns, content: content) { EmptyView() }
    }
}

/// Small explaining words. More than two lines fold behind "More", so a long explanation never pushes the settings away. Markdown: `code`, **bold**,
/// links.
public struct PDCaption: View {
    let text: String
    @State private var open = false
    @State private var whole: CGFloat = 0
    @State private var shown: CGFloat = 0
    @Environment(\.pdTheme) private var theme

    public init(_ text: String) { self.text = text }

    private var words: Text { Text(LocalizedStringKey(text)).font(PDType.font(11.5)) }

    public var body: some View {
        HStack(alignment: .lastTextBaseline, spacing: 6) {
            words.lineLimit(open ? nil : 2).fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, alignment: .leading)
                .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { shown = $0 }
                .background(alignment: .top) {
                    words.fixedSize(horizontal: false, vertical: true).hidden().accessibilityHidden(true)
                        .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { whole = $0 }
                }
                .accessibilityLabel(Text(LocalizedStringKey(text)))  // all of it, folded or not
            if open || whole > shown + 2 {
                Button(open ? "Less" : "More") { open.toggle() }.buttonStyle(.plain).font(PDType.font(11.5, .bold)).foregroundStyle(theme.accent).fixedSize()
                    .pdTip(open ? "Fold these words" : "Show all of it")
            }
        }
        .foregroundStyle(theme.secondaryInk).tint(theme.accent)
    }
}

// MARK: - Lines

/// One setting: its name, a few words under it when the name is not enough, and its control at the right. When both do not fit on one line the control
/// goes under the name. There is a ready one for a switch, a pop-up, a number and a field (`PDToggle`, `PDPicker`, `PDStepper`, `PDField`); use this one
/// for everything else: a value, a button, a slider, radio buttons, several controls. Give a control in it its own label with `labelsHidden()`.
public struct PDLine<Control: View>: View {
    let title: String, caption: String, problem: String, symbol: String?, strong: Bool, control: Control
    var spoken = true
    @Environment(\.pdTheme) private var theme
    @Environment(\.isEnabled) private var enabled

    /// `problem`: what is wrong with this setting, in its place under the name. `symbol`: before the name. `strong`: an item in a list ("Fix the build"),
    /// not a setting.
    public init(_ title: String, caption: String = "", problem: String = "", symbol: String? = nil, strong: Bool = false, @ViewBuilder control: () -> Control) {
        (self.title, self.caption, self.problem, self.symbol, self.strong, self.control) = (title, caption, problem, symbol, strong, control())
    }

    public var body: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: 10) {
                words.layoutPriority(1)
                Spacer(minLength: 8)
                control.fixedSize()
            }
            VStack(alignment: .leading, spacing: 6) { words; HStack { Spacer(minLength: 0); control } }
        }
        .modifier(PDLineEdge(tall: !caption.isEmpty || !problem.isEmpty))
    }

    private var words: some View {
        HStack(spacing: 10) {
            if let symbol { Image(systemName: symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(theme.secondaryInk).accessibilityHidden(true) }
            VStack(alignment: .leading, spacing: 1) {
                Text(verbatim: title).font(PDType.font(13, strong ? .semibold : .medium)).foregroundStyle(enabled ? theme.ink : theme.secondaryInk).accessibilityHidden(!spoken)
                if !caption.isEmpty {
                    // It wraps before it pushes the control down.
                    Text(verbatim: caption).font(PDType.font(11.5)).foregroundStyle(theme.secondaryInk).lineLimit(3).fixedSize(horizontal: false, vertical: true)
                        .frame(minWidth: 0, idealWidth: 150, maxWidth: .infinity, alignment: .leading).accessibilityHidden(!spoken)
                }
                if !problem.isEmpty { PDProblem(problem).frame(minWidth: 0, idealWidth: 150, maxWidth: .infinity, alignment: .leading) }
            }
        }
    }

    /// The control says the name and the caption itself: VoiceOver must not read them twice.
    func saidByControl() -> PDLine { var line = self; line.spoken = false; return line }
}

/// The room around a line, and the hairline above it.
private struct PDLineEdge: ViewModifier {
    var tall = false
    @Environment(\.pdTheme) private var theme
    func body(content: Content) -> some View {
        content.padding(.horizontal, 14).padding(.vertical, tall ? 6 : 4).frame(minHeight: 33)
            .frame(maxWidth: .infinity, alignment: .leading)
            .overlay(alignment: .top) { theme.stroke.frame(height: 1).padding(.horizontal, 14) }
    }
}

/// A setting that is on or off. Name it by what is so when it is on: "Open at Login".
public struct PDToggle: View {
    let title: String, caption: String, problem: String
    @Binding var isOn: Bool
    public init(_ title: String, caption: String = "", problem: String = "", isOn: Binding<Bool>) { (self.title, self.caption, self.problem, _isOn) = (title, caption, problem, isOn) }
    public var body: some View {
        PDLine(title, caption: caption, problem: problem) { Toggle(title, isOn: $isOn).labelsHidden().toggleStyle(.switch).controlSize(.mini).accessibilityHint(caption) }.saidByControl()
    }
}

/// One of several values, in a pop-up. Up to three short ones can be radio buttons instead (`radio`).
public struct PDPicker<Value: Hashable, Options: View>: View {
    let title: String, caption: String, radio: Bool, options: Options
    @Binding var selection: Value
    /// `options`: `Text("Every hour").tag(60)` and so on.
    public init(_ title: String, caption: String = "", radio: Bool = false, selection: Binding<Value>, @ViewBuilder options: () -> Options) {
        (self.title, self.caption, self.radio, _selection, self.options) = (title, caption, radio, selection, options())
    }
    public var body: some View {
        PDLine(title, caption: caption) {
            let picker = Picker(title, selection: $selection) { options }.labelsHidden().fontDesign(.rounded).accessibilityHint(caption)
            if radio { picker.pickerStyle(.radioGroup).horizontalRadioGroupLayout() } else { picker.pickerStyle(.menu) }
        }
        .saidByControl()
    }
}

/// A number with small steps. `words`: the value as people say it, "80%" or "9 pt".
public struct PDStepper<Value: Strideable>: View {
    let title: String, words: String, caption: String, range: ClosedRange<Value>, step: Value.Stride
    @Binding var value: Value
    public init(_ title: String, _ words: String, caption: String = "", value: Binding<Value>, in range: ClosedRange<Value>, step: Value.Stride = 1) {
        (self.title, self.words, self.caption, _value, self.range, self.step) = (title, words, caption, value, range, step)
    }
    public var body: some View {
        PDLine(title, caption: caption) {
            HStack(spacing: 6) {
                Text(verbatim: words).monospacedDigit()
                Stepper(title, value: $value, in: range, step: step).labelsHidden()
            }
            // The system's stepper says no value: one element with the words, and VoiceOver's own up and down.
            .accessibilityElement(children: .ignore).accessibilityLabel(title).accessibilityValue(words).accessibilityHint(caption)
            .accessibilityAdjustableAction { direction in
                let next = value.advanced(by: direction == .increment ? step : -step)
                if range.contains(next) { value = next }
            }
        }
        .saidByControl()
    }
}

/// Words the user types; `secret` for a key or a password. Its own button ("Connect") goes in `button`.
public struct PDField<Button: View>: View {
    let title: String, prompt: String, caption: String, problem: String, secret: Bool, width: CGFloat, button: Button
    @Binding var text: String
    @Environment(\.pdTheme) private var theme

    /// `prompt`: an example, or what an empty field means ("Default topic"). Save on `onSubmit` and when the page closes, or at every key.
    public init(_ title: String, text: Binding<String>, prompt: String = "", caption: String = "", problem: String = "", secret: Bool = false, width: CGFloat = 240, @ViewBuilder button: () -> Button) {
        (self.title, _text, self.prompt, self.caption, self.problem, self.secret, self.width, self.button) = (title, text, prompt, caption, problem, secret, width, button())
    }

    public var body: some View {
        PDLine(title, caption: caption, problem: problem) {
            HStack(spacing: PDSpace.gap) {
                let example = theme.example(prompt)
                Group {
                    if secret { SecureField(title, text: $text, prompt: example) } else { TextField(title, text: $text, prompt: example) }
                }
                .labelsHidden().accessibilityLabel(title).accessibilityHint(problem.isEmpty ? caption : problem).pdField(width: width)
                button
            }
        }
        .saidByControl()
    }
}

extension PDField where Button == EmptyView {
    public init(_ title: String, text: Binding<String>, prompt: String = "", caption: String = "", problem: String = "", secret: Bool = false, width: CGFloat = 240) {
        self.init(title, text: text, prompt: prompt, caption: caption, problem: problem, secret: secret, width: width) { EmptyView() }
    }
}

extension PDTheme {
    /// Example words in an empty field, lighter than what is typed (still 4.5:1). `PDField` uses it; give it as the `prompt` of any other field: built
    /// with the macOS 27 SDK, a plain one is as dark as typed text.
    public func example(_ words: String) -> Text { Text(verbatim: words).foregroundStyle(secondaryInk.opacity(0.85)).fontWeight(.regular) }
}

extension View {
    /// The look of a system text field outside a `PDField`, or of a `TextEditor` (give it a `height`): its own box, with the accent's edge while it is
    /// typed in.
    public func pdField(width: CGFloat? = nil, height: CGFloat = 24) -> some View { modifier(PDFieldLook(width: width, height: height)) }
}

private struct PDFieldLook: ViewModifier {
    let width: CGFloat?, height: CGFloat
    @FocusState private var focused: Bool
    @Environment(\.pdTheme) private var theme
    @Environment(\.colorSchemeContrast) private var contrast
    @Environment(\.isEnabled) private var enabled

    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: 7, style: .continuous)
        content.textFieldStyle(.plain).scrollContentBackground(.hidden).focused($focused).font(PDType.font(13))
            .padding(.horizontal, 8).padding(.vertical, height > 24 ? 6 : 0).frame(width: width, height: height)
            .background(shape.fill(theme.surface))
            .overlay(shape.strokeBorder(focused ? theme.accent : contrast == .increased ? theme.ink : theme.stroke, lineWidth: focused ? 2 : 1))
            .opacity(enabled ? 1 : 0.6)
    }
}

/// Anything else in a group, between hairlines: checkboxes, an editor, a picture, a row of buttons.
public struct PDBlock<Content: View>: View {
    let content: Content
    public init(@ViewBuilder content: () -> Content) { self.content = content() }
    public var body: some View { content.frame(maxWidth: .infinity, alignment: .leading).modifier(PDLineEdge(tall: true)) }
}

/// What is wrong, right where it is wrong.
public struct PDProblem: View {
    let text: String
    @Environment(\.pdTheme) private var theme
    public init(_ text: String) { self.text = text }
    public var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 4) {
            Image(systemName: "exclamationmark.triangle.fill").font(.system(size: 10, weight: .bold))
            Text(verbatim: text).font(PDType.font(11.5, .semibold)).fixedSize(horizontal: false, vertical: true)
        }
        .foregroundStyle(theme.tone(.fix).ink)
        .accessibilityElement(children: .ignore).accessibilityLabel("Problem: \(text)")
    }
}

/// Nothing in a group yet. With a `symbol`: what would be here and the button that adds the first one. Without: one quiet line, for a list that is often
/// empty.
public struct PDNothing<Actions: View>: View {
    let text: String, symbol: String?, actions: Actions
    @Environment(\.pdTheme) private var theme
    public init(_ text: String, symbol: String? = nil, @ViewBuilder actions: () -> Actions) { (self.text, self.symbol, self.actions) = (text, symbol, actions()) }
    public var body: some View {
        let words = Text(verbatim: text).font(PDType.font(13)).foregroundStyle(theme.secondaryInk).fixedSize(horizontal: false, vertical: true)
        if let symbol {
            VStack(spacing: 8) {
                Image(systemName: symbol).font(.system(size: 18, weight: .medium)).foregroundStyle(theme.accent).accessibilityHidden(true)
                words.multilineTextAlignment(.center)
                actions
            }
            .padding(.vertical, 18).padding(.horizontal, 14).frame(maxWidth: .infinity)
        } else {
            HStack { words; Spacer(minLength: 8); actions }.modifier(PDLineEdge())
        }
    }
}

extension PDNothing where Actions == EmptyView {
    public init(_ text: String, symbol: String? = nil) { self.init(text, symbol: symbol) { EmptyView() } }
}

// MARK: - A list with add and remove

extension View {
    /// On a system `List(selection:)` in a `PDGroup`: as high as its rows, from `least` to `most` of them, then it scrolls. The app keeps its own
    /// `onMove`, context menu and double-click.
    public func pdItems(count: Int, rowHeight: CGFloat = 34, least: Int = 2, most: Int = 6) -> some View {
        listStyle(.plain).scrollContentBackground(.hidden).scrollDisabled(count <= most)
            .environment(\.defaultMinListRowHeight, rowHeight)
            .frame(height: CGFloat(min(max(count, least), most)) * rowHeight).padding(.top, 5).padding(.bottom, 4)
    }

    /// On each row of it: the card with the accent's outline while it is selected.
    public func pdItem(selected: Bool, rowHeight: CGFloat = 34) -> some View { modifier(PDItemLook(selected: selected, height: rowHeight)) }
}

private struct PDItemLook: ViewModifier {
    let selected: Bool, height: CGFloat
    @Environment(\.pdTheme) private var theme
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: PDRadius.chip, style: .continuous)
        content.padding(.horizontal, 6).frame(maxWidth: .infinity, alignment: .leading).frame(height: height)
            .environment(\.backgroundProminence, .standard)
            .listRowSeparator(.hidden).listRowInsets(EdgeInsets())
            .listRowBackground(ZStack {
                theme.soft  // hides the system's own fill
                if selected { shape.fill(theme.surface).overlay(shape.strokeBorder(theme.accent, lineWidth: 2)).padding(.horizontal, 5).padding(.vertical, 1) }
            })
    }
}

/// The + of `PDAddRemove`.
public struct PDPlus: View {
    let tip: String
    public var body: some View { Label(tip, systemImage: "plus").labelStyle(.iconOnly) }
}

/// The + and − under a list. `add`: a button's action, or a menu's items when there is more than one kind to add. `more`: what else belongs there
/// ("Edit…", an Undo).
public struct PDAddRemove<Add: View, More: View>: View {
    let addTip: String, removeTip: String, add: Add, remove: (() -> Void)?, more: More

    /// One kind to add. `remove`: nil while nothing is selected.
    public init(addTip: String, removeTip: String, add: @escaping () -> Void, remove: (() -> Void)?, @ViewBuilder more: () -> More) where Add == Button<PDPlus> {
        (self.addTip, self.removeTip, self.add, self.remove, self.more) = (addTip, removeTip, Button(action: add) { PDPlus(tip: addTip) }, remove, more())
    }

    public var body: some View {
        PDBlock {
            HStack(spacing: PDSpace.gap) {
                add.menuStyle(.button).menuIndicator(.hidden).pdButton(small: true, tip: addTip).fixedSize()
                Button { remove?() } label: { Image(systemName: "minus").frame(height: 10) }.pdButton(small: true, tip: removeTip).accessibilityLabel(removeTip).disabled(remove == nil)
                more
            }
        }
    }
}

extension PDAddRemove where More == EmptyView {
    public init(addTip: String, removeTip: String, add: @escaping () -> Void, remove: (() -> Void)?) where Add == Button<PDPlus> {
        self.init(addTip: addTip, removeTip: removeTip, add: add, remove: remove) { EmptyView() }
    }

    /// Several kinds, in a menu.
    public init<Items: View>(addTip: String, removeTip: String, remove: (() -> Void)?, @ViewBuilder items: () -> Items) where Add == Menu<PDPlus, Items> {
        (self.addTip, self.removeTip, self.add, self.remove, more) = (addTip, removeTip, Menu(content: items) { PDPlus(tip: addTip) }, remove, EmptyView())
    }
}

// MARK: - Sheets

/// A sheet or small window that sets something up: a title and a line on the header's colours, the settings in groups or `PDStep`s, and the buttons at
/// the bottom, the main one last and filled. Give it its width; a long one also gets a height and `scrolls`, so the title and the buttons stay. For a
/// question or one field use `PDSheet`.
public struct PDSetupSheet<Content: View, Leading: View, Buttons: View>: View {
    let title: String, text: String, scrolls: Bool, content: Content, leading: Leading, buttons: Buttons
    @Environment(\.pdTheme) private var theme

    /// `leading`: at the left of the buttons, a third button ("Try It") or what is going on.
    public init(_ title: String, text: String = "", scrolls: Bool = false, @ViewBuilder content: () -> Content, @ViewBuilder leading: () -> Leading, @ViewBuilder buttons: () -> Buttons) {
        (self.title, self.text, self.scrolls, self.content, self.leading, self.buttons) = (title, text, scrolls, content(), leading(), buttons())
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            VStack(alignment: .leading, spacing: 4) {
                Text(verbatim: title).font(PDType.font(18, .heavy)).foregroundStyle(theme.ink).fixedSize(horizontal: false, vertical: true).accessibilityAddTraits(.isHeader)
                if !text.isEmpty { PDCaption(text) }
            }
            .padding(.horizontal, 20).padding(.top, 16).padding(.bottom, 12).frame(maxWidth: .infinity, alignment: .leading)
            .background(theme.hero)
            let parts = VStack(alignment: .leading, spacing: 14) { content }.padding(.horizontal, 20).padding(.vertical, 14).frame(maxWidth: .infinity, alignment: .leading)
                .font(PDType.font(13)).foregroundStyle(theme.ink)
            if scrolls { ScrollView { parts } } else { parts }
            if scrolls { theme.stroke.frame(height: 1) }
            HStack(spacing: PDSpace.gap) {
                leading.font(PDType.font(13)).foregroundStyle(theme.ink)
                Spacer(minLength: 0)
                buttons
            }
            .padding(.horizontal, 20).padding(.top, scrolls ? 12 : 0).padding(.bottom, 16)
        }
        .background(theme.window)
        .modifier(PDWindowControls())
    }
}

extension PDSetupSheet where Leading == EmptyView {
    public init(_ title: String, text: String = "", scrolls: Bool = false, @ViewBuilder content: () -> Content, @ViewBuilder buttons: () -> Buttons) {
        self.init(title, text: text, scrolls: scrolls, content: content, leading: { EmptyView() }, buttons: buttons)
    }
}

/// Things to do in order: a number for each, joined by a line; a done one has a check. What the step needs goes under its title.
public struct PDSetupStep<Content: View>: View {
    let number: Int, title: String, done: Bool, last: Bool, content: Content
    @Environment(\.pdTheme) private var theme

    public init(_ number: Int, _ title: String, done: Bool = false, last: Bool = false, @ViewBuilder content: () -> Content) {
        (self.number, self.title, self.done, self.last, self.content) = (number, title, done, last, content())
    }

    public var body: some View {
        HStack(alignment: .top, spacing: 10) {
            VStack(spacing: 3) {
                ZStack {
                    Circle().fill(done ? theme.tone(.ready).circle : theme.accentPale)
                    if done { Image(systemName: "checkmark").font(.system(size: 10, weight: .bold)).foregroundStyle(theme.circleInk) }
                    else { Text(verbatim: "\(number)").font(PDType.font(12, .bold)).foregroundStyle(theme.accent) }
                }
                .frame(width: 22, height: 22)
                if !last { theme.stroke.frame(width: 2).frame(maxHeight: .infinity) }
            }
            .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 5) {
                Text(verbatim: title).font(PDType.rowTitle).foregroundStyle(theme.ink).frame(minHeight: 22)
                    .accessibilityLabel("Step \(number)\(done ? ", done" : ""): \(title)").accessibilityAddTraits(.isHeader)
                content
            }
            .padding(.bottom, last ? 0 : 12).frame(maxWidth: .infinity, alignment: .leading)
        }
        .fixedSize(horizontal: false, vertical: true)
    }
}

/// At the bottom of an editor that has its own Save: what is wrong or what happened at the left, the buttons at the right.
public struct PDSaveBar<Buttons: View>: View {
    let problem: String, done: String, buttons: Buttons
    @Environment(\.pdTheme) private var theme
    public init(problem: String = "", done: String = "", @ViewBuilder buttons: () -> Buttons) { (self.problem, self.done, self.buttons) = (problem, done, buttons()) }
    public var body: some View {
        HStack(spacing: PDSpace.gap) {
            if !problem.isEmpty { PDProblem(problem) } else if !done.isEmpty { PDDone(done) }
            Spacer(minLength: 8)
            buttons.fixedSize()
        }
        .padding(.horizontal, 20).padding(.vertical, 10).background(theme.window).overlay(alignment: .top) { theme.stroke.frame(height: 1) }
    }
}
