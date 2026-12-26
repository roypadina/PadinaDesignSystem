import AppKit
import SwiftUI
import XCTest
@testable import Gallery
@testable import PadinaDesignSystem

/// A Settings window works by keyboard and holds the system's controls. The windows are never shown.
@MainActor final class SettingsTests: XCTestCase {
    private final class Model: ObservableObject {
        @Published var page = "General"
        @Published var on = false
        @Published var number = 5
        @Published var choice = 1
        @Published var text = "old"
        @Published var chosen: String? = "one"
    }

    private struct Root: View {
        @ObservedObject var model: Model
        var pages = 3
        var body: some View {
            PDSettings(Array([
                PDSettingsPage("General", symbol: "gearshape") {
                    PDPane {
                        ForEach(["First", "Second", "Third", "Fourth"], id: \.self) { name in
                            PDGroup(name) { ForEach(0..<9) { PDLine("\(name) \($0)") { Text("value") } } }
                        }
                    }
                },
                PDSettingsPage("Controls", symbol: "switch.2") {
                    PDPane {
                        PDGroup("Only") {
                            PDToggle("Open at Login", caption: "At every start", isOn: $model.on)
                            PDStepper("Size", "\(model.number) pt", value: $model.number, in: 1...9)
                            PDPicker("Look for news", selection: $model.choice) { Text("Often").tag(1); Text("Seldom").tag(2) }
                            PDField("Server", text: $model.text, problem: "No answer")
                        }
                    }
                },
                PDSettingsPage("List", symbol: "list.bullet") {
                    PDPane {
                        PDGroup {
                            List(selection: $model.chosen) { ForEach(["one", "two", "three"], id: \.self) { Text($0).pdItem(selected: $0 == model.chosen).tag($0) } }.pdItems(count: 3)
                            PDAddRemove(addTip: "Add Person", removeTip: "Remove Person", add: {}, remove: nil)
                        }
                    }
                },
            ].prefix(pages)), selection: $model.page)
        }
    }

    private func wait(_ seconds: TimeInterval = 0.4) { RunLoop.main.run(until: Date().addingTimeInterval(seconds)) }

    private func window(_ model: Model, pages: Int = 3) -> NSWindow {
        let window = PDSettingsWindow.make(Root(model: model, pages: pages))
        wait()
        window.contentView?.layoutSubtreeIfNeeded()
        return window
    }

    private func all<T: NSView>(_ type: T.Type, _ view: NSView?) -> [T] { (view?.subviews ?? []).flatMap { [$0 as? T].compactMap { $0 } + all(type, $0) } }

    private func press(_ code: UInt16, _ character: Int, _ view: NSView) throws {
        let key = try XCTUnwrap(NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [.function, .numericPad], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: view.window?.windowNumber ?? 0,
                                                 context: nil, characters: String(UnicodeScalar(character)!), charactersIgnoringModifiers: String(UnicodeScalar(character)!), isARepeat: false, keyCode: code))
        view.keyDown(with: key)
        wait()
    }

    private func pageScroll(_ window: NSWindow) throws -> NSScrollView {
        try XCTUnwrap(all(NSScrollView.self, window.contentView).filter { !($0.documentView is NSTableView) }.max { $0.frame.height < $1.frame.height })
    }

    /// The down arrow in the sidebar goes to the open page's groups (the page scrolls there), then to the next page.
    func test_theArrowKeysWalkThroughPagesAndGroups() throws {
        let model = Model(), window = window(model)
        let sidebar = try XCTUnwrap(all(NSTableView.self, window.contentView).first)
        XCTAssertEqual(sidebar.numberOfRows, 3 + 4, "three pages, and the open one's four groups")
        XCTAssertTrue(window.makeFirstResponder(sidebar))
        XCTAssertEqual(try pageScroll(window).contentView.bounds.minY, 0, accuracy: 1)
        for _ in 0..<2 { try press(125, NSDownArrowFunctionKey, sidebar) }
        XCTAssertEqual(model.page, "General")
        let second = try pageScroll(window).contentView.bounds.minY
        XCTAssertGreaterThan(second, 200, "the page is at its second group")
        try press(125, NSDownArrowFunctionKey, sidebar)
        XCTAssertGreaterThan(try pageScroll(window).contentView.bounds.minY, second + 200, "and now at its third")
        for _ in 0..<2 { try press(125, NSDownArrowFunctionKey, sidebar) }
        XCTAssertEqual(model.page, "Controls")
        XCTAssertEqual(sidebar.numberOfRows, 3, "one group is not listed")
        XCTAssertEqual(window.title, "Controls", "the Window menu names the page")
        try press(126, NSUpArrowFunctionKey, sidebar)
        XCTAssertEqual(model.page, "General")
        XCTAssertEqual(try pageScroll(window).contentView.bounds.minY, 0, accuracy: 1, "a page opens at its top")
    }

    func test_onePageHasNoSidebar() {
        let model = Model()
        model.page = "gone in this version"
        let one = window(model, pages: 1)
        XCTAssertTrue(all(NSTableView.self, one.contentView).isEmpty)
        XCTAssertEqual(one.title, "General", "an unknown page shows the first")
        XCTAssertFalse(all(NSTableView.self, window(model, pages: 2).contentView).isEmpty, "two pages have one")
    }

    /// The controls are AppKit's, so they do what every switch and pop-up does; and what the user does reaches the app.
    func test_theControlsAreTheSystems() throws {
        let model = Model()
        model.page = "Controls"
        let view = window(model).contentView
        let toggle = try XCTUnwrap(all(NSSwitch.self, view).first)
        toggle.performClick(nil)
        XCTAssertTrue(model.on)
        XCTAssertEqual(all(NSStepper.self, view).count, 1)
        XCTAssertEqual(all(NSTextField.self, view).filter(\.isEditable).map(\.stringValue), ["old"])
    }

    func test_theArrowKeysWalkThroughAList() throws {
        let model = Model()
        model.page = "List"
        let window = window(model), list = try XCTUnwrap(all(NSTableView.self, window.contentView).last)
        XCTAssertEqual(list.numberOfRows, 3)
        XCTAssertTrue(window.makeFirstResponder(list))
        try press(125, NSDownArrowFunctionKey, list)
        XCTAssertEqual(model.chosen, "two")
    }

    /// The window keeps its width and has a least height, also when an earlier version left it narrower.
    func test_theWindow() {
        let name = "PDSettingsWindowTest-\(UUID().uuidString)", key = "NSWindow Frame \(name)"
        defer { UserDefaults.standard.removeObject(forKey: key) }
        UserDefaults.standard.set("100 100 520 300 0 0 1440 900 ", forKey: key)
        let window = PDSettingsWindow.make(Text("x"), autosave: name)
        XCTAssertEqual(window.contentRect(forFrameRect: window.frame).size, NSSize(width: 780, height: 480))
        XCTAssertFalse(window.isVisible)
        XCTAssertEqual(window.contentMaxSize.width, 780)
        let shown = self.window(Model())
        XCTAssertEqual(shown.contentMinSize, NSSize(width: 780, height: 480), "also once it is laid out")
        XCTAssertEqual(shown.contentRect(forFrameRect: shown.frame).size, NSSize(width: 780, height: 660))
        XCTAssertEqual(PDSettingsWindow.make(Text("x"), width: 940, resizesWidth: true).contentMaxSize.width, 10_000)
    }

    /// A long name, or a narrow window, never cuts a control off.
    func test_aLongNameGoesOverItsControl() {
        func height(_ name: String, _ width: CGFloat) -> CGFloat {
            let host = NSHostingView(rootView: PDLine(name) { Button("Choose…") {}.pdButton(tip: "x") }.frame(width: width))
            return host.fittingSize.height
        }
        XCTAssertEqual(height("Folder", 400), 34, accuracy: 2)
        XCTAssertGreaterThan(height("Folder for everything the print shop sends back to us", 260), 60)
    }

    func test_longCaptionsFold() {
        func height(_ text: String) -> CGFloat {
            let host = NSHostingView(rootView: PDCaption(text).frame(width: 300))
            wait(0.2)
            return host.fittingSize.height
        }
        let long = Array(repeating: "Harbor asks the shop once an hour.", count: 12).joined(separator: " ")
        XCTAssertLessThan(height(long), 40)
        XCTAssertLessThan(height("Short."), 20)
    }
}
